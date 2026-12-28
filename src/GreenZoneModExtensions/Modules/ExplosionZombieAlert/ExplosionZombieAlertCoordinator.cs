using System;
using System.Collections.Generic;
using GreenZone.ModExtensions.Contracts;

namespace GreenZone.ModExtensions.Modules.ExplosionZombieAlert
{
    /// <summary>
    /// Pure-C# coordinator that guarantees ALL explosions (AGS-30/17, UBGL, autocannons, tank shells,
    /// rockets/ATGMs, grenades, and destroyed vehicles) attract nearby zombies at realistic distances
    /// (96m-128m) across navmesh region borders while deduplicating overlapping callbacks from the same blast.
    /// </summary>
    public sealed class ExplosionZombieAlertCoordinator
    {
        public const float DefaultExplosiveBulletRadiusMeters = 96f;
        public const float DefaultHeavyProjectileRadiusMeters = 112f;
        public const float DefaultVehicleExplosionRadiusMeters = 128f;
        public const float DefaultSplashDamageRadiusMeters = 96f;
        public const float DefaultDedupRadiusMeters = 3.5f;
        public const double DefaultDedupWindowSeconds = 0.20;

        private readonly IExplosionZombieAlertAdapter adapter;
        private readonly IModExtensionsHost host;
        private readonly string moduleId;
        private readonly float explosiveBulletRadius;
        private readonly float heavyProjectileRadius;
        private readonly float vehicleExplosionRadius;
        private readonly float splashDamageRadius;
        private readonly float dedupSqrRadius;
        private readonly double dedupWindowSeconds;
        private readonly List<RecentBlast> recentBlasts = new List<RecentBlast>(16);

        private double elapsedSeconds;

        public ExplosionZombieAlertCoordinator(
            IExplosionZombieAlertAdapter adapter,
            IModExtensionsHost host,
            string moduleId,
            float explosiveBulletRadius = DefaultExplosiveBulletRadiusMeters,
            float heavyProjectileRadius = DefaultHeavyProjectileRadiusMeters,
            float vehicleExplosionRadius = DefaultVehicleExplosionRadiusMeters,
            float splashDamageRadius = DefaultSplashDamageRadiusMeters,
            float dedupRadiusMeters = DefaultDedupRadiusMeters,
            double dedupWindowSeconds = DefaultDedupWindowSeconds)
        {
            this.adapter = adapter ?? throw new ArgumentNullException(nameof(adapter));
            this.host = host;
            this.moduleId = string.IsNullOrWhiteSpace(moduleId) ? "explosion-zombie-alert" : moduleId.Trim();
            this.explosiveBulletRadius = Math.Max(32f, explosiveBulletRadius);
            this.heavyProjectileRadius = Math.Max(32f, heavyProjectileRadius);
            this.vehicleExplosionRadius = Math.Max(32f, vehicleExplosionRadius);
            this.splashDamageRadius = Math.Max(32f, splashDamageRadius);
            var clampedDedup = Math.Max(0.1f, dedupRadiusMeters);
            this.dedupSqrRadius = clampedDedup * clampedDedup;
            this.dedupWindowSeconds = Math.Max(0.01, dedupWindowSeconds);
        }

        public float ResolveRadius(ExplosionAlertKind kind)
        {
            return kind switch
            {
                ExplosionAlertKind.ExplosiveBullet => explosiveBulletRadius,
                ExplosionAlertKind.HeavyProjectile => heavyProjectileRadius,
                ExplosionAlertKind.VehicleDestruction => vehicleExplosionRadius,
                ExplosionAlertKind.SplashDamage => splashDamageRadius,
                _ => explosiveBulletRadius,
            };
        }

        public void OnFixedTick(float deltaTime)
        {
            if (deltaTime <= 0f || float.IsNaN(deltaTime) || float.IsInfinity(deltaTime))
            {
                return;
            }

            elapsedSeconds += deltaTime;
            PruneExpiredBlasts();
        }

        /// <summary>
        /// Handles an explosion event and broadcasts a deduplicated zombie alert.
        /// Returns the number of zombies alerted (or 0 when deduplicated).
        /// </summary>
        public int HandleExplosion(AlertVec3 position, ExplosionAlertKind kind)
        {
            if (float.IsNaN(position.X) || float.IsNaN(position.Y) || float.IsNaN(position.Z) ||
                float.IsInfinity(position.X) || float.IsInfinity(position.Y) || float.IsInfinity(position.Z))
            {
                return 0;
            }

            PruneExpiredBlasts();
            var radius = ResolveRadius(kind);

            for (var i = 0; i < recentBlasts.Count; i++)
            {
                var prev = recentBlasts[i];
                if (prev.Position.SqrDistanceTo(position) <= dedupSqrRadius && prev.Radius >= radius)
                {
                    return 0;
                }
            }

            recentBlasts.Add(new RecentBlast(position, radius, elapsedSeconds));

            try
            {
                return adapter.BroadcastExplosionAlert(position, radius);
            }
            catch (Exception ex)
            {
                host?.LogError(moduleId, "Failed to broadcast explosion zombie alert.", ex);
                return 0;
            }
        }

        public void Reset()
        {
            recentBlasts.Clear();
            elapsedSeconds = 0.0;
        }

        private void PruneExpiredBlasts()
        {
            var cutoff = elapsedSeconds - dedupWindowSeconds;
            for (var i = recentBlasts.Count - 1; i >= 0; i--)
            {
                if (recentBlasts[i].Timestamp < cutoff)
                {
                    recentBlasts.RemoveAt(i);
                }
            }
        }

        private readonly struct RecentBlast
        {
            public AlertVec3 Position { get; }
            public float Radius { get; }
            public double Timestamp { get; }

            public RecentBlast(AlertVec3 position, float radius, double timestamp)
            {
                Position = position;
                Radius = radius;
                Timestamp = timestamp;
            }
        }
    }
}
