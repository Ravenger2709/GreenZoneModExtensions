using System;
using System.Collections.Generic;
using GreenZone.ModExtensions.Contracts;
using GreenZone.ModExtensions.Core;
using SDG.Unturned;

namespace GreenZone.ModExtensions.Modules.RetractableTurretHatch
{
    /// <summary>
    /// Feature module enforcing retractable roof-turret hatch mechanics (such as the Armored SUV ID 47712
    /// roof M134 turret bound to <c>InteractableVehicle.sirensOn</c>) using strictly public U3-SDK APIs
    /// (zero Harmony, zero reflection).
    /// </summary>
    public sealed class RetractableTurretHatchModule : IModFeatureModule
    {
        /// <summary>Canonical module identifier.</summary>
        public const string DefaultModuleId = "retractable-turret-hatch";

        private readonly bool isEnabled;
        private readonly Dictionary<uint, VehicleSirenSubscription> sirenSubscriptions =
            new Dictionary<uint, VehicleSirenSubscription>();

        private IModExtensionsHost host;
        private RetractableTurretHatchConfig config;
        private RetractableTurretHatchCoordinator coordinator;
        private bool subscribed;
        private float subscriptionSyncTimerSeconds;

        /// <summary>Creates a new <see cref="RetractableTurretHatchModule"/> instance.</summary>
        public RetractableTurretHatchModule(bool isEnabled = true)
        {
            this.isEnabled = isEnabled;
        }

        /// <inheritdoc />
        public string ModuleId => DefaultModuleId;

        /// <inheritdoc />
        public bool IsEnabled => isEnabled;

        /// <inheritdoc />
        public void Initialize(IModExtensionsHost host)
        {
            this.host = host ?? throw new ArgumentNullException(nameof(host));

            var configStore = new RetractableTurretHatchConfigStore(host.PluginDirectory, ModuleId);
            config = configStore.LoadOrCreate(host);

            var adapter = new UnturnedRetractableHatchVehicleAdapter();
            coordinator = new RetractableTurretHatchCoordinator(config, adapter, host, ModuleId);

            SubscribeGlobalEvents();
            SyncVehicleSirenSubscriptions();
            coordinator.ReconcileLiveVehicles();
        }

        /// <inheritdoc />
        public void Shutdown()
        {
            UnsubscribeGlobalEvents();
            UnsubscribeAllVehicleSirens();

            try
            {
                coordinator?.Shutdown();
            }
            finally
            {
                coordinator = null;
                config = null;
                host = null;
                subscriptionSyncTimerSeconds = 0f;
            }
        }

        /// <inheritdoc />
        public void OnFixedTick(float deltaTime)
        {
            if (coordinator == null)
            {
                return;
            }

            if (deltaTime >= 0f && !float.IsNaN(deltaTime) && !float.IsInfinity(deltaTime))
            {
                var syncInterval = config != null && config.ReconcileIntervalSeconds > 0f
                    ? config.ReconcileIntervalSeconds
                    : RetractableTurretHatchConfig.DefaultReconcileIntervalSeconds;

                subscriptionSyncTimerSeconds += deltaTime;
                if (subscriptionSyncTimerSeconds >= syncInterval)
                {
                    subscriptionSyncTimerSeconds = 0f;
                    SyncVehicleSirenSubscriptions();
                }
            }

            coordinator.OnFixedTick(deltaTime);
        }

        private void SubscribeGlobalEvents()
        {
            if (subscribed)
            {
                return;
            }

            VehicleManager.onEnterVehicleRequested += OnEnterVehicleRequested;
            VehicleManager.onSwapSeatRequested += OnSwapSeatRequested;
            InteractableVehicle.OnPassengerAdded_Global += OnPassengerAdded;
            InteractableVehicle.OnPassengerChangedSeats_Global += OnPassengerChangedSeats;
            InteractableVehicle.OnPassengerRemoved_Global += OnPassengerRemoved;
            VehicleManager.OnPreDestroyVehicle += OnVehicleDestroyed;
            VehicleManager.OnVehicleExploded += OnVehicleExploded;
            subscribed = true;
        }

        private void UnsubscribeGlobalEvents()
        {
            if (!subscribed)
            {
                return;
            }

            VehicleManager.onEnterVehicleRequested -= OnEnterVehicleRequested;
            VehicleManager.onSwapSeatRequested -= OnSwapSeatRequested;
            InteractableVehicle.OnPassengerAdded_Global -= OnPassengerAdded;
            InteractableVehicle.OnPassengerChangedSeats_Global -= OnPassengerChangedSeats;
            InteractableVehicle.OnPassengerRemoved_Global -= OnPassengerRemoved;
            VehicleManager.OnPreDestroyVehicle -= OnVehicleDestroyed;
            VehicleManager.OnVehicleExploded -= OnVehicleExploded;
            subscribed = false;
        }

        private void OnEnterVehicleRequested(
            Player player,
            InteractableVehicle vehicle,
            ref bool shouldAllow)
        {
            if (!shouldAllow || coordinator == null || vehicle == null || player == null)
            {
                return;
            }

            if (!TryGetPlayerSteamId(player, out var playerId))
            {
                return;
            }

            EnsureVehicleSirenSubscription(vehicle);

            if (!vehicle.tryAddPlayer(out var predictedSeat, player))
            {
                return;
            }

            if (!coordinator.OnEnterVehicleRequested(playerId, vehicle.instanceID, predictedSeat))
            {
                shouldAllow = false;
            }
        }

        private void OnSwapSeatRequested(
            Player player,
            InteractableVehicle vehicle,
            ref bool shouldAllow,
            byte fromSeatIndex,
            ref byte toSeatIndex)
        {
            if (!shouldAllow || coordinator == null || vehicle == null || player == null)
            {
                return;
            }

            if (!TryGetPlayerSteamId(player, out var playerId))
            {
                return;
            }

            EnsureVehicleSirenSubscription(vehicle);

            if (!coordinator.OnSwapSeatRequested(playerId, vehicle.instanceID, fromSeatIndex, toSeatIndex))
            {
                shouldAllow = false;
            }
        }

        private void OnPassengerAdded(InteractableVehicle vehicle, int seatIndex)
        {
            if (coordinator == null || vehicle == null || vehicle.passengers == null ||
                seatIndex < 0 || seatIndex >= vehicle.passengers.Length || seatIndex > byte.MaxValue)
            {
                return;
            }

            var passenger = vehicle.passengers[seatIndex];
            if (!TryGetPlayerSteamId(passenger?.player?.player, out var playerId))
            {
                return;
            }

            EnsureVehicleSirenSubscription(vehicle);
            coordinator.OnPassengerAdded(vehicle.instanceID, (byte)seatIndex, playerId);
        }

        private void OnPassengerChangedSeats(InteractableVehicle vehicle, int fromSeatIndex, int toSeatIndex)
        {
            if (coordinator == null || vehicle == null || vehicle.passengers == null ||
                fromSeatIndex < 0 || fromSeatIndex > byte.MaxValue ||
                toSeatIndex < 0 || toSeatIndex >= vehicle.passengers.Length || toSeatIndex > byte.MaxValue)
            {
                return;
            }

            var passenger = vehicle.passengers[toSeatIndex];
            if (!TryGetPlayerSteamId(passenger?.player?.player, out var playerId))
            {
                return;
            }

            EnsureVehicleSirenSubscription(vehicle);
            coordinator.OnPassengerChangedSeats(
                vehicle.instanceID,
                (byte)fromSeatIndex,
                (byte)toSeatIndex,
                playerId);
        }

        private void OnPassengerRemoved(InteractableVehicle vehicle, int seatIndex, Player player)
        {
            if (coordinator == null || vehicle == null)
            {
                return;
            }

            if (player != null && SyntheticPlayerGuard.ShouldExclude(player))
            {
                return;
            }

            coordinator.OnPassengerRemoved(vehicle.instanceID);
            if (!HasAnyRealOccupant(vehicle))
            {
                RemoveVehicleSirenSubscription(vehicle.instanceID);
            }
        }

        private void OnVehicleDestroyed(InteractableVehicle vehicle)
        {
            if (vehicle == null)
            {
                return;
            }

            RemoveVehicleSirenSubscription(vehicle.instanceID);
            coordinator?.OnVehicleDestroyed(vehicle.instanceID);
        }

        private void OnVehicleExploded(InteractableVehicle vehicle)
        {
            if (vehicle == null)
            {
                return;
            }

            RemoveVehicleSirenSubscription(vehicle.instanceID);
            coordinator?.OnVehicleDestroyed(vehicle.instanceID);
        }

        private void OnVehicleSirensUpdated(uint vehicleInstanceId)
        {
            try
            {
                coordinator?.OnVehicleSirensUpdated(vehicleInstanceId);
            }
            catch (Exception ex)
            {
                host?.LogError(
                    ModuleId,
                    $"Unhandled exception handling siren/hatch update for vehicle {vehicleInstanceId}.",
                    ex);
            }
        }

        private void SyncVehicleSirenSubscriptions()
        {
            if (!Provider.isServer || !Level.isLoaded || config == null)
            {
                return;
            }

            var vehicles = VehicleManager.vehicles;
            var liveOccupiedMatchingIds = new HashSet<uint>();

            if (vehicles != null)
            {
                for (var i = 0; i < vehicles.Count; i++)
                {
                    var vehicle = vehicles[i];
                    if (vehicle == null || vehicle.asset == null || vehicle.isExploded ||
                        vehicle.IsPendingDestroy || vehicle.instanceID == 0 || !HasAnyRealOccupant(vehicle))
                    {
                        continue;
                    }

                    if (config.FindMatchingRule(vehicle.asset.GUID, vehicle.asset.id) == null)
                    {
                        continue;
                    }

                    liveOccupiedMatchingIds.Add(vehicle.instanceID);
                    EnsureVehicleSirenSubscription(vehicle);
                }
            }

            if (sirenSubscriptions.Count > 0)
            {
                var staleIds = new List<uint>();
                foreach (var kvp in sirenSubscriptions)
                {
                    if (!liveOccupiedMatchingIds.Contains(kvp.Key) ||
                        kvp.Value.Vehicle == null ||
                        kvp.Value.Vehicle.isExploded ||
                        kvp.Value.Vehicle.IsPendingDestroy)
                    {
                        staleIds.Add(kvp.Key);
                    }
                }

                for (var i = 0; i < staleIds.Count; i++)
                {
                    RemoveVehicleSirenSubscription(staleIds[i]);
                }
            }
        }

        private void EnsureVehicleSirenSubscription(InteractableVehicle vehicle)
        {
            if (config == null || vehicle == null || vehicle.asset == null ||
                vehicle.isExploded || vehicle.IsPendingDestroy || vehicle.instanceID == 0)
            {
                return;
            }

            if (config.FindMatchingRule(vehicle.asset.GUID, vehicle.asset.id) == null)
            {
                return;
            }

            if (sirenSubscriptions.TryGetValue(vehicle.instanceID, out var existing))
            {
                if (ReferenceEquals(existing.Vehicle, vehicle))
                {
                    return;
                }

                RemoveVehicleSirenSubscription(vehicle.instanceID);
            }

            var instanceId = vehicle.instanceID;
            VehicleSirensUpdated handler = () => OnVehicleSirensUpdated(instanceId);
            vehicle.onSirensUpdated += handler;
            sirenSubscriptions[instanceId] = new VehicleSirenSubscription(vehicle, handler);
        }

        private void RemoveVehicleSirenSubscription(uint vehicleInstanceId)
        {
            if (vehicleInstanceId == 0 || !sirenSubscriptions.TryGetValue(vehicleInstanceId, out var sub))
            {
                return;
            }

            sirenSubscriptions.Remove(vehicleInstanceId);
            if (sub.Vehicle != null)
            {
                sub.Vehicle.onSirensUpdated -= sub.Handler;
            }
        }

        private void UnsubscribeAllVehicleSirens()
        {
            if (sirenSubscriptions.Count == 0)
            {
                return;
            }

            foreach (var sub in sirenSubscriptions.Values)
            {
                if (sub.Vehicle != null)
                {
                    sub.Vehicle.onSirensUpdated -= sub.Handler;
                }
            }

            sirenSubscriptions.Clear();
        }

        private static bool HasAnyRealOccupant(InteractableVehicle vehicle)
        {
            if (vehicle == null || vehicle.passengers == null)
            {
                return false;
            }

            for (var i = 0; i < vehicle.passengers.Length; i++)
            {
                var passenger = vehicle.passengers[i];
                if (passenger?.player != null &&
                    SyntheticPlayerGuard.TryResolveRealPlayer(passenger.player, out _, out _))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryGetPlayerSteamId(Player player, out ulong steamId)
        {
            return SyntheticPlayerGuard.TryResolveRealPlayer(player, out steamId);
        }

        private sealed class VehicleSirenSubscription
        {
            public VehicleSirenSubscription(InteractableVehicle vehicle, VehicleSirensUpdated handler)
            {
                Vehicle = vehicle;
                Handler = handler;
            }

            public InteractableVehicle Vehicle { get; }

            public VehicleSirensUpdated Handler { get; }
        }
    }
}
