using System.Collections.Generic;
using System.IO;
using GreenZone.ModExtensions.Configuration;
using GreenZone.ModExtensions.Modules.VehicleRaidProtection;

namespace GreenZone.ModExtensions.Tests
{
    internal static class VehicleRaidProtectionTests
    {
        public static void RunAll()
        {
            TestDefaultConfigAllowsOnlyPlanesAndRoundtrips();
            TestGroundVehiclesAndHelicoptersBlockDoorsAndStructuresButDamageMetalPlate1091();
            TestConfigurableAllowedEnginesAndSpecificVehicleIds();
            TestJumpOutMidFlightAndServerExplosionScopeProtection();
            TestAuditFixes_PistolAfterRocketDoesNotClearAttribution_CorruptConfigFailsClosed_NonExplosiveTurretBullets();
            TestAstraR2Fixes_ExactBulletImpactAndDestroyedProjectileCleanup_AndZeroWindowFailsClosed();
            TestInfantryC4GrenadesAndHandheldWeaponsNeverBlocked();
            TestRootPluginConfigToggle();
        }

        private static void TestDefaultConfigAllowsOnlyPlanesAndRoundtrips()
        {
            using var temp = new TempDirectoryScope("raid_prot");
            var host = new RecordingHost(temp.DirectoryPath);
            var store = new VehicleRaidProtectionConfigStore(temp.DirectoryPath, "vehicle-raid-protection");

            var cfg = store.LoadOrCreate(host);
            AssertEx.Require(File.Exists(store.ConfigFilePath), "vehicle-raid-protection config auto-created");
            AssertEx.Equal(1, cfg.AllowedRaidVehicleEngines.Count, "default allows 1 vehicle engine type");
            AssertEx.Equal("PLANE", cfg.AllowedRaidVehicleEngines[0], "default allowed engine is PLANE");
            AssertEx.Equal(0, cfg.AllowedRaidVehicleIds.Count, "default explicit vehicle ID list is empty");
            AssertEx.Require(cfg.AllowDamageToVulnerableBarricades, "default allows damage to vulnerable barricades (e.g. 1091 Large Metal Plate)");
            AssertEx.Require(!cfg.AllowDamageToVulnerableStructures, "default blocks damage to all player structures");

            // Admin customizes engines to add HELICOPTER + specific tank ID 19002.
            cfg.AllowedRaidVehicleEngines.Add("helicopter");
            cfg.AllowedRaidVehicleEngines.Add("plane"); // duplicate case-insensitive should deduplicate
            cfg.AllowedRaidVehicleIds.Add(19002);
            store.Save(cfg, host);

            var reloaded = store.LoadOrCreate(host);
            AssertEx.Equal(2, reloaded.AllowedRaidVehicleEngines.Count, "deduplicated engine list survives roundtrip");
            AssertEx.Require(reloaded.IsVehicleAllowedToRaid("PLANE", 5660), "A-10 plane allowed");
            AssertEx.Require(reloaded.IsVehicleAllowedToRaid("HELICOPTER", 12003), "heli allowed after admin edit");
            AssertEx.Require(reloaded.IsVehicleAllowedToRaid("CAR", 19002), "explicit tank ID 19002 allowed");
            AssertEx.Require(!reloaded.IsVehicleAllowedToRaid("CAR", 18995), "other tanks remain blocked");
        }

        private static void TestGroundVehiclesAndHelicoptersBlockDoorsAndStructuresButDamageMetalPlate1091()
        {
            var policy = new VehicleRaidProtectionPolicy(VehicleRaidProtectionConfig.CreateDefault());

            var plane = new VehicleDamageSource("PLANE", 5660, isVehicleSource: true);
            var tank = new VehicleDamageSource("CAR", 18995, isVehicleSource: true);
            var heli = new VehicleDamageSource("HELICOPTER", 12003, isVehicleSource: true);

            // Planes can raid EVERYTHING: metal doors (!vulnerable), metal walls (!vulnerable), wood, 1091 plate.
            AssertEx.Require(policy.ShouldAllowBarricadeDamage(plane, barricadeIsVulnerable: false), "Plane damages Metal Door 378");
            AssertEx.Require(policy.ShouldAllowBarricadeDamage(plane, barricadeIsVulnerable: true), "Plane damages Metal Plate 1091");
            AssertEx.Require(policy.ShouldAllowStructureDamage(plane, structureIsVulnerable: false), "Plane damages Metal Wall 371");
            AssertEx.Require(policy.ShouldAllowStructureDamage(plane, structureIsVulnerable: true), "Plane damages Wood Wall");

            // Tanks/BMPs (CAR) & Helicopters CANNOT damage Metal Door 378 (!vulnerable) or ANY structure!
            AssertEx.Require(!policy.ShouldAllowBarricadeDamage(tank, barricadeIsVulnerable: false), "Tank BLOCKED from Metal Door 378 / Locker / Safe");
            AssertEx.Require(!policy.ShouldAllowStructureDamage(tank, structureIsVulnerable: false), "Tank BLOCKED from Metal Wall 371");
            AssertEx.Require(!policy.ShouldAllowStructureDamage(tank, structureIsVulnerable: true), "Tank BLOCKED from Wood Wall");
            AssertEx.Require(!policy.ShouldAllowBarricadeDamage(heli, barricadeIsVulnerable: false), "Heli BLOCKED from Metal Door 378");
            AssertEx.Require(!policy.ShouldAllowStructureDamage(heli, structureIsVulnerable: false), "Heli BLOCKED from Metal Wall 371");

            // Tanks/BMPs & Helicopters CAN damage vulnerable barricades like 1091 Large Metal Plate!
            AssertEx.Require(policy.ShouldAllowBarricadeDamage(tank, barricadeIsVulnerable: true), "Tank ALLOWED on Large Metal Plate 1091 (vulnerable)");
            AssertEx.Require(policy.ShouldAllowBarricadeDamage(heli, barricadeIsVulnerable: true), "Heli ALLOWED on Large Metal Plate 1091 (vulnerable)");
        }

        private static void TestConfigurableAllowedEnginesAndSpecificVehicleIds()
        {
            var cfg = VehicleRaidProtectionConfig.CreateDefault();
            cfg.AllowedRaidVehicleEngines = new List<string> { "plane", "heli", "boat" };
            cfg.AllowedRaidVehicleIds = new List<ushort> { 47728 }; // Stryker M1129 MC explicitly whitelisted
            cfg.Normalize();

            var policy = new VehicleRaidProtectionPolicy(cfg);
            AssertEx.Require(policy.ShouldAllowBarricadeDamage(new VehicleDamageSource("HELICOPTER", 12003, true), false), "Normalized 'heli' allows HELICOPTER raiding");
            AssertEx.Require(policy.ShouldAllowStructureDamage(new VehicleDamageSource("BOAT", 900, true), false), "BOAT allowed when configured");
            AssertEx.Require(policy.ShouldAllowStructureDamage(new VehicleDamageSource("CAR", 47728, true), false), "Explicitly whitelisted vehicle ID 47728 allowed");
            AssertEx.Require(!policy.ShouldAllowStructureDamage(new VehicleDamageSource("CAR", 18994, true), false), "Non-whitelisted BMP-3 still blocked");
        }

        private static void TestJumpOutMidFlightAndServerExplosionScopeProtection()
        {
            var policy = new VehicleRaidProtectionPolicy(VehicleRaidProtectionConfig.CreateDefault());
            const ulong gunnerId = 76561198000011111UL;

            // 1. Gunner fires tank cannon at t=100s and jumps out before rocket/shell hits at t=105s.
            policy.RecordTurretShot(gunnerId, "CAR", 18995, nowSeconds: 100d);
            var resolved = policy.ResolveDamageSource(
                gunnerId,
                RaidDamageOriginKind.RocketExplosion,
                liveSeatedTurretSource: VehicleDamageSource.None,
                liveSeatedAnyVehicleSource: VehicleDamageSource.None,
                nowSeconds: 105d);
            AssertEx.Require(resolved.IsVehicleSource && resolved.EngineName == "CAR" && resolved.VehicleAssetId == 18995,
                "Jump-out-mid-flight still attributes rocket explosion to CAR 18995");
            AssertEx.Require(!policy.ShouldAllowBarricadeDamage(resolved, barricadeIsVulnerable: false),
                "Jump-out tank shot still blocked against Metal Door 378");

            // After player fires an infantry weapon (ClearPlayer), stale tank attribution disappears immediately.
            policy.ClearPlayer(gunnerId);
            var afterInfantry = policy.ResolveDamageSource(
                gunnerId,
                RaidDamageOriginKind.RocketExplosion,
                VehicleDamageSource.None,
                VehicleDamageSource.None,
                nowSeconds: 106d);
            AssertEx.Require(!afterInfantry.IsVehicleSource, "Infantry RPG after ClearPlayer is not treated as vehicle shot");

            // 2. Server-authoritative explosion scope (Mortar / Guided ATGM) attributes exact engine even after exit/destruction.
            var allowedInsideCarScope = true;
            var allowedInsidePlaneScope = false;
            VehicleExplosionScopeContext.Execute("CAR", 47728, () =>
            {
                var src = policy.ResolveDamageSource(gunnerId, RaidDamageOriginKind.RocketExplosion, VehicleDamageSource.None, VehicleDamageSource.None, 200d);
                allowedInsideCarScope = policy.ShouldAllowBarricadeDamage(src, barricadeIsVulnerable: false);
            });
            VehicleExplosionScopeContext.Execute("PLANE", 5606, () =>
            {
                var src = policy.ResolveDamageSource(gunnerId, RaidDamageOriginKind.RocketExplosion, VehicleDamageSource.None, VehicleDamageSource.None, 200d);
                allowedInsidePlaneScope = policy.ShouldAllowStructureDamage(src, structureIsVulnerable: false);
            });
            AssertEx.Require(!allowedInsideCarScope, "Mortar/ATGM scope from CAR blocks Metal Door 378");
            AssertEx.Require(allowedInsidePlaneScope, "Guided missile scope from PLANE allows Metal Wall raiding");
            AssertEx.Require(!VehicleExplosionScopeContext.TryGetCurrent(out _), "Explosion scope stack cleans up after Execute");
        }

        private static void TestAuditFixes_PistolAfterRocketDoesNotClearAttribution_CorruptConfigFailsClosed_NonExplosiveTurretBullets()
        {
            // P0-1: Gunner fires helicopter NAR rockets, exits, and fires an infantry pistol/rifle -> ClearPlayerBulletShot
            // MUST NOT erase recentTurretProjectileShots so airborne vehicle rockets remain blocked against Metal Doors/Safes!
            var policy = new VehicleRaidProtectionPolicy(VehicleRaidProtectionConfig.CreateDefault());
            const ulong pilotId = 76561198000099991UL;

            policy.RecordTurretProjectileShot(pilotId, "HELICOPTER", 12003, nowSeconds: 100d);
            policy.ClearPlayerBulletShot(pilotId); // player jumped out and fired a pistol!

            var resolvedRocket = policy.ResolveDamageSource(
                pilotId,
                RaidDamageOriginKind.RocketExplosion,
                VehicleDamageSource.None,
                VehicleDamageSource.None,
                nowSeconds: 103d);
            AssertEx.Require(resolvedRocket.IsVehicleSource && resolvedRocket.EngineName == "HELICOPTER" && resolvedRocket.VehicleAssetId == 12003,
                "P0-1: Firing a pistol mid-flight does NOT clear airborne vehicle rocket raid attribution");
            AssertEx.Require(!policy.ShouldAllowBarricadeDamage(resolvedRocket, barricadeIsVulnerable: false),
                "P0-1: Airborne heli NAR still blocked against Metal Door 378 after pistol shot");

            // P2-2: Non-explosive heavy MG turret bullet (Useable_Gun) arriving after gunner exits turret is still attributed!
            policy.RecordTurretBulletShot(pilotId, "CAR", 403, nowSeconds: 120d);
            var resolvedBullet = policy.ResolveDamageSource(
                pilotId,
                RaidDamageOriginKind.VehicleTurretGun,
                VehicleDamageSource.None,
                VehicleDamageSource.None,
                nowSeconds: 120.5d);
            AssertEx.Require(resolvedBullet.IsVehicleSource && resolvedBullet.VehicleAssetId == 403,
                "P2-2: Non-explosive turret bullet arriving after exit stays attributed to vehicle");

            // P2-1 & P1-G: Corrupted syntax OR invalid schema JSON fails CLOSED (0 allowed engines, no silent PLANE fallback)!
            foreach (var badJson in new[]
            {
                "{ broken json !!!",
                "{}",
                "{\"allowedRaidVehicleEngines\": null}",
                "{\"allowedRaidVehicleEngines\": \"CAR\"}",
                "{\"allowedRaidVehicleEngines\": [\"PLANE\"], \"recentTurretShotWindowSeconds\": -5}"
            })
            {
                using var temp = new TempDirectoryScope("raid_corrupt");
                var host = new RecordingHost(temp.DirectoryPath);
                var store = new VehicleRaidProtectionConfigStore(temp.DirectoryPath, "vehicle-raid-protection");
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);
                File.WriteAllText(store.ConfigFilePath, badJson);
                var failClosed = store.LoadOrCreate(host);
                AssertEx.Equal(0, failClosed.AllowedRaidVehicleEngines.Count, $"P1-G: Invalid raid config '{badJson}' fails closed");
                AssertEx.Require(!failClosed.IsVehicleAllowedToRaid("PLANE", 5660), $"P1-G: Even PLANE blocked on '{badJson}'");
            }

            // P0-A: Gunner fires rocket from disallowed HELICOPTER, then hops into allowed PLANE turret mid-flight!
            // Recorded projectile origin MUST take priority over liveSeatedTurretSource (no laundering)!
            const ulong swapperId = 76561198000099992UL;
            policy.RecordTurretProjectileShot(swapperId, "HELICOPTER", 12003, nowSeconds: 200d);
            var planeTurret = new VehicleDamageSource("PLANE", 5660, isVehicleSource: true);
            var swappedRes = policy.ResolveDamageSource(
                swapperId,
                RaidDamageOriginKind.RocketExplosion,
                liveSeatedTurretSource: planeTurret,
                liveSeatedAnyVehicleSource: planeTurret,
                nowSeconds: 202d);
            AssertEx.Require(swappedRes.IsVehicleSource && swappedRes.EngineName == "HELICOPTER",
                "P0-A: Re-seating into allowed PLANE mid-flight cannot launder airborne HELICOPTER rocket");
            AssertEx.Require(!policy.ShouldAllowBarricadeDamage(swappedRes, barricadeIsVulnerable: false),
                "P0-A: Laundered HELICOPTER->PLANE rocket still blocked on Metal Door 378");

            // P0-A overlapping rockets: even if player fires a second rocket from PLANE while HELICOPTER rocket is airborne -> conservative block!
            policy.RecordTurretProjectileShot(swapperId, "PLANE", 5660, nowSeconds: 202.5d);
            var overlapRes = policy.ResolveDamageSource(swapperId, RaidDamageOriginKind.RocketExplosion, planeTurret, planeTurret, 203d);
            AssertEx.Require(overlapRes.EngineName == "HELICOPTER", "P0-A: Overlapping HELICOPTER + PLANE airborne rockets resolve conservatively");

            // P0-A reverse case: player fires infantry handheld RPG, THEN enters disallowed CAR turret -> must NOT be falsely blocked!
            const ulong infantryId = 76561198000099993UL;
            policy.RecordInfantryProjectileShot(infantryId, nowSeconds: 300d);
            var tankTurret = new VehicleDamageSource("CAR", 18995, isVehicleSource: true);
            var infRes = policy.ResolveDamageSource(infantryId, RaidDamageOriginKind.RocketExplosion, tankTurret, tankTurret, 302d);
            AssertEx.Require(!infRes.IsVehicleSource, "P0-A: Infantry RPG fired before entering tank turret is not falsely blocked");
        }

        private static void TestAstraR2Fixes_ExactBulletImpactAndDestroyedProjectileCleanup_AndZeroWindowFailsClosed()
        {
            var policy = new VehicleRaidProtectionPolicy(VehicleRaidProtectionConfig.CreateDefault());
            const ulong playerId = 76561198000099994UL;

            // P1-NEW-1 (Bullets): Gunner fires disallowed BTR-90 turret bullet at t=100s, exits, and shoots an infantry
            // raiding rifle/explosive round at t=103s -> exact BulletInfo impact overrides stale 20s bullet history!
            policy.RecordTurretBulletShot(playerId, "CAR", 403, nowSeconds: 100d);
            policy.RecordExactImpactingBullet(playerId, VehicleDamageSource.None, nowSeconds: 103d);

            var infGunRes = policy.ResolveDamageSource(
                playerId, RaidDamageOriginKind.VehicleTurretGun, VehicleDamageSource.None, VehicleDamageSource.None, nowSeconds: 103d);
            AssertEx.Require(!infGunRes.IsVehicleSource, "P1-NEW-1: Infantry gun hit after turret shot is NOT falsely blocked for 20s");
            AssertEx.Require(policy.ShouldAllowStructureDamage(infGunRes, structureIsVulnerable: false), "P1-NEW-1: Infantry gun allowed on structure");

            var infExplRes = policy.ResolveDamageSource(
                playerId, RaidDamageOriginKind.BulletExplosion, VehicleDamageSource.None, VehicleDamageSource.None, nowSeconds: 103d);
            AssertEx.Require(!infExplRes.IsVehicleSource, "P1-NEW-1: Infantry explosive bullet after turret shot is NOT falsely blocked for 20s");

            // Meanwhile, if an airborne disallowed turret bullet actually impacts next, its own BulletInfo tags exact CAR 403 -> BLOCKED!
            policy.RecordExactImpactingBullet(playerId, new VehicleDamageSource("CAR", 403, true), nowSeconds: 103.05d);
            var turretExplRes = policy.ResolveDamageSource(
                playerId, RaidDamageOriginKind.BulletExplosion, VehicleDamageSource.None, VehicleDamageSource.None, nowSeconds: 103.05d);
            AssertEx.Require(turretExplRes.IsVehicleSource && turretExplRes.VehicleAssetId == 403, "P1-NEW-1: Airborne turret BulletInfo impact still resolves to CAR 403");
            AssertEx.Require(!policy.ShouldAllowBarricadeDamage(turretExplRes, barricadeIsVulnerable: false), "P1-NEW-1: Airborne turret bullet still blocked on Metal Door 378");

            // P1-NEW-1 (Projectiles): Two airborne helicopter rockets (7001, 7002); removing 7001 keeps 7002 active,
            // and removing 7002 clears disallowed history immediately so a subsequent infantry RPG is NOT blocked for 20s!
            const ulong rocketPlayer = 76561198000099995UL;
            policy.RecordTurretProjectileShot(rocketPlayer, "HELICOPTER", 12003, nowSeconds: 200d, projectileInstanceId: 7001);
            policy.RecordTurretProjectileShot(rocketPlayer, "HELICOPTER", 12003, nowSeconds: 200.2d, projectileInstanceId: 7002);
            policy.RecordInfantryProjectileShot(rocketPlayer, nowSeconds: 201d);

            policy.RemoveProjectileShot(rocketPlayer, 7001);
            var stillOneAirborne = policy.ResolveDamageSource(
                rocketPlayer, RaidDamageOriginKind.RocketExplosion, VehicleDamageSource.None, VehicleDamageSource.None, nowSeconds: 201.5d);
            AssertEx.Require(stillOneAirborne.IsVehicleSource && stillOneAirborne.EngineName == "HELICOPTER",
                "P1-NEW-1: Removing one destroyed rocket preserves second still-airborne helicopter rocket");

            policy.RemoveProjectileShot(rocketPlayer, 7002);
            var afterAllDestroyed = policy.ResolveDamageSource(
                rocketPlayer, RaidDamageOriginKind.RocketExplosion, VehicleDamageSource.None, VehicleDamageSource.None, nowSeconds: 202d);
            AssertEx.Require(!afterAllDestroyed.IsVehicleSource,
                "P1-NEW-1: Once all turret projectiles are destroyed/removed, infantry RPG resolves to None immediately (not blocked 20s)");
            AssertEx.Require(policy.ShouldAllowBarricadeDamage(afterAllDestroyed, barricadeIsVulnerable: false),
                "P1-NEW-1: Infantry RPG allowed immediately after prior turret rockets finished");

            // P2: recentTurretShotWindowSeconds == 0 MUST fail CLOSED!
            using var zeroTemp = new TempDirectoryScope("raid_zero_win");
            var zeroHost = new RecordingHost(zeroTemp.DirectoryPath);
            var zeroStore = new VehicleRaidProtectionConfigStore(zeroTemp.DirectoryPath, "vehicle-raid-protection");
            Directory.CreateDirectory(Path.GetDirectoryName(zeroStore.ConfigFilePath)!);
            File.WriteAllText(zeroStore.ConfigFilePath, "{\"allowedRaidVehicleEngines\": [\"PLANE\"], \"recentTurretShotWindowSeconds\": 0}");
            var zeroCfg = zeroStore.LoadOrCreate(zeroHost);
            AssertEx.Equal(0, zeroCfg.AllowedRaidVehicleEngines.Count, "P2: recentTurretShotWindowSeconds == 0 fails closed");
            AssertEx.Require(!zeroCfg.IsVehicleAllowedToRaid("PLANE", 5660), "P2: PLANE blocked when window is zero");
        }

        private static void TestInfantryC4GrenadesAndHandheldWeaponsNeverBlocked()
        {
            var policy = new VehicleRaidProtectionPolicy(VehicleRaidProtectionConfig.CreateDefault());
            const ulong raiderId = 76561198000022222UL;
            var seatedInCar = new VehicleDamageSource("CAR", 403, isVehicleSource: true);

            // Player plants C4, hops into BTR-90 for cover, and detonates C4 -> Charge_Explosion MUST NOT be blocked!
            var c4Source = policy.ResolveDamageSource(
                raiderId,
                RaidDamageOriginKind.InfantryExplosiveOrTool,
                liveSeatedTurretSource: seatedInCar,
                liveSeatedAnyVehicleSource: seatedInCar,
                nowSeconds: 50d);
            AssertEx.Require(!c4Source.IsVehicleSource, "C4/Grenade origin is never attributed to a vehicle");
            AssertEx.Require(policy.ShouldAllowStructureDamage(c4Source, structureIsVulnerable: false), "C4 damages Metal Wall");
            AssertEx.Require(policy.ShouldAllowBarricadeDamage(c4Source, barricadeIsVulnerable: false), "C4 damages Metal Door");

            // Passenger shooting handheld RPG (liveSeatedTurretSource == None, liveSeatedAnyVehicleSource == CAR) is NOT a vehicle turret.
            var passengerRpg = policy.ResolveDamageSource(
                raiderId,
                RaidDamageOriginKind.RocketExplosion,
                liveSeatedTurretSource: VehicleDamageSource.None,
                liveSeatedAnyVehicleSource: seatedInCar,
                nowSeconds: 51d);
            AssertEx.Require(!passengerRpg.IsVehicleSource, "Handheld RPG from passenger seat is not blocked as vehicle turret");
        }

        private static void TestRootPluginConfigToggle()
        {
            var cfg = new GreenZoneModExtensionsConfiguration();
            cfg.LoadDefaults();
            AssertEx.Require(cfg.EnableVehicleRaidProtection, "EnableVehicleRaidProtection defaults to true");
            AssertEx.Require(cfg.IsModuleEnabled("vehicle-raid-protection"), "module enabled by default");

            cfg.EnableVehicleRaidProtection = false;
            AssertEx.Require(!cfg.IsModuleEnabled("vehicle-raid-protection"), "module disabled when toggle is false");
        }
    }
}
