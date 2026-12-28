using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using GreenZone.ModExtensions.Contracts;
using GreenZone.ModExtensions.Core;
using SDG.Unturned;
using Steamworks;
using UnityEngine;

namespace GreenZone.ModExtensions.Modules.VehicleRaidProtection
{
    /// <summary>
    /// Feature module restricting vehicle-based base raiding (structures and non-vulnerable barricades
    /// such as Metal Doors 378, Vaults, Garages, Lockers, Safes) strictly to configured vehicle engine
    /// types (default: <c>PLANE</c>) and optional vehicle IDs, while allowing heavy ground vehicles to
    /// break vulnerable field cover such as Large Metal Plate (<c>1091</c>).
    /// Uses strictly public Unturned SDK events (zero Harmony, zero reflection).
    /// </summary>
    public sealed class VehicleRaidProtectionModule : IModFeatureModule
    {
        public const string DefaultModuleId = "vehicle-raid-protection";

        private const double DestroyedProjectileGraceSeconds = 0.15d;

        private readonly bool isEnabled;
        private readonly Dictionary<ulong, List<TrackedTurretProjectile>> liveTurretProjectiles = new Dictionary<ulong, List<TrackedTurretProjectile>>(16);
        private ConditionalWeakTable<BulletInfo, BoxedVehicleSource> bulletSources = new ConditionalWeakTable<BulletInfo, BoxedVehicleSource>();
        private IModExtensionsHost host;
        private VehicleRaidProtectionConfig config;
        private VehicleRaidProtectionPolicy policy;
        private double elapsedSeconds;
        private double pruneAccumulator;
        private bool subscribed;

        public VehicleRaidProtectionModule(bool isEnabled = true)
        {
            this.isEnabled = isEnabled;
        }

        public string ModuleId => DefaultModuleId;

        public bool IsEnabled => isEnabled;

        public void Initialize(IModExtensionsHost host)
        {
            this.host = host ?? throw new ArgumentNullException(nameof(host));
            var store = new VehicleRaidProtectionConfigStore(host.PluginDirectory, ModuleId);
            config = store.LoadOrCreate(host);
            policy = new VehicleRaidProtectionPolicy(config);
            elapsedSeconds = 0d;
            pruneAccumulator = 0d;
            SubscribeEvents();

            var enginesText = config.AllowedRaidVehicleEngines.Count > 0
                ? string.Join(", ", config.AllowedRaidVehicleEngines)
                : "(none)";
            host.LogInfo(
                ModuleId,
                $"Initialized: allowedEngines=[{enginesText}], allowedVehicleIds={config.AllowedRaidVehicleIds.Count}, allowVulnerableBarricades={config.AllowDamageToVulnerableBarricades}, allowVulnerableStructures={config.AllowDamageToVulnerableStructures}.");
        }

        public void Shutdown()
        {
            UnsubscribeEvents();
            liveTurretProjectiles.Clear();
            bulletSources = new ConditionalWeakTable<BulletInfo, BoxedVehicleSource>();
            policy?.Reset();
            policy = null;
            config = null;
            host = null;
        }

        public void OnFixedTick(float deltaTime)
        {
            if (policy == null)
            {
                return;
            }

            var dt = deltaTime > 0f && !float.IsNaN(deltaTime) ? deltaTime : 0f;
            elapsedSeconds += dt;
            pruneAccumulator += dt;
            if (pruneAccumulator >= 0.25d)
            {
                pruneAccumulator = 0d;
                PruneDestroyedProjectiles();
                policy.PruneExpired(elapsedSeconds);
            }
        }

        private void SubscribeEvents()
        {
            if (subscribed)
            {
                return;
            }

            BarricadeManager.onDamageBarricadeRequested += OnDamageBarricadeRequested;
            StructureManager.onDamageStructureRequested += OnDamageStructureRequested;
            UseableGun.onBulletSpawned += OnBulletSpawned;
            UseableGun.onBulletHit += OnBulletHit;
            UseableGun.onProjectileSpawned += OnProjectileSpawned;
            subscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!subscribed)
            {
                return;
            }

            BarricadeManager.onDamageBarricadeRequested -= OnDamageBarricadeRequested;
            StructureManager.onDamageStructureRequested -= OnDamageStructureRequested;
            UseableGun.onBulletSpawned -= OnBulletSpawned;
            UseableGun.onBulletHit -= OnBulletHit;
            UseableGun.onProjectileSpawned -= OnProjectileSpawned;
            subscribed = false;
        }

        private void OnBulletSpawned(UseableGun gun, BulletInfo bullet)
        {
            if (policy == null || gun?.player == null)
            {
                return;
            }

            var player = gun.player;
            if (!SyntheticPlayerGuard.TryResolveRealPlayer(player, out var steamId))
            {
                return;
            }

            var vehicle = player.movement?.getVehicle();
            var isTurret = vehicle?.asset != null && player.equipment != null && player.equipment.isTurret;
            var exactSource = isTurret
                ? new VehicleDamageSource(vehicle.asset.engine.ToString(), vehicle.asset.id, isVehicleSource: true)
                : VehicleDamageSource.None;

            // P1-NEW-1: Bind exact origin directly to this BulletInfo instance (auto-GC'd, zero cross-bullet contamination!).
            if (bullet != null)
            {
                bulletSources.Remove(bullet);
                bulletSources.Add(bullet, new BoxedVehicleSource(exactSource));
            }

            // On hitscan servers (Ballistics == false), bullets resolve synchronously in fire() without ballistics()/onBulletHit.
            if (Provider.modeConfigData?.Gameplay != null && !Provider.modeConfigData.Gameplay.Ballistics)
            {
                policy.RecordExactImpactingBullet(steamId, exactSource, elapsedSeconds);
            }

            if (isTurret)
            {
                policy.RecordTurretBulletShot(steamId, exactSource.EngineName, exactSource.VehicleAssetId, elapsedSeconds);
            }
            else
            {
                policy.RecordInfantryBulletShot(steamId, elapsedSeconds);
            }
        }

        private void OnBulletHit(UseableGun gun, BulletInfo bullet, InputInfo hit, ref bool shouldAllow)
        {
            if (!shouldAllow || policy == null || gun?.player == null)
            {
                return;
            }

            var player = gun.player;
            if (!SyntheticPlayerGuard.TryResolveRealPlayer(player, out var steamId))
            {
                return;
            }

            VehicleDamageSource exactSource;
            if (bullet != null && bulletSources.TryGetValue(bullet, out var boxed))
            {
                exactSource = boxed.Source;
            }
            else
            {
                var vehicle = player.movement?.getVehicle();
                var isTurret = vehicle?.asset != null && player.equipment != null && player.equipment.isTurret;
                exactSource = isTurret
                    ? new VehicleDamageSource(vehicle.asset.engine.ToString(), vehicle.asset.id, isVehicleSource: true)
                    : VehicleDamageSource.None;
            }

            // Deliver exact per-bullet origin to synchronous DamageTool callbacks immediately following OnBulletHit!
            policy.RecordExactImpactingBullet(steamId, exactSource, elapsedSeconds);
        }

        private void OnProjectileSpawned(UseableGun gun, GameObject projectile)
        {
            if (policy == null || gun?.player == null)
            {
                return;
            }

            var player = gun.player;
            if (!SyntheticPlayerGuard.TryResolveRealPlayer(player, out var steamId))
            {
                return;
            }

            var vehicle = player.movement?.getVehicle();
            var isTurret = vehicle?.asset != null && player.equipment != null && player.equipment.isTurret;
            if (isTurret)
            {
                var projId = projectile != null ? projectile.GetInstanceID() : 0;
                policy.RecordTurretProjectileShot(steamId, vehicle.asset.engine.ToString(), vehicle.asset.id, elapsedSeconds, projId);
                TrackLiveTurretProjectile(steamId, projectile, projId);
                return;
            }

            // Infantry rocket (e.g. handheld RPG): prune destroyed turret projectiles first, then ALWAYS record this infantry rocket.
            if (!HasLiveTurretProjectile(steamId))
            {
                policy.ClearPlayerProjectileShot(steamId);
            }
            policy.RecordInfantryProjectileShot(steamId, elapsedSeconds);
        }

        private void TrackLiveTurretProjectile(ulong steamId, GameObject projectile, int projectileInstanceId)
        {
            if (steamId == 0UL || projectile == null)
            {
                return;
            }

            if (!liveTurretProjectiles.TryGetValue(steamId, out var list))
            {
                list = new List<TrackedTurretProjectile>(8);
                liveTurretProjectiles[steamId] = list;
            }

            PruneListInPlace(steamId, list, elapsedSeconds);
            var window = config != null && config.RecentTurretShotWindowSeconds > 0f
                ? config.RecentTurretShotWindowSeconds
                : 20f;
            if (list.Count >= 64)
            {
                list.RemoveAt(0);
            }

            list.Add(new TrackedTurretProjectile(projectile, projectileInstanceId, elapsedSeconds + window));
        }

        private bool HasLiveTurretProjectile(ulong steamId)
        {
            if (steamId == 0UL || !liveTurretProjectiles.TryGetValue(steamId, out var list))
            {
                return false;
            }

            PruneListInPlace(steamId, list, elapsedSeconds);
            if (list.Count == 0)
            {
                liveTurretProjectiles.Remove(steamId);
                return false;
            }

            return true;
        }

        private void PruneDestroyedProjectiles()
        {
            if (liveTurretProjectiles.Count == 0)
            {
                return;
            }

            List<ulong> emptyKeys = null;
            foreach (var kv in liveTurretProjectiles)
            {
                PruneListInPlace(kv.Key, kv.Value, elapsedSeconds);
                if (kv.Value.Count == 0)
                {
                    emptyKeys ??= new List<ulong>(4);
                    emptyKeys.Add(kv.Key);
                }
            }

            if (emptyKeys != null)
            {
                for (var i = 0; i < emptyKeys.Count; i++)
                {
                    liveTurretProjectiles.Remove(emptyKeys[i]);
                }
            }
        }

        private void PruneListInPlace(ulong steamId, List<TrackedTurretProjectile> list, double nowSeconds)
        {
            for (var i = list.Count - 1; i >= 0; i--)
            {
                var item = list[i];
                if (nowSeconds > item.ExpiresAtSeconds)
                {
                    policy?.RemoveProjectileShot(steamId, item.ProjectileInstanceId);
                    list.RemoveAt(i);
                    continue;
                }

                var isGone = item.Object == null || !item.Object.activeInHierarchy;
                if (isGone)
                {
                    if (item.DestroyedAtSeconds < 0d)
                    {
                        item.DestroyedAtSeconds = nowSeconds;
                        list[i] = item;
                    }
                    else if ((nowSeconds - item.DestroyedAtSeconds) >= DestroyedProjectileGraceSeconds)
                    {
                        policy?.RemoveProjectileShot(steamId, item.ProjectileInstanceId);
                        list.RemoveAt(i);
                    }
                }
            }
        }

        private sealed class BoxedVehicleSource
        {
            public BoxedVehicleSource(VehicleDamageSource source) => Source = source;
            public VehicleDamageSource Source { get; }
        }

        private struct TrackedTurretProjectile
        {
            public TrackedTurretProjectile(GameObject obj, int projectileInstanceId, double expiresAtSeconds)
            {
                Object = obj;
                ProjectileInstanceId = projectileInstanceId;
                ExpiresAtSeconds = expiresAtSeconds;
                DestroyedAtSeconds = -1d;
            }

            public GameObject Object { get; }
            public int ProjectileInstanceId { get; }
            public double ExpiresAtSeconds { get; }
            public double DestroyedAtSeconds { get; set; }
        }

        private void OnDamageBarricadeRequested(
            CSteamID instigatorSteamID,
            Transform barricadeTransform,
            ref ushort pendingTotalDamage,
            ref bool shouldAllow,
            EDamageOrigin damageOrigin)
        {
            if (!shouldAllow || pendingTotalDamage == 0 || policy == null || barricadeTransform == null)
            {
                return;
            }

            var originKind = ClassifyOrigin(damageOrigin);
            ResolveLiveVehicle(instigatorSteamID, out var liveTurretSource, out var liveAnyVehicleSource);
            var source = policy.ResolveDamageSource(
                instigatorSteamID.m_SteamID,
                originKind,
                liveTurretSource,
                liveAnyVehicleSource,
                elapsedSeconds);

            if (!source.IsVehicleSource)
            {
                return;
            }

            var drop = BarricadeManager.FindBarricadeByRootTransform(barricadeTransform);
            var asset = drop?.asset;
            var isVulnerable = asset != null && asset.isVulnerable;

            if (!policy.ShouldAllowBarricadeDamage(source, isVulnerable))
            {
                shouldAllow = false;
                pendingTotalDamage = 0;

                if (config != null && config.LogBlockedHits)
                {
                    host?.LogInfo(
                        ModuleId,
                        $"Blocked barricade raid hit: vehicle={source.VehicleAssetId}({source.EngineName}) -> barricade={asset?.id ?? 0} (vulnerable={isVulnerable}, origin={damageOrigin}).");
                }
            }
        }

        private void OnDamageStructureRequested(
            CSteamID instigatorSteamID,
            Transform structureTransform,
            ref ushort pendingTotalDamage,
            ref bool shouldAllow,
            EDamageOrigin damageOrigin)
        {
            if (!shouldAllow || pendingTotalDamage == 0 || policy == null || structureTransform == null)
            {
                return;
            }

            var originKind = ClassifyOrigin(damageOrigin);
            ResolveLiveVehicle(instigatorSteamID, out var liveTurretSource, out var liveAnyVehicleSource);
            var source = policy.ResolveDamageSource(
                instigatorSteamID.m_SteamID,
                originKind,
                liveTurretSource,
                liveAnyVehicleSource,
                elapsedSeconds);

            if (!source.IsVehicleSource)
            {
                return;
            }

            var drop = StructureManager.FindStructureByRootTransform(structureTransform);
            var asset = drop?.asset;
            var isVulnerable = asset != null && asset.isVulnerable;

            if (!policy.ShouldAllowStructureDamage(source, isVulnerable))
            {
                shouldAllow = false;
                pendingTotalDamage = 0;

                if (config != null && config.LogBlockedHits)
                {
                    host?.LogInfo(
                        ModuleId,
                        $"Blocked structure raid hit: vehicle={source.VehicleAssetId}({source.EngineName}) -> structure={asset?.id ?? 0} (vulnerable={isVulnerable}, origin={damageOrigin}).");
                }
            }
        }

        private static void ResolveLiveVehicle(
            CSteamID instigatorSteamID,
            out VehicleDamageSource liveTurretSource,
            out VehicleDamageSource liveAnyVehicleSource)
        {
            liveTurretSource = VehicleDamageSource.None;
            liveAnyVehicleSource = VehicleDamageSource.None;

            if (instigatorSteamID == CSteamID.Nil ||
                !SyntheticPlayerGuard.TryFindRealPlayer(instigatorSteamID.m_SteamID, out var player))
            {
                return;
            }

            var vehicle = player.movement?.getVehicle();
            if (vehicle?.asset == null)
            {
                return;
            }

            var src = new VehicleDamageSource(vehicle.asset.engine.ToString(), vehicle.asset.id, isVehicleSource: true);
            liveAnyVehicleSource = src;
            if (player.equipment != null && player.equipment.isTurret)
            {
                liveTurretSource = src;
            }
        }

        private static RaidDamageOriginKind ClassifyOrigin(EDamageOrigin origin)
        {
            return origin switch
            {
                EDamageOrigin.Useable_Gun => RaidDamageOriginKind.VehicleTurretGun,
                EDamageOrigin.Bullet_Explosion => RaidDamageOriginKind.BulletExplosion,
                EDamageOrigin.Rocket_Explosion => RaidDamageOriginKind.RocketExplosion,
                EDamageOrigin.Vehicle_Bumper => RaidDamageOriginKind.VehicleBumper,
                EDamageOrigin.Vehicle_Explosion => RaidDamageOriginKind.VehicleExplosion,
                EDamageOrigin.Charge_Explosion => RaidDamageOriginKind.InfantryExplosiveOrTool,
                EDamageOrigin.Charge_Self_Destruct => RaidDamageOriginKind.InfantryExplosiveOrTool,
                EDamageOrigin.Grenade_Explosion => RaidDamageOriginKind.InfantryExplosiveOrTool,
                EDamageOrigin.Trap_Explosion => RaidDamageOriginKind.InfantryExplosiveOrTool,
                EDamageOrigin.Useable_Melee => RaidDamageOriginKind.InfantryExplosiveOrTool,
                EDamageOrigin.Punch => RaidDamageOriginKind.InfantryExplosiveOrTool,
                _ => RaidDamageOriginKind.Other
            };
        }
    }
}
