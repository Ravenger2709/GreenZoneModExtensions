using System;
using System.Collections.Generic;
using GreenZone.ModExtensions.Contracts;
using GreenZone.ModExtensions.Core;
using GreenZone.ModExtensions.Modules.ExplosionZombieAlert;
using GreenZone.ModExtensions.Modules.GuidedOrdnance;
using SDG.Unturned;
using Steamworks;
using UnityEngine;

namespace GreenZone.ModExtensions.Modules.MortarArtillery
{
    /// <summary>
    /// Feature module hosting the Arma 2 OA-style interactive Artillery Computer for indirect-fire mortar vehicles
    /// such as the Stryker M1129 MC (zero Harmony, zero reflection).
    /// </summary>
    public sealed class MortarArtilleryModule : IModFeatureModule
    {
        public const string DefaultModuleId = "mortar-artillery";

        private readonly bool isEnabled;
        private readonly Dictionary<ulong, OrdnanceKeyBinding> playerMortarKeyOverrides = new Dictionary<ulong, OrdnanceKeyBinding>();

        private IModExtensionsHost host;
        private MortarArtilleryConfig config;
        private UnturnedMortarArtilleryAdapter adapter;
        private MortarArtilleryCoordinator coordinator;
        private bool subscribed;

        public static MortarArtilleryModule ActiveInstance { get; private set; }

        public MortarArtilleryModule(bool isEnabled = true)
        {
            this.isEnabled = isEnabled;
        }

        public string ModuleId => DefaultModuleId;
        public bool IsEnabled => isEnabled;

        public void Initialize(IModExtensionsHost host)
        {
            this.host = host ?? throw new ArgumentNullException(nameof(host));

            var store = new MortarArtilleryConfigStore(host.PluginDirectory, ModuleId);
            config = store.LoadOrCreate(host);

            adapter = new UnturnedMortarArtilleryAdapter(config, playerMortarKeyOverrides, host);
            coordinator = new MortarArtilleryCoordinator(config, adapter, host, ModuleId);

            SubscribeEvents();
            ActiveInstance = this;
        }

        public void Shutdown()
        {
            if (ReferenceEquals(ActiveInstance, this))
            {
                ActiveInstance = null;
            }

            UnsubscribeEvents();
            try
            {
                coordinator?.Shutdown();
                adapter?.Dispose();
            }
            finally
            {
                coordinator = null;
                adapter = null;
                config = null;
                host = null;
                playerMortarKeyOverrides.Clear();
            }
        }

        public void OnFixedTick(float deltaTime)
        {
            coordinator?.OnFixedTick(deltaTime);
        }

        public bool IsMortarHotkeyEnabled =>
            config != null && (config.DirectFireMarkerOnKey || config.EnableOpenComputerHotkey);

        public bool TrySetPlayerMortarKey(ulong playerId, OrdnanceKeyBinding binding, out string reply)
        {
            if (!IsMortarHotkeyEnabled)
            {
                reply = "Горячая клавиша миномёта отключена — стрельба ведётся по ЛКМ (метка ПКМ на карте M) или /mortar fire.";
                return false;
            }

            if (binding == null)
            {
                reply = "Invalid key binding.";
                return false;
            }

            playerMortarKeyOverrides[playerId] = binding.Clone();
            reply = $"Mortar Artillery Computer bound to {binding.ToDisplayName()}.";
            return true;
        }

        public string DescribeBindingForPlayer(ulong playerId)
        {
            return "Миномёт=ЛКМ (метка ПКМ на карте M, /mortar)";
        }

        /// <summary>Toggles the manual fire-control grid UI for <paramref name="playerId"/> (used by <c>/mortar ui</c>).</summary>
        public bool TryToggleComputerForPlayer(ulong playerId, out string feedback)
        {
            feedback = string.Empty;
            if (coordinator == null || adapter == null)
            {
                feedback = "Mortar module is not active.";
                return false;
            }

            if (!adapter.TryGetLiveOperatorSnapshot(playerId, out var op) || op == null)
            {
                feedback = "Sit in the mortar operator seat (Stryker M1129 F3).";
                return false;
            }

            var isRu = op.Language == MortarUiLanguage.Russian;
            if (coordinator.TryToggleComputer(op))
            {
                if (isRu)
                {
                    feedback = coordinator.IsComputerOpen(playerId)
                        ? "Панель управления огнём миномёта открыта."
                        : "Панель управления огнём миномёта закрыта.";
                }
                else
                {
                    feedback = coordinator.IsComputerOpen(playerId)
                        ? "Mortar fire-control UI opened."
                        : "Mortar fire-control UI closed.";
                }

                return true;
            }

            feedback = isRu
                ? "Не удалось открыть панель управления огнём (проверь, открыт ли люк LCtrl)."
                : "Could not open mortar fire-control UI (verify the roof hatch is open with LCtrl).";
            return false;
        }

        /// <summary>Fires directly at the player's active native <c>M</c> map RMB marker (used by <c>/mortar fire</c>).</summary>
        public bool TryFireMarkerForPlayer(ulong playerId, out string feedback)
        {
            if (coordinator == null)
            {
                feedback = "Модуль миномёта не активен.";
                return false;
            }

            return coordinator.TryFireAtActiveMarker(playerId, out feedback);
        }

        /// <summary>Returns current mortar status string (used by <c>/mortar status</c>).</summary>
        public string DescribeStatusForPlayer(ulong playerId) =>
            coordinator != null ? coordinator.DescribeOperatorStatus(playerId) : "Модуль миномёта не активен.";

        /// <summary>Emergency command escape hatch closing any stuck modal Artillery Computer UI (P1-7).</summary>
        public void ForceCloseUi(ulong playerId)
        {
            if (coordinator != null)
            {
                coordinator.ForceCloseComputer(playerId);
                return;
            }

            adapter?.CloseArtilleryUi(playerId);
        }

        private void SubscribeEvents()
        {
            if (subscribed) return;

            EffectManager.onEffectButtonClicked += OnEffectButtonClicked;
            UseableGun.onProjectileSpawned += OnProjectileSpawned;
            InteractableVehicle.OnPassengerRemoved_Global += OnPassengerRemoved;
            InteractableVehicle.OnPassengerChangedSeats_Global += OnPassengerChangedSeats;
            VehicleManager.OnPreDestroyVehicle += OnVehicleDestroyed;
            VehicleManager.OnVehicleExploded += OnVehicleDestroyed;
            Provider.onServerDisconnected += OnPlayerDisconnected;
            Provider.onCommenceShutdown += OnServerShutdown;
            Provider.onServerShutdown += OnServerShutdown;
            SaveManager.onPreSave += OnPreSave;
            SaveManager.onPostSave += OnPostSave;
            PlayerLife.OnPreDeath += OnPlayerPreDeath;
            PlayerLife.onPlayerDied += OnPlayerDied;
            ItemManager.onServerSpawningItemDrop += OnServerSpawningItemDrop;
            PlayerCrafting.OnCraftBlueprintRequestedV2 += OnCraftBlueprintRequestedV2;
            subscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!subscribed) return;

            EffectManager.onEffectButtonClicked -= OnEffectButtonClicked;
            UseableGun.onProjectileSpawned -= OnProjectileSpawned;
            InteractableVehicle.OnPassengerRemoved_Global -= OnPassengerRemoved;
            InteractableVehicle.OnPassengerChangedSeats_Global -= OnPassengerChangedSeats;
            VehicleManager.OnPreDestroyVehicle -= OnVehicleDestroyed;
            VehicleManager.OnVehicleExploded -= OnVehicleDestroyed;
            Provider.onServerDisconnected -= OnPlayerDisconnected;
            Provider.onCommenceShutdown -= OnServerShutdown;
            Provider.onServerShutdown -= OnServerShutdown;
            SaveManager.onPreSave -= OnPreSave;
            SaveManager.onPostSave -= OnPostSave;
            PlayerLife.OnPreDeath -= OnPlayerPreDeath;
            PlayerLife.onPlayerDied -= OnPlayerDied;
            ItemManager.onServerSpawningItemDrop -= OnServerSpawningItemDrop;
            PlayerCrafting.OnCraftBlueprintRequestedV2 -= OnCraftBlueprintRequestedV2;
            subscribed = false;
        }

        private void OnEffectButtonClicked(Player player, string buttonName)
        {
            if (coordinator == null || player == null || !SyntheticPlayerGuard.TryResolveRealPlayer(player, out var steamId))
            {
                return;
            }

            coordinator.OnUiButtonClicked(steamId, buttonName);
        }

        private void OnProjectileSpawned(UseableGun sender, GameObject projectile)
        {
            if (coordinator == null || adapter == null || config == null || sender == null || projectile == null || sender.player == null)
            {
                return;
            }

            if (!SyntheticPlayerGuard.TryResolveRealPlayer(sender.player, out var steamId))
            {
                return;
            }

            if (!adapter.TryGetLiveOperatorSnapshot(steamId, out var op) || op == null)
            {
                return;
            }

            var profile = config.FindMatchingProfile(op.VehicleAssetGuid, op.VehicleAssetId, op.SeatIndex);
            if (profile == null)
            {
                return;
            }

            if (profile.TurretWeaponItemId != 0 &&
                (sender.equippedGunAsset == null || sender.equippedGunAsset.id != profile.TurretWeaponItemId))
            {
                return;
            }

            // P0-1: Capture pre-fire eq.state[10] BEFORE calling coordinator (UseableGun.fire() has already decremented
            // private ammo to N-1, while state[10] still equals N and will be overwritten after onProjectileSpawned returns).
            var eqState = sender.player.equipment?.state;
            var preFireAmmo = (eqState != null && eqState.Length > 10) ? eqState[10] : (byte)0;

            var outcome = coordinator.HandleTurretProjectileFired(op, preFireAmmo, out _);
            if (outcome != MortarProjectileHandleOutcome.Ignored)
            {
                // Suppress vanilla short-range rocket immediately so authoritative indirect-fire arc takes over.
                ExplosionZombieAlertModule.MarkProjectileSuppressed(projectile);
                var rocket = projectile.GetComponent<SDG.Unturned.Rocket>();
                if (rocket != null)
                {
                    rocket.enabled = false;
                }

                projectile.SetActive(false);
                UnityEngine.Object.Destroy(projectile);
            }
        }

        private void OnPassengerRemoved(InteractableVehicle vehicle, int seatIndex, Player player)
        {
            if (coordinator == null || player == null || !SyntheticPlayerGuard.TryResolveRealPlayer(player, out var steamId))
            {
                return;
            }

            coordinator.OnPlayerRemoved(steamId);
        }

        private void OnPassengerChangedSeats(InteractableVehicle vehicle, int fromSeatIndex, int toSeatIndex)
        {
            if (coordinator == null || vehicle == null || vehicle.passengers == null ||
                toSeatIndex < 0 || toSeatIndex >= vehicle.passengers.Length)
            {
                return;
            }

            var player = vehicle.passengers[toSeatIndex]?.player?.player;
            if (player == null || !SyntheticPlayerGuard.TryResolveRealPlayer(player, out var steamId))
            {
                return;
            }

            // Revoke temporary GPS & marker override immediately upon leaving the mortar seat!
            if (vehicle.asset == null || config?.FindMatchingProfile(vehicle.asset.GUID, vehicle.asset.id, (byte)toSeatIndex) == null)
            {
                coordinator.OnPlayerRemoved(steamId);
            }
        }

        private void OnVehicleDestroyed(InteractableVehicle vehicle)
        {
            if (vehicle != null)
            {
                coordinator?.OnVehicleDestroyed(vehicle.instanceID);
            }
        }

        private void OnPlayerPreDeath(PlayerLife life)
        {
            if (life?.player != null && SyntheticPlayerGuard.TryResolveRealPlayer(life.player, out var steamId))
            {
                // Remove temporary GPS BEFORE Unturned drops inventory on death!
                coordinator?.OnPlayerRemoved(steamId);
            }
        }

        private void OnPlayerDied(PlayerLife sender, EDeathCause cause, ELimb limb, CSteamID instigator)
        {
            if (sender?.player != null && SyntheticPlayerGuard.TryResolveRealPlayer(sender.player, out var steamId))
            {
                coordinator?.OnPlayerRemoved(steamId);
            }
        }

        private void OnPlayerDisconnected(CSteamID steamID)
        {
            if (!SyntheticPlayerGuard.ShouldExclude(steamID))
            {
                var id = steamID.m_SteamID;
                coordinator?.OnPlayerRemoved(id, saveInventory: true);
                adapter?.FlushDisconnectedPlayerInventoryIfNeeded(id);
                playerMortarKeyOverrides.Remove(id);
            }
        }

        private void OnServerSpawningItemDrop(Item item, ref Vector3 location, ref bool shouldAllow)
        {
            adapter?.OnServerSpawningItemDrop(item, ref location, ref shouldAllow);
        }

        private void OnCraftBlueprintRequestedV2(PlayerCrafting crafting, ref Blueprint blueprint, ref bool shouldAllow)
        {
            adapter?.OnCraftBlueprintRequested(crafting, ref blueprint, ref shouldAllow);
        }

        private void OnPreSave()
        {
            coordinator?.OnPreWorldSave();
        }

        private void OnPostSave()
        {
            coordinator?.OnPostWorldSave();
        }

        private void OnServerShutdown()
        {
            coordinator?.OnServerShutdown();
        }
    }
}
