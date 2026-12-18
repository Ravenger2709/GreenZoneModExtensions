using System;
using System.Collections.Generic;
using GreenZone.ModExtensions.Contracts;
using GreenZone.PlayerSessions;

namespace GreenZone.ModExtensions.Modules.RetractableTurretHatch
{
    /// <summary>
    /// Platform-independent state coordinator enforcing retractable roof-turret hatch rules
    /// (blocking entry/swap into a closed roof turret, relocating gunners into free cabin seats on close,
    /// re-opening the roof hatch when cabin seats are full, and defensively guarding unexpected seat entries).
    /// </summary>
    public sealed class RetractableTurretHatchCoordinator
    {
        private readonly RetractableTurretHatchConfig config;
        private readonly IRetractableHatchVehicleAdapter adapter;
        private readonly IModExtensionsHost host;
        private readonly string moduleId;

        private readonly Dictionary<uint, bool> lastKnownRoofOpen = new Dictionary<uint, bool>();
        private readonly HashSet<uint> processingVehicles = new HashSet<uint>();
        private float reconcileTimerSeconds;

        /// <summary>Creates a new <see cref="RetractableTurretHatchCoordinator"/>.</summary>
        public RetractableTurretHatchCoordinator(
            RetractableTurretHatchConfig config,
            IRetractableHatchVehicleAdapter adapter,
            IModExtensionsHost host = null,
            string moduleId = "retractable-turret-hatch")
        {
            this.config = config ?? throw new ArgumentNullException(nameof(config));
            this.adapter = adapter ?? throw new ArgumentNullException(nameof(adapter));
            this.host = host;
            this.moduleId = string.IsNullOrWhiteSpace(moduleId) ? "retractable-turret-hatch" : moduleId.Trim();
        }

        /// <summary>Number of configured vehicles currently tracked for roof-hatch state transitions.</summary>
        public int TrackedVehicleCount => lastKnownRoofOpen.Count;

        /// <summary>
        /// Evaluates a player's vehicle entry request using the first free seat from the vehicle snapshot.
        /// Returns <c>false</c> when entry must be denied (<c>shouldAllow = false</c>).
        /// </summary>
        public bool OnEnterVehicleRequested(ulong playerId, uint vehicleInstanceId)
        {
            if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(playerId))
            {
                return true;
            }

            var snapshot = adapter.GetVehicleSnapshot(vehicleInstanceId);
            if (snapshot == null)
            {
                return true;
            }

            if (!TryFindFirstEmptySeat(snapshot, out var predictedSeatIndex))
            {
                return true;
            }

            return EvaluateEnterVehicleRequest(playerId, snapshot, predictedSeatIndex);
        }

        /// <summary>
        /// Evaluates a player's vehicle entry request with Unturned's exact predicted assignment seat
        /// (from <c>InteractableVehicle.tryAddPlayer(out byte seat, player)</c>).
        /// Returns <c>false</c> when entry must be denied (<c>shouldAllow = false</c>).
        /// </summary>
        public bool OnEnterVehicleRequested(ulong playerId, uint vehicleInstanceId, byte predictedSeatIndex)
        {
            if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(playerId))
            {
                return true;
            }

            var snapshot = adapter.GetVehicleSnapshot(vehicleInstanceId);
            if (snapshot == null)
            {
                return true;
            }

            return EvaluateEnterVehicleRequest(playerId, snapshot, predictedSeatIndex);
        }

        /// <summary>
        /// Evaluates a player's seat-swap request.
        /// Returns <c>false</c> when the swap must be denied (<c>shouldAllow = false</c>).
        /// </summary>
        public bool OnSwapSeatRequested(
            ulong playerId,
            uint vehicleInstanceId,
            byte fromSeatIndex,
            byte toSeatIndex)
        {
            if (fromSeatIndex == toSeatIndex || !SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(playerId))
            {
                return true;
            }

            var snapshot = adapter.GetVehicleSnapshot(vehicleInstanceId);
            if (snapshot == null)
            {
                return true;
            }

            var rule = config.FindMatchingRule(snapshot.VehicleGuid, snapshot.VehicleId);
            if (rule == null)
            {
                return true;
            }

            lastKnownRoofOpen[vehicleInstanceId] = snapshot.IsRoofOpen;
            if (!rule.RequireRoofOpenForGunner)
            {
                return true;
            }

            if (toSeatIndex == rule.GunnerSeatIndex && !snapshot.IsRoofOpen)
            {
                SendNotification(playerId, config.BlockedEntryMessage);
                return false;
            }

            return true;
        }

        /// <summary>
        /// Handles a siren/hatch state update on <paramref name="vehicleInstanceId"/>.
        /// When the roof hatch is closed while a gunner sits in the configured gunner seat, relocates the gunner
        /// to the first free cabin seat, or re-opens the roof hatch if all fallback cabin seats are full
        /// (falling back to safe ejection only if re-opening is disabled or impossible such as dead battery/underwater).
        /// </summary>
        public void OnVehicleSirensUpdated(uint vehicleInstanceId)
        {
            if (vehicleInstanceId == 0 || !processingVehicles.Add(vehicleInstanceId))
            {
                return;
            }

            try
            {
                var snapshot = adapter.GetVehicleSnapshot(vehicleInstanceId);
                if (snapshot == null)
                {
                    lastKnownRoofOpen.Remove(vehicleInstanceId);
                    return;
                }

                var rule = config.FindMatchingRule(snapshot.VehicleGuid, snapshot.VehicleId);
                if (rule == null)
                {
                    lastKnownRoofOpen.Remove(vehicleInstanceId);
                    return;
                }

                lastKnownRoofOpen[vehicleInstanceId] = snapshot.IsRoofOpen;
                if (snapshot.IsRoofOpen)
                {
                    return;
                }

                HandleClosedHatchWithPotentialGunner(vehicleInstanceId, snapshot, rule);
            }
            finally
            {
                processingVehicles.Remove(vehicleInstanceId);
            }
        }

        /// <summary>
        /// Defensive guard for <c>InteractableVehicle.OnPassengerAdded_Global</c>.
        /// If a player lands in the configured gunner seat while the roof hatch is closed (e.g. plugin/admin force-entry),
        /// immediately relocates them to the first free cabin seat or ejects them if the cabin is full.
        /// </summary>
        public void OnPassengerAdded(uint vehicleInstanceId, byte seatIndex, ulong playerId)
        {
            HandlePassengerLandedInSeat(vehicleInstanceId, seatIndex, playerId);
        }

        /// <summary>
        /// Defensive guard for <c>InteractableVehicle.OnPassengerChangedSeats_Global</c>.
        /// If a player lands in the configured gunner seat while the roof hatch is closed despite request hooks,
        /// immediately relocates them to the first free cabin seat or ejects them if the cabin is full.
        /// </summary>
        public void OnPassengerChangedSeats(
            uint vehicleInstanceId,
            byte fromSeatIndex,
            byte toSeatIndex,
            ulong playerId)
        {
            HandlePassengerLandedInSeat(vehicleInstanceId, toSeatIndex, playerId);
        }

        /// <summary>Updates tracking when a passenger exits <paramref name="vehicleInstanceId"/>.</summary>
        public void OnPassengerRemoved(uint vehicleInstanceId)
        {
            if (vehicleInstanceId == 0)
            {
                return;
            }

            var snapshot = adapter.GetVehicleSnapshot(vehicleInstanceId);
            if (snapshot == null || !snapshot.HasAnyOccupant)
            {
                lastKnownRoofOpen.Remove(vehicleInstanceId);
            }
        }

        /// <summary>Removes tracking state when a vehicle explodes or is destroyed.</summary>
        public void OnVehicleDestroyed(uint vehicleInstanceId)
        {
            if (vehicleInstanceId != 0)
            {
                lastKnownRoofOpen.Remove(vehicleInstanceId);
            }
        }

        /// <summary>
        /// Scans currently live vehicles to synchronize tracked hatch states, catch any missed siren transitions,
        /// and enforce the closed-hatch occupancy guard (for example right after plugin hot-reload).
        /// </summary>
        public void ReconcileLiveVehicles()
        {
            if (!adapter.IsWorldLoaded)
            {
                return;
            }

            var liveVehicles = adapter.GetLiveVehicles();
            var activeIds = new HashSet<uint>();

            if (liveVehicles != null)
            {
                for (var i = 0; i < liveVehicles.Count; i++)
                {
                    var snapshot = liveVehicles[i];
                    if (snapshot == null || snapshot.VehicleInstanceId == 0)
                    {
                        continue;
                    }

                    var rule = config.FindMatchingRule(snapshot.VehicleGuid, snapshot.VehicleId);
                    if (rule == null)
                    {
                        continue;
                    }

                    if (!snapshot.HasAnyOccupant)
                    {
                        continue;
                    }

                    activeIds.Add(snapshot.VehicleInstanceId);

                    var hadPrevious = lastKnownRoofOpen.TryGetValue(snapshot.VehicleInstanceId, out var wasOpen);
                    if (hadPrevious && wasOpen && !snapshot.IsRoofOpen)
                    {
                        OnVehicleSirensUpdated(snapshot.VehicleInstanceId);
                        continue;
                    }

                    lastKnownRoofOpen[snapshot.VehicleInstanceId] = snapshot.IsRoofOpen;

                    if (!snapshot.IsRoofOpen &&
                        rule.RequireRoofOpenForGunner &&
                        TryGetOccupant(snapshot, rule.GunnerSeatIndex, out var gunnerId))
                    {
                        EnforceClosedHatchOccupancyGuard(snapshot.VehicleInstanceId, snapshot, rule, gunnerId);
                    }
                }
            }

            if (lastKnownRoofOpen.Count > 0)
            {
                var staleIds = new List<uint>();
                foreach (var trackedId in lastKnownRoofOpen.Keys)
                {
                    if (!activeIds.Contains(trackedId))
                    {
                        staleIds.Add(trackedId);
                    }
                }

                for (var i = 0; i < staleIds.Count; i++)
                {
                    lastKnownRoofOpen.Remove(staleIds[i]);
                }
            }
        }

        /// <summary>Periodic fixed-tick driver invoking lightweight reconciliation.</summary>
        public void OnFixedTick(float deltaTime)
        {
            if (deltaTime < 0f || float.IsNaN(deltaTime) || float.IsInfinity(deltaTime))
            {
                return;
            }

            var interval = config.ReconcileIntervalSeconds > 0f
                ? config.ReconcileIntervalSeconds
                : RetractableTurretHatchConfig.DefaultReconcileIntervalSeconds;

            reconcileTimerSeconds += deltaTime;
            if (reconcileTimerSeconds < interval)
            {
                return;
            }

            reconcileTimerSeconds = 0f;
            ReconcileLiveVehicles();
        }

        /// <summary>Clears all in-memory tracking state on module shutdown.</summary>
        public void Shutdown()
        {
            lastKnownRoofOpen.Clear();
            processingVehicles.Clear();
            reconcileTimerSeconds = 0f;
        }

        /// <summary>Finds the first empty seat index matching vanilla <c>InteractableVehicle.tryAddPlayer</c> ordering.</summary>
        public static bool TryFindFirstEmptySeat(VehicleHatchSnapshot snapshot, out byte seatIndex)
        {
            seatIndex = byte.MaxValue;
            if (snapshot == null || snapshot.SeatOccupants == null)
            {
                return false;
            }

            var count = Math.Min(snapshot.SeatOccupants.Count, byte.MaxValue);
            for (byte i = 0; i < count; i++)
            {
                if (snapshot.SeatOccupants[i] == 0UL)
                {
                    seatIndex = i;
                    return true;
                }
            }

            return false;
        }

        private bool EvaluateEnterVehicleRequest(
            ulong playerId,
            VehicleHatchSnapshot snapshot,
            byte predictedSeatIndex)
        {
            var rule = config.FindMatchingRule(snapshot.VehicleGuid, snapshot.VehicleId);
            if (rule == null)
            {
                return true;
            }

            lastKnownRoofOpen[snapshot.VehicleInstanceId] = snapshot.IsRoofOpen;
            if (!rule.RequireRoofOpenForGunner)
            {
                return true;
            }

            if (predictedSeatIndex == rule.GunnerSeatIndex && !snapshot.IsRoofOpen)
            {
                SendNotification(playerId, config.BlockedEntryMessage);
                return false;
            }

            return true;
        }

        private void HandlePassengerLandedInSeat(uint vehicleInstanceId, byte seatIndex, ulong playerId)
        {
            if (playerId != 0UL && !SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(playerId))
            {
                return;
            }

            if (vehicleInstanceId == 0 || !processingVehicles.Add(vehicleInstanceId))
            {
                return;
            }

            try
            {
                var snapshot = adapter.GetVehicleSnapshot(vehicleInstanceId);
                if (snapshot == null)
                {
                    lastKnownRoofOpen.Remove(vehicleInstanceId);
                    return;
                }

                var rule = config.FindMatchingRule(snapshot.VehicleGuid, snapshot.VehicleId);
                if (rule == null)
                {
                    return;
                }

                lastKnownRoofOpen[vehicleInstanceId] = snapshot.IsRoofOpen;
                if (!rule.RequireRoofOpenForGunner || seatIndex != rule.GunnerSeatIndex || snapshot.IsRoofOpen)
                {
                    return;
                }

                var effectivePlayerId = playerId;
                if (effectivePlayerId == 0UL && !TryGetOccupant(snapshot, seatIndex, out effectivePlayerId))
                {
                    return;
                }

                EnforceClosedHatchOccupancyGuard(vehicleInstanceId, snapshot, rule, effectivePlayerId);
            }
            finally
            {
                processingVehicles.Remove(vehicleInstanceId);
            }
        }

        private void HandleClosedHatchWithPotentialGunner(
            uint vehicleInstanceId,
            VehicleHatchSnapshot snapshot,
            RetractableTurretHatchRule rule)
        {
            if (!TryGetOccupant(snapshot, rule.GunnerSeatIndex, out var gunnerId))
            {
                return;
            }

            if (!rule.AutoSwapGunnerOnClose && !rule.ReopenIfCabinFull && !rule.RequireRoofOpenForGunner)
            {
                return;
            }

            if (rule.AutoSwapGunnerOnClose &&
                TryRelocateGunnerToFallbackSeat(vehicleInstanceId, snapshot, rule, out var cabinSeat))
            {
                SendNotification(gunnerId, config.GunnerRelocatedMessage);
                host?.LogInfo(
                    moduleId,
                    $"Roof hatch closed on vehicle {vehicleInstanceId} ({rule.RuleId}): relocated gunner {gunnerId} from seat {rule.GunnerSeatIndex} to cabin seat {cabinSeat}.");
                return;
            }

            if (rule.ReopenIfCabinFull && snapshot.CanReopenHatch)
            {
                if (adapter.TrySetVehicleSirens(vehicleInstanceId, true))
                {
                    lastKnownRoofOpen[vehicleInstanceId] = true;
                    var driverId = snapshot.SeatOccupants.Count > 0 ? snapshot.SeatOccupants[0] : 0UL;
                    var notifyTarget = SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(driverId) ? driverId : gunnerId;
                    SendNotification(notifyTarget, config.CabinFullReopenMessage);
                    host?.LogInfo(
                        moduleId,
                        $"Re-opened roof hatch on vehicle {vehicleInstanceId} ({rule.RuleId}): all fallback cabin seats occupied while gunner {gunnerId} sits in seat {rule.GunnerSeatIndex}.");
                    return;
                }
            }

            if (rule.RequireRoofOpenForGunner && adapter.TryForceRemovePlayer(vehicleInstanceId, gunnerId))
            {
                SendNotification(gunnerId, config.GunnerEjectedMessage);
                host?.LogInfo(
                    moduleId,
                    $"Ejected gunner {gunnerId} from vehicle {vehicleInstanceId} ({rule.RuleId}) seat {rule.GunnerSeatIndex}: roof closed with no free cabin seat and hatch reopen unavailable.");
            }
        }

        private void EnforceClosedHatchOccupancyGuard(
            uint vehicleInstanceId,
            VehicleHatchSnapshot snapshot,
            RetractableTurretHatchRule rule,
            ulong gunnerId)
        {
            if (TryRelocateGunnerToFallbackSeat(vehicleInstanceId, snapshot, rule, out var cabinSeat))
            {
                SendNotification(gunnerId, config.BlockedEntryMessage);
                host?.LogInfo(
                    moduleId,
                    $"Defensive closed-hatch guard on vehicle {vehicleInstanceId} ({rule.RuleId}): relocated player {gunnerId} from closed gunner seat {rule.GunnerSeatIndex} to cabin seat {cabinSeat}.");
                return;
            }

            if (adapter.TryForceRemovePlayer(vehicleInstanceId, gunnerId))
            {
                SendNotification(gunnerId, config.BlockedEntryMessage);
                host?.LogInfo(
                    moduleId,
                    $"Defensive closed-hatch guard on vehicle {vehicleInstanceId} ({rule.RuleId}): ejected player {gunnerId} from closed gunner seat {rule.GunnerSeatIndex} because all cabin seats were occupied.");
            }
        }

        private bool TryRelocateGunnerToFallbackSeat(
            uint vehicleInstanceId,
            VehicleHatchSnapshot snapshot,
            RetractableTurretHatchRule rule,
            out byte selectedSeat)
        {
            selectedSeat = byte.MaxValue;
            if (rule.FallbackCabinSeatIndices == null || rule.FallbackCabinSeatIndices.Count == 0)
            {
                return false;
            }

            for (var i = 0; i < rule.FallbackCabinSeatIndices.Count; i++)
            {
                var candidateSeat = rule.FallbackCabinSeatIndices[i];
                if (candidateSeat == rule.GunnerSeatIndex || candidateSeat >= snapshot.SeatOccupants.Count)
                {
                    continue;
                }

                if (snapshot.SeatOccupants[candidateSeat] != 0UL)
                {
                    continue;
                }

                if (adapter.TrySwapPlayerSeat(vehicleInstanceId, rule.GunnerSeatIndex, candidateSeat))
                {
                    selectedSeat = candidateSeat;
                    return true;
                }
            }

            return false;
        }

        private static bool TryGetOccupant(VehicleHatchSnapshot snapshot, byte seatIndex, out ulong playerId)
        {
            playerId = 0UL;
            if (snapshot == null || snapshot.SeatOccupants == null || seatIndex >= snapshot.SeatOccupants.Count)
            {
                return false;
            }

            var candidate = snapshot.SeatOccupants[seatIndex];
            if (!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(candidate))
            {
                return false;
            }

            playerId = candidate;
            return true;
        }

        private void SendNotification(ulong playerId, string message)
        {
            if (playerId != 0UL && !string.IsNullOrWhiteSpace(message))
            {
                adapter.NotifyPlayer(playerId, message);
            }
        }
    }
}
