using System;
using GreenZone.ModExtensions.Contracts;
using GreenZone.ModExtensions.Core;
using GreenZone.VehicleState.Contracts;
using SDG.NetTransport;
using SDG.Unturned;
using Steamworks;
using UnityEngine;

namespace GreenZone.ModExtensions.Modules.VehicleMultiWeapon
{
    /// <summary>
    /// Feature module enabling declarative multi-weapon turret switching on firemode key (<c>V</c>)
    /// for vehicles such as BRDM-2, Vodnik BPPU, and Mi-24P Hind-F without Harmony or reflection.
    /// </summary>
    public sealed class VehicleMultiWeaponModule : IModFeatureModule, IVehicleStateExtension
    {
        /// <summary>Canonical module identifier.</summary>
        public const string DefaultModuleId = "vehicle-multi-weapon";

        /// <summary>Canonical cross-plugin vehicle state extension identifier.</summary>
        public const string VehicleStateExtensionId = "gzme.vehicle-multi-weapon";

        /// <summary>Canonical 902V Tucha 81mm smoke launcher turret item ID (APC/IFV).</summary>
        public const ushort TuchaSmokeLauncherItemId = 24301;

        /// <summary>Canonical 902B Tucha 81mm V-switchable smoke launcher turret item ID (T-72/T-90 tanks).</summary>
        public const ushort TankTuchaSmokeLauncherItemId = 49432;

        private static readonly ClientInstanceMethod<Vector3, Vector3, ushort, ushort> SendPlayProjectRpc =
            ClientInstanceMethod<Vector3, Vector3, ushort, ushort>.Get(typeof(UseableGun), "ReceivePlayProject");

        // 5 extra mortar tubes flanking the original center grenade -> full 6-tube 902V "Tucha" wide low crescent salvo!
        // (yawDeg, pitchBoostDeg, lateralOffsetMeters)
        private static readonly (float yawDeg, float pitchUpDeg, float sideOffsetM)[] TuchaExtraTubes =
        {
            (-38f, 4.0f, -1.10f),
            (-23f, 5.5f, -0.80f),
            (-9f,  6.5f, -0.45f),
            (13f,  6.0f,  0.65f),
            (32f,  4.5f,  1.05f),
        };

        private readonly bool isEnabled;
        private IModExtensionsHost host;
        private VehicleMultiWeaponCoordinator coordinator;
        private bool subscribed;
        private bool registeredVehicleStateExtension;
        private bool isSpawningTuchaSalvo;
        private float rotorFlipCheckTimer;
        private static readonly Collider[] RotorOverlapBuffer = new Collider[16];

        /// <summary>Creates a new <see cref="VehicleMultiWeaponModule"/> instance.</summary>
        public VehicleMultiWeaponModule(bool isEnabled = true)
        {
            this.isEnabled = isEnabled;
        }

        /// <inheritdoc />
        public string ModuleId => DefaultModuleId;

        /// <inheritdoc />
        public string ExtensionId => VehicleStateExtensionId;

        /// <inheritdoc />
        public bool IsEnabled => isEnabled;

        /// <inheritdoc />
        public void Initialize(IModExtensionsHost host)
        {
            this.host = host ?? throw new ArgumentNullException(nameof(host));

            var configStore = new VehicleMultiWeaponConfigStore(host.PluginDirectory, ModuleId);
            var config = configStore.LoadOrCreate(host);

            var repository = new VehicleWeaponStateRepository(host.PluginDirectory, ModuleId);
            repository.Load(host);

            var adapter = new UnturnedTurretEquipmentAdapter();
            coordinator = new VehicleMultiWeaponCoordinator(config, repository, adapter, host, ModuleId);

            SubscribeEvents();
            coordinator.ReconcileSeatedPassengers();

            registeredVehicleStateExtension = GreenZoneVehicleStateExtensionRegistry.TryRegister(this);
            if (!registeredVehicleStateExtension)
            {
                host.LogWarning(
                    ModuleId,
                    $"Vehicle state extension '{ExtensionId}' was already registered; skipped duplicate registration.");
            }
        }

        /// <inheritdoc />
        public void Shutdown()
        {
            if (registeredVehicleStateExtension)
            {
                GreenZoneVehicleStateExtensionRegistry.Unregister(this);
                registeredVehicleStateExtension = false;
            }

            UnsubscribeEvents();

            try
            {
                coordinator?.Shutdown();
            }
            finally
            {
                coordinator = null;
                host = null;
            }
        }

        /// <inheritdoc />
        public byte[] CaptureVehicleState(uint vehicleInstanceId, ushort vehicleId, Guid vehicleGuid)
        {
            var activeCoordinator = coordinator;
            return activeCoordinator?.ExportVehicleStateJson(vehicleInstanceId, vehicleId, vehicleGuid);
        }

        /// <inheritdoc />
        public void RestoreVehicleState(uint newVehicleInstanceId, ushort vehicleId, Guid vehicleGuid, byte[] payload)
        {
            var activeCoordinator = coordinator;
            activeCoordinator?.ImportVehicleStateJson(newVehicleInstanceId, vehicleId, vehicleGuid, payload);
        }

        /// <inheritdoc />
        public void OnFixedTick(float deltaTime)
        {
            coordinator?.OnFixedTick(deltaTime);

            rotorFlipCheckTimer += deltaTime;
            if (rotorFlipCheckTimer >= 0.25f)
            {
                rotorFlipCheckTimer = 0f;
                CheckFlippedHelicopterRotorStrikes();
            }
        }

        private void SubscribeEvents()
        {
            if (subscribed)
            {
                return;
            }

            InteractableVehicle.OnPassengerAdded_Global += OnPassengerAdded;
            InteractableVehicle.OnPassengerChangedSeats_Global += OnPassengerChangedSeats;
            InteractableVehicle.OnPassengerRemoved_Global += OnPassengerRemoved;
            VehicleManager.onExitVehicleRequested += OnExitVehicleRequested;
            VehicleManager.onSwapSeatRequested += OnSwapSeatRequested;
            VehicleManager.OnPreDestroyVehicle += OnVehicleDestroyed;
            VehicleManager.OnVehicleExploded += OnVehicleExploded;
            PlayerLife.OnPreDeath += OnPreDeath;
            PlayerLife.onPlayerDied += OnPlayerDied;
            Provider.onServerDisconnected += OnServerDisconnected;
            UseableGun.onProjectileSpawned += OnProjectileSpawned;
            subscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!subscribed)
            {
                return;
            }

            InteractableVehicle.OnPassengerAdded_Global -= OnPassengerAdded;
            InteractableVehicle.OnPassengerChangedSeats_Global -= OnPassengerChangedSeats;
            InteractableVehicle.OnPassengerRemoved_Global -= OnPassengerRemoved;
            VehicleManager.onExitVehicleRequested -= OnExitVehicleRequested;
            VehicleManager.onSwapSeatRequested -= OnSwapSeatRequested;
            VehicleManager.OnPreDestroyVehicle -= OnVehicleDestroyed;
            VehicleManager.OnVehicleExploded -= OnVehicleExploded;
            PlayerLife.OnPreDeath -= OnPreDeath;
            PlayerLife.onPlayerDied -= OnPlayerDied;
            Provider.onServerDisconnected -= OnServerDisconnected;
            UseableGun.onProjectileSpawned -= OnProjectileSpawned;
            subscribed = false;
        }

        private void OnPassengerAdded(InteractableVehicle vehicle, int seatIndex)
        {
            if (coordinator == null || vehicle == null || vehicle.asset == null ||
                vehicle.passengers == null || seatIndex < 0 || seatIndex >= vehicle.passengers.Length)
            {
                return;
            }

            var passenger = vehicle.passengers[seatIndex];
            if (!TryGetPlayerSteamId(passenger?.player?.player, out var playerId))
            {
                return;
            }

            coordinator.OnPassengerEntered(
                playerId,
                vehicle.instanceID,
                vehicle.asset.id,
                vehicle.asset.GUID,
                (byte)seatIndex);
        }

        private void OnPassengerChangedSeats(InteractableVehicle vehicle, int fromSeatIndex, int toSeatIndex)
        {
            if (coordinator == null || vehicle == null || vehicle.asset == null ||
                vehicle.passengers == null || fromSeatIndex < 0 || fromSeatIndex > byte.MaxValue ||
                toSeatIndex < 0 || toSeatIndex >= vehicle.passengers.Length)
            {
                return;
            }

            var toPassenger = vehicle.passengers[toSeatIndex];
            if (!TryGetPlayerSteamId(toPassenger?.player?.player, out var playerId))
            {
                return;
            }

            coordinator.OnPassengerChangedSeats(
                playerId,
                vehicle.instanceID,
                vehicle.asset.id,
                vehicle.asset.GUID,
                (byte)fromSeatIndex,
                (byte)toSeatIndex);
        }

        private void OnPassengerRemoved(InteractableVehicle vehicle, int seatIndex, Player player)
        {
            if (coordinator == null || vehicle == null || seatIndex < 0 || seatIndex > byte.MaxValue)
            {
                return;
            }

            if (player != null && SyntheticPlayerGuard.ShouldExclude(player))
            {
                return;
            }

            var playerId = TryGetPlayerSteamId(player, out var resolvedId) ? resolvedId : 0UL;
            coordinator.OnPassengerRemoved(playerId, vehicle.instanceID, (byte)seatIndex);
        }

        private void OnExitVehicleRequested(
            Player player,
            InteractableVehicle vehicle,
            ref bool shouldAllow,
            ref Vector3 pendingLocation,
            ref float pendingYaw)
        {
            if (!shouldAllow || coordinator == null || !TryGetPlayerSteamId(player, out var playerId))
            {
                return;
            }

            coordinator.OnBeforePassengerLeaveOrSwap(playerId);
        }

        private void OnSwapSeatRequested(
            Player player,
            InteractableVehicle vehicle,
            ref bool shouldAllow,
            byte fromSeatIndex,
            ref byte toSeatIndex)
        {
            if (!shouldAllow || coordinator == null || !TryGetPlayerSteamId(player, out var playerId))
            {
                return;
            }

            coordinator.OnBeforePassengerLeaveOrSwap(playerId);
        }

        private void OnVehicleDestroyed(InteractableVehicle vehicle)
        {
            if (coordinator != null && vehicle != null)
            {
                coordinator.OnVehicleDestroyed(vehicle.instanceID);
            }
        }

        private void OnVehicleExploded(InteractableVehicle vehicle)
        {
            if (coordinator != null && vehicle != null)
            {
                coordinator.OnVehicleDestroyed(vehicle.instanceID);
            }
        }

        private void OnPreDeath(PlayerLife life)
        {
            if (coordinator != null && TryGetPlayerSteamId(life?.player, out var playerId))
            {
                coordinator.OnBeforePassengerLeaveOrSwap(playerId);
            }
        }

        private void OnPlayerDied(PlayerLife sender, EDeathCause cause, ELimb limb, CSteamID instigator)
        {
            if (coordinator != null && TryGetPlayerSteamId(sender?.player, out var playerId))
            {
                coordinator.OnPlayerDied(playerId);
            }
        }

        private void OnServerDisconnected(CSteamID steamID)
        {
            if (coordinator != null && !SyntheticPlayerGuard.ShouldExclude(steamID))
            {
                coordinator.OnPlayerDisconnected(steamID.m_SteamID);
            }
        }

        private void OnProjectileSpawned(UseableGun sender, GameObject projectile)
        {
            // Unturned sets Rocket.ignoreTransform = player.transform (NOT vehicle.transform), so pitched/diving
            // helicopters can self-detonate their own rockets against protruding nose/cabin colliders.
            if (sender == null || projectile == null || sender.player == null || sender.player.movement == null ||
                SyntheticPlayerGuard.ShouldExclude(sender.player))
            {
                return;
            }

            var vehicle = sender.player.movement.getVehicle();
            if (vehicle == null)
            {
                return;
            }

            var rocket = projectile.GetComponent<SDG.Unturned.Rocket>();
            if (rocket != null)
            {
                rocket.ignoreTransform = vehicle.transform;
            }

            // Inherit positive forward vehicle speed so diving/pitching helicopters never overtake a fresh v=0 rocket.
            var projRb = projectile.GetComponent<Rigidbody>();
            var vehRb = vehicle.GetComponent<Rigidbody>();
            if (projRb != null && vehRb != null)
            {
                Vector3 fwd = projectile.transform.up; // UseableGun rotates Projectile Euler(90,0,0) -> +Y is flight forward.
                float fwdSpeed = Mathf.Max(0f, Vector3.Dot(vehRb.velocity, fwd));
                if (fwdSpeed > 0.01f)
                {
                    projRb.velocity += fwd * fwdSpeed;
                }
            }

            var projCols = projectile.GetComponentsInChildren<Collider>(true);
            var vehCols = vehicle.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < projCols.Length; i++)
            {
                var pc = projCols[i];
                if (pc == null) continue;
                for (int j = 0; j < vehCols.Length; j++)
                {
                    var vc = vehCols[j];
                    if (vc != null)
                    {
                        Physics.IgnoreCollision(pc, vc, true);
                    }
                }
            }

            // 902V "Tucha" 6-tube smoke mortar salvo: launch 5 extra fanned physical 3D6 grenades alongside
            // the primary shot so all 6 tubes fire simultaneously and every grenade spawns its own smoke cloud!
            if (!isSpawningTuchaSalvo && sender.equippedGunAsset != null && VehicleMultiWeaponConfig.IsTuchaSmokeLauncher(sender.equippedGunAsset.id))
            {
                SpawnTuchaExtraSalvoGrenades(sender, vehicle, projectile);
            }
        }

        private void SpawnTuchaExtraSalvoGrenades(UseableGun sender, InteractableVehicle vehicle, GameObject primaryProjectile)
        {
            isSpawningTuchaSalvo = true;
            try
            {
                Vector3 baseOrigin = primaryProjectile.transform.position;
                Vector3 baseFwd = primaryProjectile.transform.up;
                if (baseFwd.sqrMagnitude < 1e-4f)
                {
                    baseFwd = vehicle.transform.forward;
                }
                baseFwd.Normalize();

                Vector3 right = Vector3.Cross(Vector3.up, baseFwd);
                if (right.sqrMagnitude < 1e-4f)
                {
                    right = vehicle.transform.right;
                }
                right.Normalize();

                byte[] eqState = sender.player.equipment.state;
                ushort barrelId = (eqState != null && eqState.Length >= 8) ? BitConverter.ToUInt16(eqState, 6) : (ushort)0;
                ushort magId = (eqState != null && eqState.Length >= 10) ? BitConverter.ToUInt16(eqState, 8) : (ushort)24201;
                if (magId == 0)
                {
                    magId = 24201;
                }

                for (int i = 0; i < TuchaExtraTubes.Length; i++)
                {
                    var tube = TuchaExtraTubes[i];
                    Vector3 dir = (Quaternion.AngleAxis(tube.yawDeg, Vector3.up)
                        * Quaternion.AngleAxis(-tube.pitchUpDeg, right)
                        * baseFwd).normalized;
                    Vector3 origin = baseOrigin + right * tube.sideOffsetM + Vector3.up * 0.16f;

                    sender.ReceivePlayProject(origin, dir, barrelId, magId);
                    SendPlayProjectRpc?.Invoke(
                        sender.GetNetId(),
                        ENetReliability.Reliable,
                        Provider.GatherRemoteClientConnections(),
                        origin,
                        dir,
                        barrelId,
                        magId);
                }
            }
            catch (Exception ex)
            {
                host?.LogWarning(ModuleId, $"Failed spawning extra 902V Tucha smoke salvo grenades: {ex.Message}");
            }
            finally
            {
                isSpawningTuchaSalvo = false;
            }
        }

        private static void CheckFlippedHelicopterRotorStrikes()
        {
            var vehicles = VehicleManager.vehicles;
            if (vehicles == null || vehicles.Count == 0)
            {
                return;
            }

            const int SolidWorldMask = RayMasks.GROUND | RayMasks.LARGE | RayMasks.MEDIUM |
                                       RayMasks.RESOURCE | RayMasks.BARRICADE | RayMasks.STRUCTURE;

            for (int i = 0; i < vehicles.Count; i++)
            {
                var veh = vehicles[i];
                if (veh == null || veh.isDead || !veh.isDriven || veh.asset == null ||
                    veh.asset.engine != EEngine.HELICOPTER || !veh.asset.isVulnerableToBumper)
                {
                    continue;
                }

                // Only trigger when helicopter is rolled/pitched past ~62 deg onto its side or inverted onto rotors
                if (Vector3.Dot(veh.transform.up, Vector3.up) > 0.47f)
                {
                    continue;
                }

                Vector3 boxCenter;
                Vector3 halfExtents;
                Quaternion boxRot = veh.transform.rotation;
                var bumperTf = veh.transform.Find("Bumper");
                var bumpCol = bumperTf != null ? bumperTf.GetComponent<BoxCollider>() : null;
                if (bumpCol != null)
                {
                    boxCenter = bumperTf.TransformPoint(bumpCol.center);
                    halfExtents = Vector3.Scale(bumpCol.size * 0.5f, bumperTf.lossyScale);
                    boxRot = bumperTf.rotation;
                }
                else
                {
                    boxCenter = veh.transform.TransformPoint(new Vector3(0f, 4.5f, 0f));
                    halfExtents = new Vector3(5.5f, 0.5f, 5.5f);
                }

                int hits = Physics.OverlapBoxNonAlloc(
                    boxCenter, halfExtents, RotorOverlapBuffer, boxRot, SolidWorldMask, QueryTriggerInteraction.Ignore);
                bool struckWorld = false;
                for (int h = 0; h < hits; h++)
                {
                    var col = RotorOverlapBuffer[h];
                    RotorOverlapBuffer[h] = null;
                    if (col == null || col.transform.IsChildOf(veh.transform) || col.CompareTag("Border"))
                    {
                        continue;
                    }
                    struckWorld = true;
                }

                if (struckWorld)
                {
                    VehicleManager.damage(veh, 20000f, 1f, canRepair: false);
                }
            }
        }

        private static bool TryGetPlayerSteamId(Player player, out ulong steamId)
        {
            return SyntheticPlayerGuard.TryResolveRealPlayer(player, out steamId);
        }
    }
}
