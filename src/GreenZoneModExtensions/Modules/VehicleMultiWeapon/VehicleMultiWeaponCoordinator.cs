using System;
using System.Collections.Generic;
using System.Text;
using GreenZone.ModExtensions.Contracts;
using GreenZone.ModExtensions.Core;
using GreenZone.PlayerSessions;

namespace GreenZone.ModExtensions.Modules.VehicleMultiWeapon
{
    /// <summary>
    /// Pure, platform-independent coordinator implementing turret multi-weapon switching on firemode toggle (<c>V</c>),
    /// cooldown enforcement, slot state synchronization, backport-safe slot 0 preservation,
    /// debounced disk persistence, and periodic orphan-vehicle cleanup.
    /// </summary>
    public sealed class VehicleMultiWeaponCoordinator
    {
        /// <summary>Unturned <c>ItemGunAsset</c> state byte index storing <c>EFiremode</c>.</summary>
        public const int FiremodeStateIndex = 11;

        /// <summary>Minimum byte length of a valid Unturned firearm state array.</summary>
        public const int MinimumWeaponStateLength = 18;

        /// <summary>Current JSON payload schema version used for cross-plugin vehicle state export/import.</summary>
        public const int ExportPayloadVersion = 1;

        /// <summary>Interval in seconds between lightweight seat-tracking reconciliation sweeps in <see cref="OnFixedTick"/>.</summary>
        public const float DefaultSeatReconcileIntervalSeconds = 0.5f;

        private static readonly UTF8Encoding StrictUtf8NoBom =
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        private readonly VehicleMultiWeaponConfig config;
        private readonly VehicleWeaponStateRepository repository;
        private readonly ITurretEquipmentAdapter adapter;
        private readonly IModExtensionsHost host;
        private readonly string moduleId;

        private readonly Dictionary<ulong, ActiveGunnerSession> activeSessions =
            new Dictionary<ulong, ActiveGunnerSession>();
        private readonly List<ulong> tickPlayerBuffer = new List<ulong>(16);
        private readonly HashSet<string> loggedMissingAssets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private float dirtyElapsedSeconds;
        private float cleanupElapsedSeconds;
        private float reconcileElapsedSeconds;

        /// <summary>Creates a new coordinator bound to configuration, repository, and turret equipment adapter.</summary>
        public VehicleMultiWeaponCoordinator(
            VehicleMultiWeaponConfig config,
            VehicleWeaponStateRepository repository,
            ITurretEquipmentAdapter adapter,
            IModExtensionsHost host = null,
            string moduleId = "vehicle-multi-weapon")
        {
            this.config = config ?? throw new ArgumentNullException(nameof(config));
            this.repository = repository ?? throw new ArgumentNullException(nameof(repository));
            this.adapter = adapter ?? throw new ArgumentNullException(nameof(adapter));
            this.host = host;
            this.moduleId = string.IsNullOrWhiteSpace(moduleId) ? "vehicle-multi-weapon" : moduleId.Trim();
        }

        /// <summary>Number of gunners currently tracked in configured multi-weapon turret seats.</summary>
        public int ActiveGunnerCount => activeSessions.Count;

        /// <summary>
        /// Scans currently seated turret passengers and attaches tracking sessions.
        /// Enables seamless hot-reload while players are already occupying configured vehicles.
        /// </summary>
        public void ReconcileSeatedPassengers()
        {
            var seated = adapter.GetCurrentlySeatedTurretPassengers();
            if (seated == null || seated.Count == 0)
            {
                return;
            }

            for (var i = 0; i < seated.Count; i++)
            {
                var info = seated[i];
                OnPassengerEntered(
                    info.PlayerId,
                    info.VehicleInstanceId,
                    info.VehicleId,
                    info.VehicleGuid,
                    info.SeatIndex);
            }
        }

        /// <summary>
        /// Handles a player entering a vehicle seat (after vanilla <c>InteractableVehicle.addPlayer</c> has equipped the default turret).
        /// </summary>
        public void OnPassengerEntered(
            ulong playerId,
            uint vehicleInstanceId,
            ushort vehicleId,
            Guid vehicleGuid,
            byte seatIndex)
        {
            if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(playerId) || vehicleInstanceId == 0)
            {
                return;
            }

            var seatKey = new VehicleSeatKey(vehicleInstanceId, seatIndex);

            // Clean up any stale session for this player or this seat before attaching.
            if (activeSessions.TryGetValue(playerId, out var existingPlayerSession))
            {
                SaveSessionState(existingPlayerSession, allowEquipmentRead: false);
                activeSessions.Remove(playerId);
            }

            DetachOtherOccupantOfSeat(seatKey, playerId);

            var profile = config.FindMatchingProfile(vehicleGuid, vehicleId, seatIndex);
            if (profile == null)
            {
                return;
            }

            var snapshot = adapter.GetEquipmentSnapshot(playerId, vehicleInstanceId, seatIndex);
            if (!snapshot.IsValid || !snapshot.IsAlive || !snapshot.IsInSameVehicleAndSeat || !snapshot.IsTurret)
            {
                return;
            }

            var desiredSlotIndex = 0;
            if (repository.TryGetActiveSlotIndex(seatKey, out var persistedSlotIndex) &&
                persistedSlotIndex > 0 &&
                persistedSlotIndex < profile.Weapons.Count)
            {
                desiredSlotIndex = persistedSlotIndex;
            }

            if (desiredSlotIndex > 0 && TryAttachSecondarySlotOnEnter(playerId, seatKey, profile, desiredSlotIndex, snapshot))
            {
                return;
            }

            if (desiredSlotIndex > 0)
            {
                // Graceful fallback to slot 0 when saved secondary weapon asset cannot be resolved.
                repository.SetActiveSlotIndex(seatKey, profile.ProfileId, 0);
            }

            AttachPrimarySlotOnEnter(playerId, seatKey, profile, snapshot);
        }

        /// <summary>
        /// Non-destructively snapshots live equipment state immediately before vanilla dequips a turret
        /// (e.g. <c>onExitVehicleRequested</c>, <c>onSwapSeatRequested</c>, <c>PlayerLife.OnPreDeath</c>).
        /// </summary>
        public void OnBeforePassengerLeaveOrSwap(ulong playerId)
        {
            if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(playerId) || !activeSessions.TryGetValue(playerId, out var session))
            {
                return;
            }

            SaveSessionState(session, allowEquipmentRead: true);
        }

        /// <summary>
        /// Handles a player swapping seats within the same vehicle (<c>OnPassengerChangedSeats_Global</c>).
        /// </summary>
        public void OnPassengerChangedSeats(
            ulong playerId,
            uint vehicleInstanceId,
            ushort vehicleId,
            Guid vehicleGuid,
            byte fromSeatIndex,
            byte toSeatIndex)
        {
            if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(playerId) || vehicleInstanceId == 0)
            {
                return;
            }

            if (activeSessions.TryGetValue(playerId, out var existing) &&
                existing.SeatKey.VehicleInstanceId == vehicleInstanceId &&
                existing.SeatKey.SeatIndex == fromSeatIndex)
            {
                // Never read player.equipment.state here because vanilla already equipped toSeatIndex's turret.
                SaveSessionState(existing, allowEquipmentRead: false);
                activeSessions.Remove(playerId);
            }

            OnPassengerEntered(playerId, vehicleInstanceId, vehicleId, vehicleGuid, toSeatIndex);
        }

        /// <summary>
        /// Handles a player leaving a vehicle seat (<c>OnPassengerRemoved_Global</c>).
        /// </summary>
        public void OnPassengerRemoved(ulong playerId, uint vehicleInstanceId, byte seatIndex)
        {
            if (vehicleInstanceId == 0)
            {
                return;
            }

            if (playerId != 0 && activeSessions.TryGetValue(playerId, out var session) &&
                session.SeatKey.VehicleInstanceId == vehicleInstanceId &&
                session.SeatKey.SeatIndex == seatIndex)
            {
                SaveSessionState(session, allowEquipmentRead: false);
                activeSessions.Remove(playerId);
                return;
            }

            // Fallback when player reference is null on removal (e.g. post-disconnect): locate by seat key.
            var seatKey = new VehicleSeatKey(vehicleInstanceId, seatIndex);
            DetachOtherOccupantOfSeat(seatKey, excludedPlayerId: 0);
        }

        /// <summary>Handles player death by saving the last known active weapon state and detaching.</summary>
        public void OnPlayerDied(ulong playerId)
        {
            if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(playerId) || !activeSessions.TryGetValue(playerId, out var session))
            {
                return;
            }

            SaveSessionState(session, allowEquipmentRead: false);
            activeSessions.Remove(playerId);
        }

        /// <summary>Handles player disconnect by saving the last known active weapon state and detaching.</summary>
        public void OnPlayerDisconnected(ulong playerId)
        {
            if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(playerId) || !activeSessions.TryGetValue(playerId, out var session))
            {
                return;
            }

            SaveSessionState(session, allowEquipmentRead: false);
            activeSessions.Remove(playerId);
        }

        /// <summary>
        /// Handles vehicle destruction or explosion by dropping active sessions on that vehicle
        /// and purging all persisted records for <paramref name="vehicleInstanceId"/>.
        /// </summary>
        public void OnVehicleDestroyed(uint vehicleInstanceId)
        {
            if (vehicleInstanceId == 0)
            {
                return;
            }

            List<ulong> playersToDrop = null;
            foreach (var pair in activeSessions)
            {
                if (pair.Value.SeatKey.VehicleInstanceId == vehicleInstanceId)
                {
                    if (playersToDrop == null)
                    {
                        playersToDrop = new List<ulong>();
                    }

                    playersToDrop.Add(pair.Key);
                }
            }

            if (playersToDrop != null)
            {
                for (var i = 0; i < playersToDrop.Count; i++)
                {
                    activeSessions.Remove(playersToDrop[i]);
                }
            }

            repository.RemoveVehicle(vehicleInstanceId);
        }

        /// <summary>
        /// Exports a read-only UTF-8 JSON snapshot of all multi-weapon seat states belonging to
        /// <paramref name="vehicleInstanceId"/> without mutating or deleting repository records.
        /// Synchronizes any active gunner sessions on that vehicle first so recent shots or reloads
        /// before the next fixed tick are preserved.
        /// </summary>
        public byte[] ExportVehicleStateJson(uint vehicleInstanceId, ushort vehicleId, Guid vehicleGuid)
        {
            if (vehicleInstanceId == 0)
            {
                return null;
            }

            foreach (var pair in activeSessions)
            {
                if (pair.Value.SeatKey.VehicleInstanceId == vehicleInstanceId)
                {
                    SaveSessionState(pair.Value, allowEquipmentRead: true);
                }
            }

            var exportedSeats = repository.ExportVehicleRecords(vehicleInstanceId);
            if (exportedSeats == null || exportedSeats.Count == 0)
            {
                return null;
            }

            var root = new JsonObject();
            root.Set("version", JsonValue.FromInteger(ExportPayloadVersion));

            var seatsArray = new JsonArray();
            for (var i = 0; i < exportedSeats.Count; i++)
            {
                var seat = exportedSeats[i];
                var seatObj = new JsonObject();
                seatObj.Set("seatIndex", JsonValue.FromInteger(seat.SeatIndex));
                seatObj.Set("profileId", JsonValue.FromString(seat.ProfileId ?? string.Empty));
                seatObj.Set("activeSlotIndex", JsonValue.FromInteger(seat.ActiveSlotIndex));

                var slotsObj = new JsonObject();
                var slotKeys = new List<string>(seat.SecondarySlots.Keys);
                slotKeys.Sort(StringComparer.OrdinalIgnoreCase);
                for (var j = 0; j < slotKeys.Count; j++)
                {
                    var slotKey = slotKeys[j];
                    var bytes = seat.SecondarySlots[slotKey];
                    if (bytes != null && bytes.Length >= MinimumWeaponStateLength)
                    {
                        slotsObj.Set(slotKey, JsonValue.FromString(Convert.ToBase64String(bytes)));
                    }
                }

                seatObj.Set("secondarySlots", JsonValue.FromObject(slotsObj));
                seatsArray.Add(JsonValue.FromObject(seatObj));
            }

            root.Set("seats", JsonValue.FromArray(seatsArray));
            var json = MinimalJson.Serialize(JsonValue.FromObject(root), indented: false);
            return StrictUtf8NoBom.GetBytes(json);
        }

        /// <summary>
        /// Imports a UTF-8 JSON multi-weapon state snapshot previously produced by
        /// <see cref="ExportVehicleStateJson"/> onto a newly spawned vehicle instance.
        /// Malformed payloads, mismatched profiles, and invalid slots are logged and safely ignored.
        /// Never mutates vanilla <c>Passenger.state</c>.
        /// </summary>
        public void ImportVehicleStateJson(uint newVehicleInstanceId, ushort vehicleId, Guid vehicleGuid, byte[] payload)
        {
            if (newVehicleInstanceId == 0 || payload == null || payload.Length == 0)
            {
                return;
            }

            JsonObject rootObj;
            try
            {
                var json = StrictUtf8NoBom.GetString(payload);
                var parsed = MinimalJson.Parse(json);
                rootObj = parsed.AsObject();
            }
            catch (Exception ex)
            {
                host?.LogWarning(
                    moduleId,
                    $"Ignored corrupt vehicle state payload for vehicle {newVehicleInstanceId} (id={vehicleId}): {ex.Message}");
                return;
            }

            if (rootObj == null)
            {
                host?.LogWarning(
                    moduleId,
                    $"Ignored vehicle state payload for vehicle {newVehicleInstanceId}: root value is not a JSON object.");
                return;
            }

            if (!rootObj.TryGetValue("version", out var versionVal) ||
                !versionVal.TryGetInt32(out var version) ||
                version != ExportPayloadVersion)
            {
                host?.LogWarning(
                    moduleId,
                    $"Ignored vehicle state payload for vehicle {newVehicleInstanceId}: missing or unsupported payload version.");
                return;
            }

            if (!rootObj.TryGetValue("seats", out var seatsVal) || seatsVal.AsArray() == null)
            {
                host?.LogWarning(
                    moduleId,
                    $"Ignored vehicle state payload for vehicle {newVehicleInstanceId}: missing or invalid 'seats' array.");
                return;
            }

            var seatsArr = seatsVal.AsArray();
            var validatedSeats = new List<VehicleSeatStateSnapshot>(seatsArr.Count);

            for (var i = 0; i < seatsArr.Count; i++)
            {
                var seatObj = seatsArr[i].AsObject();
                if (seatObj == null)
                {
                    host?.LogWarning(
                        moduleId,
                        $"Ignored malformed seat entry at index {i} while importing vehicle {newVehicleInstanceId}.");
                    continue;
                }

                if (!seatObj.TryGetValue("seatIndex", out var seatIdxVal) || !seatIdxVal.TryGetByte(out var seatIndex))
                {
                    host?.LogWarning(
                        moduleId,
                        $"Ignored seat entry at index {i} for vehicle {newVehicleInstanceId}: invalid 'seatIndex'.");
                    continue;
                }

                var profile = config.FindMatchingProfile(vehicleGuid, vehicleId, seatIndex);
                if (profile == null)
                {
                    host?.LogWarning(
                        moduleId,
                        $"Skipped imported state for vehicle {newVehicleInstanceId} (id={vehicleId}, seat={seatIndex}): no matching profile.");
                    continue;
                }

                var savedProfileId = seatObj.TryGetValue("profileId", out var pidVal) && pidVal.Kind == JsonValueKind.String
                    ? pidVal.AsString()?.Trim() ?? string.Empty
                    : string.Empty;

                if (!string.IsNullOrEmpty(savedProfileId) &&
                    !string.Equals(savedProfileId, profile.ProfileId, StringComparison.OrdinalIgnoreCase))
                {
                    host?.LogWarning(
                        moduleId,
                        $"Skipped imported state for vehicle {newVehicleInstanceId} seat {seatIndex}: " +
                        $"payload profile '{savedProfileId}' does not match configured profile '{profile.ProfileId}'.");
                    continue;
                }

                var activeSlotIndex = 0;
                if (seatObj.TryGetValue("activeSlotIndex", out var activeVal) && activeVal.Kind != JsonValueKind.Null)
                {
                    if (activeVal.TryGetInt32(out var parsedActive) &&
                        parsedActive >= 0 &&
                        parsedActive < profile.Weapons.Count)
                    {
                        activeSlotIndex = parsedActive;
                    }
                    else
                    {
                        host?.LogWarning(
                            moduleId,
                            $"Reset out-of-range activeSlotIndex for vehicle {newVehicleInstanceId} seat {seatIndex} profile '{profile.ProfileId}'.");
                    }
                }

                var secondarySlotConfigs = new Dictionary<string, WeaponSlotConfig>(StringComparer.OrdinalIgnoreCase);
                for (var w = 1; w < profile.Weapons.Count; w++)
                {
                    var weaponSlot = profile.Weapons[w];
                    if (weaponSlot != null && !string.IsNullOrWhiteSpace(weaponSlot.SlotKey))
                    {
                        secondarySlotConfigs[weaponSlot.SlotKey.Trim()] = weaponSlot;
                    }
                }

                var validatedSecondarySlots = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
                if (seatObj.TryGetValue("secondarySlots", out var slotsVal) && slotsVal.Kind != JsonValueKind.Null)
                {
                    var slotsObj = slotsVal.AsObject();
                    if (slotsObj == null)
                    {
                        host?.LogWarning(
                            moduleId,
                            $"Ignored invalid 'secondarySlots' value for vehicle {newVehicleInstanceId} seat {seatIndex}.");
                    }
                    else
                    {
                        var slotEntries = slotsObj.Entries;
                        for (var j = 0; j < slotEntries.Count; j++)
                        {
                            var rawKey = slotEntries[j].Key?.Trim();
                            if (string.IsNullOrEmpty(rawKey) || !secondarySlotConfigs.TryGetValue(rawKey, out var slotConfig))
                            {
                                host?.LogWarning(
                                    moduleId,
                                    $"Skipped unknown or non-secondary slot '{rawKey}' for vehicle {newVehicleInstanceId} seat {seatIndex} profile '{profile.ProfileId}'.");
                                continue;
                            }

                            var b64 = slotEntries[j].Value.AsString();
                            if (string.IsNullOrEmpty(b64))
                            {
                                host?.LogWarning(
                                    moduleId,
                                    $"Skipped empty weapon state for slot '{rawKey}' on vehicle {newVehicleInstanceId} seat {seatIndex}.");
                                continue;
                            }

                            byte[] decoded;
                            try
                            {
                                decoded = Convert.FromBase64String(b64);
                            }
                            catch (FormatException)
                            {
                                host?.LogWarning(
                                    moduleId,
                                    $"Skipped malformed Base64 state for slot '{rawKey}' on vehicle {newVehicleInstanceId} seat {seatIndex}.");
                                continue;
                            }

                            if (decoded.Length < MinimumWeaponStateLength)
                            {
                                host?.LogWarning(
                                    moduleId,
                                    $"Skipped truncated weapon state ({decoded.Length} bytes) for slot '{rawKey}' on vehicle {newVehicleInstanceId} seat {seatIndex}.");
                                continue;
                            }

                            decoded[FiremodeStateIndex] = slotConfig.DefaultFiremode;
                            validatedSecondarySlots[slotConfig.SlotKey.Trim()] = decoded;
                        }
                    }
                }

                if (activeSlotIndex > 0)
                {
                    var activeSlotKey = profile.Weapons[activeSlotIndex]?.SlotKey?.Trim();
                    if (string.IsNullOrEmpty(activeSlotKey) || !validatedSecondarySlots.ContainsKey(activeSlotKey))
                    {
                        host?.LogWarning(
                            moduleId,
                            $"Reset activeSlotIndex {activeSlotIndex} to 0 for vehicle {newVehicleInstanceId} seat {seatIndex} " +
                            $"because no valid state was present for slot '{activeSlotKey}'.");
                        activeSlotIndex = 0;
                    }
                }

                if (validatedSecondarySlots.Count == 0 && activeSlotIndex == 0)
                {
                    continue;
                }

                validatedSeats.Add(new VehicleSeatStateSnapshot(
                    seatIndex,
                    profile.ProfileId,
                    activeSlotIndex,
                    validatedSecondarySlots));
            }

            if (validatedSeats.Count > 0)
            {
                repository.ImportVehicleRecords(newVehicleInstanceId, validatedSeats);
            }
        }

        /// <summary>
        /// Executes O(active_gunners) firemode-change detection, ammo synchronization,
        /// debounced state persistence, and periodic orphan vehicle cleanup.
        /// </summary>
        public void OnFixedTick(float deltaTime)
        {
            if (activeSessions.Count > 0)
            {
                tickPlayerBuffer.Clear();
                foreach (var playerId in activeSessions.Keys)
                {
                    tickPlayerBuffer.Add(playerId);
                }

                for (var i = 0; i < tickPlayerBuffer.Count; i++)
                {
                    var playerId = tickPlayerBuffer[i];
                    if (activeSessions.TryGetValue(playerId, out var session))
                    {
                        TickSession(session);
                    }
                }
            }

            var safeDelta = deltaTime > 0f && !float.IsNaN(deltaTime) && !float.IsInfinity(deltaTime)
                ? deltaTime
                : 0f;

            if (repository.IsDirty)
            {
                dirtyElapsedSeconds += safeDelta;
                if (dirtyElapsedSeconds >= config.PersistDebounceSeconds)
                {
                    repository.SaveIfDirty(host);
                    dirtyElapsedSeconds = 0f;
                }
            }
            else
            {
                dirtyElapsedSeconds = 0f;
            }

            if (adapter.IsWorldLoaded)
            {
                reconcileElapsedSeconds += safeDelta;
                if (reconcileElapsedSeconds >= DefaultSeatReconcileIntervalSeconds)
                {
                    reconcileElapsedSeconds = 0f;
                    ReconcileMissingSeatedPassengers();
                }

                cleanupElapsedSeconds += safeDelta;
                if (cleanupElapsedSeconds >= config.OrphanCleanupIntervalSeconds)
                {
                    cleanupElapsedSeconds = 0f;
                    var activeVehicles = adapter.GetActiveVehicleInstanceIds();
                    if (activeVehicles != null)
                    {
                        repository.PruneMissingVehicles(activeVehicles);
                    }
                }
            }
        }

        /// <summary>
        /// Saves all active gunner weapon states, clears runtime tracking, and flushes dirty repository state to disk.
        /// </summary>
        public void Shutdown()
        {
            foreach (var pair in activeSessions)
            {
                SaveSessionState(pair.Value, allowEquipmentRead: true);
            }

            activeSessions.Clear();
            repository.SaveIfDirty(host);
            dirtyElapsedSeconds = 0f;
            cleanupElapsedSeconds = 0f;
            reconcileElapsedSeconds = 0f;
        }

        private void ReconcileMissingSeatedPassengers()
        {
            var seated = adapter.GetCurrentlySeatedTurretPassengers();
            if (seated == null || seated.Count == 0)
            {
                return;
            }

            for (var i = 0; i < seated.Count; i++)
            {
                var info = seated[i];
                if (info.PlayerId == 0 || info.VehicleInstanceId == 0)
                {
                    continue;
                }

                if (activeSessions.TryGetValue(info.PlayerId, out var existing) &&
                    existing.SeatKey.VehicleInstanceId == info.VehicleInstanceId &&
                    existing.SeatKey.SeatIndex == info.SeatIndex)
                {
                    continue;
                }

                if (config.FindMatchingProfile(info.VehicleGuid, info.VehicleId, info.SeatIndex) == null)
                {
                    continue;
                }

                OnPassengerEntered(
                    info.PlayerId,
                    info.VehicleInstanceId,
                    info.VehicleId,
                    info.VehicleGuid,
                    info.SeatIndex);
            }
        }

        private bool TryAttachSecondarySlotOnEnter(
            ulong playerId,
            VehicleSeatKey seatKey,
            VehicleWeaponProfileConfig profile,
            int slotIndex,
            TurretEquipmentSnapshot snapshot)
        {
            var slot = profile.Weapons[slotIndex];
            var resolvedItemId = adapter.ResolveWeaponItemId(slot);
            if (resolvedItemId == 0)
            {
                LogMissingWeaponAssetOnce(profile.ProfileId, slot);
                return false;
            }

            // Seamless hot-reload path: player already has this secondary weapon equipped.
            if (snapshot.EquippedItemId == resolvedItemId &&
                snapshot.EquipmentState != null &&
                snapshot.EquipmentState.Length >= MinimumWeaponStateLength)
            {
                var liveBuffer = snapshot.EquipmentState;
                if (liveBuffer[FiremodeStateIndex] != slot.DefaultFiremode)
                {
                    liveBuffer[FiremodeStateIndex] = slot.DefaultFiremode;
                    adapter.SendUpdateState(playerId);
                }

                repository.SetSecondarySlotState(seatKey, profile.ProfileId, slot.SlotKey, liveBuffer);
                activeSessions[playerId] = new ActiveGunnerSession(
                    playerId,
                    seatKey,
                    profile,
                    slotIndex,
                    resolvedItemId,
                    slot.DefaultFiremode,
                    liveBuffer);
                host?.LogInfo(
                    moduleId,
                    $"Attached gunner {playerId} to '{profile.ProfileId}' (vehicleId={profile.VehicleId}, instance={seatKey.VehicleInstanceId}, seat={seatKey.SeatIndex}, slot={slotIndex}, itemId={resolvedItemId}, firemode={slot.DefaultFiremode}).");
                return true;
            }

            if (!repository.TryGetSecondarySlotState(seatKey, slot.SlotKey, out var equipBuffer))
            {
                equipBuffer = adapter.CreateDefaultWeaponState(slot);
                if (equipBuffer == null || equipBuffer.Length < MinimumWeaponStateLength)
                {
                    LogMissingWeaponAssetOnce(profile.ProfileId, slot);
                    return false;
                }
            }

            equipBuffer = VehicleWeaponStateRepository.CloneBytes(equipBuffer);
            equipBuffer[FiremodeStateIndex] = slot.DefaultFiremode;

            if (!adapter.EquipTurretWeapon(playerId, resolvedItemId, equipBuffer))
            {
                return false;
            }

            repository.SetSecondarySlotState(seatKey, profile.ProfileId, slot.SlotKey, equipBuffer);
            activeSessions[playerId] = new ActiveGunnerSession(
                playerId,
                seatKey,
                profile,
                slotIndex,
                resolvedItemId,
                slot.DefaultFiremode,
                equipBuffer);
            host?.LogInfo(
                moduleId,
                $"Attached gunner {playerId} to '{profile.ProfileId}' (vehicleId={profile.VehicleId}, instance={seatKey.VehicleInstanceId}, seat={seatKey.SeatIndex}, slot={slotIndex}, itemId={resolvedItemId}, firemode={slot.DefaultFiremode}).");
            return true;
        }

        private void AttachPrimarySlotOnEnter(
            ulong playerId,
            VehicleSeatKey seatKey,
            VehicleWeaponProfileConfig profile,
            TurretEquipmentSnapshot snapshot)
        {
            var slot0 = profile.Weapons[0];
            var resolvedSlot0Id = adapter.ResolveWeaponItemId(slot0);
            var activeItemId = snapshot.EquippedItemId != 0 ? snapshot.EquippedItemId : resolvedSlot0Id;
            var liveBuffer = snapshot.EquipmentState;

            if (liveBuffer == null || liveBuffer.Length < MinimumWeaponStateLength)
            {
                var fallbackState = adapter.GetPassengerState(seatKey.VehicleInstanceId, seatKey.SeatIndex);
                if (fallbackState == null || fallbackState.Length < MinimumWeaponStateLength)
                {
                    fallbackState = adapter.CreateDefaultWeaponState(slot0);
                }

                if (fallbackState == null || fallbackState.Length < MinimumWeaponStateLength || activeItemId == 0)
                {
                    LogMissingWeaponAssetOnce(profile.ProfileId, slot0);
                    return;
                }

                fallbackState[FiremodeStateIndex] = slot0.DefaultFiremode;
                adapter.SetPassengerState(seatKey.VehicleInstanceId, seatKey.SeatIndex, fallbackState);
                if (!adapter.EquipTurretWeapon(playerId, activeItemId, fallbackState))
                {
                    return;
                }

                liveBuffer = fallbackState;
            }
            else if (liveBuffer[FiremodeStateIndex] != slot0.DefaultFiremode)
            {
                liveBuffer[FiremodeStateIndex] = slot0.DefaultFiremode;
                if (!ReferenceEquals(liveBuffer, snapshot.PassengerState))
                {
                    adapter.SetPassengerState(seatKey.VehicleInstanceId, seatKey.SeatIndex, liveBuffer);
                }

                adapter.SendUpdateState(playerId);
            }

            activeSessions[playerId] = new ActiveGunnerSession(
                playerId,
                seatKey,
                profile,
                0,
                activeItemId,
                slot0.DefaultFiremode,
                liveBuffer);
            host?.LogInfo(
                moduleId,
                $"Attached gunner {playerId} to '{profile.ProfileId}' (vehicleId={profile.VehicleId}, instance={seatKey.VehicleInstanceId}, seat={seatKey.SeatIndex}, slot=0, itemId={activeItemId}, firemode={slot0.DefaultFiremode}).");
        }

        private void TickSession(ActiveGunnerSession session)
        {
            var snapshot = adapter.GetEquipmentSnapshot(
                session.PlayerId,
                session.SeatKey.VehicleInstanceId,
                session.SeatKey.SeatIndex);

            if (!snapshot.IsValid || !snapshot.IsAlive || !snapshot.IsInSameVehicleAndSeat)
            {
                SaveSessionState(session, allowEquipmentRead: false);
                activeSessions.Remove(session.PlayerId);
                return;
            }

            if (!snapshot.IsTurret ||
                snapshot.EquipmentState == null ||
                snapshot.EquipmentState.Length < MinimumWeaponStateLength)
            {
                return;
            }

            if (session.ActiveItemId != 0 && snapshot.EquippedItemId != session.ActiveItemId)
            {
                return;
            }

            var currentSlot = session.Profile.Weapons[session.ActiveSlotIndex];
            var currentState = snapshot.EquipmentState;
            session.LiveStateBuffer = currentState;

            if (currentState[FiremodeStateIndex] == session.ExpectedFiremode)
            {
                // Steady-state tick: keep ammo/magazine/attachment changes synchronized.
                if (session.ActiveSlotIndex == 0)
                {
                    if (!ReferenceEquals(currentState, snapshot.PassengerState))
                    {
                        adapter.SetPassengerState(
                            session.SeatKey.VehicleInstanceId,
                            session.SeatKey.SeatIndex,
                            currentState);
                    }
                }
                else
                {
                    repository.SetSecondarySlotState(
                        session.SeatKey,
                        session.Profile.ProfileId,
                        currentSlot.SlotKey,
                        currentState);
                }

                return;
            }

            // Firemode changed (player pressed V). Wait if equipment is currently busy.
            if (snapshot.IsBusy)
            {
                return;
            }

            var nowMs = adapter.NowMilliseconds;
            var cooldownMs = currentSlot.SwitchCooldownMs;
            if (session.HasSwitched && cooldownMs > 0 && (nowMs - session.LastSwitchTimestampMs) < cooldownMs)
            {
                // Enforce cooldown: revert firemode immediately so it does not trigger a delayed switch or stick in SEMI.
                currentState[FiremodeStateIndex] = session.ExpectedFiremode;
                if (session.ActiveSlotIndex == 0 && !ReferenceEquals(currentState, snapshot.PassengerState))
                {
                    adapter.SetPassengerState(
                        session.SeatKey.VehicleInstanceId,
                        session.SeatKey.SeatIndex,
                        currentState);
                }

                adapter.SendUpdateState(session.PlayerId);
                return;
            }

            PerformWeaponSwitch(session, snapshot, currentSlot, nowMs);
        }

        private void PerformWeaponSwitch(
            ActiveGunnerSession session,
            TurretEquipmentSnapshot snapshot,
            WeaponSlotConfig currentSlot,
            long nowMs)
        {
            var currentState = snapshot.EquipmentState;

            // 1. Immediately restore firemode so the weapon stays in AUTO (or configured defaultFiremode) when returned to.
            currentState[FiremodeStateIndex] = currentSlot.DefaultFiremode;

            // 2. Persist current weapon's 18+ byte state to its proper owner (slot 0 -> passenger.state; slots 1..N -> repo).
            if (session.ActiveSlotIndex == 0)
            {
                adapter.SetPassengerState(
                    session.SeatKey.VehicleInstanceId,
                    session.SeatKey.SeatIndex,
                    currentState);
            }
            else
            {
                repository.SetSecondarySlotState(
                    session.SeatKey,
                    session.Profile.ProfileId,
                    currentSlot.SlotKey,
                    currentState);
            }

            // 3. Advance to the next weapon slot cyclically.
            var nextSlotIndex = (session.ActiveSlotIndex + 1) % session.Profile.Weapons.Count;
            var nextSlot = session.Profile.Weapons[nextSlotIndex];
            var nextItemId = adapter.ResolveWeaponItemId(nextSlot);
            if (nextItemId == 0)
            {
                LogMissingWeaponAssetOnce(session.Profile.ProfileId, nextSlot);
                adapter.SendUpdateState(session.PlayerId);
                return;
            }

            // 4. Obtain or initialize the next weapon's state without ever aliasing secondary state onto passenger.state.
            byte[] nextEquipState;
            if (nextSlotIndex == 0)
            {
                var passengerState = adapter.GetPassengerState(
                    session.SeatKey.VehicleInstanceId,
                    session.SeatKey.SeatIndex);
                if (passengerState == null || passengerState.Length < MinimumWeaponStateLength)
                {
                    passengerState = adapter.CreateDefaultWeaponState(nextSlot);
                    if (passengerState == null || passengerState.Length < MinimumWeaponStateLength)
                    {
                        LogMissingWeaponAssetOnce(session.Profile.ProfileId, nextSlot);
                        adapter.SendUpdateState(session.PlayerId);
                        return;
                    }

                    passengerState[FiremodeStateIndex] = nextSlot.DefaultFiremode;
                    adapter.SetPassengerState(
                        session.SeatKey.VehicleInstanceId,
                        session.SeatKey.SeatIndex,
                        passengerState);
                }
                else
                {
                    passengerState[FiremodeStateIndex] = nextSlot.DefaultFiremode;
                }

                nextEquipState = passengerState;
            }
            else
            {
                if (!repository.TryGetSecondarySlotState(session.SeatKey, nextSlot.SlotKey, out var savedSecondary))
                {
                    savedSecondary = adapter.CreateDefaultWeaponState(nextSlot);
                    if (savedSecondary == null || savedSecondary.Length < MinimumWeaponStateLength)
                    {
                        LogMissingWeaponAssetOnce(session.Profile.ProfileId, nextSlot);
                        adapter.SendUpdateState(session.PlayerId);
                        return;
                    }
                }

                nextEquipState = VehicleWeaponStateRepository.CloneBytes(savedSecondary);
                nextEquipState[FiremodeStateIndex] = nextSlot.DefaultFiremode;
                repository.SetSecondarySlotState(
                    session.SeatKey,
                    session.Profile.ProfileId,
                    nextSlot.SlotKey,
                    nextEquipState);
            }

            // 5. Equip the next turret weapon on the player.
            if (!adapter.EquipTurretWeapon(session.PlayerId, nextItemId, nextEquipState))
            {
                adapter.SendUpdateState(session.PlayerId);
                return;
            }

            // 6. Commit runtime session state and record active slot index for this vehicle seat.
            var previousSlotIndex = session.ActiveSlotIndex;
            var previousItemId = session.ActiveItemId;
            session.ActiveSlotIndex = nextSlotIndex;
            session.ActiveItemId = nextItemId;
            session.ExpectedFiremode = nextSlot.DefaultFiremode;
            session.LiveStateBuffer = nextEquipState;
            session.LastSwitchTimestampMs = nowMs;
            session.HasSwitched = true;

            repository.SetActiveSlotIndex(session.SeatKey, session.Profile.ProfileId, nextSlotIndex);
            host?.LogInfo(
                moduleId,
                $"Switched gunner {session.PlayerId} on '{session.Profile.ProfileId}' (seat={session.SeatKey.SeatIndex}): " +
                $"slot {previousSlotIndex} ({previousItemId}) -> slot {nextSlotIndex} ({nextItemId}, firemode={nextSlot.DefaultFiremode}).");
        }

        private void SaveSessionState(ActiveGunnerSession session, bool allowEquipmentRead)
        {
            if (session == null || session.ActiveSlotIndex < 0 || session.ActiveSlotIndex >= session.Profile.Weapons.Count)
            {
                return;
            }

            byte[] sourceState = null;
            if (allowEquipmentRead)
            {
                var snapshot = adapter.GetEquipmentSnapshot(
                    session.PlayerId,
                    session.SeatKey.VehicleInstanceId,
                    session.SeatKey.SeatIndex);

                if (snapshot.IsValid &&
                    snapshot.IsInSameVehicleAndSeat &&
                    snapshot.IsTurret &&
                    snapshot.EquipmentState != null &&
                    snapshot.EquipmentState.Length >= MinimumWeaponStateLength &&
                    (session.ActiveItemId == 0 || snapshot.EquippedItemId == session.ActiveItemId))
                {
                    sourceState = snapshot.EquipmentState;
                    session.LiveStateBuffer = sourceState;
                }
            }

            if (sourceState == null)
            {
                sourceState = session.LiveStateBuffer;
            }

            if (sourceState == null || sourceState.Length < MinimumWeaponStateLength)
            {
                return;
            }

            var currentSlot = session.Profile.Weapons[session.ActiveSlotIndex];
            var normalizedCopy = VehicleWeaponStateRepository.CloneBytes(sourceState);
            normalizedCopy[FiremodeStateIndex] = currentSlot.DefaultFiremode;

            if (session.ActiveSlotIndex == 0)
            {
                adapter.SetPassengerState(
                    session.SeatKey.VehicleInstanceId,
                    session.SeatKey.SeatIndex,
                    normalizedCopy);
            }
            else
            {
                repository.SetSecondarySlotState(
                    session.SeatKey,
                    session.Profile.ProfileId,
                    currentSlot.SlotKey,
                    normalizedCopy);
            }
        }

        private void DetachOtherOccupantOfSeat(VehicleSeatKey seatKey, ulong excludedPlayerId)
        {
            ulong stalePlayerId = 0;
            ActiveGunnerSession staleSession = null;

            foreach (var pair in activeSessions)
            {
                if (pair.Key != excludedPlayerId && pair.Value.SeatKey.Equals(seatKey))
                {
                    stalePlayerId = pair.Key;
                    staleSession = pair.Value;
                    break;
                }
            }

            if (staleSession != null)
            {
                SaveSessionState(staleSession, allowEquipmentRead: false);
                activeSessions.Remove(stalePlayerId);
            }
        }

        private void LogMissingWeaponAssetOnce(string profileId, WeaponSlotConfig slot)
        {
            var dedupKey = string.Concat(profileId ?? string.Empty, "|", slot?.SlotKey ?? string.Empty);
            if (!loggedMissingAssets.Add(dedupKey))
            {
                return;
            }

            host?.LogWarning(
                moduleId,
                $"Unable to resolve ItemAsset for profile '{profileId}', slot '{slot?.SlotKey}' " +
                $"(itemId={slot?.ItemId}, itemGuid='{slot?.ItemGuid}'); weapon switch skipped.");
        }

        private sealed class ActiveGunnerSession
        {
            public ActiveGunnerSession(
                ulong playerId,
                VehicleSeatKey seatKey,
                VehicleWeaponProfileConfig profile,
                int activeSlotIndex,
                ushort activeItemId,
                byte expectedFiremode,
                byte[] liveStateBuffer)
            {
                PlayerId = playerId;
                SeatKey = seatKey;
                Profile = profile;
                ActiveSlotIndex = activeSlotIndex;
                ActiveItemId = activeItemId;
                ExpectedFiremode = expectedFiremode;
                LiveStateBuffer = liveStateBuffer;
            }

            public ulong PlayerId { get; }

            public VehicleSeatKey SeatKey { get; }

            public VehicleWeaponProfileConfig Profile { get; }

            public int ActiveSlotIndex { get; set; }

            public ushort ActiveItemId { get; set; }

            public byte ExpectedFiremode { get; set; }

            public byte[] LiveStateBuffer { get; set; }

            public long LastSwitchTimestampMs { get; set; }

            public bool HasSwitched { get; set; }
        }
    }
}
