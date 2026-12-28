using System;
using System.Collections.Generic;

namespace GreenZone.ModExtensions.Modules.VehicleRaidProtection
{
    /// <summary>Normalized origin classification of barricade/structure damage events.</summary>
    public enum RaidDamageOriginKind
    {
        Other = 0,
        VehicleTurretGun = 1,
        BulletExplosion = 2,
        RocketExplosion = 3,
        VehicleBumper = 4,
        InfantryExplosiveOrTool = 5,
        VehicleExplosion = 6
    }

    /// <summary>Identified vehicle source responsible for an incoming barricade/structure hit.</summary>
    public readonly struct VehicleDamageSource
    {
        public VehicleDamageSource(string engineName, ushort vehicleAssetId, bool isVehicleSource)
        {
            EngineName = VehicleRaidProtectionConfig.NormalizeEngineName(engineName);
            VehicleAssetId = vehicleAssetId;
            IsVehicleSource = isVehicleSource;
        }

        public string EngineName { get; }
        public ushort VehicleAssetId { get; }
        public bool IsVehicleSource { get; }

        public static VehicleDamageSource None => new VehicleDamageSource(string.Empty, 0, false);
    }

    /// <summary>
    /// Ambient thread-local scope stack used by server-authoritative weapon systems
    /// (<c>GuidedOrdnance</c>, <c>MortarArtillery</c>) around <c>DamageTool.explode</c> so the
    /// exact launching vehicle engine &amp; asset ID are known even if the gunner jumped out or the
    /// launching vehicle was destroyed while the missile/shell was in flight.
    /// </summary>
    public static class VehicleExplosionScopeContext
    {
        [ThreadStatic]
        private static Stack<VehicleDamageSource> scopeStack;

        public static bool TryGetCurrent(out VehicleDamageSource source)
        {
            var stack = scopeStack;
            if (stack != null && stack.Count > 0)
            {
                source = stack.Peek();
                return true;
            }

            source = VehicleDamageSource.None;
            return false;
        }

        public static void Execute(string engineName, ushort vehicleAssetId, Action action)
        {
            if (action == null)
            {
                return;
            }

            var hasVehicle = !string.IsNullOrWhiteSpace(engineName) || vehicleAssetId != 0;
            if (!hasVehicle)
            {
                action();
                return;
            }

            var stack = scopeStack ??= new Stack<VehicleDamageSource>(4);
            stack.Push(new VehicleDamageSource(engineName, vehicleAssetId, isVehicleSource: true));
            try
            {
                action();
            }
            finally
            {
                stack.Pop();
            }
        }
    }

    /// <summary>
    /// Pure, Unity-free decision policy determining whether a barricade or structure hit originating from
    /// a vehicle weapon should be allowed or blocked.
    /// </summary>
    public sealed class VehicleRaidProtectionPolicy
    {
        private const int MaxTrackedShotsPerPlayer = 32;
        private const double ExactBulletImpactWindowSeconds = 0.25d;

        private readonly VehicleRaidProtectionConfig config;
        private readonly Dictionary<ulong, List<RecentTurretShot>> recentBulletShots = new Dictionary<ulong, List<RecentTurretShot>>(32);
        private readonly Dictionary<ulong, List<RecentTurretShot>> recentProjectileShots = new Dictionary<ulong, List<RecentTurretShot>>(32);
        private readonly Dictionary<ulong, RecentTurretShot> exactImpactingBullets = new Dictionary<ulong, RecentTurretShot>(32);

        public VehicleRaidProtectionPolicy(VehicleRaidProtectionConfig config)
        {
            this.config = config ?? VehicleRaidProtectionConfig.CreateDefault();
            this.config.Normalize();
        }

        public VehicleRaidProtectionConfig Config => config;

        public void RecordTurretShot(ulong playerId, string engineName, ushort vehicleAssetId, double nowSeconds)
        {
            RecordTurretBulletShot(playerId, engineName, vehicleAssetId, nowSeconds);
            RecordTurretProjectileShot(playerId, engineName, vehicleAssetId, nowSeconds);
        }

        public void RecordTurretBulletShot(ulong playerId, string engineName, ushort vehicleAssetId, double nowSeconds)
        {
            AppendShot(
                recentBulletShots,
                playerId,
                new VehicleDamageSource(engineName, vehicleAssetId, isVehicleSource: true),
                nowSeconds,
                projectileInstanceId: 0);
        }

        public void RecordTurretProjectileShot(
            ulong playerId,
            string engineName,
            ushort vehicleAssetId,
            double nowSeconds,
            int projectileInstanceId = 0)
        {
            AppendShot(
                recentProjectileShots,
                playerId,
                new VehicleDamageSource(engineName, vehicleAssetId, isVehicleSource: true),
                nowSeconds,
                projectileInstanceId);
        }

        public void RecordInfantryBulletShot(ulong playerId, double nowSeconds)
        {
            AppendShot(recentBulletShots, playerId, VehicleDamageSource.None, nowSeconds, projectileInstanceId: 0);
        }

        public void RecordInfantryProjectileShot(ulong playerId, double nowSeconds)
        {
            AppendShot(recentProjectileShots, playerId, VehicleDamageSource.None, nowSeconds, projectileInstanceId: 0);
        }

        /// <summary>
        /// Records the exact per-bullet source resolved in <c>UseableGun.onBulletHit</c> via
        /// <c>BulletInfo</c> tagging, immediately overriding stale completed-bullet history so legitimate
        /// infantry shots after exiting a turret are never blocked for 20s (P1-NEW-1).
        /// </summary>
        public void RecordExactImpactingBullet(ulong playerId, VehicleDamageSource source, double nowSeconds)
        {
            if (playerId == 0)
            {
                return;
            }

            exactImpactingBullets[playerId] = new RecentTurretShot(
                source,
                nowSeconds + ExactBulletImpactWindowSeconds,
                projectileInstanceId: 0);
        }

        /// <summary>
        /// Removes a specific destroyed turret projectile from active attribution once its Unity
        /// <c>GameObject</c> has detonated and finished its synchronous damage callback (P1-NEW-1).
        /// </summary>
        public void RemoveProjectileShot(ulong playerId, int projectileInstanceId)
        {
            if (playerId == 0 || projectileInstanceId == 0 ||
                !recentProjectileShots.TryGetValue(playerId, out var list))
            {
                return;
            }

            for (var i = list.Count - 1; i >= 0; i--)
            {
                if (list[i].ProjectileInstanceId == projectileInstanceId)
                {
                    list.RemoveAt(i);
                }
            }

            if (list.Count == 0)
            {
                recentProjectileShots.Remove(playerId);
            }
        }

        public void ClearPlayerBulletShot(ulong playerId)
        {
            if (playerId != 0)
            {
                recentBulletShots.Remove(playerId);
                exactImpactingBullets.Remove(playerId);
            }
        }

        public void ClearPlayerProjectileShot(ulong playerId)
        {
            if (playerId != 0)
            {
                recentProjectileShots.Remove(playerId);
            }
        }

        public void ClearPlayer(ulong playerId)
        {
            if (playerId != 0)
            {
                recentBulletShots.Remove(playerId);
                recentProjectileShots.Remove(playerId);
                exactImpactingBullets.Remove(playerId);
            }
        }

        public void Reset()
        {
            recentBulletShots.Clear();
            recentProjectileShots.Clear();
            exactImpactingBullets.Clear();
        }

        public void PruneExpired(double nowSeconds)
        {
            PruneDictionary(recentBulletShots, nowSeconds);
            PruneDictionary(recentProjectileShots, nowSeconds);
            if (exactImpactingBullets.Count > 0)
            {
                List<ulong> expired = null;
                foreach (var kv in exactImpactingBullets)
                {
                    if (nowSeconds > kv.Value.ExpiresAtSeconds)
                    {
                        expired ??= new List<ulong>(4);
                        expired.Add(kv.Key);
                    }
                }

                if (expired != null)
                {
                    for (var i = 0; i < expired.Count; i++)
                    {
                        exactImpactingBullets.Remove(expired[i]);
                    }
                }
            }
        }

        private void AppendShot(
            Dictionary<ulong, List<RecentTurretShot>> dict,
            ulong playerId,
            VehicleDamageSource source,
            double nowSeconds,
            int projectileInstanceId)
        {
            if (playerId == 0 || config.RecentTurretShotWindowSeconds <= 0f)
            {
                return;
            }

            if (!dict.TryGetValue(playerId, out var list))
            {
                list = new List<RecentTurretShot>(4);
                dict[playerId] = list;
            }

            PruneListInPlace(list, nowSeconds);
            if (list.Count >= MaxTrackedShotsPerPlayer)
            {
                // Never evict a disallowed vehicle shot while capping queue size; drop oldest allowed/infantry first.
                var evictIdx = 0;
                for (var i = 0; i < list.Count; i++)
                {
                    if (!IsDisallowedVehicle(list[i].Source))
                    {
                        evictIdx = i;
                        break;
                    }
                }
                list.RemoveAt(evictIdx);
            }

            list.Add(new RecentTurretShot(source, nowSeconds + config.RecentTurretShotWindowSeconds, projectileInstanceId));
        }

        private static void PruneDictionary(Dictionary<ulong, List<RecentTurretShot>> dict, double nowSeconds)
        {
            if (dict.Count == 0)
            {
                return;
            }

            List<ulong> empty = null;
            foreach (var kv in dict)
            {
                PruneListInPlace(kv.Value, nowSeconds);
                if (kv.Value.Count == 0)
                {
                    empty ??= new List<ulong>(4);
                    empty.Add(kv.Key);
                }
            }

            if (empty != null)
            {
                for (var i = 0; i < empty.Count; i++)
                {
                    dict.Remove(empty[i]);
                }
            }
        }

        private static void PruneListInPlace(List<RecentTurretShot> list, double nowSeconds)
        {
            for (var i = list.Count - 1; i >= 0; i--)
            {
                if (nowSeconds > list[i].ExpiresAtSeconds)
                {
                    list.RemoveAt(i);
                }
            }
        }

        private bool IsDisallowedVehicle(VehicleDamageSource src)
        {
            return src.IsVehicleSource && !config.IsVehicleAllowedToRaid(src.EngineName, src.VehicleAssetId);
        }

        /// <summary>
        /// Resolves the effective vehicle source for an incoming damage callback using:
        /// 1) active <see cref="VehicleExplosionScopeContext"/> (server-authoritative missiles/mortars),
        /// 2) exact per-bullet impact source captured in <c>UseableGun.onBulletHit</c> (eliminates stale 20s bullet carry-over),
        /// 3) active recorded projectile/bullet history BEFORE live turret seat (prevents HELICOPTER -&gt; PLANE laundering), and
        /// 4) currently occupied vehicle turret seat as fallback.
        /// </summary>
        public VehicleDamageSource ResolveDamageSource(
            ulong instigatorPlayerId,
            RaidDamageOriginKind origin,
            VehicleDamageSource liveSeatedTurretSource,
            VehicleDamageSource liveSeatedAnyVehicleSource,
            double nowSeconds)
        {
            // 1. Server-authoritative guided missile / mortar explosion explicitly tagged with launcher vehicle.
            if (VehicleExplosionScopeContext.TryGetCurrent(out var scoped) && scoped.IsVehicleSource)
            {
                return scoped;
            }

            // Never interfere with infantry charges (C4), grenades, melee, punch, etc.
            if (origin == RaidDamageOriginKind.InfantryExplosiveOrTool || origin == RaidDamageOriginKind.Other)
            {
                return VehicleDamageSource.None;
            }

            if (origin == RaidDamageOriginKind.VehicleBumper)
            {
                return config.BlockVehicleBumperBaseDamage && liveSeatedAnyVehicleSource.IsVehicleSource
                    ? liveSeatedAnyVehicleSource
                    : VehicleDamageSource.None;
            }

            if (origin == RaidDamageOriginKind.VehicleExplosion)
            {
                if (!config.BlockVehicleExplosionBaseDamage)
                {
                    return VehicleDamageSource.None;
                }

                return liveSeatedAnyVehicleSource.IsVehicleSource
                    ? liveSeatedAnyVehicleSource
                    : new VehicleDamageSource("VEHICLE", 0, isVehicleSource: true);
            }

            // 2. P1-NEW-1: Exact per-bullet source tagged via BulletInfo at spawn and confirmed at OnBulletHit!
            if (instigatorPlayerId != 0 &&
                (origin == RaidDamageOriginKind.BulletExplosion || origin == RaidDamageOriginKind.VehicleTurretGun) &&
                exactImpactingBullets.TryGetValue(instigatorPlayerId, out var exactHit))
            {
                if (nowSeconds <= exactHit.ExpiresAtSeconds)
                {
                    return exactHit.Source;
                }

                exactImpactingBullets.Remove(instigatorPlayerId);
            }

            // 3. P0-A: Check active recorded shot history BEFORE liveSeatedTurretSource so re-seating into an allowed
            //    PLANE turret mid-flight CANNOT launder an airborne HELICOPTER/CAR rocket or shell!
            if (instigatorPlayerId != 0)
            {
                if (origin == RaidDamageOriginKind.RocketExplosion &&
                    TryResolveFromHistory(recentProjectileShots, instigatorPlayerId, nowSeconds, out var projSource))
                {
                    return projSource;
                }

                if ((origin == RaidDamageOriginKind.BulletExplosion || origin == RaidDamageOriginKind.VehicleTurretGun) &&
                    TryResolveFromHistory(recentBulletShots, instigatorPlayerId, nowSeconds, out var bulletSource))
                {
                    return bulletSource;
                }
            }

            // 4. Fallback to currently seated vehicle turret when no prior recorded shot history exists.
            if (liveSeatedTurretSource.IsVehicleSource)
            {
                return liveSeatedTurretSource;
            }

            return VehicleDamageSource.None;
        }

        private bool TryResolveFromHistory(
            Dictionary<ulong, List<RecentTurretShot>> dict,
            ulong playerId,
            double nowSeconds,
            out VehicleDamageSource resolved)
        {
            if (!dict.TryGetValue(playerId, out var list) || list.Count == 0)
            {
                resolved = VehicleDamageSource.None;
                return false;
            }

            PruneListInPlace(list, nowSeconds);
            if (list.Count == 0)
            {
                dict.Remove(playerId);
                resolved = VehicleDamageSource.None;
                return false;
            }

            // Conservative anti-exploit rule for overlapping airborne shots: if ANY active shot from this player
            // originated from a disallowed vehicle, attribute conservatively to that disallowed vehicle!
            for (var i = 0; i < list.Count; i++)
            {
                if (IsDisallowedVehicle(list[i].Source))
                {
                    resolved = list[i].Source;
                    return true;
                }
            }

            // Otherwise return the most recent active origin (either an allowed vehicle like PLANE or explicit infantry None).
            resolved = list[list.Count - 1].Source;
            return true;
        }

        /// <summary>
        /// Returns <see langword="true"/> when barricade damage is allowed; <see langword="false"/> when blocked.
        /// For disallowed vehicles:
        /// - <paramref name="barricadeIsVulnerable"/> == <see langword="true"/> (e.g. Large Metal Plate 1091, wood cover)
        ///   is allowed when <see cref="VehicleRaidProtectionConfig.AllowDamageToVulnerableBarricades"/> is enabled.
        /// - <paramref name="barricadeIsVulnerable"/> == <see langword="false"/> (e.g. Metal Door 378, Vault, Garage, Locker, Safe)
        ///   is BLOCKED!
        /// </summary>
        public bool ShouldAllowBarricadeDamage(VehicleDamageSource source, bool barricadeIsVulnerable)
        {
            if (!source.IsVehicleSource)
            {
                return true;
            }

            if (config.IsVehicleAllowedToRaid(source.EngineName, source.VehicleAssetId))
            {
                return true;
            }

            return barricadeIsVulnerable && config.AllowDamageToVulnerableBarricades;
        }

        /// <summary>
        /// Returns <see langword="true"/> when structure damage is allowed; <see langword="false"/> when blocked.
        /// For disallowed vehicles, all base structures are blocked unless
        /// <see cref="VehicleRaidProtectionConfig.AllowDamageToVulnerableStructures"/> is explicitly enabled for vulnerable (wood) structures.
        /// </summary>
        public bool ShouldAllowStructureDamage(VehicleDamageSource source, bool structureIsVulnerable)
        {
            if (!source.IsVehicleSource)
            {
                return true;
            }

            if (config.IsVehicleAllowedToRaid(source.EngineName, source.VehicleAssetId))
            {
                return true;
            }

            return structureIsVulnerable && config.AllowDamageToVulnerableStructures;
        }

        private readonly struct RecentTurretShot
        {
            public RecentTurretShot(VehicleDamageSource source, double expiresAtSeconds, int projectileInstanceId)
            {
                Source = source;
                ExpiresAtSeconds = expiresAtSeconds;
                ProjectileInstanceId = projectileInstanceId;
            }

            public VehicleDamageSource Source { get; }
            public double ExpiresAtSeconds { get; }
            public int ProjectileInstanceId { get; }
        }
    }
}
