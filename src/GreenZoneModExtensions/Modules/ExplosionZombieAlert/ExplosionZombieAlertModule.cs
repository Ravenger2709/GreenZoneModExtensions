using System;
using System.Collections.Generic;
using GreenZone.ModExtensions.Contracts;
using GreenZone.ModExtensions.Core;
using SDG.Unturned;
using UnityEngine;

namespace GreenZone.ModExtensions.Modules.ExplosionZombieAlert
{
    /// <summary>
    /// Feature module guaranteeing zombies react to ALL explosive detonations (AGS-30/17, UBGL,
    /// autocannons, tank shells, rockets/ATGMs/SAMs, grenades, and vehicle destruction) using strictly
    /// public U3-SDK events (zero Harmony, zero reflection).
    /// </summary>
    public sealed class ExplosionZombieAlertModule : IModFeatureModule
    {
        public const string DefaultModuleId = "explosion-zombie-alert";
        private const int MaxTrackedProjectiles = 256;

        private readonly bool isEnabled;
        private readonly List<TrackedProjectile> trackedProjectiles = new List<TrackedProjectile>(16);
        private static readonly HashSet<int> SuppressedProjectileInstanceIds = new HashSet<int>();
        private static ExplosionZombieAlertModule activeInstance;

        private IModExtensionsHost host;
        private ExplosionZombieAlertCoordinator coordinator;
        private bool subscribed;

        /// <summary>
        /// Marks a vanilla projectile as intercepted by server-authoritative guidance (e.g. <c>GuidedOrdnance</c>)
        /// so destroying it does NOT trigger a false zombie horde alert at the launcher origin.
        /// </summary>
        public static void MarkProjectileSuppressed(GameObject projectile)
        {
            if (projectile == null)
            {
                return;
            }

            var id = projectile.GetInstanceID();
            SuppressedProjectileInstanceIds.Add(id);
            if (SuppressedProjectileInstanceIds.Count > 512)
            {
                SuppressedProjectileInstanceIds.Clear();
                SuppressedProjectileInstanceIds.Add(id);
            }
        }

        /// <summary>
        /// Reports a real server-authoritative explosion (guided SAM/ATGM or indirect mortar strike)
        /// so nearby zombies react at the true impact crater.
        /// </summary>
        public static void NotifyServerExplosion(Vector3 position, ExplosionAlertKind kind = ExplosionAlertKind.HeavyProjectile)
        {
            var inst = activeInstance;
            inst?.coordinator?.HandleExplosion(new AlertVec3(position.x, position.y, position.z), kind);
        }

        public ExplosionZombieAlertModule(bool isEnabled = true)
        {
            this.isEnabled = isEnabled;
        }

        public string ModuleId => DefaultModuleId;

        public bool IsEnabled => isEnabled;

        public void Initialize(IModExtensionsHost host)
        {
            this.host = host ?? throw new ArgumentNullException(nameof(host));
            var adapter = new UnturnedExplosionZombieAlertAdapter();
            coordinator = new ExplosionZombieAlertCoordinator(adapter, host, ModuleId);
            SubscribeEvents();
            activeInstance = this;
        }

        public void Shutdown()
        {
            if (ReferenceEquals(activeInstance, this))
            {
                activeInstance = null;
            }

            UnsubscribeEvents();
            trackedProjectiles.Clear();
            SuppressedProjectileInstanceIds.Clear();
            coordinator?.Reset();
            coordinator = null;
            host = null;
        }

        public void OnFixedTick(float deltaTime)
        {
            if (coordinator == null)
            {
                return;
            }

            coordinator.OnFixedTick(deltaTime);

            for (var i = trackedProjectiles.Count - 1; i >= 0; i--)
            {
                var entry = trackedProjectiles[i];
                if (entry.GameObject == null)
                {
                    trackedProjectiles.RemoveAt(i);
                    if (SuppressedProjectileInstanceIds.Remove(entry.InstanceId))
                    {
                        continue;
                    }

                    coordinator.HandleExplosion(entry.LastPosition, ExplosionAlertKind.HeavyProjectile);
                }
                else
                {
                    var p = entry.GameObject.transform.position;
                    entry.LastPosition = new AlertVec3(p.x, p.y, p.z);
                    trackedProjectiles[i] = entry;
                }
            }
        }

        private void SubscribeEvents()
        {
            if (subscribed)
            {
                return;
            }

            UseableGun.onBulletHit += OnBulletHit;
            UseableGun.onProjectileSpawned += OnProjectileSpawned;
            VehicleManager.OnVehicleExploded += OnVehicleExploded;
            DamageTool.damagePlayerRequested += OnDamagePlayerRequested;
            subscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!subscribed)
            {
                return;
            }

            UseableGun.onBulletHit -= OnBulletHit;
            UseableGun.onProjectileSpawned -= OnProjectileSpawned;
            VehicleManager.OnVehicleExploded -= OnVehicleExploded;
            DamageTool.damagePlayerRequested -= OnDamagePlayerRequested;
            subscribed = false;
        }

        private void OnBulletHit(UseableGun gun, BulletInfo bullet, InputInfo hit, ref bool shouldAllow)
        {
            if (!shouldAllow || coordinator == null || bullet == null || hit == null)
            {
                return;
            }

            if (gun?.player != null && SyntheticPlayerGuard.ShouldExclude(gun.player))
            {
                return;
            }

            var mag = bullet.magazineAsset;
            if (mag == null || !mag.isExplosive)
            {
                return;
            }

            var impact = hit.point + (hit.normal * 0.25f);
            coordinator.HandleExplosion(
                new AlertVec3(impact.x, impact.y, impact.z),
                ExplosionAlertKind.ExplosiveBullet);
        }

        private void OnProjectileSpawned(UseableGun gun, GameObject projectile)
        {
            if (coordinator == null || projectile == null)
            {
                return;
            }

            if (gun?.player != null && SyntheticPlayerGuard.ShouldExclude(gun.player))
            {
                return;
            }

            if (trackedProjectiles.Count >= MaxTrackedProjectiles)
            {
                trackedProjectiles.RemoveAt(0);
            }

            var p = projectile.transform.position;
            trackedProjectiles.Add(new TrackedProjectile(projectile, projectile.GetInstanceID(), new AlertVec3(p.x, p.y, p.z)));
        }

        private void OnVehicleExploded(InteractableVehicle vehicle)
        {
            if (coordinator == null || vehicle == null || vehicle.transform == null)
            {
                return;
            }

            var p = vehicle.transform.position;
            coordinator.HandleExplosion(
                new AlertVec3(p.x, p.y, p.z),
                ExplosionAlertKind.VehicleDestruction);
        }

        private void OnDamagePlayerRequested(ref DamagePlayerParameters parameters, ref bool shouldAllow)
        {
            if (!shouldAllow || coordinator == null || parameters.player == null || parameters.player.transform == null)
            {
                return;
            }

            if (SyntheticPlayerGuard.ShouldExclude(parameters.player))
            {
                return;
            }

            if (!IsExplosiveDeathCause(parameters.cause))
            {
                return;
            }

            var p = parameters.player.transform.position;
            coordinator.HandleExplosion(
                new AlertVec3(p.x, p.y, p.z),
                ExplosionAlertKind.SplashDamage);
        }

        private static bool IsExplosiveDeathCause(EDeathCause cause)
        {
            return cause == EDeathCause.SPLASH
                || cause == EDeathCause.GRENADE
                || cause == EDeathCause.MISSILE
                || cause == EDeathCause.CHARGE
                || cause == EDeathCause.LANDMINE
                || cause == EDeathCause.VEHICLE;
        }

        private struct TrackedProjectile
        {
            public GameObject GameObject { get; }
            public int InstanceId { get; }
            public AlertVec3 LastPosition { get; set; }

            public TrackedProjectile(GameObject gameObject, int instanceId, AlertVec3 lastPosition)
            {
                GameObject = gameObject;
                InstanceId = instanceId;
                LastPosition = lastPosition;
            }
        }
    }
}
