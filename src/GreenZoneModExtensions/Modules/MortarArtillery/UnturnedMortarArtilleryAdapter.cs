using System;
using System.Collections.Generic;
using GreenZone.ModExtensions.Contracts;
using GreenZone.ModExtensions.Core;
using GreenZone.ModExtensions.Modules.ExplosionZombieAlert;
using GreenZone.ModExtensions.Modules.GuidedOrdnance;
using Rocket.Unturned.Chat;
using SDG.Unturned;
using Steamworks;
using UnityEngine;

namespace GreenZone.ModExtensions.Modules.MortarArtillery
{
    /// <summary>
    /// Thin public U3-SDK adapter for <see cref="MortarArtilleryCoordinator"/>:
    /// drives the zero-port native uGUI Artillery Computer (<c>53098</c>) strictly via delta-diff
    /// <c>EffectManager.sendUIEffectVisibility</c> and <c>sendUIEffectText</c> (zero HTTP server, zero TCP ports),
    /// manages modal cursor unlocking via <c>EPluginWidgetFlags.Modal</c>, consumes turret shells, notifies EZA on real
    /// impacts, and executes server-authoritative high-angle impacts beyond Unturned's 500m bullet cap.
    /// </summary>
    public sealed class UnturnedMortarArtilleryAdapter : IMortarArtilleryAdapter, IDisposable
    {
        // Exclude RayMasks.VEHICLE so helicopters flying over the target area do not detonate mortar shells in mid-air!
        private const int GroundImpactMask =
            RayMasks.GROUND | RayMasks.LARGE | RayMasks.MEDIUM |
            RayMasks.RESOURCE | RayMasks.BARRICADE | RayMasks.STRUCTURE;

        private readonly MortarArtilleryConfig config;
        private readonly Dictionary<ulong, OrdnanceKeyBinding> playerMortarKeyOverrides;
        private readonly IModExtensionsHost host;
        private readonly CombatHud53095Manager hudManager;
        private readonly Dictionary<ushort, EffectAsset> effectCache = new Dictionary<ushort, EffectAsset>();
        private readonly Dictionary<ulong, PlayerUiDiffCache> uiCaches = new Dictionary<ulong, PlayerUiDiffCache>();
        private readonly Dictionary<ulong, TrackedTempGps> grantedGpsByPlayer = new Dictionary<ulong, TrackedTempGps>();
        private readonly HashSet<ulong> recentlyRevokedGpsPlayers = new HashSet<ulong>();
        private readonly List<MortarOperatorSnapshot> operatorsScratch = new List<MortarOperatorSnapshot>(16);
        private readonly List<string> markerScratch = new List<string>(32);
        private readonly System.Random rng = new System.Random();

        public UnturnedMortarArtilleryAdapter(
            MortarArtilleryConfig config,
            Dictionary<ulong, OrdnanceKeyBinding> playerMortarKeyOverrides,
            IModExtensionsHost host,
            CombatHud53095Manager hudManager = null)
        {
            this.config = config ?? throw new ArgumentNullException(nameof(config));
            this.playerMortarKeyOverrides = playerMortarKeyOverrides ?? new Dictionary<ulong, OrdnanceKeyBinding>();
            this.host = host;
            this.hudManager = hudManager ?? UnturnedCombatHud53095Transport.Shared;
        }

        public bool IsWorldLoaded => Provider.isServer && Level.isLoaded;

        public float GetMapSizeMeters()
        {
            return Level.size > 0 ? Level.size : 2048f;
        }

        public IReadOnlyList<MortarOperatorSnapshot> GetSeatedOperators()
        {
            var clients = Provider.clients;
            if (clients == null || clients.Count == 0)
            {
                return Array.Empty<MortarOperatorSnapshot>();
            }

            operatorsScratch.Clear();
            for (var i = 0; i < clients.Count; i++)
            {
                var sp = clients[i];
                if (!SyntheticPlayerGuard.TryResolveRealPlayer(sp, out var steamId, out var player))
                {
                    continue;
                }

                if (TryBuildOperatorSnapshot(steamId, sp, player, out var snapshot))
                {
                    operatorsScratch.Add(snapshot);
                }
            }

            return operatorsScratch;
        }

        public bool TryGetLiveOperatorSnapshot(ulong playerId, out MortarOperatorSnapshot snapshot)
        {
            snapshot = null;
            if (!TryResolveSteamPlayer(playerId, out var sp) || sp?.player == null)
            {
                return false;
            }

            return TryBuildOperatorSnapshot(playerId, sp, sp.player, out snapshot);
        }

        private bool TryBuildOperatorSnapshot(ulong steamId, SteamPlayer sp, Player player, out MortarOperatorSnapshot snapshot)
        {
            snapshot = null;
            var veh = player?.movement?.getVehicle();
            if (veh == null || veh.asset == null || !UnturnedGuidedOrdnanceAdapter.TryFindSeatIndex(veh, player, out var seatIndex))
            {
                return false;
            }

            var profile = config.FindMatchingProfile(veh.asset.GUID, veh.asset.id, seatIndex);
            if (profile == null)
            {
                return false;
            }

            var binding = playerMortarKeyOverrides.TryGetValue(steamId, out var ov) ? ov : config.OpenComputerKey;
            var aim = player.look?.aim;
            var muzzlePos = aim != null
                ? UnturnedGuidedOrdnanceAdapter.ToVec3(aim.position + Vector3.up * 0.6f)
                : UnturnedGuidedOrdnanceAdapter.ToVec3(veh.transform.position + Vector3.up * 2.4f);

            var markerPlaced = player.quests != null && player.quests.isMarkerPlaced;
            var markerPos = markerPlaced
                ? new Vec2(player.quests.markerPosition.x, player.quests.markerPosition.z)
                : default;
            var markerY = markerPlaced ? player.quests.markerPosition.y : 0f;
            var markerText = markerPlaced ? (player.quests.markerTextOverride ?? string.Empty) : string.Empty;

            ReadCurrentTurretAmmo(player, out var currentShells, out var maxShells, out var loadedMagId);
            var equippedGunAsset = player.equipment?.asset as ItemGunAsset;
            // An empty/unloaded magazine (loadedMagId == 0) is out-of-ammo, NEVER an incompatible magazine type!
            var isMagCompatible = loadedMagId == 0 ||
                IsCompatibleMortarMagazine(equippedGunAsset, loadedMagId, profile.TurretMagazineItemId);

            snapshot = new MortarOperatorSnapshot
            {
                PlayerId = steamId,
                IsAlive = player.life != null && !player.life.isDead,
                VehicleInstanceId = veh.instanceID,
                VehicleAssetId = veh.asset.id,
                VehicleAssetGuid = veh.asset.GUID,
                VehicleEngine = veh.asset.engine.ToString().ToUpperInvariant(),
                VehicleDisplayName = veh.asset.vehicleName ?? string.Empty,
                WeaponDisplayName = equippedGunAsset?.itemName ?? string.Empty,
                SeatIndex = seatIndex,
                IsHatchOpen = veh.sirensOn,
                VehiclePosition = UnturnedGuidedOrdnanceAdapter.ToVec3(veh.transform.position),
                MuzzlePosition = muzzlePos,
                OpenComputerKeyDown = (config.EnableOpenComputerHotkey || config.DirectFireMarkerOnKey) &&
                                      UnturnedGuidedOrdnanceAdapter.IsBindingPressed(player.input, binding),
                EffectiveMortarKeyLabel = "LMB",
                Language = MortarArtilleryCoordinator.ResolveLanguageFromClientLocale(sp?.language),
                HasMapMarker = markerPlaced,
                MapMarkerWorld = markerPos,
                MapMarkerWorldY = markerY,
                MapMarkerText = markerText,
                AvailableShells = currentShells,
                MaxShells = maxShells,
                LoadedMagazineItemId = loadedMagId,
                IsLoadedMagazineCompatible = isMagCompatible
            };
            return true;
        }

        public void OpenArtilleryUi(ulong playerId, MortarUiRenderState initialState)
        {
            if (!TryResolveSteamPlayer(playerId, out var sp))
            {
                return;
            }

            var uiAsset = FindEffectAsset(config.UiEffectId);
            if (uiAsset == null)
            {
                NotifyPlayer(playerId, "Artillery Computer UI effect asset is not loaded yet.");
                return;
            }

            sp.player.enablePluginWidgetFlag(EPluginWidgetFlags.Modal | EPluginWidgetFlags.NoBlur);
            EffectManager.SendUIEffect(uiAsset, config.UiEffectKey, sp.transportConnection, reliable: true);
            uiCaches[playerId] = new PlayerUiDiffCache();
            UpdateArtilleryUi(playerId, initialState);
        }

        public void UpdateArtilleryUi(ulong playerId, MortarUiRenderState state)
        {
            if (state == null || !TryResolveSteamPlayer(playerId, out var sp))
            {
                return;
            }

            if (!uiCaches.TryGetValue(playerId, out var cache))
            {
                cache = new PlayerUiDiffCache();
                uiCaches[playerId] = cache;
            }

            var conn = sp.transportConnection;
            var key = config.UiEffectKey;

            // 1. Delta-diff text telemetry labels (only transmit when value actually changes!).
            PushTextIfChanged(key, conn, "HeaderLabel", state.HeaderText ?? string.Empty, ref cache.LastHeader, reliable: true);
            PushTextIfChanged(key, conn, "AmmoLabel", state.AmmoText ?? string.Empty, ref cache.LastAmmo, reliable: true);
            PushTextIfChanged(key, conn, "SolutionLabel", state.SolutionText ?? string.Empty, ref cache.LastSolution, reliable: true);
            PushTextIfChanged(key, conn, "EtaLabel", state.EtaText ?? string.Empty, ref cache.LastEta, reliable: false);
            PushTextIfChanged(key, conn, "MaxRangeLabel", state.MaxRangeLabelText ?? string.Empty, ref cache.LastMaxRange, reliable: true);
            PushTextIfChanged(key, conn, "SalvoHeaderLabel", state.SalvoHeaderText ?? string.Empty, ref cache.LastSalvoHeader, reliable: false);

            if (!cache.HasCanFire || cache.LastCanFire != state.CanFire)
            {
                cache.HasCanFire = true;
                cache.LastCanFire = state.CanFire;
                EffectManager.sendUIEffectVisibility(key, conn, reliable: true, MortarArtilleryCoordinator.FireButtonName, state.CanFire);
            }

            // 2. Delta-diff native 24×24 radar markers (Dot_*, Target_*, Shell_*, Impact_*).
            var nextMarkers = state.ActiveMarkers;
            var nextSet = cache.ScratchSet;
            nextSet.Clear();
            if (nextMarkers != null)
            {
                for (var i = 0; i < nextMarkers.Count; i++)
                {
                    if (!string.IsNullOrEmpty(nextMarkers[i]))
                    {
                        nextSet.Add(nextMarkers[i]);
                    }
                }
            }

            // Hide markers that were visible on the previous frame but are no longer active.
            markerScratch.Clear();
            foreach (var prev in cache.VisibleMarkers)
            {
                if (!nextSet.Contains(prev))
                {
                    markerScratch.Add(prev);
                }
            }

            for (var i = 0; i < markerScratch.Count; i++)
            {
                var m = markerScratch[i];
                cache.VisibleMarkers.Remove(m);
                EffectManager.sendUIEffectVisibility(key, conn, reliable: true, m, false);
            }

            // Show newly active markers.
            foreach (var curr in nextSet)
            {
                if (cache.VisibleMarkers.Add(curr))
                {
                    EffectManager.sendUIEffectVisibility(key, conn, reliable: true, curr, true);
                }
            }

            // 3. Delta-diff 5-row Per-Shell Salvo Tracker (SalvoEmpty_i / SalvoActive_i / SalvoImpact_i).
            var slots = state.SalvoSlots;
            for (var i = 0; i < MortarUiRenderState.SalvoSlotCount; i++)
            {
                var slot = (slots != null && i < slots.Length && slots[i] != null)
                    ? slots[i]
                    : null;
                var mode = slot != null ? slot.Mode : MortarSalvoSlotMode.Empty;
                var text = slot?.DisplayText ?? string.Empty;

                if (cache.LastSlotMode[i] != (int)mode)
                {
                    cache.LastSlotMode[i] = (int)mode;
                    EffectManager.sendUIEffectVisibility(key, conn, reliable: true, $"SalvoEmpty_{i}", mode == MortarSalvoSlotMode.Empty);
                    EffectManager.sendUIEffectVisibility(key, conn, reliable: true, $"SalvoActive_{i}", mode == MortarSalvoSlotMode.InFlight);
                    EffectManager.sendUIEffectVisibility(key, conn, reliable: true, $"SalvoImpact_{i}", mode == MortarSalvoSlotMode.Impact);
                }

                if (!string.Equals(cache.LastSlotText[i], text, StringComparison.Ordinal))
                {
                    cache.LastSlotText[i] = text;
                    if (mode == MortarSalvoSlotMode.InFlight)
                    {
                        EffectManager.sendUIEffectText(key, conn, reliable: false, $"SalvoActiveText_{i}", text);
                    }
                    else if (mode == MortarSalvoSlotMode.Impact)
                    {
                        EffectManager.sendUIEffectText(key, conn, reliable: true, $"SalvoImpactText_{i}", text);
                    }
                }
            }
        }

        public void CloseArtilleryUi(ulong playerId)
        {
            uiCaches.Remove(playerId);
            if (!TryResolveSteamPlayer(playerId, out var sp))
            {
                return;
            }

            sp.player.disablePluginWidgetFlag(EPluginWidgetFlags.Modal | EPluginWidgetFlags.NoBlur);

            var uiAsset = FindEffectAsset(config.UiEffectId);
            if (uiAsset != null)
            {
                EffectManager.ClearEffectByGuid(uiAsset.GUID, sp.transportConnection);
            }
        }

        public bool UpdateNonModalHud(ulong playerId, MortarHudRenderState state)
        {
            if (state == null)
            {
                return false;
            }

            return hudManager.UpdateMortarHud(
                playerId,
                state.HeaderText,
                state.AmmoText,
                state.StatusText,
                state.SolutionText,
                state.SalvoText,
                state.ControlsText);
        }

        public void ClearNonModalHud(ulong playerId)
        {
            hudManager.ReleaseMortarHud(playerId);
        }

        public TempGpsGrantStatus TryGrantTemporaryGps(ulong playerId, ushort gpsItemId)
        {
            if (gpsItemId == 0 || !TryResolveSteamPlayer(playerId, out var sp) || sp?.player?.inventory == null)
            {
                return TempGpsGrantStatus.Unavailable;
            }

            var player = sp.player;
            var inventory = player.inventory;

            if (grantedGpsByPlayer.TryGetValue(playerId, out var existing))
            {
                if (ContainsItemByReference(inventory, existing.Item))
                {
                    return TempGpsGrantStatus.Granted;
                }

                DetachTrackedGpsHooks(existing);
                grantedGpsByPlayer.Remove(playerId);
            }

            if (PlayerHasAnyMapItem(inventory))
            {
                return TempGpsGrantStatus.AlreadyOwned;
            }

            var gpsItem = new Item(gpsItemId, full: true);
            if (!inventory.tryAddItem(gpsItem, auto: true))
            {
                return TempGpsGrantStatus.InventoryFull;
            }

            recentlyRevokedGpsPlayers.Remove(playerId);

            var isRu = MortarArtilleryCoordinator.ResolveLanguageFromClientLocale(sp.language) == MortarUiLanguage.Russian;
            DropItemRequestHandler dropHandler = (PlayerInventory inv, Item item, ref bool shouldAllow) =>
            {
                if (item != null && ReferenceEquals(item, gpsItem))
                {
                    shouldAllow = false;
                    NotifyPlayer(
                        playerId,
                        isRu ? "Бортовой GPS миномёта нельзя выбросить." : "Onboard mortar GPS cannot be dropped.");
                }
            };

            InventoryAdded addedHandler = (byte page, byte index, ItemJar jar) =>
            {
                if (page != PlayerInventory.STORAGE || jar?.item == null || !ReferenceEquals(jar.item, gpsItem))
                {
                    return;
                }

                var storage = inventory.items != null && PlayerInventory.STORAGE < inventory.items.Length
                    ? inventory.items[PlayerInventory.STORAGE]
                    : null;
                if (storage != null)
                {
                    var foundIdx = FindItemIndexByReference(storage, gpsItem);
                    if (foundIdx != byte.MaxValue)
                    {
                        inventory.removeItem(PlayerInventory.STORAGE, foundIdx);
                    }
                }

                // Return to player inventory if space exists; otherwise simply keep removed (zero dupe in trunk!).
                inventory.tryAddItem(gpsItem, auto: true);
                NotifyPlayer(
                    playerId,
                    isRu ? "Бортовой GPS миномёта нельзя переложить в хранилище." : "Onboard mortar GPS cannot be moved into storage.");
            };

            inventory.onDropItemRequested += dropHandler;
            inventory.onInventoryAdded += addedHandler;
            grantedGpsByPlayer[playerId] = new TrackedTempGps(player, gpsItem, gpsItemId, dropHandler, addedHandler);
            return TempGpsGrantStatus.Granted;
        }

        public void RevokeTemporaryGps(ulong playerId, bool saveInventory = false)
        {
            if (!grantedGpsByPlayer.TryGetValue(playerId, out var tracked))
            {
                return;
            }

            grantedGpsByPlayer.Remove(playerId);
            recentlyRevokedGpsPlayers.Add(playerId);
            DetachTrackedGpsHooks(tracked);

            var inv = tracked.Player?.inventory;
            if (inv != null)
            {
                RemoveItemByReference(inv, tracked.Item);
                if (saveInventory)
                {
                    TrySaveInventory(inv);
                    recentlyRevokedGpsPlayers.Remove(playerId);
                }
            }
        }

        public IReadOnlyList<ulong> SuspendTemporaryGpsForSave()
        {
            if (grantedGpsByPlayer.Count == 0)
            {
                return Array.Empty<ulong>();
            }

            var keys = new List<ulong>(grantedGpsByPlayer.Keys);
            for (var i = 0; i < keys.Count; i++)
            {
                var playerId = keys[i];
                if (!grantedGpsByPlayer.TryGetValue(playerId, out var tracked))
                {
                    continue;
                }

                grantedGpsByPlayer.Remove(playerId);
                DetachTrackedGpsHooks(tracked);
                var inv = tracked.Player?.inventory;
                if (inv != null)
                {
                    RemoveItemByReference(inv, tracked.Item);
                }
            }

            return keys;
        }

        public void DiscardSuspendedTempGps()
        {
            recentlyRevokedGpsPlayers.Clear();
        }

        public void FlushDisconnectedPlayerInventoryIfNeeded(ulong playerId)
        {
            if (!recentlyRevokedGpsPlayers.Remove(playerId))
            {
                return;
            }

            if (TryResolveSteamPlayer(playerId, out var sp) && sp?.player?.inventory != null)
            {
                TrySaveInventory(sp.player.inventory);
            }
        }

        public void OnServerSpawningItemDrop(Item item, ref Vector3 location, ref bool shouldAllow)
        {
            if (!shouldAllow || item == null || grantedGpsByPlayer.Count == 0)
            {
                return;
            }

            foreach (var tracked in grantedGpsByPlayer.Values)
            {
                if (ReferenceEquals(tracked.Item, item))
                {
                    shouldAllow = false;
                    return;
                }
            }
        }

        public void OnCraftBlueprintRequested(PlayerCrafting crafting, ref Blueprint blueprint, ref bool shouldAllow)
        {
            if (!shouldAllow || crafting?.player == null || blueprint == null || grantedGpsByPlayer.Count == 0)
            {
                return;
            }

            if (!SyntheticPlayerGuard.TryResolveRealPlayer(crafting.player, out var steamId) ||
                !grantedGpsByPlayer.TryGetValue(steamId, out var tracked))
            {
                return;
            }

            var targetAsset = blueprint.TargetItem?.FindItemAsset();
            if (targetAsset != null && targetAsset.id == tracked.ItemId)
            {
                shouldAllow = false;
                NotifyPlayer(steamId, "Бортовой GPS миномёта нельзя разобрать.");
                return;
            }

            var supplies = blueprint.supplies;
            if (supplies != null)
            {
                for (var i = 0; i < supplies.Length; i++)
                {
                    var supplyAsset = supplies[i]?.FindItemAsset();
                    if (supplyAsset != null && supplyAsset.id == tracked.ItemId)
                    {
                        shouldAllow = false;
                        NotifyPlayer(steamId, "Бортовой GPS миномёта нельзя использовать для крафта.");
                        return;
                    }
                }
            }
        }

        public void UpdateMapMarkerLabel(ulong playerId, Vec3 markerWorldPos, string label)
        {
            if (!TryResolveSteamPlayer(playerId, out var sp) || sp?.player?.quests == null || !sp.player.quests.isMarkerPlaced)
            {
                return;
            }

            sp.player.quests.replicateSetMarker(true, UnturnedGuidedOrdnanceAdapter.ToUnity(markerWorldPos), label ?? string.Empty);
        }

        public void ClearMapMarkerLabel(ulong playerId, string restoreLabel, Vec2 expectedMarkerPos, string lastManagedLabel)
        {
            if (!TryResolveSteamPlayer(playerId, out var sp) || sp?.player?.quests == null || !sp.player.quests.isMarkerPlaced)
            {
                return;
            }

            var quests = sp.player.quests;
            var livePos = new Vec2(quests.markerPosition.x, quests.markerPosition.z);
            var liveText = quests.markerTextOverride ?? string.Empty;
            var samePosition = Vec2.Distance(livePos, expectedMarkerPos) <= 1.0f;
            var isManagedText = (!string.IsNullOrEmpty(lastManagedLabel) &&
                                 string.Equals(liveText, lastManagedLabel, StringComparison.Ordinal)) ||
                                MortarArtilleryCoordinator.IsMortarManagedMarkerLabel(liveText);

            // A11: Never overwrite a newly placed custom marker B with marker A's old restoreLabel!
            if (samePosition)
            {
                if (isManagedText)
                {
                    quests.replicateSetMarker(true, quests.markerPosition, restoreLabel ?? string.Empty);
                }
            }
            else if (isManagedText)
            {
                // Player moved marker to a new spot while Unturned carried our managed tooltip -> clear managed text without pasting old label!
                quests.replicateSetMarker(true, quests.markerPosition, string.Empty);
            }
        }

        public bool TryConsumeMortarShell(
            ulong playerId,
            uint vehicleInstanceId,
            byte expectedSeatIndex,
            bool requireHatchOpen,
            ushort expectedTurretWeaponItemId,
            ushort expectedTurretMagazineItemId)
        {
            if (!TryResolveSteamPlayer(playerId, out var sp) || sp?.player == null)
            {
                return false;
            }

            var player = sp.player;
            if (player.life == null || player.life.isDead)
            {
                return false;
            }

            var veh = player.movement?.getVehicle();
            if (veh == null || veh.instanceID != vehicleInstanceId)
            {
                return false;
            }

            if (!UnturnedGuidedOrdnanceAdapter.TryFindSeatIndex(veh, player, out var liveSeat) ||
                liveSeat != expectedSeatIndex)
            {
                return false;
            }

            if (requireHatchOpen && !veh.sirensOn)
            {
                return false;
            }

            var eq = player.equipment;
            if (eq == null || !eq.isTurret || eq.state == null || eq.state.Length < 18 || eq.state[10] == 0)
            {
                return false;
            }

            if (expectedTurretWeaponItemId != 0 && (eq.asset == null || eq.asset.id != expectedTurretWeaponItemId))
            {
                return false;
            }

            var loadedMagId = BitConverter.ToUInt16(eq.state, 8);
            if (!IsCompatibleMortarMagazine(eq.asset as ItemGunAsset, loadedMagId, expectedTurretMagazineItemId))
            {
                return false;
            }

            var nextAmmo = (byte)(eq.state[10] - 1);
            eq.state[10] = nextAmmo;

            if (veh.passengers != null &&
                liveSeat < veh.passengers.Length &&
                veh.passengers[liveSeat]?.state != null &&
                veh.passengers[liveSeat].state.Length >= 18 &&
                !ReferenceEquals(veh.passengers[liveSeat].state, eq.state))
            {
                veh.passengers[liveSeat].state[10] = nextAmmo;
            }

            eq.sendUpdateState();
            return true;
        }

        public bool TryRefundMortarShell(
            ulong playerId,
            uint vehicleInstanceId,
            byte expectedSeatIndex,
            ushort expectedTurretWeaponItemId,
            ushort expectedTurretMagazineItemId,
            byte preFireAmmo)
        {
            if (!TryResolveSteamPlayer(playerId, out var sp) || sp?.player == null)
            {
                return false;
            }

            var player = sp.player;
            var veh = player.movement?.getVehicle();
            if (veh == null || veh.instanceID != vehicleInstanceId)
            {
                return false;
            }

            if (!UnturnedGuidedOrdnanceAdapter.TryFindSeatIndex(veh, player, out var liveSeat) ||
                liveSeat != expectedSeatIndex)
            {
                return false;
            }

            var eq = player.equipment;
            if (eq == null || !eq.isTurret || eq.state == null || eq.state.Length < 18)
            {
                return false;
            }

            if (expectedTurretWeaponItemId != 0 && (eq.asset == null || eq.asset.id != expectedTurretWeaponItemId))
            {
                return false;
            }

            var loadedMagId = BitConverter.ToUInt16(eq.state, 8);
            if (!IsCompatibleMortarMagazine(eq.asset as ItemGunAsset, loadedMagId, expectedTurretMagazineItemId))
            {
                return false;
            }

            var maxAmount = byte.MaxValue;
            if (loadedMagId != 0 && Assets.find(EAssetType.ITEM, loadedMagId) is ItemMagazineAsset magAsset && magAsset.amount > 0)
            {
                maxAmount = magAsset.amount;
            }

            // P0-1: Inside UseableGun.onProjectileSpawned, private UseableGun.ammo was already decremented (N -> N-1)
            // while eq.state[10] STILL holds pre-fire N. NEVER add +1 (which duped 1..15 -> 16), and ALWAYS call
            // eq.sendUpdateState() even when N == maxAmount (16/16) so UseableGun.updateState resets private ammo back to N!
            if (!MortarArtilleryCoordinator.TryComputeRefundedPreFireAmmo(preFireAmmo, maxAmount, out var restored))
            {
                return false;
            }

            eq.state[10] = restored;

            if (veh.passengers != null &&
                liveSeat < veh.passengers.Length &&
                veh.passengers[liveSeat]?.state != null &&
                veh.passengers[liveSeat].state.Length >= 18 &&
                !ReferenceEquals(veh.passengers[liveSeat].state, eq.state))
            {
                veh.passengers[liveSeat].state[10] = restored;
            }

            eq.sendUpdateState();
            return true;
        }

        public float ResolveSurfaceHeight(float worldX, float worldZ)
        {
            var topY = Mathf.Max(Level.HEIGHT, 1024f);
            var probeTop = new Vector3(worldX, topY, worldZ);
            if (Physics.Raycast(probeTop, Vector3.down, out var hit, topY * 2f, GroundImpactMask, QueryTriggerInteraction.Ignore))
            {
                return hit.point.y;
            }

            return LevelGround.getHeight(new Vector3(worldX, 0f, worldZ));
        }

        public void TriggerWorldEffect(ushort effectId, Vec3 position, Vec3 direction, float relevantDistance, bool reliable)
        {
            var asset = FindEffectAsset(effectId);
            if (asset == null)
            {
                return;
            }

            var p = new TriggerEffectParameters(asset)
            {
                position = UnturnedGuidedOrdnanceAdapter.ToUnity(position),
                relevantDistance = relevantDistance,
                reliable = reliable,
                shouldReplicate = true
            };
            if (direction.SqrMagnitude > 1e-6f)
            {
                p.SetDirection(UnturnedGuidedOrdnanceAdapter.ToUnity(direction).normalized);
            }

            EffectManager.triggerEffect(p);
        }

        public void TriggerMortarExplosion(
            Vec3 impactPos,
            float blastRadiusMeters,
            ulong shooterPlayerId,
            ushort explosionEffectId,
            float playerDamage,
            float zombieDamage,
            float vehicleDamage,
            float barricadeDamage,
            float structureDamage)
        {
            if (explosionEffectId != 0)
            {
                TriggerWorldEffect(explosionEffectId, impactPos, Vec3.Up, 1400f, reliable: true);
            }

            var unityPos = UnturnedGuidedOrdnanceAdapter.ToUnity(impactPos);
            var parameters = new ExplosionParameters(
                unityPos,
                blastRadiusMeters,
                EDeathCause.MISSILE,
                new CSteamID(shooterPlayerId))
            {
                playerDamage = playerDamage,
                zombieDamage = zombieDamage,
                animalDamage = playerDamage,
                vehicleDamage = vehicleDamage,
                barricadeDamage = barricadeDamage,
                structureDamage = structureDamage,
                resourceDamage = barricadeDamage,
                objectDamage = barricadeDamage,
                damageOrigin = EDamageOrigin.Rocket_Explosion,
                playImpactEffect = false
            };
            DamageTool.explode(parameters, out _);

            ExplosionZombieAlertModule.NotifyServerExplosion(unityPos, ExplosionAlertKind.HeavyProjectile);
        }

        public void NotifyPlayer(ulong playerId, string message)
        {
            if (string.IsNullOrWhiteSpace(message) || !TryResolveSteamPlayer(playerId, out var sp))
            {
                return;
            }

            UnturnedChat.Say(sp.playerID.steamID, message, Color.cyan);
        }

        public float NextRandom01() => (float)rng.NextDouble();

        public void Dispose()
        {
            if (grantedGpsByPlayer.Count > 0)
            {
                var keys = new List<ulong>(grantedGpsByPlayer.Keys);
                for (var i = 0; i < keys.Count; i++)
                {
                    RevokeTemporaryGps(keys[i], saveInventory: true);
                }
            }

            recentlyRevokedGpsPlayers.Clear();
            uiCaches.Clear();
            hudManager.ReleaseAllMortar();
            effectCache.Clear();
        }

        private static bool PlayerHasAnyMapItem(PlayerInventory inventory)
        {
            if (inventory?.items == null)
            {
                return false;
            }

            for (byte page = 0; page < PlayerInventory.STORAGE && page < inventory.items.Length; page++)
            {
                var container = inventory.items[page];
                if (container == null)
                {
                    continue;
                }

                var count = container.getItemCount();
                for (byte idx = 0; idx < count; idx++)
                {
                    var jar = container.getItem(idx);
                    if (jar?.item != null && jar.item.GetAsset() is ItemMapAsset)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool ContainsItemByReference(PlayerInventory inventory, Item targetItem)
        {
            if (inventory?.items == null || targetItem == null)
            {
                return false;
            }

            for (byte page = 0; page < PlayerInventory.AREA && page < inventory.items.Length; page++)
            {
                var container = inventory.items[page];
                if (container != null && FindItemIndexByReference(container, targetItem) != byte.MaxValue)
                {
                    return true;
                }
            }

            return false;
        }

        private static void RemoveItemByReference(PlayerInventory inventory, Item targetItem)
        {
            if (inventory?.items == null || targetItem == null)
            {
                return;
            }

            for (byte page = 0; page < PlayerInventory.AREA && page < inventory.items.Length; page++)
            {
                var container = inventory.items[page];
                if (container == null)
                {
                    continue;
                }

                var idx = FindItemIndexByReference(container, targetItem);
                if (idx != byte.MaxValue)
                {
                    inventory.removeItem(page, idx);
                    return;
                }
            }
        }

        private static byte FindItemIndexByReference(Items container, Item targetItem)
        {
            if (container == null || targetItem == null)
            {
                return byte.MaxValue;
            }

            var count = container.getItemCount();
            for (byte idx = 0; idx < count; idx++)
            {
                var jar = container.getItem(idx);
                if (jar?.item != null && ReferenceEquals(jar.item, targetItem))
                {
                    return idx;
                }
            }

            return byte.MaxValue;
        }

        private static void DetachTrackedGpsHooks(TrackedTempGps tracked)
        {
            var inv = tracked?.Player?.inventory;
            if (inv == null)
            {
                return;
            }

            if (tracked.DropHandler != null)
            {
                inv.onDropItemRequested -= tracked.DropHandler;
            }

            if (tracked.AddedHandler != null)
            {
                inv.onInventoryAdded -= tracked.AddedHandler;
            }
        }

        private static void TrySaveInventory(PlayerInventory inventory)
        {
            if (inventory == null || !Provider.isServer || !Level.isLoaded)
            {
                return;
            }

            if (Level.info != null && Level.info.type != ELevelType.SURVIVAL)
            {
                return;
            }

            inventory.save();
        }

        private static void PushTextIfChanged(
            short key,
            SDG.NetTransport.ITransportConnection conn,
            string childName,
            string value,
            ref string lastValue,
            bool reliable)
        {
            if (string.Equals(lastValue, value, StringComparison.Ordinal))
            {
                return;
            }

            lastValue = value;
            EffectManager.sendUIEffectText(key, conn, reliable, childName, value);
        }

        private EffectAsset FindEffectAsset(ushort effectId)
        {
            if (effectId == 0)
            {
                return null;
            }

            if (effectCache.TryGetValue(effectId, out var cached) && cached != null)
            {
                return cached;
            }

            var found = Assets.find(EAssetType.EFFECT, effectId) as EffectAsset;
            if (found != null)
            {
                effectCache[effectId] = found;
            }

            return found;
        }

        /// <summary>
        /// Unified compatible-magazine validation shared across LMB interception, <c>/mortar fire</c>, and shell refunds:
        /// accepts exact configured <paramref name="expectedMagId"/>, the turret gun's default magazine, or any magazine
        /// sharing a non-zero caliber with <paramref name="gunAsset"/>.
        /// </summary>
        public static bool IsCompatibleMortarMagazine(ItemGunAsset gunAsset, ushort loadedMagId, ushort expectedMagId)
        {
            if (loadedMagId == 0)
            {
                return expectedMagId == 0;
            }

            if (expectedMagId == 0 || loadedMagId == expectedMagId)
            {
                return true;
            }

            if (gunAsset != null)
            {
                if (gunAsset.GetDefaultMagazineLegacyId() == loadedMagId)
                {
                    return true;
                }

                if (Assets.find(EAssetType.ITEM, loadedMagId) is ItemMagazineAsset loadedMag)
                {
                    var gunCalibers = gunAsset.magazineCalibers;
                    var magCalibers = loadedMag.calibers;
                    if (gunCalibers != null && magCalibers != null)
                    {
                        for (var i = 0; i < gunCalibers.Length; i++)
                        {
                            var gc = gunCalibers[i];
                            if (gc == 0) continue;
                            for (var j = 0; j < magCalibers.Length; j++)
                            {
                                if (magCalibers[j] == gc)
                                {
                                    return true;
                                }
                            }
                        }
                    }
                }
            }

            return false;
        }

        private static void ReadCurrentTurretAmmo(Player player, out int currentShells, out int maxShells, out ushort loadedMagId)
        {
            currentShells = 0;
            maxShells = 0;
            loadedMagId = 0;

            var eq = player?.equipment;
            var state = eq?.state;
            if (state != null && state.Length > 10)
            {
                currentShells = state[10];
                loadedMagId = BitConverter.ToUInt16(state, 8);
                if (loadedMagId != 0 && Assets.find(EAssetType.ITEM, loadedMagId) is ItemMagazineAsset magAsset && magAsset.amount > 0)
                {
                    maxShells = magAsset.amount;
                }
            }

            if (maxShells <= 0 && eq?.asset is ItemGunAsset gunAsset)
            {
                var defMagId = gunAsset.GetDefaultMagazineLegacyId();
                if (defMagId != 0 &&
                    Assets.find(EAssetType.ITEM, defMagId) is ItemMagazineAsset defMag &&
                    defMag.amount > 0)
                {
                    maxShells = defMag.amount;
                }
                else if (gunAsset.ammoMax > 0)
                {
                    maxShells = gunAsset.ammoMax;
                }
            }
        }

        private static bool TryResolveSteamPlayer(ulong steamId, out SteamPlayer steamPlayer)
        {
            steamPlayer = null;
            if (steamId == 0UL) return false;

            var sp = PlayerTool.getSteamPlayer(new CSteamID(steamId));
            if (sp == null || sp.player == null || SyntheticPlayerGuard.ShouldExclude(sp))
            {
                return false;
            }

            steamPlayer = sp;
            return true;
        }

        private sealed class PlayerUiDiffCache
        {
            public string LastHeader;
            public string LastAmmo;
            public string LastSolution;
            public string LastEta;
            public string LastMaxRange;
            public string LastSalvoHeader;
            public bool HasCanFire;
            public bool LastCanFire;
            public readonly HashSet<string> VisibleMarkers = new HashSet<string>(StringComparer.Ordinal);
            public readonly HashSet<string> ScratchSet = new HashSet<string>(StringComparer.Ordinal);
            public readonly int[] LastSlotMode = { -1, -1, -1, -1, -1 };
            public readonly string[] LastSlotText = new string[MortarUiRenderState.SalvoSlotCount];
        }

        private sealed class TrackedTempGps
        {
            public TrackedTempGps(
                Player player,
                Item item,
                ushort itemId,
                DropItemRequestHandler dropHandler,
                InventoryAdded addedHandler)
            {
                Player = player;
                Item = item;
                ItemId = itemId;
                DropHandler = dropHandler;
                AddedHandler = addedHandler;
            }

            public Player Player { get; }
            public Item Item { get; }
            public ushort ItemId { get; }
            public DropItemRequestHandler DropHandler { get; }
            public InventoryAdded AddedHandler { get; }
        }
    }
}
