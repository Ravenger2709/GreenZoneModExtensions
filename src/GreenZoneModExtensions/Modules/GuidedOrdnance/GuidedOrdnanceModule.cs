using System;
using System.Collections.Generic;
using GreenZone.ModExtensions.Contracts;
using GreenZone.ModExtensions.Core;
using GreenZone.ModExtensions.Modules.ExplosionZombieAlert;
using SDG.Unturned;
using Steamworks;
using UnityEngine;

namespace GreenZone.ModExtensions.Modules.GuidedOrdnance
{
    /// <summary>
    /// Feature module hosting server-authoritative SAM aircraft-only lock-on (8s IRL), ATGM SACLOS guidance,
    /// helicopter IR flares, and smoke-screen anti-guidance obscuration (zero Harmony, zero reflection).
    /// </summary>
    public sealed class GuidedOrdnanceModule : IModFeatureModule, IDisposable
    {
        public const string DefaultModuleId = "guided-ordnance";

        private readonly bool isEnabled;
        private readonly Dictionary<ulong, OrdnanceKeyBinding> playerGuidanceOverrides = new Dictionary<ulong, OrdnanceKeyBinding>();
        private readonly Dictionary<ulong, OrdnanceKeyBinding> playerFlareOverrides = new Dictionary<ulong, OrdnanceKeyBinding>();

        private IModExtensionsHost host;
        private GuidedOrdnanceConfig config;
        private UnturnedGuidedOrdnanceAdapter adapter;
        private GuidedOrdnanceCoordinator coordinator;
        private bool subscribed;

        public static GuidedOrdnanceModule ActiveInstance { get; private set; }

        public GuidedOrdnanceModule(bool isEnabled = true)
        {
            this.isEnabled = isEnabled;
        }

        public string ModuleId => DefaultModuleId;
        public bool IsEnabled => isEnabled;

        public void Initialize(IModExtensionsHost host)
        {
            this.host = host ?? throw new ArgumentNullException(nameof(host));
            if (!isEnabled)
            {
                return;
            }

            var store = new GuidedOrdnanceConfigStore(host.PluginDirectory, ModuleId);
            config = store.LoadOrCreate(host);

            adapter = new UnturnedGuidedOrdnanceAdapter(config, playerGuidanceOverrides, playerFlareOverrides);
            coordinator = new GuidedOrdnanceCoordinator(config, adapter, host, ModuleId);

            SubscribeEvents();
            ActiveInstance = this;
            GuidedOrdnanceBotBridge.Attach(coordinator, adapter.BuildHandheldWeaponProbeSnapshot);
        }

        public void Shutdown()
        {
            GuidedOrdnanceBotBridge.Detach(coordinator);
            if (ReferenceEquals(ActiveInstance, this))
            {
                ActiveInstance = null;
            }

            UnsubscribeEvents();
            try
            {
                coordinator?.Shutdown();
            }
            finally
            {
                coordinator = null;
                adapter = null;
                config = null;
                host = null;
                playerGuidanceOverrides.Clear();
                playerFlareOverrides.Clear();
            }
        }

        public void Dispose() => Shutdown();

        public void OnFixedTick(float deltaTime)
        {
            coordinator?.OnFixedTick(deltaTime);
        }

        /// <summary>Allows a player to customize their guidance or flare key at runtime via <c>/gzkey</c>.</summary>
        public bool TrySetPlayerKeyBinding(ulong playerId, string actionName, OrdnanceKeyBinding binding, out string reply)
        {
            if (binding == null || string.IsNullOrWhiteSpace(actionName))
            {
                reply = "Invalid key binding.";
                return false;
            }

            var norm = actionName.Trim().ToLowerInvariant();
            if (norm == "flare" || norm == "flares")
            {
                playerFlareOverrides[playerId] = binding.Clone();
                reply = $"Helicopter flares bound to {binding.ToDisplayName()}.";
                return true;
            }

            if (norm == "guidance" || norm == "lock" || norm == "sam" || norm == "atgm")
            {
                playerGuidanceOverrides[playerId] = binding.Clone();
                reply = $"SAM/ATGM guidance bound to {binding.ToDisplayName()}.";
                return true;
            }

            reply = "Unknown guided-ordnance action. Use 'flare' or 'guidance'.";
            return false;
        }

        /// <summary>Returns a summary of effective keybindings for <paramref name="playerId"/>.</summary>
        public string DescribeBindingsForPlayer(ulong playerId)
        {
            var g = playerGuidanceOverrides.TryGetValue(playerId, out var gOv) ? gOv : config?.GuidanceKey;
            var f = playerFlareOverrides.TryGetValue(playerId, out var fOv) ? fOv : config?.FlareKey;
            return $"Наведение(все ПВО/ПТУР/ПЗРК)=ПКМ(ADS) [резерв:{g?.ToDisplayName() ?? "SHIFT"}], ЛТЦ={f?.ToDisplayName() ?? "SPACE"}";
        }

        private void SubscribeEvents()
        {
            if (subscribed)
            {
                return;
            }

            UseableGun.onProjectileSpawned += OnProjectileSpawned;
            InteractableVehicle.OnHealthChanged_Global += OnVehicleHealthChanged;
            VehicleManager.OnPreDestroyVehicle += OnVehicleDestroyed;
            VehicleManager.OnVehicleExploded += OnVehicleDestroyed;
            Provider.onServerDisconnected += OnPlayerDisconnected;
            PlayerLife.onPlayerDied += OnPlayerDied;
            subscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!subscribed)
            {
                return;
            }

            UseableGun.onProjectileSpawned -= OnProjectileSpawned;
            InteractableVehicle.OnHealthChanged_Global -= OnVehicleHealthChanged;
            VehicleManager.OnPreDestroyVehicle -= OnVehicleDestroyed;
            VehicleManager.OnVehicleExploded -= OnVehicleDestroyed;
            Provider.onServerDisconnected -= OnPlayerDisconnected;
            PlayerLife.onPlayerDied -= OnPlayerDied;
            subscribed = false;
        }

        private void OnProjectileSpawned(UseableGun sender, GameObject projectile)
        {
            if (coordinator == null || adapter == null || sender == null || projectile == null || sender.player == null)
            {
                return;
            }

            if (!SyntheticPlayerGuard.TryResolvePlayerOrBot(sender.player, out var steamId))
            {
                return;
            }

            var snapshot = adapter.BuildShooterSnapshot(sender.player, steamId);
            var origin = UnturnedGuidedOrdnanceAdapter.ToVec3(projectile.transform.position);
            var forward = UnturnedGuidedOrdnanceAdapter.ToVec3(projectile.transform.up);

            if (coordinator.OnProjectileFired(snapshot, origin, forward, out _))
            {
                // P0-5: Suppress false ExplosionZombieAlert at launcher origin BEFORE destroying vanilla rocket!
                ExplosionZombieAlertModule.MarkProjectileSuppressed(projectile);

                // Server-authoritative missile took over; neutralize vanilla unsteered rocket immediately
                // (SetActive(false) blocks same-step Unity OnTriggerEnter before deferred Destroy runs!).
                var rocket = projectile.GetComponent<SDG.Unturned.Rocket>();
                if (rocket != null)
                {
                    rocket.enabled = false;
                }

                projectile.SetActive(false);
                UnityEngine.Object.Destroy(projectile);
            }
        }

        private void OnVehicleHealthChanged(InteractableVehicle vehicle)
        {
            if (vehicle != null && (vehicle.isDead || vehicle.isExploded || vehicle.health == 0))
            {
                coordinator?.OnVehicleDestroyed(vehicle.instanceID);
            }
        }

        private void OnVehicleDestroyed(InteractableVehicle vehicle)
        {
            if (vehicle != null)
            {
                coordinator?.OnVehicleDestroyed(vehicle.instanceID);
            }
        }

        private void OnPlayerDied(PlayerLife sender, EDeathCause cause, ELimb limb, CSteamID instigator)
        {
            if (sender?.player != null && SyntheticPlayerGuard.TryResolvePlayerOrBot(sender.player, out var steamId))
            {
                coordinator?.OnPlayerRemoved(steamId);
            }
        }

        private void OnPlayerDisconnected(CSteamID steamID)
        {
            var id = steamID.m_SteamID;
            if (id != 0UL)
            {
                coordinator?.OnPlayerRemoved(id);
                playerGuidanceOverrides.Remove(id);
                playerFlareOverrides.Remove(id);
            }
        }
    }
}
