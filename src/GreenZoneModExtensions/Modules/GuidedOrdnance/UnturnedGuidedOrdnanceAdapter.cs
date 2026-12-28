using System;
using System.Collections.Generic;
using GreenZone.ModExtensions.Core;
using GreenZone.ModExtensions.Modules.ExplosionZombieAlert;
using Rocket.Unturned.Chat;
using SDG.Unturned;
using Steamworks;
using UnityEngine;

namespace GreenZone.ModExtensions.Modules.GuidedOrdnance
{
    /// <summary>
    /// Thin public U3-SDK adapter bridging <see cref="GuidedOrdnanceCoordinator"/> with Unturned runtime APIs
    /// (zero Harmony, zero reflection).
    /// </summary>
    public sealed class UnturnedGuidedOrdnanceAdapter : IGuidedOrdnanceWorldAdapter
    {
        private const int WorldLosMask =
            RayMasks.GROUND | RayMasks.GROUND2 | RayMasks.LARGE | RayMasks.MEDIUM |
            RayMasks.SMALL | RayMasks.RESOURCE | RayMasks.BARRICADE | RayMasks.STRUCTURE |
            RayMasks.ENVIRONMENT;

        private const int MissileHitMask = WorldLosMask | RayMasks.VEHICLE | RayMasks.PLAYER | RayMasks.ENEMY;

        private const int LaserRangefinderMask = WorldLosMask | RayMasks.VEHICLE | RayMasks.ENEMY;

        private readonly GuidedOrdnanceConfig config;
        private readonly Dictionary<ulong, OrdnanceKeyBinding> playerGuidanceOverrides;
        private readonly Dictionary<ulong, OrdnanceKeyBinding> playerFlareOverrides;
        private readonly CombatHud53095Manager hudManager;
        private readonly Dictionary<ushort, EffectAsset> effectCache = new Dictionary<ushort, EffectAsset>();
        private readonly Dictionary<ushort, bool> vehicleSmokeAssetCache = new Dictionary<ushort, bool>();
        private readonly List<OrdnanceShooterSnapshot> shootersScratch = new List<OrdnanceShooterSnapshot>(32);
        private readonly List<TrackedVehicleSnapshot> vehiclesScratch = new List<TrackedVehicleSnapshot>(64);
        private readonly List<ulong> crewIdScratch = new List<ulong>(8);
        private readonly RaycastHit[] raycastBuffer = new RaycastHit[32];
        private readonly RaycastHit[] sphereCastBuffer = new RaycastHit[32];
        private readonly System.Random rng = new System.Random();

        public UnturnedGuidedOrdnanceAdapter(
            GuidedOrdnanceConfig config,
            Dictionary<ulong, OrdnanceKeyBinding> playerGuidanceOverrides,
            Dictionary<ulong, OrdnanceKeyBinding> playerFlareOverrides,
            CombatHud53095Manager hudManager = null)
        {
            this.config = config ?? throw new ArgumentNullException(nameof(config));
            this.playerGuidanceOverrides = playerGuidanceOverrides ?? new Dictionary<ulong, OrdnanceKeyBinding>();
            this.playerFlareOverrides = playerFlareOverrides ?? new Dictionary<ulong, OrdnanceKeyBinding>();
            this.hudManager = hudManager ?? UnturnedCombatHud53095Transport.Shared;
        }

        public bool IsWorldLoaded => Provider.isServer && Level.isLoaded;

        public IReadOnlyList<OrdnanceShooterSnapshot> GetActiveShooters()
        {
            var clients = Provider.clients;
            if (clients == null || clients.Count == 0)
            {
                return Array.Empty<OrdnanceShooterSnapshot>();
            }

            shootersScratch.Clear();
            for (var i = 0; i < clients.Count; i++)
            {
                var sp = clients[i];
                if (!SyntheticPlayerGuard.TryResolvePlayerOrBot(sp, out var steamId, out var player))
                {
                    continue;
                }

                var isSynthetic = sp.transportConnection == null || SyntheticPlayerGuard.ShouldExclude(sp);
                if (isSynthetic &&
                    player.movement?.getVehicle() == null &&
                    (player.equipment?.asset is not ItemGunAsset botGun ||
                     (botGun.projectile == null && botGun.action != EAction.Rocket)))
                {
                    continue;
                }

                shootersScratch.Add(BuildShooterSnapshot(player, steamId, isSynthetic));
            }

            return shootersScratch;
        }

        public OrdnanceShooterSnapshot BuildShooterSnapshot(Player player, ulong steamId)
        {
            var isSynthetic = SyntheticPlayerGuard.ShouldExclude(player) ||
                              player?.channel?.owner?.transportConnection == null;
            return BuildShooterSnapshot(player, steamId, isSynthetic);
        }

        public OrdnanceShooterSnapshot BuildShooterSnapshot(Player player, ulong steamId, bool isSynthetic)
        {
            var veh = player.movement?.getVehicle();
            byte seatIndex = 0;
            var hasResolvedSeat = false;
            var isDriver = false;
            if (veh != null && TryFindSeatIndex(veh, player, out var seat))
            {
                seatIndex = seat;
                hasResolvedSeat = true;
                isDriver = seat == 0;
            }

            var equippedAsset = player.equipment?.asset;
            var gunAsset = equippedAsset as ItemGunAsset;
            ItemMagazineAsset magAsset = null;
            var state = player.equipment?.state;
            if (gunAsset != null && gunAsset.projectile != null && state != null && state.Length >= 10)
            {
                var magId = BitConverter.ToUInt16(state, 8);
                if (magId != 0)
                {
                    magAsset = Assets.find(EAssetType.ITEM, magId) as ItemMagazineAsset;
                }
            }

            var aim = player.look?.aim;
            // A2: Only read vehicle turretAim when the player's seat index was actually resolved!
            // Unresolved passengers must NEVER borrow passengers[0].turretAim.
            Transform effectiveAim = aim;
            if (veh != null && hasResolvedSeat && veh.passengers != null && seatIndex < veh.passengers.Length &&
                veh.passengers[seatIndex]?.turretAim != null)
            {
                effectiveAim = veh.passengers[seatIndex].turretAim;
            }

            var aimOrigin = effectiveAim != null ? ToVec3(effectiveAim.position) : ToVec3(player.transform.position + Vector3.up * 1.6f);
            var aimFwd = effectiveAim != null ? ToVec3(effectiveAim.forward) : ToVec3(player.transform.forward);
            var aimUp = effectiveAim != null ? ToVec3(effectiveAim.up) : Vec3.Up;
            var aimRight = effectiveAim != null ? ToVec3(effectiveAim.right) : ToVec3(player.transform.right);

            var guidanceBinding = playerGuidanceOverrides.TryGetValue(steamId, out var gOv) ? gOv : config.GuidanceKey;
            var flareBinding = playerFlareOverrides.TryGetValue(steamId, out var fOv) ? fOv : config.FlareKey;
            var vehRb = veh != null ? veh.GetComponent<Rigidbody>() : null;

            return new OrdnanceShooterSnapshot
            {
                PlayerId = steamId,
                IsAlive = player.life != null && !player.life.isDead,
                IsSyntheticPlayer = isSynthetic,
                EquippedWeaponId = equippedAsset != null ? equippedAsset.id : (ushort)0,
                EquippedWeaponGuid = equippedAsset != null ? equippedAsset.GUID : Guid.Empty,
                EquippedWeaponAssetName = equippedAsset?.name ?? string.Empty,
                EquippedWeaponDisplayName = equippedAsset?.itemName ?? string.Empty,
                EquippedMagazineId = magAsset != null ? magAsset.id : (ushort)0,
                EquippedMagazineAssetName = magAsset?.name ?? string.Empty,
                EquippedMagazineDisplayName = magAsset?.itemName ?? string.Empty,
                EquippedWeaponIsProjectile = gunAsset != null && gunAsset.projectile != null,
                EquippedWeaponIsTurret = player.equipment != null && player.equipment.isTurret,
                EquippedWeaponVehicleDamage = gunAsset != null ? gunAsset.vehicleDamage : 0f,
                EquippedWeaponPlayerDamage = gunAsset != null ? gunAsset.playerDamageMultiplier.damage : 0f,
                EquippedWeaponZombieDamage = gunAsset != null ? gunAsset.zombieDamageMultiplier.damage : 0f,
                EquippedWeaponBarricadeDamage = gunAsset != null ? gunAsset.barricadeDamage : 0f,
                EquippedWeaponRange = gunAsset != null ? gunAsset.range : 0f,
                EquippedWeaponExplosionEffectId = magAsset != null && magAsset.explosion != 0 ? magAsset.explosion : (ushort)0,
                VehicleInstanceId = veh != null ? veh.instanceID : 0U,
                VehicleAssetId = veh?.asset != null ? veh.asset.id : (ushort)0,
                VehicleAssetGuid = veh?.asset != null ? veh.asset.GUID : Guid.Empty,
                VehicleAssetName = veh?.asset?.name ?? string.Empty,
                VehicleDisplayName = veh?.asset?.vehicleName ?? string.Empty,
                VehicleEngine = veh?.asset != null ? MapEngine(veh.asset.engine) : (VehicleEngineKind?)null,
                SeatIndex = seatIndex,
                HasResolvedSeat = hasResolvedSeat,
                IsDriver = isDriver,
                AimOrigin = aimOrigin,
                AimForward = aimFwd,
                AimUp = aimUp,
                AimRight = aimRight,
                VehiclePosition = veh != null ? ToVec3(veh.transform.position) : aimOrigin,
                VehicleForward = veh != null ? ToVec3(veh.transform.forward) : aimFwd,
                VehicleRight = veh != null ? ToVec3(veh.transform.right) : aimRight,
                VehicleUp = veh != null ? ToVec3(veh.transform.up) : aimUp,
                VehicleVelocity = vehRb != null ? ToVec3(vehRb.velocity) : Vec3.Zero,
                GuidanceKeyDown = IsBindingPressed(player.input, guidanceBinding),
                FlareKeyDown = IsBindingPressed(player.input, flareBinding),
                EffectiveFlareKeyLabel = (flareBinding ?? config.FlareKey)?.ToDisplayName() ?? "SPACE",
                IsAimingDownSights = player.equipment?.useable is UseableGun equippedGun && equippedGun.isAiming
            };
        }

        public IReadOnlyList<TrackedVehicleSnapshot> GetTrackedVehicles()
        {
            var vehicles = VehicleManager.vehicles;
            if (vehicles == null || vehicles.Count == 0)
            {
                return Array.Empty<TrackedVehicleSnapshot>();
            }

            vehiclesScratch.Clear();
            for (var i = 0; i < vehicles.Count; i++)
            {
                var v = vehicles[i];
                if (v == null || v.asset == null || v.IsPendingDestroy || v.instanceID == 0 ||
                    v.isDead || v.isExploded || v.health == 0 || !v.gameObject.activeInHierarchy)
                {
                    continue;
                }

                var isAircraft = v.asset.engine == EEngine.HELICOPTER ||
                                 v.asset.engine == EEngine.PLANE ||
                                 v.asset.engine == EEngine.BLIMP;
                ulong pilotId = 0UL;
                crewIdScratch.Clear();
                if (v.passengers != null)
                {
                    for (var p = 0; p < v.passengers.Length; p++)
                    {
                        var sp = v.passengers[p]?.player;
                        if (sp != null && SyntheticPlayerGuard.TryResolveRealPlayer(sp, out var resolvedId, out _))
                        {
                            crewIdScratch.Add(resolvedId);
                            if (p == 0)
                            {
                                pilotId = resolvedId;
                            }
                        }
                    }
                }

                // Track ALL alive vehicles (aircraft, occupied armor, unoccupied ground/sea vehicles) so
                // Hellfire / ATGMs can lock onto any live ground or naval vehicle while LWR only alerts occupied smoke armor.
                var hasSmokeCountermeasures = !isAircraft && crewIdScratch.Count > 0 && VehicleHasSmokeCountermeasures(v);

                var rb = v.GetComponent<Rigidbody>();
                var maxHp = v.asset.health > 0 ? (float)v.asset.health : 100f;
                var hpFrac = Math.Max(0f, Math.Min(1f, v.health / maxHp));
                var isRuHeli = config.HelicopterWarnings?.RussianHelicopterIds != null &&
                               config.HelicopterWarnings.RussianHelicopterIds.Contains(v.asset.id);
                // Offset aim center above ground pivot (+1.25m for ground/sea hulls, +1.65m for aircraft fuselage/turbine)
                // so LOS raycasts and 6-deg seeker cones target the hull/engine rather than skimming terrain under skids!
                var centerOffsetY = isAircraft ? 1.65f : 1.25f;

                vehiclesScratch.Add(new TrackedVehicleSnapshot
                {
                    InstanceId = v.instanceID,
                    AssetId = v.asset.id,
                    AssetGuid = v.asset.GUID,
                    DisplayName = v.asset.vehicleName ?? v.asset.name ?? string.Empty,
                    Engine = MapEngine(v.asset.engine),
                    Faction = isRuHeli ? SeekerFaction.Ru : SeekerFaction.Usa,
                    IsDead = false,
                    HasSmokeCountermeasures = hasSmokeCountermeasures,
                    HealthFraction01 = hpFrac,
                    Position = ToVec3(v.transform.position + (Vector3.up * centerOffsetY)),
                    Velocity = rb != null ? ToVec3(rb.velocity) : Vec3.Zero,
                    Forward = ToVec3(v.transform.forward),
                    Right = ToVec3(v.transform.right),
                    Up = ToVec3(v.transform.up),
                    PilotSteamId = pilotId,
                    CrewSteamIds = crewIdScratch.Count > 0 ? crewIdScratch.ToArray() : Array.Empty<ulong>()
                });
            }

            return vehiclesScratch;
        }

        public bool HasWorldLineOfSight(Vec3 from, Vec3 to, uint ignoreSourceVehicleId, uint ignoreTargetVehicleId)
        {
            var a = ToUnity(from);
            var b = ToUnity(to);
            var dir = b - a;
            var dist = dir.magnitude;
            if (float.IsNaN(dist) || float.IsInfinity(dist))
            {
                return false;
            }

            if (dist < 0.25f)
            {
                return true;
            }

            var unitDir = dir / dist;
            var probeDist = Math.Max(0.1f, dist - 0.1f);

            // WorldLosMask strictly excludes RayMasks.VEHICLE & PLAYER while including ALL solid world geometry
            // (terrain GROUND/GROUND2, buildings LARGE/MEDIUM/SMALL, trees/rocks RESOURCE, ENVIRONMENT, BARRICADE, STRUCTURE).
            // Probe BOTH forward (a -> b) and reverse (b -> a) so one-sided terrain hills, cliffs, or building meshes
            // can never be penetrated from a backface!
            if (Physics.Raycast(a, unitDir, out _, probeDist, WorldLosMask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            if (Physics.Raycast(b, -unitDir, out _, probeDist, WorldLosMask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            return true;
        }

        public Vec3 RaycastAimPoint(Vec3 origin, Vec3 forward, float maxDistanceMeters, uint ignoreVehicleId)
        {
            var o = ToUnity(origin);
            var d = ToUnity(forward).normalized;
            if (d.sqrMagnitude < 1e-6f)
            {
                return origin;
            }

            var hitCount = Physics.RaycastNonAlloc(o, d, raycastBuffer, maxDistanceMeters, MissileHitMask, QueryTriggerInteraction.Ignore);
            var hits = raycastBuffer;
            // A12: On NonAlloc buffer saturation, retry via RaycastAll so dense scenes never miss the nearest hit.
            if (hitCount >= raycastBuffer.Length)
            {
                hits = Physics.RaycastAll(o, d, maxDistanceMeters, MissileHitMask, QueryTriggerInteraction.Ignore);
                hitCount = hits.Length;
            }

            var bestDist = maxDistanceMeters;
            var bestPoint = o + (d * maxDistanceMeters);

            for (var i = 0; i < hitCount; i++)
            {
                var h = hits[i];
                if (h.collider == null || h.distance >= bestDist || h.distance < 1.5f)
                {
                    continue;
                }

                var hitVeh = h.collider.GetComponentInParent<InteractableVehicle>();
                if (hitVeh != null && ignoreVehicleId != 0 && hitVeh.instanceID == ignoreVehicleId)
                {
                    continue;
                }

                bestDist = h.distance;
                bestPoint = h.point;
            }

            return ToVec3(bestPoint);
        }

        public bool TryRaycastLaserRange(Vec3 origin, Vec3 forward, float maxDistanceMeters, uint ignoreVehicleId, out float distanceMeters)
        {
            distanceMeters = 0f;
            var o = ToUnity(origin);
            var d = ToUnity(forward).normalized;
            if (d.sqrMagnitude < 1e-6f || maxDistanceMeters <= 1f)
            {
                return false;
            }

            var hitCount = Physics.RaycastNonAlloc(o, d, raycastBuffer, maxDistanceMeters, LaserRangefinderMask, QueryTriggerInteraction.Ignore);
            var hits = raycastBuffer;
            // A12: Guard NonAlloc buffer saturation in dense foliage/building scenes.
            if (hitCount >= raycastBuffer.Length)
            {
                hits = Physics.RaycastAll(o, d, maxDistanceMeters, LaserRangefinderMask, QueryTriggerInteraction.Ignore);
                hitCount = hits.Length;
            }

            var bestDist = float.MaxValue;
            var found = false;

            for (var i = 0; i < hitCount; i++)
            {
                var h = hits[i];
                if (h.collider == null || h.distance >= bestDist || h.distance < 1.5f)
                {
                    continue;
                }

                var hitVeh = h.collider.GetComponentInParent<InteractableVehicle>();
                if (hitVeh != null && ignoreVehicleId != 0 && hitVeh.instanceID == ignoreVehicleId)
                {
                    continue;
                }

                bestDist = h.distance;
                found = true;
            }

            if (found)
            {
                distanceMeters = bestDist;
                return true;
            }

            return false;
        }

        public MissileHitResult ProbeMissileStep(
            Vec3 from,
            Vec3 to,
            float radiusMeters,
            uint ignoreSourceVehicleId,
            ulong ignoreShooterPlayerId)
        {
            var a = ToUnity(from);
            var b = ToUnity(to);
            var delta = b - a;
            var dist = delta.magnitude;
            if (dist < 1e-4f)
            {
                return new MissileHitResult(false, to, 0U);
            }

            // P0-3 + A12: Evaluate BOTH zero-radius Raycast (never misses thin Road_Segment_* MeshColliders or surfaces
            // already grazing inside the 0.35m sphere) AND SphereCast (catches glancing impacts), ignoring launch vehicle
            // AND handheld shooter capsule, and never trusting Vector3.zero when distance == 0!
            var dir = delta / dist;
            var bestDist = float.MaxValue;
            var found = false;
            var hitPoint = b;
            uint hitVehId = 0U;

            void EvaluateHits(RaycastHit[] buffer, int count)
            {
                for (var i = 0; i < count; i++)
                {
                    var h = buffer[i];
                    if (h.collider == null || h.distance >= bestDist)
                    {
                        continue;
                    }

                    var veh = h.collider.GetComponentInParent<InteractableVehicle>();
                    if (veh != null && ignoreSourceVehicleId != 0 && veh.instanceID == ignoreSourceVehicleId)
                    {
                        continue;
                    }

                    if (ignoreShooterPlayerId != 0UL)
                    {
                        var hitPlayer = h.collider.GetComponentInParent<Player>();
                        if (hitPlayer != null &&
                            SyntheticPlayerGuard.TryResolvePlayerOrBot(hitPlayer, out var hitSteamId) &&
                            hitSteamId == ignoreShooterPlayerId)
                        {
                            continue;
                        }
                    }

                    bestDist = h.distance;
                    found = true;
                    hitPoint = h.distance <= 0.001f ? a : h.point;
                    hitVehId = veh != null ? veh.instanceID : 0U;
                }
            }

            var rayCount = Physics.RaycastNonAlloc(a, dir, raycastBuffer, dist, MissileHitMask, QueryTriggerInteraction.Ignore);
            if (rayCount >= raycastBuffer.Length)
            {
                var allRays = Physics.RaycastAll(a, dir, dist, MissileHitMask, QueryTriggerInteraction.Ignore);
                EvaluateHits(allRays, allRays.Length);
            }
            else if (rayCount > 0)
            {
                EvaluateHits(raycastBuffer, rayCount);
            }

            var hitCount = Physics.SphereCastNonAlloc(a, radiusMeters, dir, sphereCastBuffer, dist, MissileHitMask, QueryTriggerInteraction.Ignore);
            if (hitCount >= sphereCastBuffer.Length)
            {
                var allSpheres = Physics.SphereCastAll(a, radiusMeters, dir, dist, MissileHitMask, QueryTriggerInteraction.Ignore);
                EvaluateHits(allSpheres, allSpheres.Length);
            }
            else if (hitCount > 0)
            {
                EvaluateHits(sphereCastBuffer, hitCount);
            }

            return new MissileHitResult(found, ToVec3(hitPoint), hitVehId, found ? bestDist : -1f);
        }

        public void TriggerWorldEffect(ushort effectId, Vec3 position, Vec3 direction, float relevantDistance, bool reliable)
        {
            var asset = ResolveEffectAsset(effectId);
            if (asset == null)
            {
                return;
            }

            var p = new TriggerEffectParameters(asset)
            {
                position = ToUnity(position),
                relevantDistance = relevantDistance,
                reliable = reliable,
                shouldReplicate = true
            };
            if (direction.SqrMagnitude > 1e-6f)
            {
                p.SetDirection(ToUnity(direction).normalized);
            }

            EffectManager.triggerEffect(p);
        }

        public void TriggerPlayerAudioCue(ulong playerId, ushort effectId, OrdnanceAudioCue cue)
        {
            if (!TryResolveSteamPlayer(playerId, out var sp))
            {
                return;
            }

            var asset = ResolveEffectAsset(effectId);
            if (asset == null)
            {
                return;
            }

            var p = new TriggerEffectParameters(asset)
            {
                position = sp.player.transform.position,
                relevantDistance = 1024f,
                reliable = GuidedOrdnanceConfig.IsReliableAudioCue(cue),
                shouldReplicate = true
            };
            p.SetRelevantPlayer(sp.transportConnection);
            EffectManager.triggerEffect(p);
        }

        public void StopPlayerAudioCue(ulong playerId, ushort effectId)
        {
            if (effectId == 0 || !TryResolveSteamPlayer(playerId, out var sp))
            {
                return;
            }

            var asset = ResolveEffectAsset(effectId);
            if (asset != null)
            {
                EffectManager.ClearEffectByGuid(asset.GUID, sp.transportConnection);
            }
        }

        public bool UpdateTargetingHud(ulong playerId, HudBracketState state)
        {
            if (state == null || !TryResolveSteamPlayer(playerId, out _))
            {
                return false;
            }

            return hudManager.UpdateGuidedTargeting(
                playerId,
                state.BracketStageIndex,
                state.SectorCol,
                state.SectorRow,
                state.IsLocked,
                state.StatusText,
                state.TargetName);
        }

        public void ClearTargetingHud(ulong playerId)
        {
            if (!hudManager.IsEffectOpenForPlayer(playerId) && !TryResolveSteamPlayer(playerId, out _))
            {
                return;
            }

            hudManager.ReleaseGuidedTargeting(playerId);
        }

        public bool UpdateLaserRangefinderHud(ulong playerId, string lrfText)
        {
            if (!TryResolveSteamPlayer(playerId, out _))
            {
                return false;
            }

            return hudManager.UpdateGuidedLrf(playerId, lrfText);
        }

        public void ClearLaserRangefinderHud(ulong playerId)
        {
            if (!hudManager.IsEffectOpenForPlayer(playerId) && !TryResolveSteamPlayer(playerId, out _))
            {
                return;
            }

            hudManager.ReleaseGuidedLrf(playerId);
        }

        /// <summary>
        /// Resolves item metadata for <paramref name="weaponItemId"/> into a handheld probe snapshot so
        /// <see cref="GuidedOrdnanceBotBridge.TryClassifyHandheldWeapon"/> can also classify unlisted
        /// future modded launchers via <see cref="GuidedWeaponClassifier.TryClassifyAuto"/>.
        /// </summary>
        public OrdnanceShooterSnapshot BuildHandheldWeaponProbeSnapshot(ushort weaponItemId)
        {
            if (weaponItemId == 0)
            {
                return null;
            }

            var gunAsset = Assets.find(EAssetType.ITEM, weaponItemId) as ItemGunAsset;
            if (gunAsset == null)
            {
                return null;
            }

            var isTurret = gunAsset.isTurret || !gunAsset.canPlayerEquip;
            ItemMagazineAsset magAsset = null;
            var defaultMagId = gunAsset.GetDefaultMagazineLegacyId();
            if (defaultMagId != 0)
            {
                magAsset = Assets.find(EAssetType.ITEM, defaultMagId) as ItemMagazineAsset;
            }

            return new OrdnanceShooterSnapshot
            {
                PlayerId = 0UL,
                IsAlive = true,
                IsSyntheticPlayer = true,
                EquippedWeaponId = gunAsset.id,
                EquippedWeaponGuid = gunAsset.GUID,
                EquippedWeaponAssetName = gunAsset.name ?? string.Empty,
                EquippedWeaponDisplayName = gunAsset.itemName ?? string.Empty,
                EquippedMagazineId = magAsset != null ? magAsset.id : (ushort)0,
                EquippedMagazineAssetName = magAsset?.name ?? string.Empty,
                EquippedMagazineDisplayName = magAsset?.itemName ?? string.Empty,
                EquippedWeaponIsProjectile = gunAsset.projectile != null,
                EquippedWeaponIsTurret = isTurret,
                EquippedWeaponVehicleDamage = gunAsset.vehicleDamage,
                EquippedWeaponPlayerDamage = gunAsset.playerDamageMultiplier.damage,
                EquippedWeaponZombieDamage = gunAsset.zombieDamageMultiplier.damage,
                EquippedWeaponBarricadeDamage = gunAsset.barricadeDamage,
                EquippedWeaponRange = gunAsset.range,
                EquippedWeaponExplosionEffectId = magAsset != null && magAsset.explosion != 0 ? magAsset.explosion : (ushort)0,
                VehicleInstanceId = 0U,
                VehicleAssetId = 0,
                HasResolvedSeat = false
            };
        }

        public void TriggerExplosion(
            Vec3 position,
            float blastRadiusMeters,
            ulong instigatorPlayerId,
            ushort explosionEffectId,
            float playerDamage,
            float zombieDamage,
            float vehicleDamage,
            float barricadeDamage,
            float structureDamage)
        {
            if (explosionEffectId != 0)
            {
                TriggerWorldEffect(explosionEffectId, position, Vec3.Up, 1200f, reliable: true);
            }

            var unityPos = ToUnity(position);
            var parameters = new ExplosionParameters(
                unityPos,
                blastRadiusMeters,
                EDeathCause.MISSILE,
                new CSteamID(instigatorPlayerId))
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

            // P0-5: Alert zombies at the TRUE impact crater!
            ExplosionZombieAlertModule.NotifyServerExplosion(unityPos, ExplosionAlertKind.HeavyProjectile);
        }

        private EffectAsset ResolveEffectAsset(ushort effectId)
        {
            if (effectId == 0) return null;
            if (effectCache.TryGetValue(effectId, out var cached)) return cached;
            var found = Assets.find(EAssetType.EFFECT, effectId) as EffectAsset;
            if (found != null) effectCache[effectId] = found;
            return found;
        }

        public void NotifyPlayer(ulong playerId, string message)
        {
            if (string.IsNullOrWhiteSpace(message) || !TryResolveSteamPlayer(playerId, out var sp))
            {
                return;
            }

            UnturnedChat.Say(sp.playerID.steamID, message, Color.yellow);
        }

        public float NextRandom01() => (float)rng.NextDouble();

        public static bool IsBindingPressed(PlayerInput input, OrdnanceKeyBinding binding)
        {
            if (input == null || binding == null)
            {
                return false;
            }

            if (binding.Source == OrdnanceKeySource.PluginKey)
            {
                return input.IsPluginKeyHeld(binding.PluginKeyIndex);
            }

            var keys = input.keys;
            if (keys == null)
            {
                return false;
            }

            if (binding.Source == OrdnanceKeySource.Jump)
            {
                // ControlsSettings.jump (Space -> keys[0]): 100% unused in Unturned helicopters & airborne planes,
                // transmitted unconditionally in DRIVING & SITTING, works instantaneously in both 1PP and 3PP!
                return keys.Length > 0 && keys[0];
            }

            if (binding.Source == OrdnanceKeySource.Sprint)
            {
                // Unturned PlayerStance.cs zeroes keys[5] (_localWantsToSprint) every frame when Sprint is set to Toggle
                // and the player is stationary in a vehicle seat (input_x == 0 && input_y == 0), whereas keys[9]
                // (localWantsToSteadyAim = InputEx.GetKey(ControlsSettings.sprint)) ALWAYS reflects live Shift held!
                return (keys.Length > 5 && keys[5]) || (keys.Length > 9 && keys[9]);
            }

            var idx = binding.Source switch
            {
                OrdnanceKeySource.Jump => 0,
                OrdnanceKeySource.Crouch => 3,
                OrdnanceKeySource.Prone => 4,
                OrdnanceKeySource.LeanLeft => 6,
                OrdnanceKeySource.LeanRight => 7,
                _ => 5
            };

            return idx >= 0 && idx < keys.Length && keys[idx];
        }

        public static Vec3 ToVec3(Vector3 v) => new Vec3(v.x, v.y, v.z);
        public static Vector3 ToUnity(Vec3 v) => new Vector3(v.X, v.Y, v.Z);

        public static bool TryFindSeatIndex(InteractableVehicle vehicle, Player player, out byte seatIndex)
        {
            seatIndex = 0;
            if (vehicle == null || player == null || vehicle.passengers == null)
            {
                return false;
            }

            for (var i = 0; i < vehicle.passengers.Length && i <= byte.MaxValue; i++)
            {
                if (ReferenceEquals(vehicle.passengers[i]?.player?.player, player))
                {
                    seatIndex = (byte)i;
                    return true;
                }
            }

            return false;
        }

        private bool VehicleHasSmokeCountermeasures(InteractableVehicle v)
        {
            var gw = config.GroundWarnings;
            if (gw == null || !gw.Enabled || v == null || v.asset == null)
            {
                return false;
            }

            if (vehicleSmokeAssetCache.TryGetValue(v.asset.id, out var cached))
            {
                return cached;
            }

            var detected = ComputeVehicleHasSmokeCountermeasures(v, gw);
            vehicleSmokeAssetCache[v.asset.id] = detected;
            return detected;
        }

        private bool ComputeVehicleHasSmokeCountermeasures(InteractableVehicle v, GroundAtgmWarningConfig gw)
        {
            if (v.asset.turrets != null)
            {
                for (var t = 0; t < v.asset.turrets.Length; t++)
                {
                    var turret = v.asset.turrets[t];
                    if (turret != null && turret.itemID != 0 && config.FindSmokeRule(turret.itemID) != null)
                    {
                        return true;
                    }
                }
            }

            // Vehicles carrying V-switch smoke launcher slots (902V/902B Tucha or M257 NATO smoke) in VehicleMultiWeapon.
            // Excludes SHORAD vehicles without smoke dischargers (47727 Tunguska, 47736 Avenger).
            return v.asset.id switch
            {
                403 => true,   // BTR-90 (902V Tucha)
                5621 => true,  // M1126 Stryker ICV (M257 Smoke)
                5802 => true,  // LAV-25 (M257 Smoke)
                18994 => true, // BMP-3 (902V Tucha)
                18995 => true, // T-90 (902B Tucha / Shtora)
                19001 => true, // M2A3 Bradley (M257 Smoke)
                19002 => true, // M1A2 SEP Abrams (M257 Smoke)
                33023 => true, // M1128 Stryker MGS (M257 Smoke)
                47729 => true, // LAV-AD (M257 Smoke)
                47730 => true, // M6 Linebacker (M257 Smoke)
                _ => false
            };
        }

        private static VehicleEngineKind MapEngine(EEngine engine)
        {
            return engine switch
            {
                EEngine.PLANE => VehicleEngineKind.Plane,
                EEngine.HELICOPTER => VehicleEngineKind.Helicopter,
                EEngine.BLIMP => VehicleEngineKind.Blimp,
                EEngine.BOAT => VehicleEngineKind.Boat,
                EEngine.TRAIN => VehicleEngineKind.Train,
                _ => VehicleEngineKind.Car
            };
        }

        private static bool TryResolveSteamPlayer(ulong steamId, out SteamPlayer steamPlayer)
        {
            steamPlayer = null;
            if (steamId == 0UL)
            {
                return false;
            }

            var sp = PlayerTool.getSteamPlayer(new CSteamID(steamId));
            if (sp == null || sp.player == null || sp.transportConnection == null || SyntheticPlayerGuard.ShouldExclude(sp))
            {
                return false;
            }

            steamPlayer = sp;
            return true;
        }
    }
}
