using System.Collections.Generic;
using GreenZone.ModExtensions.Configuration;
using GreenZone.ModExtensions.Modules.ExplosionZombieAlert;

namespace GreenZone.ModExtensions.Tests
{
    internal static class ExplosionZombieAlertTests
    {
        public static void RunAll()
        {
            TestRadiiByExplosionKind();
            TestDeduplicationWithinWindowAndEscalation();
            TestNavBoundsClampingForOutsideBlasts();
            TestConfigToggleAndDisableList();
        }

        private static void TestRadiiByExplosionKind()
        {
            var fake = new FakeAlertAdapter();
            var coord = new ExplosionZombieAlertCoordinator(fake, null, "explosion-zombie-alert");

            coord.HandleExplosion(new AlertVec3(10f, 0f, 10f), ExplosionAlertKind.ExplosiveBullet);
            coord.HandleExplosion(new AlertVec3(100f, 0f, 10f), ExplosionAlertKind.HeavyProjectile);
            coord.HandleExplosion(new AlertVec3(200f, 0f, 10f), ExplosionAlertKind.VehicleDestruction);

            AssertEx.Equal(3, fake.Calls.Count, "3 separated blasts broadcast 3 alerts");
            AssertEx.Equal(ExplosionZombieAlertCoordinator.DefaultExplosiveBulletRadiusMeters, fake.Calls[0].Radius, "AGS/explosive bullet radius=96m");
            AssertEx.Equal(ExplosionZombieAlertCoordinator.DefaultHeavyProjectileRadiusMeters, fake.Calls[1].Radius, "rocket/ATGM radius=112m");
            AssertEx.Equal(ExplosionZombieAlertCoordinator.DefaultVehicleExplosionRadiusMeters, fake.Calls[2].Radius, "vehicle explosion radius=128m");
        }

        private static void TestDeduplicationWithinWindowAndEscalation()
        {
            var fake = new FakeAlertAdapter();
            var coord = new ExplosionZombieAlertCoordinator(fake, null, "explosion-zombie-alert");

            var p = new AlertVec3(50f, 2f, 80f);
            coord.HandleExplosion(p, ExplosionAlertKind.ExplosiveBullet);
            // Overlapping splash callback 1m away within 0.05s must be deduplicated
            coord.OnFixedTick(0.05f);
            coord.HandleExplosion(new AlertVec3(51f, 2f, 80f), ExplosionAlertKind.SplashDamage);
            AssertEx.Equal(1, fake.Calls.Count, "overlapping splash within 0.20s deduplicated");

            // Larger radius (vehicle blast) at same point still escalates
            coord.HandleExplosion(p, ExplosionAlertKind.VehicleDestruction);
            AssertEx.Equal(2, fake.Calls.Count, "larger radius vehicle blast still broadcasts");

            // After dedup window expires, next grenade at same spot broadcasts again
            coord.OnFixedTick(0.30f);
            coord.HandleExplosion(p, ExplosionAlertKind.ExplosiveBullet);
            AssertEx.Equal(3, fake.Calls.Count, "subsequent round after dedup window broadcasts");
        }

        private static void TestNavBoundsClampingForOutsideBlasts()
        {
            var townNav = new AlertNavBounds(0f, 0f, 0f, 100f, 40f, 100f);

            var inside = new AlertVec3(40f, 5f, 60f);
            var clampedInside = townNav.ClampTarget(inside);
            AssertEx.Equal(40f, clampedInside.X, "inside blast X preserved");
            AssertEx.Equal(60f, clampedInside.Z, "inside blast Z preserved");

            // AGS grenade landing 8m outside the town's north-west navmesh edge
            var outside = new AlertVec3(-8f, 5f, 50f);
            var clampedOutside = townNav.ClampTarget(outside, insetMeters: 0.5f);
            AssertEx.Equal(true, townNav.Contains(clampedOutside), "clamped outside blast lies strictly inside town navmesh");
            AssertEx.Equal(0.5f, clampedOutside.X, "clamped X sits at town edge facing blast");
            AssertEx.Equal(50f, clampedOutside.Z, "clamped Z preserves lateral alignment");
        }

        private static void TestConfigToggleAndDisableList()
        {
            var cfg = new GreenZoneModExtensionsConfiguration();
            cfg.LoadDefaults();
            AssertEx.Equal(true, cfg.IsModuleEnabled("explosion-zombie-alert"), "enabled by default");

            cfg.EnableExplosionZombieAlert = false;
            AssertEx.Equal(false, cfg.IsModuleEnabled("explosion-zombie-alert"), "disabled via XML flag");

            cfg.EnableExplosionZombieAlert = true;
            cfg.DisabledModules.Add("explosion-zombie-alert");
            AssertEx.Equal(false, cfg.IsModuleEnabled("explosion-zombie-alert"), "disabled via DisabledModules list");
        }

        private sealed class FakeAlertAdapter : IExplosionZombieAlertAdapter
        {
            public List<(AlertVec3 Center, float Radius)> Calls { get; } = new List<(AlertVec3, float)>();

            public int BroadcastExplosionAlert(AlertVec3 center, float radiusMeters)
            {
                Calls.Add((center, radiusMeters));
                return 5;
            }
        }
    }
}
