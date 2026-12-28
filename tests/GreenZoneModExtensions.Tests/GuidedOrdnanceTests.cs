using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GreenZone.ModExtensions.Modules.GuidedOrdnance;
using GreenZone.ModExtensions.Modules.VehicleBallistics;

namespace GreenZone.ModExtensions.Tests
{
    internal static class GuidedOrdnanceTests
    {
        private const ulong GunnerId = 76561198000010001UL;
        private const ulong PilotId = 76561198000010002UL;
        private const ulong TargetPilotId = 76561198000020001UL;
        private const ulong TargetGunnerId = 76561198000020002UL;
        private const ulong TargetPassengerId = 76561198000020003UL;

        public static void RunAll()
        {
            TestConfigDefaultRoundtripMigrationAndKeyParsing();
            TestSam8SecondLockTimerAndInstantResetOnOcclusionOrExit();
            TestSamAircraftOnlyRejectsCarsAndBoats();
            TestDigitalHudClosingBracketsVsAudioOnlyIglaAndDistinctUsaRuTones();
            TestPilotSeatVSwitchForViperSidewinderAndAtgmGuidanceDrop();
            TestHelicopterFlaresApplyToAllAndFutureHelisProximityDivertSeatRestrictionAndRearm();
            TestSmokeScreenSalvoDedupeBloomDelayAndBreaksBothSamAndAtgm();
            TestAtgmShiftToggleModeSaclosSteeringAndInflightTrail();
            TestArmingDistancePreventsSelfDetonationAndFiniteDifferenceVelocityLead();
            TestHelicopterCockpitWarningSystemRwrSpo15MissileAndLowHealth();
            TestPlanesAndVanillaAircraftFlares20sCooldownAndRwr();
            TestGroundArmorAtgmLwrBeamAndIncomingMissileWarningAndSmokeSilence();
            TestTwoConeBoresightVsUncagedGimbalAndBehindBackDrop();
            TestOpusReview2FixesNoBoomerangAtgmReacquireAndSafeDefaults();
            TestAstraR2ProxFuseDetonatesAtProxPointAndRequiresClearLosToTarget();
            TestSplitLockTimersClassMatrixAndZeroIdAutoClassification();
            TestAstraR3Fixes_DisabledProfileAndFailClosed_PreLaunchFlares_InPlaceV3Migration_AndP2s();
            TestPlaytest4UnifiedAdsLockAllClassesZeroShiftConflictAndBtr90Konkurs();
            TestPlaytest4CleanLockAudioZeroOverlapCadenceAndImmediateStop();
            TestPlaytest4SpaceJumpFlareKeyAndBoardingHint();
            TestCarbonP12_GuidedOrdnanceV4ToV5MigrationPreservesCustomAndUpgradesDefaults();
            TestCarbonP23_HudClearsOnDigitalToAudioOnlySwitchAndEffectiveFlareKeyLabels();
            TestPlaytest4V35_PilotOnlyFlaresOnApacheAndViperWithReliableVfx();
            TestPlaytest4V35_ApacheViperGunnerAndLinebackerStingerHudZeroDistanceZeroFlightTime();
            TestPlaytest4V35_DeadAndExplodedVehiclesBlockedFromSamAndAtgmLockAndBreakMidFlight();
            TestPlaytest4V35_UnifiedLiveLaserRangefinderAllFcsAndGuidedZeroSpamAndTeardown();
            TestPlaytest4V35_GuidedOrdnanceV5ToV6MigrationPilotOnlyFlaresAndLrfBackfill();
            TestPlaytest4V35_AllAtgmsPlainLmbAlwaysSaclosWithoutRmbAndV6ToV7Migration();
            TestAstraFixes_A1SendFail_A2UnresolvedSeat_A3ContextBinding_A4FailClosedLrf_A5IdempotentMigrations_A12AimCache();
            TestPlaytest5_FlareNotificationsZeroBoardingSpamDeployAndSeatedRearmOnly();
            TestPlaytest5_LodVisibilityLockRangeCapsAndStrictSeekerCones();
            TestPlaytest5_V7ToV8ConfigMigrationAndIdempotency();
            TestPlaytest5_PerVehiclePerSeatElectronicLrfGatingExcludes11990AndMechanicalMounts();
            TestPlaytest5_StaggeredLiveHullFlareRippleWithVelocityInheritanceAndDestroyCleanup();
            TestPlaytest5_V8ToV9MigrationAndStrictFailClosedLrfContract();
            TestPlaytest6V37_AtgmDamageAlignmentAndV9ToV10MigrationAndStrykerSmokeLrfContract();
            TestPlaytest7V38_Tow2AndAllAtgmsPointBlankDetonationSelfIgnoreSpawnBacktrackAndV10ToV11Migration();
            TestPlaytest7V38_WeaponZoomSplitsLrfRulesAndV11ToV12Migration();
            TestPlaytest7V38_SamRebalanceAndV12ToV13Migration();
            TestPlaytest8V39_Lav25LwrCoaxLrfAndStrykerMgsCrowsLrfV13ToV14Migration();
            TestPlaytest9V40_ReliableImmediateAircraftRwrSpo15AudioAndChatOnStingerLock();
            TestPlaytest9V40_FastClimbingMi24PFlaresBreakStingerLockStopAudioAndSuppressRelockFor45Seconds();
            TestPlaytest9V40_ModernGroundLwrMatrixImmediateAlertsAndColdWarExclusion();
            TestPlaytest9V40_SchemaV14ToV15MigrationAndRoundtripPreservesCustomOperatorSettings();
            TestPlaytest9V40_ManpadsProxFuseDetonatesAtTargetCenterFullSamDamageAndWallBlock();
            TestV42_SchemaV15ToV16MissileSpeedRebalanceAndPreservation();
            TestV42_CrossingTargetInterceptsNoGimbalDropAtRebalancedSpeeds();
            TestV42_TailChaseInterceptsFleeingAircraftWithinScaledFlightRange();
            TestV42_DivertedIrSamAntiBoomerangDropsGuidanceAfterPassingFallingFlare();
            TestStaticSourceContractNoHarmonyNoReflection();
        }

        private static void TestV42_SchemaV15ToV16MissileSpeedRebalanceAndPreservation()
        {
            using var temp = new TempDirectoryScope("guided-ordnance-v16-speeds");
            var host = new RecordingHost(temp.DirectoryPath);
            var store = new GuidedOrdnanceConfigStore(temp.DirectoryPath);

            // Seed a legacy v15 config with pre-v42 high speeds, legacy tight gimbals, and custom operator overrides
            var legacy = GuidedOrdnanceConfig.CreateDefault();
            legacy.SchemaVersion = 15;
            legacy.ClassMatrix.AaManpads.DefaultMissileSpeedMps = 265f;
            legacy.ClassMatrix.AaManpads.DefaultTrackingGimbalHalfAngleDeg = 18f;
            legacy.ClassMatrix.AaVehicle.DefaultMissileSpeedMps = 285f;
            legacy.ClassMatrix.AaVehicle.DefaultTrackingGimbalHalfAngleDeg = 24f;
            legacy.ClassMatrix.AtHandheld.DefaultMissileSpeedMps = 199f; // custom operator class speed override!
            legacy.ClassMatrix.AtGroundVehicle.DefaultMissileSpeedMps = 205f;
            legacy.ClassMatrix.AgmAirAntiHeli.DefaultMissileSpeedMps = 220f;
            legacy.ClassMatrix.AgmAirAntiHeli.DefaultTrackingGimbalHalfAngleDeg = 22f;
            foreach (var w in legacy.Weapons)
            {
                if (w.ProfileId == "manpads_stinger_fim92_sam") { w.MissileSpeedMps = 270f; w.TrackingGimbalHalfAngleDeg = 18f; }
                else if (w.ProfileId == "manpads_igla_9k38_sam") { w.MissileSpeedMps = 260f; w.TrackingGimbalHalfAngleDeg = 18f; }
                else if (w.ProfileId == "uaz452_igla_sam") { w.MissileSpeedMps = 260f; w.TrackingGimbalHalfAngleDeg = 18f; }
                else if (w.ProfileId == "tunguska_9m311_sam") { w.MissileSpeedMps = 300f; w.TrackingGimbalHalfAngleDeg = 22f; }
                else if (w.ProfileId == "avenger_stinger_sam") { w.MissileSpeedMps = 270f; w.TrackingGimbalHalfAngleDeg = 22f; }
                else if (w.ProfileId == "lav_ad_stinger_sam") { w.MissileSpeedMps = 270f; w.TrackingGimbalHalfAngleDeg = 31f; } // custom gimbal override!
                else if (w.ProfileId == "viper_aim9_sidewinder_sam") { w.MissileSpeedMps = 340f; w.TrackingGimbalHalfAngleDeg = 38f; }
                else if (w.ProfileId == "shturm_v_9m114_atgm") { w.MissileSpeedMps = 220f; w.TrackingGimbalHalfAngleDeg = 22f; }
                else if (w.ProfileId == "konkurs_9m113_atgm") w.MissileSpeedMps = 185f;
                else if (w.ProfileId == "agm114_hellfire_atgm") w.MissileSpeedMps = 240f;
                else if (w.ProfileId == "tow2_digital_atgm") w.MissileSpeedMps = 177f; // custom operator override!
            }
            var rawLegacyJson = GuidedOrdnanceConfigStore.Serialize(legacy);
            AssertEx.Require(rawLegacyJson.Contains("\"defaultMissileSpeedMps\": 265"), "ClassRuleToJson serializes defaultMissileSpeedMps (265)");
            AssertEx.Require(rawLegacyJson.Contains("\"defaultMissileSpeedMps\": 199"), "ClassRuleToJson serializes custom defaultMissileSpeedMps (199)");
            AssertEx.Require(rawLegacyJson.Contains("\"defaultTrackingGimbalHalfAngleDeg\": 18"), "ClassRuleToJson serializes defaultTrackingGimbalHalfAngleDeg (18)");

            // Verify Parse() faithfully reads defaultMissileSpeedMps & defaultTrackingGimbalHalfAngleDeg from JSON BEFORE migration!
            var parsedBeforeMig = GuidedOrdnanceConfigStore.Parse(rawLegacyJson);
            AssertEx.Equal(265f, parsedBeforeMig.ClassMatrix.AaManpads.DefaultMissileSpeedMps, "ApplyClassRule parses defaultMissileSpeedMps (265)");
            AssertEx.Equal(199f, parsedBeforeMig.ClassMatrix.AtHandheld.DefaultMissileSpeedMps, "ApplyClassRule parses custom defaultMissileSpeedMps (199)");
            AssertEx.Equal(18f, parsedBeforeMig.ClassMatrix.AaManpads.DefaultTrackingGimbalHalfAngleDeg, "ApplyClassRule parses defaultTrackingGimbalHalfAngleDeg (18)");

            Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);
            File.WriteAllText(store.ConfigFilePath, rawLegacyJson);

            var migrated = store.LoadOrCreate(host);
            AssertEx.Equal(16, migrated.SchemaVersion, "v15 -> v16 bumped schema version");
            AssertEx.Equal(125f, migrated.ClassMatrix.AaManpads.DefaultMissileSpeedMps, "AaManpads default speed migrated 265 -> 125");
            AssertEx.Equal(40f, migrated.ClassMatrix.AaManpads.DefaultTrackingGimbalHalfAngleDeg, "AaManpads default gimbal migrated 18 -> 40");
            AssertEx.Equal(135f, migrated.ClassMatrix.AaVehicle.DefaultMissileSpeedMps, "AaVehicle default speed migrated 285 -> 135");
            AssertEx.Equal(40f, migrated.ClassMatrix.AaVehicle.DefaultTrackingGimbalHalfAngleDeg, "AaVehicle default gimbal migrated 24 -> 40");
            AssertEx.Equal(199f, migrated.ClassMatrix.AtHandheld.DefaultMissileSpeedMps, "Custom operator ClassMatrix speed override (199 m/s) MUST be preserved");
            AssertEx.Equal(85f, migrated.ClassMatrix.AtGroundVehicle.DefaultMissileSpeedMps, "AtGroundVehicle default speed migrated 205 -> 85");
            AssertEx.Equal(100f, migrated.ClassMatrix.AgmAirAntiHeli.DefaultMissileSpeedMps, "AgmAirAntiHeli default speed migrated 220 -> 100");
            AssertEx.Equal(32f, migrated.ClassMatrix.AgmAirAntiHeli.DefaultTrackingGimbalHalfAngleDeg, "AgmAirAntiHeli default gimbal migrated 22 -> 32");
            AssertEx.Equal(130f, migrated.Weapons.First(w => w.ProfileId == "manpads_stinger_fim92_sam").MissileSpeedMps, "Stinger 270 -> 130 m/s");
            AssertEx.Equal(40f, migrated.Weapons.First(w => w.ProfileId == "manpads_stinger_fim92_sam").TrackingGimbalHalfAngleDeg, "Stinger gimbal 18 -> 40 deg");
            AssertEx.Equal(120f, migrated.Weapons.First(w => w.ProfileId == "manpads_igla_9k38_sam").MissileSpeedMps, "Igla 260 -> 120 m/s");
            AssertEx.Equal(40f, migrated.Weapons.First(w => w.ProfileId == "manpads_igla_9k38_sam").TrackingGimbalHalfAngleDeg, "Igla gimbal 18 -> 40 deg");
            AssertEx.Equal(40f, migrated.Weapons.First(w => w.ProfileId == "uaz452_igla_sam").TrackingGimbalHalfAngleDeg, "UAZ-452 Igla gimbal 18 -> 40 deg");
            AssertEx.Equal(140f, migrated.Weapons.First(w => w.ProfileId == "tunguska_9m311_sam").MissileSpeedMps, "Tunguska 9M311 300 -> 140 m/s");
            AssertEx.Equal(40f, migrated.Weapons.First(w => w.ProfileId == "tunguska_9m311_sam").TrackingGimbalHalfAngleDeg, "Tunguska gimbal 22 -> 40 deg");
            AssertEx.Equal(40f, migrated.Weapons.First(w => w.ProfileId == "avenger_stinger_sam").TrackingGimbalHalfAngleDeg, "Avenger gimbal 22 -> 40 deg");
            AssertEx.Equal(31f, migrated.Weapons.First(w => w.ProfileId == "lav_ad_stinger_sam").TrackingGimbalHalfAngleDeg, "Custom operator gimbal override (31 deg) MUST be preserved");
            AssertEx.Equal(155f, migrated.Weapons.First(w => w.ProfileId == "viper_aim9_sidewinder_sam").MissileSpeedMps, "AIM-9M 340 -> 155 m/s");
            AssertEx.Equal(40f, migrated.Weapons.First(w => w.ProfileId == "viper_aim9_sidewinder_sam").TrackingGimbalHalfAngleDeg, "AIM-9M gimbal 38 -> 40 deg");
            AssertEx.Equal(100f, migrated.Weapons.First(w => w.ProfileId == "shturm_v_9m114_atgm").MissileSpeedMps, "Shturm-V 220 -> 100 m/s");
            AssertEx.Equal(32f, migrated.Weapons.First(w => w.ProfileId == "shturm_v_9m114_atgm").TrackingGimbalHalfAngleDeg, "Shturm-V gimbal 22 -> 32 deg");
            AssertEx.Equal(80f, migrated.Weapons.First(w => w.ProfileId == "konkurs_9m113_atgm").MissileSpeedMps, "Konkurs 185 -> 80 m/s");
            AssertEx.Equal(115f, migrated.Weapons.First(w => w.ProfileId == "agm114_hellfire_atgm").MissileSpeedMps, "Hellfire 240 -> 115 m/s");
            AssertEx.Equal(177f, migrated.Weapons.First(w => w.ProfileId == "tow2_digital_atgm").MissileSpeedMps, "Custom operator speed override (177 m/s) MUST be preserved");

            // Reload from disk to confirm full JSON round-trip of ClassMatrix.defaultMissileSpeedMps & defaultTrackingGimbalHalfAngleDeg!
            var reloaded = store.LoadOrCreate(host);
            AssertEx.Equal(125f, reloaded.ClassMatrix.AaManpads.DefaultMissileSpeedMps, "Reload preserves AaManpads defaultMissileSpeedMps=125");
            AssertEx.Equal(199f, reloaded.ClassMatrix.AtHandheld.DefaultMissileSpeedMps, "Reload preserves custom AtHandheld defaultMissileSpeedMps=199");
            AssertEx.Equal(40f, reloaded.ClassMatrix.AaManpads.DefaultTrackingGimbalHalfAngleDeg, "Reload preserves AaManpads defaultTrackingGimbalHalfAngleDeg=40");
            AssertEx.Equal(32f, reloaded.ClassMatrix.AgmAirAntiHeli.DefaultTrackingGimbalHalfAngleDeg, "Reload preserves AgmAirAntiHeli defaultTrackingGimbalHalfAngleDeg=32");
        }

        private static void TestV42_CrossingTargetInterceptsNoGimbalDropAtRebalancedSpeeds()
        {
            static void AssertCrossingInterceptHits(
                string label,
                ushort weaponId,
                ushort shooterVehicleId,
                uint shooterVehicleInstId,
                byte seatIndex,
                Vec3 shooterPos,
                VehicleEngineKind targetEngine,
                float targetSpeedMps,
                Vec3 targetStartPos,
                Vec3 targetVelocity)
            {
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);

                var target = new TrackedVehicleSnapshot
                {
                    InstanceId = 8100,
                    AssetId = targetEngine == VehicleEngineKind.Plane ? (ushort)12315 : (ushort)47746,
                    DisplayName = label,
                    Engine = targetEngine,
                    Position = targetStartPos,
                    Velocity = targetVelocity,
                    HealthFraction01 = 1f,
                    PilotSteamId = TargetPilotId
                };
                adapter.Vehicles.Add(target);

                var shooter = adapter.AddShooter(
                    GunnerId,
                    weaponId: weaponId,
                    vehicleId: shooterVehicleId,
                    vehicleInstId: shooterVehicleInstId,
                    seatIndex: seatIndex,
                    aimOrigin: shooterPos,
                    aimFwd: (target.Position - shooterPos).Normalized,
                    guidanceKeyDown: true);

                // Acquire full lock while tracking stationary-snapshot aim, then launch against live crossing velocity!
                for (var t = 0; t < 65 && !coord.IsPlayerLocked(GunnerId); t++)
                {
                    shooter.AimForward = (target.Position - shooter.AimOrigin).Normalized;
                    coord.OnFixedTick(0.1f);
                }

                AssertEx.Require(coord.IsPlayerLocked(GunnerId), $"{label}: shooter acquired lock before crossing launch");
                shooter.AimForward = (target.Position - shooter.AimOrigin).Normalized;
                AssertEx.Require(
                    coord.OnProjectileFired(shooter, shooter.AimOrigin, shooter.AimForward, out var mid) && mid != 0UL,
                    $"{label}: missile launched");

                const float dt = 0.02f;
                var gimbalDropped = false;
                for (var step = 0; step < 350 && adapter.Explosions.Count == 0; step++)
                {
                    target.Position = target.Position + (targetVelocity * dt);
                    target.Velocity = targetVelocity;
                    coord.OnFixedTick(dt);

                    var live = coord.ActiveMissiles.FirstOrDefault(m => m.MissileId == mid);
                    if (live != null && !live.IsGuidanceActive)
                    {
                        gimbalDropped = true;
                        break;
                    }
                }

                AssertEx.Require(!gimbalDropped, $"{label}: crossing target at {targetSpeedMps:F0} m/s must NOT drop guidance (0 GIMBAL_LOST)");
                AssertEx.Equal(1, adapter.Explosions.Count, $"{label}: crossing intercept MUST detonate on target");
                var missDist = Vec3.Distance(adapter.Explosions[0].Pos, target.Position);
                AssertEx.Require(missDist <= 7.0f, $"{label}: explosion must hit target (dist={missDist:F2}m)");
            }

            AssertCrossingInterceptHits(
                "Igla 120 m/s vs crossing Ka-60 42 m/s",
                weaponId: 49680, shooterVehicleId: 0, shooterVehicleInstId: 0, seatIndex: 0,
                shooterPos: new Vec3(0f, 2f, 0f),
                targetEngine: VehicleEngineKind.Helicopter, targetSpeedMps: 42f,
                targetStartPos: new Vec3(-120f, 110f, 360f), targetVelocity: new Vec3(42f, 0f, 0f));

            AssertCrossingInterceptHits(
                "Igla 120 m/s vs crossing Su-25 48 m/s",
                weaponId: 49680, shooterVehicleId: 0, shooterVehicleInstId: 0, seatIndex: 0,
                shooterPos: new Vec3(0f, 2f, 0f),
                targetEngine: VehicleEngineKind.Plane, targetSpeedMps: 48f,
                targetStartPos: new Vec3(-140f, 130f, 360f), targetVelocity: new Vec3(48f, 0f, 0f));

            AssertCrossingInterceptHits(
                "Stinger 130 m/s vs crossing F-16 68 m/s",
                weaponId: 49681, shooterVehicleId: 0, shooterVehicleInstId: 0, seatIndex: 0,
                shooterPos: new Vec3(0f, 2f, 0f),
                targetEngine: VehicleEngineKind.Plane, targetSpeedMps: 68f,
                targetStartPos: new Vec3(-150f, 140f, 380f), targetVelocity: new Vec3(68f, 0f, 0f));

            AssertCrossingInterceptHits(
                "Tunguska 9M311 140 m/s vs crossing F-16 68 m/s",
                weaponId: 49443, shooterVehicleId: 47727, shooterVehicleInstId: 8201, seatIndex: 1,
                shooterPos: new Vec3(0f, 3f, 0f),
                targetEngine: VehicleEngineKind.Plane, targetSpeedMps: 68f,
                targetStartPos: new Vec3(-160f, 150f, 390f), targetVelocity: new Vec3(68f, 0f, 0f));

            AssertCrossingInterceptHits(
                "Shturm-V 100 m/s vs crossing Ka-60 42 m/s",
                weaponId: 55834, shooterVehicleId: 12004, shooterVehicleInstId: 8202, seatIndex: 1,
                shooterPos: new Vec3(0f, 110f, 0f),
                targetEngine: VehicleEngineKind.Helicopter, targetSpeedMps: 42f,
                targetStartPos: new Vec3(-100f, 110f, 360f), targetVelocity: new Vec3(42f, 0f, 0f));
        }

        private static void TestV42_TailChaseInterceptsFleeingAircraftWithinScaledFlightRange()
        {
            static void AssertTailChaseHits(
                string label,
                ushort weaponId,
                ushort shooterVehicleId,
                uint shooterVehicleInstId,
                byte seatIndex,
                VehicleEngineKind targetEngine,
                float lockDistanceMeters,
                float targetFleeSpeedMps)
            {
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);

                var shooterPos = new Vec3(0f, 3f, 0f);
                var target = new TrackedVehicleSnapshot
                {
                    InstanceId = 8300,
                    AssetId = targetEngine == VehicleEngineKind.Plane ? (ushort)12315 : (ushort)47746,
                    DisplayName = label,
                    Engine = targetEngine,
                    Position = new Vec3(0f, 3f, lockDistanceMeters),
                    Velocity = new Vec3(0f, 0f, targetFleeSpeedMps),
                    HealthFraction01 = 1f,
                    PilotSteamId = TargetPilotId
                };
                adapter.Vehicles.Add(target);

                var shooter = adapter.AddShooter(
                    GunnerId,
                    weaponId: weaponId,
                    vehicleId: shooterVehicleId,
                    vehicleInstId: shooterVehicleInstId,
                    seatIndex: seatIndex,
                    aimOrigin: shooterPos,
                    aimFwd: Vec3.Forward,
                    guidanceKeyDown: true);

                for (var t = 0; t < 65 && !coord.IsPlayerLocked(GunnerId); t++)
                {
                    coord.OnFixedTick(0.1f);
                }

                AssertEx.Require(coord.IsPlayerLocked(GunnerId), $"{label}: locked fleeing target at {lockDistanceMeters:F0}m");
                AssertEx.Require(
                    coord.OnProjectileFired(shooter, shooterPos, Vec3.Forward, out var mid) && mid != 0UL,
                    $"{label}: launched SAM");

                var launched = coord.ActiveMissiles.First(m => m.MissileId == mid);
                AssertEx.Require(launched.MaxRangeMeters >= 875f, $"{label}: SAM flight range scaled >= 875m (actual={launched.MaxRangeMeters:F1}m)");

                const float dt = 0.02f;
                for (var step = 0; step < 450 && adapter.Explosions.Count == 0; step++)
                {
                    target.Position = target.Position + (new Vec3(0f, 0f, targetFleeSpeedMps) * dt);
                    target.Velocity = new Vec3(0f, 0f, targetFleeSpeedMps);
                    coord.OnFixedTick(dt);
                }

                AssertEx.Equal(1, adapter.Explosions.Count, $"{label}: missile MUST catch fleeing target (not self-detonate early)");
                var hitDist = Vec3.Distance(adapter.Explosions[0].Pos, target.Position);
                AssertEx.Require(hitDist <= 7.0f, $"{label}: detonation must be a proximity hit on target, NOT max-range expiry (dist={hitDist:F2}m, z={adapter.Explosions[0].Pos.Z:F1}m)");
                AssertEx.Require(adapter.Explosions[0].Pos.Z > 650f, $"{label}: intercept occurred beyond legacy 650m cutoff (z={adapter.Explosions[0].Pos.Z:F1}m)");
            }

            AssertTailChaseHits("Igla 120 m/s vs fleeing Ka-60 42 m/s @ 460m", 49680, 0, 0, 0, VehicleEngineKind.Helicopter, 460f, 42f);
            AssertTailChaseHits("Igla 120 m/s vs fleeing Su-25 48 m/s @ 460m", 49680, 0, 0, 0, VehicleEngineKind.Plane, 460f, 48f);
            AssertTailChaseHits("Stinger 130 m/s vs fleeing Su-25 48 m/s @ 480m", 49681, 0, 0, 0, VehicleEngineKind.Plane, 480f, 48f);
            AssertTailChaseHits("Tunguska 140 m/s vs fleeing Su-25 48 m/s @ 490m", 49443, 47727, 8301, 1, VehicleEngineKind.Plane, 490f, 48f);
        }

        private static void TestV42_DivertedIrSamAntiBoomerangDropsGuidanceAfterPassingFallingFlare()
        {
            var cfg = GuidedOrdnanceConfig.CreateDefault();
            cfg.Flares.SeekerDivertChance = 1.0f;
            var adapter = new FakeGuidedWorldAdapter { FixedRandomValue = 0.0f };
            var coord = new GuidedOrdnanceCoordinator(cfg, adapter);

            var heli = adapter.AddHelicopter(8400, 12006, "AH-1Z Viper", new Vec3(0f, 120f, 260f), TargetPilotId);
            var pilot = adapter.AddShooter(TargetPilotId, weaponId: 0, vehicleId: 12006, vehicleInstId: 8400, seatIndex: 0,
                aimOrigin: heli.Position, aimFwd: Vec3.Forward, guidanceKeyDown: false);
            pilot.VehicleEngine = VehicleEngineKind.Helicopter;
            pilot.VehiclePosition = heli.Position;
            pilot.VehicleForward = Vec3.Forward;

            var samGunner = adapter.AddShooter(GunnerId, weaponId: 31014, vehicleId: 47736, vehicleInstId: 8410, seatIndex: 2,
                aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: (heli.Position - new Vec3(0f, 2f, 0f)).Normalized, guidanceKeyDown: true);

            for (var i = 0; i < 22; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(coord.IsPlayerLocked(GunnerId), "Avenger Stinger locks Viper");
            var initialDir = samGunner.AimForward;
            AssertEx.Require(coord.OnProjectileFired(samGunner, samGunner.AimOrigin, initialDir, out var samId), "Avenger Stinger fired");
            var sam = coord.ActiveMissiles.First(m => m.MissileId == samId);

            // Place missile 36m before heli as pilot pops flares so seeker diverts onto the falling flare!
            sam.Position = heli.Position - (initialDir * 36f);
            pilot.FlareKeyDown = true;
            coord.OnFixedTick(0.02f);
            pilot.FlareKeyDown = false;
            AssertEx.Require(coord.ActiveFlares.Count >= 1, "Flare deployed");

            // Step through diversion + flare pass + 3.0s post-pass flight.
            var everDiverted = false;
            var droppedGuidanceAfterPass = false;
            var maxTurnAngleFromInitial = 0f;
            var minDirectionY = float.MaxValue;
            for (var step = 0; step < 160; step++)
            {
                coord.OnFixedTick(0.02f);
                var live = coord.ActiveMissiles.FirstOrDefault(m => m.MissileId == samId);
                if (live == null)
                {
                    break;
                }

                if (live.DivertedByFlare)
                {
                    everDiverted = true;
                    if (!live.IsGuidanceActive)
                    {
                        droppedGuidanceAfterPass = true;
                    }
                }

                var turnAng = Vec3.AngleDegrees(initialDir, live.Direction);
                if (turnAng > maxTurnAngleFromInitial) maxTurnAngleFromInitial = turnAng;
                if (live.Direction.Y < minDirectionY) minDirectionY = live.Direction.Y;
            }

            AssertEx.Require(everDiverted, "SAM was diverted by falling IR flare");
            AssertEx.Require(droppedGuidanceAfterPass, "Diverted SAM MUST drop guidance after passing/reaching falling flare");
            AssertEx.Require(maxTurnAngleFromInitial < 90f,
                $"Diverted SAM must NOT boomerang >90 deg back toward ground (maxTurn={maxTurnAngleFromInitial:F1} deg)");
            AssertEx.Require(minDirectionY > -0.5f,
                $"Diverted SAM must NOT dive vertically into ground (minDirY={minDirectionY:F2})");
        }

        private static void TestConfigDefaultRoundtripMigrationAndKeyParsing()
        {
            using var temp = new TempDirectoryScope("guided-ordnance-cfg");
            var host = new RecordingHost(temp.DirectoryPath);
            var store = new GuidedOrdnanceConfigStore(temp.DirectoryPath);

            var created = store.LoadOrCreate(host);
            AssertEx.Require(File.Exists(store.ConfigFilePath), "guided-ordnance config must auto-create");
            AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, created.SchemaVersion, "schema version v16");
            AssertEx.Equal(16, GuidedOrdnanceConfig.CurrentSchemaVersion, "CurrentSchemaVersion bumped to v16");
            AssertEx.Equal(4.5f, created.Flares.FlareLockSuppressionSeconds, "default FlareLockSuppressionSeconds = 4.5s");
            AssertEx.Equal(60.0f, created.Flares.DecoyRadiusMeters, "default DecoyRadiusMeters = 60m");
            AssertEx.Equal(0.90f, created.Flares.SeekerDivertChance, "default SeekerDivertChance = 0.90");
            AssertEx.Equal(0.20f, created.HelicopterWarnings.RwrAcquisitionThreshold01, "default RwrAcquisitionThreshold01 = 0.20");
            AssertEx.Require(!created.GroundWarnings.AutoDetectSmokeTurrets, "default GroundWarnings.AutoDetectSmokeTurrets = false");
            AssertEx.Equal(6.0f, created.HandheldLockDurationSeconds, "handheld MANPADS/ATGM default lock timer = 6.0s");
            AssertEx.Equal(2.0f, created.VehicleLockDurationSeconds, "vehicle FCS default lock timer = 2.0s");
            AssertEx.Equal(450f, created.MaxGroundTargetLockRangeMeters, "default ground target Layer-26 LOD lock cap = 450m");
            AssertEx.Equal(500f, created.MaxAircraftTargetLockRangeMeters, "default aircraft target Layer-26 LOD lock cap = 500m");
            AssertEx.Equal(850f, created.GroundWarnings.MaxWarningDistanceMeters, "default ground warning cap = 850m");
            AssertEx.Equal(1500f, created.LaserRangefinder.MaxRangeMeters, "default LRF max range = 1500m");
            AssertEx.Require(!created.LaserRangefinder.EnableForAllGuidedVehicleWeapons, "LRF EnableForAllGuidedVehicleWeapons defaults to false (fail-closed)");
            AssertEx.Require(created.LaserRangefinder.RequireExplicitSeatRule, "LRF RequireExplicitSeatRule defaults to true");
            AssertEx.Require(created.AutoClassifyUnknownWeapons, "zero-ID auto-classifier enabled by default");
            AssertEx.Require(created.Flares.ApplyToAllHelicopters, "flares must apply to all helicopters by default");
            AssertEx.Require(created.Flares.ApplyToAllPlanes, "flares must apply to all planes by default");
            AssertEx.Equal(20.0f, created.Flares.SalvoCooldownSeconds, "flare salvo cooldown defaults to 20s (configurable)");
            AssertEx.Require(created.HelicopterWarnings.Enabled && created.HelicopterWarnings.ApplyToAllPlanes, "aircraft warnings enabled for helicopters + planes");
            AssertEx.Equal(OrdnanceKeySource.Sprint, created.GuidanceKey.Source, "guidance default key is SHIFT (Sprint)");
            AssertEx.Equal(OrdnanceKeySource.Jump, created.FlareKey.Source, "flare default key is SPACE (Jump, works in 1PP & 3PP)");
            AssertEx.Equal(0.40f, created.SeekerPulseIntervalSeconds, "seeker beep cadence defaults to 0.40s (>0.13s clip, zero overlap)");
            AssertEx.Equal(25.0f, created.LockAudioRefreshSeconds, "lock audio refresh defaults to 25.0s (for 30s looping lock asset)");
            AssertEx.Require(created.AtgmDefaultBeamRiding, "AtgmDefaultBeamRiding enabled by default");
            AssertEx.Require(created.GroundWarnings.CountermeasureVehicleIds.Contains(19002), "M1A2 Abrams (19002) included in GroundWarnings.CountermeasureVehicleIds");
            AssertEx.Require(created.Weapons.All(w => !w.AtgmToggleGuidanceOnPress), "all default profiles have atgmToggleGuidanceOnPress=false");
            AssertEx.Require(created.Weapons.All(w => w.AutoAcquireOnAds && w.IgnoreGuidanceKeyWhenAdsOnly), "all default profiles use unified RMB ADS trigger");

            var reloaded = store.LoadOrCreate(host);
            AssertEx.Equal(created.Weapons.Count, reloaded.Weapons.Count, "weapon profile count survives JSON roundtrip");
            AssertEx.Equal(created.SmokeLaunchers.Count, reloaded.SmokeLaunchers.Count, "smoke rules survive JSON roundtrip");
            AssertEx.Equal(3, reloaded.SmokeLaunchers.Count, "902V Tucha + 902B Tank Tucha + M257 smoke rules present");
            AssertEx.Equal(0.40f, reloaded.SeekerPulseIntervalSeconds, "SeekerPulseIntervalSeconds survives JSON roundtrip");
            AssertEx.Equal(25.0f, reloaded.LockAudioRefreshSeconds, "LockAudioRefreshSeconds survives JSON roundtrip");
            AssertEx.Require(reloaded.AtgmDefaultBeamRiding, "AtgmDefaultBeamRiding survives JSON roundtrip");
            AssertEx.Equal(OrdnanceKeySource.Jump, reloaded.FlareKey.Source, "SPACE FlareKey survives JSON roundtrip");
            AssertEx.Equal(450f, reloaded.MaxGroundTargetLockRangeMeters, "MaxGroundTargetLockRangeMeters survives JSON roundtrip");
            AssertEx.Equal(500f, reloaded.MaxAircraftTargetLockRangeMeters, "MaxAircraftTargetLockRangeMeters survives JSON roundtrip");
            AssertEx.Equal(1500f, reloaded.LaserRangefinder.MaxRangeMeters, "LaserRangefinder.MaxRangeMeters survives JSON roundtrip");

            // Verify P1-11 fields survive full serialization roundtrip!
            var tunguska = reloaded.Weapons.First(w => w.ProfileId == "tunguska_9m311_sam");
            AssertEx.Equal((ushort)53100, tunguska.FlightTrailEffectId, "Tunguska inflight trail ID survives roundtrip");
            AssertEx.Equal((ushort)52999, tunguska.ExplosionEffectId, "Tunguska explosion ID survives roundtrip");
            AssertEx.Equal(160f, tunguska.PlayerDamage, "PlayerDamage survives roundtrip");
            AssertEx.Equal(14f, tunguska.ArmingDistanceMeters, "ArmingDistanceMeters survives roundtrip");
            AssertEx.Require(reloaded.HelicopterWarnings.RussianHelicopterIds.Contains(12004), "RussianHelicopterIds survives roundtrip");
            AssertEx.Equal(1.2f, reloaded.SmokeLaunchers[0].CloudBloomDelaySeconds, "CloudBloomDelaySeconds survives roundtrip");
            AssertEx.Equal(1.5f, reloaded.SmokeLaunchers[0].SalvoDedupeWindowSeconds, "SalvoDedupeWindowSeconds survives roundtrip");
            AssertEx.Equal((byte)0, reloaded.Flares.MaxFlareOperatorSeatIndex, "MaxFlareOperatorSeatIndex defaults to 0 (pilot-only) and survives roundtrip");
            AssertEx.Require(reloaded.LaserRangefinder != null && reloaded.LaserRangefinder.Enabled, "LaserRangefinder survives roundtrip");
            AssertEx.Equal(45.0f, reloaded.Flares.AutoRearmIntervalSeconds, "AutoRearmIntervalSeconds survives roundtrip");

            // Test v1 -> v2 schema migration preserves user's custom keybind while refreshing corrected VFX defaults!
            var v1Json = "{\"schemaVersion\":1,\"flareKey\":{\"source\":\"Prone\",\"pluginKeyIndex\":0,\"toggleMode\":false},\"weapons\":[]}";
            File.WriteAllText(store.ConfigFilePath, v1Json, Encoding.UTF8);
            var migrated = store.LoadOrCreate(host);
            AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, migrated.SchemaVersion, "v1 config migrated to v2");
            AssertEx.Equal(OrdnanceKeySource.Prone, migrated.FlareKey.Source, "migration preserves custom flare keybinding");
            AssertEx.Require(migrated.Weapons.Count >= 14, "migration restores full corrected default weapon matrix");
            AssertEx.Require(File.Exists(store.ConfigFilePath + ".v1.bak"), "migration creates .v1.bak backup");

            AssertEx.Require(OrdnanceKeyBinding.TryParse("x", out var bX) && bX.Source == OrdnanceKeySource.Crouch, "parse 'x'");
            AssertEx.Require(OrdnanceKeyBinding.TryParse("shift", out var bShift) && bShift.Source == OrdnanceKeySource.Sprint, "parse 'shift'");
            AssertEx.Require(OrdnanceKeyBinding.TryParse("space", out var bSpace) && bSpace.Source == OrdnanceKeySource.Jump && bSpace.ToDisplayName() == "SPACE", "parse 'space'");
            AssertEx.Require(OrdnanceKeyBinding.TryParse("jump", out var bJump) && bJump.Source == OrdnanceKeySource.Jump, "parse 'jump'");
            AssertEx.Require(OrdnanceKeyBinding.TryParse("plugin2", out var bP2) && bP2.Source == OrdnanceKeySource.PluginKey && bP2.PluginKeyIndex == 2, "parse 'plugin2'");
            AssertEx.Require(!OrdnanceKeyBinding.TryParse("invalid_key", out _), "reject unknown key");
        }

        private static void TestSam8SecondLockTimerAndInstantResetOnOcclusionOrExit()
        {
            var adapter = new FakeGuidedWorldAdapter();
            var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);

            var heli = adapter.AddHelicopter(100, 12006, "AH-1Z Viper", new Vec3(0f, 120f, 440f), TargetPilotId, TargetGunnerId);
            var gunner = adapter.AddShooter(GunnerId, weaponId: 31014, vehicleId: 47736, vehicleInstId: 10, seatIndex: 2,
                aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: (heli.Position - new Vec3(0f, 2f, 0f)).Normalized, guidanceKeyDown: true);

            // Vehicle FCS SAM (Avenger Stinger -> AA_VEHICLE = 2.0s default): NOT locked at 1.8s!
            for (var i = 0; i < 18; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(!coord.IsPlayerLocked(GunnerId), "Vehicle SAM must NOT lock before 2.0s vehicle timer");
            AssertEx.Require(coord.GetPlayerLockElapsedSeconds(GunnerId) >= 1.75f, "Vehicle SAM lock timer accumulated to ~1.8s");

            adapter.WorldLosClear = false;
            coord.OnFixedTick(0.1f);
            AssertEx.Equal(0f, coord.GetPlayerLockElapsedSeconds(GunnerId), "LOS occlusion must immediately reset lock timer to 0");
            AssertEx.Require(!coord.IsPlayerLocked(GunnerId), "SAM not locked after occlusion");

            adapter.WorldLosClear = true;
            for (var i = 0; i < 12; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(coord.GetPlayerLockElapsedSeconds(GunnerId) >= 1.15f, "timer accumulated 1.2s after LOS restored");
            gunner.AimForward = new Vec3(1f, 0f, 0f);
            coord.OnFixedTick(0.1f);
            AssertEx.Equal(0f, coord.GetPlayerLockElapsedSeconds(GunnerId), "target leaving seeker cone must immediately reset timer to 0");

            gunner.AimForward = (heli.Position - gunner.AimOrigin).Normalized;
            for (var i = 0; i < 22; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(coord.IsPlayerLocked(GunnerId), "Vehicle SAM locks after uninterrupted 2.0s with clear LOS");
        }

        private static void TestSamAircraftOnlyRejectsCarsAndBoats()
        {
            var adapter = new FakeGuidedWorldAdapter();
            var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);

            adapter.Vehicles.Add(new TrackedVehicleSnapshot
            {
                InstanceId = 201, AssetId = 19002, DisplayName = "M1A2 Abrams",
                Engine = VehicleEngineKind.Car, Position = new Vec3(0f, 2f, 300f)
            });
            adapter.Vehicles.Add(new TrackedVehicleSnapshot
            {
                InstanceId = 202, AssetId = 5000, DisplayName = "Patrol Boat",
                Engine = VehicleEngineKind.Boat, Position = new Vec3(0f, 2f, 320f)
            });
            adapter.AddShooter(GunnerId, weaponId: 31014, vehicleId: 47736, vehicleInstId: 10, seatIndex: 2,
                aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: true);

            for (var i = 0; i < 90; i++) coord.OnFixedTick(0.1f);
            AssertEx.Equal(0f, coord.GetPlayerLockElapsedSeconds(GunnerId), "SAM must NEVER lock onto Car or Boat");
            AssertEx.Require(!coord.IsPlayerLocked(GunnerId), "SAM stays unlocked on ground/sea vehicles");

            adapter.Vehicles.Add(new TrackedVehicleSnapshot
            {
                InstanceId = 203, AssetId = 55000, DisplayName = "Su-25 Frogfoot",
                Engine = VehicleEngineKind.Plane, Position = new Vec3(0f, 5f, 450f), PilotSteamId = TargetPilotId
            });
            for (var i = 0; i < 85; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(coord.IsPlayerLocked(GunnerId), "SAM locks onto Plane after 8.0s");
        }

        private static void TestDigitalHudClosingBracketsVsAudioOnlyIglaAndDistinctUsaRuTones()
        {
            var adapter = new FakeGuidedWorldAdapter();
            var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
            var heli = adapter.AddHelicopter(100, 12004, "Mi-24V", new Vec3(0f, 100f, 450f), TargetPilotId);

            var iglaShooter = adapter.AddShooter(GunnerId, weaponId: 49680, vehicleId: 0, vehicleInstId: 0, seatIndex: 0,
                aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: (heli.Position - new Vec3(0f, 2f, 0f)).Normalized, guidanceKeyDown: true);
            for (var i = 0; i < 85; i++) coord.OnFixedTick(0.1f);

            AssertEx.Require(coord.IsPlayerLocked(GunnerId), "Handheld Igla locks after 8.0s");
            AssertEx.Equal(0, adapter.HudUpdates.Count, "Handheld Igla must be audio-only (ZERO digital HUD updates)");
            AssertEx.Require(adapter.AudioCues.Any(a => a.PlayerId == GunnerId && a.Cue == OrdnanceAudioCue.RuSamSeeker), "Igla plays RU seeker tone");
            AssertEx.Require(adapter.AudioCues.Any(a => a.PlayerId == GunnerId && a.Cue == OrdnanceAudioCue.RuSamLock), "Igla plays RU lock tone");

            adapter.AudioCues.Clear();
            adapter.HudUpdates.Clear();
            iglaShooter.EquippedWeaponId = 31014;
            iglaShooter.VehicleAssetId = 47729;
            iglaShooter.VehicleInstanceId = 55;
            iglaShooter.SeatIndex = 1;
            iglaShooter.EquippedWeaponIsTurret = true;
            for (var i = 0; i < 85; i++) coord.OnFixedTick(0.1f);

            AssertEx.Require(coord.IsPlayerLocked(GunnerId), "LAV-AD Stinger locks after 8.0s");
            AssertEx.Require(adapter.AudioCues.Any(a => a.PlayerId == GunnerId && a.Cue == OrdnanceAudioCue.UsaSamSeeker), "LAV-AD plays USA seeker tone");
            AssertEx.Require(adapter.AudioCues.Any(a => a.PlayerId == GunnerId && a.Cue == OrdnanceAudioCue.UsaSamLock), "LAV-AD plays USA lock tone");
            AssertEx.Require(adapter.HudUpdates.Count > 10, "LAV-AD digital sight receives HUD updates");
            var minStage = adapter.HudUpdates.Min(h => h.State.BracketStageIndex);
            var maxStage = adapter.HudUpdates.Max(h => h.State.BracketStageIndex);
            AssertEx.Equal(0, minStage, "Closing square brackets start wide at stage 0");
            AssertEx.Equal(HudBracketState.BracketStageCount - 1, maxStage, "Closing square brackets snap tight to stage 7 on lock");
        }

        private static void TestPilotSeatVSwitchForViperSidewinderAndAtgmGuidanceDrop()
        {
            var adapter = new FakeGuidedWorldAdapter();
            var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
            var enemyHeli = adapter.AddHelicopter(200, 12004, "Mi-24V", new Vec3(0f, 150f, 440f), TargetPilotId);

            var viperPilot = adapter.AddShooter(PilotId, weaponId: 34700, vehicleId: 12006, vehicleInstId: 77, seatIndex: 0,
                aimOrigin: new Vec3(0f, 140f, 0f), aimFwd: (enemyHeli.Position - new Vec3(0f, 140f, 0f)).Normalized, guidanceKeyDown: true);
            viperPilot.IsDriver = true;
            viperPilot.VehicleEngine = VehicleEngineKind.Helicopter;

            coord.OnFixedTick(0.2f);
            AssertEx.Equal(0, adapter.HudUpdates.Count, "Hydra-70 unguided pod does not open SAM HUD");

            viperPilot.EquippedWeaponId = 49706;
            for (var i = 0; i < 85; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(coord.IsPlayerLocked(PilotId), "Viper pilot acquires 8s AIM-9M Sidewinder lock after V-switch");
            AssertEx.Require(adapter.HudUpdates.Any(h => h.State.IsLocked && h.State.BracketStageIndex == 7), "Viper pilot gets closing electronic HUD brackets");

            var tookOver = coord.OnProjectileFired(viperPilot, viperPilot.AimOrigin, viperPilot.AimForward, out var samId);
            AssertEx.Require(tookOver && samId != 0, "Viper pilot Sidewinder launch spawns guided SAM");

            viperPilot.EquippedWeaponId = 34700;
            coord.OnFixedTick(0.1f);
            AssertEx.Require(adapter.HudClears.Contains(PilotId), "Switching away from Sidewinder via V clears pilot HUD");

            // Switch to Hellfire ATGM (49705): engage RMB ADS for guided mode!
            viperPilot.IsAimingDownSights = false;
            viperPilot.GuidanceKeyDown = false;
            viperPilot.EquippedWeaponId = 49705;
            coord.OnFixedTick(0.1f);
            viperPilot.IsAimingDownSights = true;
            coord.OnFixedTick(0.1f);
            AssertEx.Require(coord.IsPlayerAtgmGuidedActive(PilotId), "Hellfire guided mode active via RMB ADS after V-switch");
            AssertEx.Require(coord.OnProjectileFired(viperPilot, viperPilot.AimOrigin, Vec3.Forward, out var atgmId), "Hellfire missile spawned");
            var atgm = coord.ActiveMissiles.First(m => m.MissileId == atgmId);
            AssertEx.Require(atgm.IsGuidanceActive, "Hellfire guidance initially active");

            viperPilot.EquippedWeaponId = 34700;
            coord.OnFixedTick(0.1f);
            AssertEx.Require(!atgm.IsGuidanceActive, "Switching away from ATGM via V drops active SACLOS guidance cleanly");
        }

        private static void TestHelicopterFlaresApplyToAllAndFutureHelisProximityDivertSeatRestrictionAndRearm()
        {
            var adapter = new FakeGuidedWorldAdapter { FixedRandomValue = 0.25f };
            var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);

            var futureHeli = adapter.AddHelicopter(300, 59999, "Future Ka-52", new Vec3(0f, 120f, 440f), TargetPilotId);
            var gunner = adapter.AddShooter(GunnerId, weaponId: 31014, vehicleId: 47736, vehicleInstId: 10, seatIndex: 2,
                aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: (futureHeli.Position - new Vec3(0f, 2f, 0f)).Normalized, guidanceKeyDown: true);

            // P1-3: Troop passenger in Seat_3 must NOT be able to deploy helicopter flares!
            var passenger = adapter.AddShooter(TargetPassengerId, weaponId: 0, vehicleId: 59999, vehicleInstId: 300, seatIndex: 3,
                aimOrigin: futureHeli.Position, aimFwd: Vec3.Forward, guidanceKeyDown: false);
            passenger.VehicleEngine = VehicleEngineKind.Helicopter;
            passenger.FlareKeyDown = true;
            coord.OnFixedTick(0.1f);
            AssertEx.Equal(24, coord.GetRemainingFlares(300), "Passenger in Seat_3 cannot deploy flares");
            passenger.FlareKeyDown = false;

            var heliPilot = adapter.AddShooter(TargetPilotId, weaponId: 0, vehicleId: 59999, vehicleInstId: 300, seatIndex: 0,
                aimOrigin: futureHeli.Position, aimFwd: Vec3.Forward, guidanceKeyDown: false);
            heliPilot.VehicleEngine = VehicleEngineKind.Helicopter;
            heliPilot.VehiclePosition = futureHeli.Position;
            heliPilot.VehicleForward = Vec3.Forward;

            for (var i = 0; i < 85; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(coord.IsPlayerLocked(GunnerId), "SAM locked onto future helicopter");
            AssertEx.Require(coord.OnProjectileFired(gunner, gunner.AimOrigin, gunner.AimForward, out var samId), "SAM launched");
            var sam = coord.ActiveMissiles.First(m => m.MissileId == samId);

            // P1-3: Deploying flares when SAM is still >400m away must NOT magically insta-divert at 400m!
            // Staggered live-hull ripple: Cartridge #0 fires immediately at t=0, remaining 3 fire at 0.11s intervals (total 4 by 0.35s).
            heliPilot.FlareKeyDown = true;
            coord.OnFixedTick(0.1f);
            heliPilot.FlareKeyDown = false;
            AssertEx.Equal(20, coord.GetRemainingFlares(300), "Future helicopter automatically supports flares (24 -> 20)");
            AssertEx.Equal(1, coord.ActiveFlares.Count, "Staggered ripple spawns Cartridge #0 immediately at t=0");
            AssertEx.Require(!sam.DivertedByFlare, "SAM at >400m away is NOT insta-diverted before flares enter proximity/seeker cone");

            // Advance 0.35s for staggered 0.11s cheek ripple -> all 4 flare decoys active!
            for (var i = 0; i < 4; i++) coord.OnFixedTick(0.1f);
            AssertEx.Equal(4, coord.ActiveFlares.Count, "Staggered 0.11s flare ripple spawns all 4 decoy flares");

            // Move SAM close to helicopter (32m behind approaching the flares) -> realistic proximity/cone decoy diverts SAM!
            sam.Position = futureHeli.Position - (sam.Direction * 32f);
            coord.OnFixedTick(0.05f);
            AssertEx.Require(sam.DivertedByFlare, "Incoming SAM within DecoyRadiusMeters and seeker cone diverts onto IR flares");

            // P1-3: Verify timed auto-rearm restores cartridges over AutoRearmIntervalSeconds (45s)!
            for (var i = 0; i < 200; i++) coord.OnFixedTick(0.25f); // 50s elapsed
            AssertEx.Equal(24, coord.GetRemainingFlares(300), "Helicopter flare cartridges auto-rearm after AutoRearmIntervalSeconds");
        }

        private static void TestSmokeScreenSalvoDedupeBloomDelayAndBreaksBothSamAndAtgm()
        {
            var adapter = new FakeGuidedWorldAdapter();
            var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);

            var heli = adapter.AddHelicopter(400, 12006, "AH-1Z", new Vec3(0f, 30f, 400f), TargetPilotId);
            adapter.AddShooter(GunnerId, weaponId: 31014, vehicleId: 47736, vehicleInstId: 10, seatIndex: 2,
                aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: (heli.Position - new Vec3(0f, 2f, 0f)).Normalized, guidanceKeyDown: true);

            // Smoke bloom test: accumulate 1.2s of 2.0s vehicle lock before smoke blooms -> smoke immediately resets lock!
            for (var i = 0; i < 12; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(coord.GetPlayerLockElapsedSeconds(GunnerId) >= 1.15f, "SAM acquiring before smoke");

            // P1-1: Simulate 6-tube 902V Tucha salvo firing 6 grenades synchronously from the same vehicle!
            var smokeVeh = new OrdnanceShooterSnapshot
            {
                PlayerId = 99999UL, IsAlive = true, EquippedWeaponId = GuidedOrdnanceConfig.Tucha902VLauncherItemId,
                VehicleInstanceId = 401, VehiclePosition = new Vec3(0f, 12f, 182f),
                AimOrigin = new Vec3(0f, 15f, 182f), AimForward = Vec3.Forward
            };
            for (var g = 0; g < 6; g++)
            {
                coord.OnProjectileFired(smokeVeh, new Vec3(0f, 15f, 182f), Vec3.Forward, out _);
            }

            // Must NOT bloom instantaneously before 1.2s fuse delay!
            AssertEx.Equal(0, coord.ActiveSmokeClouds.Count, "Smoke grenades do NOT spawn instant walls before bloom delay");

            // Advance 1.3s -> blooms ONCE as a 3-cloud crescent (NOT 18 clouds from 6 grenades!)
            for (var i = 0; i < 13; i++) coord.OnFixedTick(0.1f);
            AssertEx.Equal(3, coord.ActiveSmokeClouds.Count, "6-tube Tucha salvo deduplicates to ONE 3-cloud crescent after 1.2s bloom delay");
            AssertEx.Equal(0f, coord.GetPlayerLockElapsedSeconds(GunnerId), "Bloomed smoke screen along LOS immediately resets SAM 8s lock");

            // Launch guided TOW-2 ATGM (toggle SHIFT ON), then smoke cloud crosses sightline -> breaks SACLOS with non-zero audio cue!
            var atgmGunner = adapter.AddShooter(PilotId, weaponId: 24304, vehicleId: 19001, vehicleInstId: 20, seatIndex: 1,
                aimOrigin: new Vec3(500f, 3f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: true);
            coord.OnFixedTick(0.1f);
            AssertEx.Require(coord.OnProjectileFired(atgmGunner, new Vec3(500f, 3f, 5f), Vec3.Forward, out var towId), "TOW-2 launched");
            var tow = coord.ActiveMissiles.First(m => m.MissileId == towId);
            AssertEx.Require(tow.IsGuidanceActive, "TOW-2 guided before smoke");

            adapter.AudioCues.Clear();
            coord.RegisterSmokeCloud(sourceVehicleInstanceId: 500, center: new Vec3(500f, 3f, 80f), radiusMeters: 18f, durationSeconds: 20f);
            coord.OnFixedTick(0.1f);
            AssertEx.Require(!tow.IsGuidanceActive && tow.GuidanceLostToSmoke, "Smoke cloud breaks in-flight ATGM SACLOS guidance");
            AssertEx.Require(
                adapter.AudioCues.Any(a => a.PlayerId == PilotId && a.Cue == OrdnanceAudioCue.AtgmGuidanceLost && a.EffectId != 0),
                "ATGM guidance loss emits non-zero audible warning cue");

            // P1-8: Smoke cloud with BreaksSamLock=false, BreaksAtgmGuidance=true MUST NOT block SAM acquisition!
            var selectiveAdapter = new FakeGuidedWorldAdapter();
            var selectiveCoord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), selectiveAdapter);
            var h2 = selectiveAdapter.AddHelicopter(410, 12006, "AH-1Z", new Vec3(0f, 30f, 400f), TargetPilotId);
            selectiveAdapter.AddShooter(GunnerId, weaponId: 31014, vehicleId: 47736, vehicleInstId: 11, seatIndex: 2,
                aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: (h2.Position - new Vec3(0f, 2f, 0f)).Normalized, guidanceKeyDown: true);
            selectiveCoord.RegisterSmokeCloud(411, new Vec3(0f, 16f, 200f), 25f, 20f, breaksSamLock: false, breaksAtgmGuidance: true);
            for (var i = 0; i < 20; i++) selectiveCoord.OnFixedTick(0.1f);
            AssertEx.Require(selectiveCoord.GetPlayerLockElapsedSeconds(GunnerId) >= 1.9f,
                "P1-8: Smoke cloud with BreaksSamLock=false must NOT break SAM lock acquisition");

            // P1-F: Direct wall/road contact at 12.0m during a step MUST detonate cleanly AT the exact impact point
            // (HitPoint Z = 12.0m, never silently disappearing as a dud while trail VFX flies through the road!).
            var armAdapter = new FakeGuidedWorldAdapter();
            var armCoord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), armAdapter);
            var h3 = armAdapter.AddHelicopter(420, 12006, "AH-1Z", new Vec3(0f, 20f, 200f), TargetPilotId);
            var stingerGunner = armAdapter.AddShooter(GunnerId, weaponId: 31014, vehicleId: 47736, vehicleInstId: 12, seatIndex: 2,
                aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: true);
            for (var i = 0; i < 82; i++) armCoord.OnFixedTick(0.1f);
            AssertEx.Require(armCoord.OnProjectileFired(stingerGunner, new Vec3(0f, 2f, 0f), Vec3.Forward, out _), "Stinger launched");
            armCoord.OnFixedTick(0.02f);
            armCoord.OnFixedTick(0.02f);
            armAdapter.ForcedHit = new MissileHitResult(true, new Vec3(0f, 2f, 12.0f), 0U, hitDistanceMeters: 1.2f);
            armCoord.OnFixedTick(0.02f);
            AssertEx.Equal(1, armAdapter.Explosions.Count, "P1-F: Direct wall/road hit at 12m detonates cleanly on impact");
            AssertEx.Require(Math.Abs(armAdapter.Explosions[0].Pos.Z - 12.0f) < 0.05f, "P1-F: Detonation occurs at exact wall/road impact point (12.0m)");
            AssertEx.Equal(0, armCoord.ActiveMissiles.Count, "P1-F: Detonated missile removed cleanly");

            // P2: SeekerDivertChance = 0.0f MUST NEVER divert even when RNG returns 0.0f!
            var zeroCfg = GuidedOrdnanceConfig.CreateDefault();
            zeroCfg.Flares.SeekerDivertChance = 0.0f;
            var zeroAdapter = new FakeGuidedWorldAdapter { FixedRandomValue = 0.0f };
            var zeroCoord = new GuidedOrdnanceCoordinator(zeroCfg, zeroAdapter);
            var h4 = zeroAdapter.AddHelicopter(430, 12006, "AH-1Z", new Vec3(0f, 30f, 200f), TargetPilotId);
            var g4 = zeroAdapter.AddShooter(GunnerId, weaponId: 31014, vehicleId: 47736, vehicleInstId: 13, seatIndex: 2,
                aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: (h4.Position - new Vec3(0f, 2f, 0f)).Normalized, guidanceKeyDown: true);
            var p4 = zeroAdapter.AddShooter(TargetPilotId, weaponId: 0, vehicleId: 12006, vehicleInstId: 430, seatIndex: 0,
                aimOrigin: h4.Position, aimFwd: Vec3.Forward, guidanceKeyDown: false);
            p4.VehicleEngine = VehicleEngineKind.Helicopter;
            for (var i = 0; i < 82; i++) zeroCoord.OnFixedTick(0.1f);
            zeroCoord.OnProjectileFired(g4, new Vec3(0f, 2f, 0f), (h4.Position - new Vec3(0f, 2f, 0f)).Normalized, out var m4Id);
            var m4 = zeroCoord.ActiveMissiles.First(m => m.MissileId == m4Id);
            m4.Position = h4.Position - new Vec3(0f, 0f, 40f);
            m4.Direction = Vec3.Forward;
            p4.FlareKeyDown = true;
            zeroCoord.OnFixedTick(0.05f);
            AssertEx.Require(!m4.DivertedByFlare, "P2: SeekerDivertChance=0.0f never diverts even when NextRandom01()==0.0f");
        }

        private static void TestAtgmShiftToggleModeSaclosSteeringAndInflightTrail()
        {
            // 1. Default AtgmDefaultBeamRiding=true: firing ATGM (TOW-2 / Konkurs) WITHOUT RMB or lock STILL launches in SACLOS beam-riding mode!
            {
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);

                var gunner = adapter.AddShooter(GunnerId, weaponId: 24304, vehicleId: 19001, vehicleInstId: 20, seatIndex: 1,
                    aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: false);
                coord.OnFixedTick(0.1f);
                AssertEx.Require(coord.IsPlayerAtgmGuidedActive(GunnerId), "ATGM SACLOS beam-riding is active by default (AtgmDefaultBeamRiding=true)");
                AssertEx.Require(coord.OnProjectileFired(gunner, new Vec3(0f, 3f, 5f), Vec3.Forward, out var guidedId), "Hipfire TOW-2 spawns in SACLOS beam-riding");
                var missile = coord.ActiveMissiles.First(m => m.MissileId == guidedId);
                AssertEx.Require(missile.IsGuidanceActive && missile.TargetVehicleInstanceId == 0U, "Hipfire TOW-2 launches in SACLOS beam-riding mode");

                gunner.AimForward = new Vec3(0.42f, 0f, 0.907f).Normalized;
                for (var i = 0; i < 15; i++) coord.OnFixedTick(0.08f);

                AssertEx.Require(missile.Direction.X > 0.2f, "SACLOS ATGM smoothly steers right toward gunner aim ray even without RMB held");
                AssertEx.Require(adapter.WorldEffects.Count(e => e.EffectId == 53104) >= 10, "Guided TOW-2 emits lightweight fx_atgm_tow2_inflight (53104) trail");
            }

            // 2. Explicit opt-out (AtgmDefaultBeamRiding=false) + admin opt-in SHIFT toggle mode still supported in JSON!
            {
                var toggleCfg = GuidedOrdnanceConfig.CreateDefault();
                toggleCfg.AtgmDefaultBeamRiding = false;
                var towProfile = toggleCfg.Weapons.First(w => w.ProfileId == "tow2_digital_atgm");
                towProfile.RequireGuidanceKeyForAtgm = true;
                towProfile.AutoAcquireOnAds = false;
                towProfile.IgnoreGuidanceKeyWhenAdsOnly = false;
                towProfile.AtgmToggleGuidanceOnPress = true;

                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(toggleCfg, adapter);
                var gunner = adapter.AddShooter(GunnerId, weaponId: 24304, vehicleId: 19001, vehicleInstId: 20, seatIndex: 1,
                    aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: false);
                coord.OnFixedTick(0.1f);
                AssertEx.Require(!coord.IsPlayerAtgmGuidedActive(GunnerId), "When AtgmDefaultBeamRiding=false, ATGM starts unguided before SHIFT toggle");
                gunner.GuidanceKeyDown = true;
                coord.OnFixedTick(0.1f);
                gunner.GuidanceKeyDown = false;
                coord.OnFixedTick(0.1f);
                AssertEx.Require(coord.IsPlayerAtgmGuidedActive(GunnerId), "Opt-in ATGM SHIFT toggle mode stays ON after releasing SHIFT");
            }
        }

        private static void TestArmingDistancePreventsSelfDetonationAndFiniteDifferenceVelocityLead()
        {
            var adapter = new FakeGuidedWorldAdapter { SimulateImmediateProbeHit = true };
            var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);

            // Direct physical contact on road/ground/wall (non-self collider) MUST detonate Stinger & Igla cleanly
            // at any range so missiles never fly visually through a road without exploding!
            var shooter = adapter.AddShooter(GunnerId, weaponId: 49681, vehicleId: 0, vehicleInstId: 0, seatIndex: 0,
                aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: false);
            AssertEx.Require(coord.OnProjectileFired(shooter, new Vec3(0f, 2f, 0f), Vec3.Forward, out _), "Stinger fired into close road/wall");
            coord.OnFixedTick(0.03f); // 130 m/s * 0.03s = 3.9m direct road/wall impact -> detonates cleanly!
            AssertEx.Equal(1, adapter.Explosions.Count, "Direct non-self road/wall contact detonates Stinger cleanly");
            AssertEx.Equal(0, coord.ActiveMissiles.Count, "Detonated Stinger removed immediately after impact");

            var iglaShooter = adapter.AddShooter(GunnerId, weaponId: 49680, vehicleId: 0, vehicleInstId: 0, seatIndex: 0,
                aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: false);
            AssertEx.Require(coord.OnProjectileFired(iglaShooter, new Vec3(0f, 2f, 0f), Vec3.Forward, out _), "Igla fired into close road/wall");
            coord.OnFixedTick(0.03f);
            AssertEx.Equal(2, adapter.Explosions.Count, "Direct non-self road/wall contact detonates Igla cleanly");
            AssertEx.Equal(0, coord.ActiveMissiles.Count, "Detonated Igla removed immediately after impact");
            adapter.Explosions.Clear();

            // Clear first 16m, then hit wall once armed -> detonates cleanly!
            adapter.SimulateImmediateProbeHit = false;
            AssertEx.Require(coord.OnProjectileFired(shooter, new Vec3(0f, 2f, 0f), Vec3.Forward, out _), "Stinger fired clear");
            coord.OnFixedTick(0.15f); // 130 m/s * 0.15s = 19.5m > 16m armed!
            AssertEx.Equal(0, adapter.Explosions.Count, "No explosion while in open air");
            adapter.SimulateImmediateProbeHit = true;
            coord.OnFixedTick(0.05f); // hits target/wall while armed!
            AssertEx.Equal(1, adapter.Explosions.Count, "Missile detonates cleanly once armed beyond 16m");

            // Proximity-fuse airburst (non-contact) MUST still respect ArmingDistanceMeters (16m) so a SAM
            // never airbursts right beside the launcher before clearing safety distance!
            adapter.SimulateImmediateProbeHit = false;
            adapter.Explosions.Clear();
            var closeHeli = adapter.AddHelicopter(799, 11990, "Close Huey", new Vec3(0f, 5f, 8f), TargetPilotId, 0UL);
            var stingerNear = adapter.AddShooter(GunnerId, weaponId: 49681, vehicleId: 0, vehicleInstId: 0, seatIndex: 0,
                aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: (closeHeli.Position - new Vec3(0f, 2f, 0f)).Normalized, guidanceKeyDown: true);
            AssertEx.Require(coord.OnProjectileFired(stingerNear, stingerNear.AimOrigin, stingerNear.AimForward, out var nearSamId), "Fired near SAM");
            var nearSam = coord.ActiveMissiles.First(m => m.MissileId == nearSamId);
            nearSam.IsGuidanceActive = true;
            nearSam.TargetVehicleInstanceId = closeHeli.InstanceId;
            coord.OnFixedTick(0.06f); // passes 7.8m < 16m arming distance without direct physical hit -> no premature proximity airburst!
            AssertEx.Equal(0, adapter.Explosions.Count, "Proximity airburst stays disarmed below 16m arming distance");
            adapter.Vehicles.Remove(closeHeli);
            coord.OnFixedTick(5.0f); // clear nearSam by max range
            adapter.Explosions.Clear();

            // P1-4: Verify finite-difference kinematic velocity derivation when target.Velocity is Vec3.Zero!
            adapter.SimulateImmediateProbeHit = false;
            adapter.Explosions.Clear();
            var plane = new TrackedVehicleSnapshot
            {
                InstanceId = 800, AssetId = 55000, DisplayName = "Kinematic Jet",
                Engine = VehicleEngineKind.Plane, Position = new Vec3(0f, 150f, 440f),
                Velocity = Vec3.Zero, PilotSteamId = TargetPilotId
            };
            adapter.Vehicles.Add(plane);
            var avenger = adapter.AddShooter(PilotId, weaponId: 31014, vehicleId: 47736, vehicleInstId: 10, seatIndex: 2,
                aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: (plane.Position - new Vec3(0f, 2f, 0f)).Normalized, guidanceKeyDown: true);
            for (var i = 0; i < 82; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(coord.IsPlayerLocked(PilotId), "Locked onto kinematic plane");
            AssertEx.Require(coord.OnProjectileFired(avenger, avenger.AimOrigin, avenger.AimForward, out var samId), "Fired SAM");
            var sam = coord.ActiveMissiles.First(m => m.MissileId == samId);
            var initialX = sam.Direction.X;

            // Move plane sideways +X at 100 m/s across ticks with Velocity still reported as Zero (client-owned kinematic Rigidbody)!
            for (var i = 0; i < 6; i++)
            {
                plane.Position = new Vec3(plane.Position.X + 10f, plane.Position.Y, plane.Position.Z);
                coord.OnFixedTick(0.1f);
            }

            AssertEx.Require(sam.Direction.X > initialX + 0.15f, "PN seeker derives finite-difference target velocity and leads kinematic aircraft");
        }

        private static void TestHelicopterCockpitWarningSystemRwrSpo15MissileAndLowHealth()
        {
            var adapter = new FakeGuidedWorldAdapter();
            var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);

            var mi24 = adapter.AddHelicopter(600, 12004, "Mi-24V Hind", new Vec3(0f, 120f, 440f), TargetPilotId, TargetGunnerId);
            mi24.Faction = SeekerFaction.Ru;
            mi24.HealthFraction01 = 0.25f;

            var avenger = adapter.AddShooter(GunnerId, weaponId: 31014, vehicleId: 47736, vehicleInstId: 10, seatIndex: 2,
                aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: (mi24.Position - new Vec3(0f, 2f, 0f)).Normalized, guidanceKeyDown: true);

            for (var i = 0; i < 85; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(adapter.AudioCues.Any(a => a.PlayerId == TargetPilotId && a.Cue == OrdnanceAudioCue.RuSpo15LockWarning && a.EffectId == 53087), "Mi-24 pilot receives distinct RU СПО-15 lock effect (53087)");
            AssertEx.Require(adapter.AudioCues.Any(a => a.PlayerId == TargetGunnerId && a.Cue == OrdnanceAudioCue.RuSpo15LockWarning && a.EffectId == 53087), "Mi-24 gunner ALSO receives RU СПО-15 lock warning");
            AssertEx.Require(adapter.AudioCues.Any(a => a.PlayerId == TargetPilotId && a.Cue == OrdnanceAudioCue.HeliMasterCautionLowHealth && a.EffectId == 53089), "Low-HP helicopter triggers distinct Master Caution alarm (53089)");

            adapter.AudioCues.Clear();
            AssertEx.Require(coord.OnProjectileFired(avenger, avenger.AimOrigin, avenger.AimForward, out _), "SAM fired at Mi-24");
            for (var i = 0; i < 15; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(adapter.AudioCues.Count(a => a.PlayerId == TargetPilotId && a.Cue == OrdnanceAudioCue.RuSpo15MissileLaunch && a.EffectId == 53088) >= 3,
                "Continuous RU СПО-15 launch alarm (53088) pulses while missile is in flight");
            AssertEx.Require(adapter.AudioCues.Any(a => a.PlayerId == TargetGunnerId && a.Cue == OrdnanceAudioCue.RuSpo15MissileLaunch && a.EffectId == 53088),
                "Gunner also hears continuous RU СПО-15 incoming missile alarm");
        }

        private static void TestPlanesAndVanillaAircraftFlares20sCooldownAndRwr()
        {
            var adapter = new FakeGuidedWorldAdapter();
            var cfg = GuidedOrdnanceConfig.CreateDefault();
            var coord = new GuidedOrdnanceCoordinator(cfg, adapter);

            // 1. Vanilla Helicopter (Huey ID=93, unarmed Seat_0 EquippedWeaponId=0) -> flares work & enforce 20s cooldown!
            var vanillaHuey = adapter.AddHelicopter(701, 93, "Huey", new Vec3(0f, 110f, 500f), TargetPilotId);
            var hueyPilot = adapter.AddShooter(TargetPilotId, weaponId: 0, vehicleId: 93, vehicleInstId: 701, seatIndex: 0,
                aimOrigin: vanillaHuey.Position, aimFwd: Vec3.Forward, guidanceKeyDown: false);
            hueyPilot.VehicleEngine = VehicleEngineKind.Helicopter;
            hueyPilot.VehiclePosition = vanillaHuey.Position;
            hueyPilot.VehicleForward = Vec3.Forward;

            hueyPilot.FlareKeyDown = true;
            coord.OnFixedTick(0.1f);
            hueyPilot.FlareKeyDown = false;
            AssertEx.Equal(20, coord.GetRemainingFlares(701), "Vanilla Huey (93) automatically deploys flares (24 -> 20)");

            // Try again at 19.0s (< 20s default cooldown) -> blocked!
            for (var i = 0; i < 76; i++) coord.OnFixedTick(0.25f); // 19.0s elapsed
            hueyPilot.FlareKeyDown = true;
            coord.OnFixedTick(0.1f);
            hueyPilot.FlareKeyDown = false;
            AssertEx.Equal(20, coord.GetRemainingFlares(701), "20s flare cooldown blocks second salvo at 19s");

            // Advance 1.5s more (> 20s cooldown) -> second salvo succeeds!
            for (var i = 0; i < 6; i++) coord.OnFixedTick(0.25f);
            hueyPilot.FlareKeyDown = true;
            coord.OnFixedTick(0.1f);
            hueyPilot.FlareKeyDown = false;
            AssertEx.Equal(16, coord.GetRemainingFlares(701), "Second flare salvo allowed once 20s cooldown elapses");

            // 2. Vanilla & Modded Planes (Su-25 Frogfoot + Vanilla Fighter Jet ID=140, HP 20%) -> flares, RU СПО-15 & Master Caution!
            var su25 = new TrackedVehicleSnapshot
            {
                InstanceId = 702, AssetId = 55000, DisplayName = "Su-25 Frogfoot",
                Engine = VehicleEngineKind.Plane, Position = new Vec3(0f, 180f, 440f),
                HealthFraction01 = 0.20f, PilotSteamId = TargetGunnerId, CrewSteamIds = new[] { TargetGunnerId }
            };
            adapter.Vehicles.Add(su25);
            var suPilot = adapter.AddShooter(TargetGunnerId, weaponId: 0, vehicleId: 55000, vehicleInstId: 702, seatIndex: 0,
                aimOrigin: su25.Position, aimFwd: Vec3.Forward, guidanceKeyDown: false);
            suPilot.VehicleEngine = VehicleEngineKind.Plane;
            suPilot.VehiclePosition = su25.Position;
            suPilot.VehicleForward = Vec3.Forward;

            suPilot.FlareKeyDown = true;
            coord.OnFixedTick(0.1f);
            suPilot.FlareKeyDown = false;
            AssertEx.Equal(20, coord.GetRemainingFlares(702), "Plane (Su-25) automatically supports IR flares");

            // Let Su-25's fresh flares burn out (4.5s) before Avenger begins 8.0s SAM lock!
            for (var i = 0; i < 50; i++) coord.OnFixedTick(0.1f);

            // SAM locks onto Su-25 -> Su-25 receives RU СПО-15 lock warning (auto-detected by name prefix) + Master Caution low-HP!
            var avenger = adapter.AddShooter(GunnerId, weaponId: 31014, vehicleId: 47736, vehicleInstId: 10, seatIndex: 2,
                aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: (su25.Position - new Vec3(0f, 2f, 0f)).Normalized, guidanceKeyDown: true);
            adapter.AudioCues.Clear();
            for (var i = 0; i < 85; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(adapter.AudioCues.Any(a => a.PlayerId == TargetGunnerId && a.Cue == OrdnanceAudioCue.RuSpo15LockWarning && a.EffectId == 53087),
                "Russian plane (Su-25) receives RU СПО-15 lock warning automatically");
            AssertEx.Require(adapter.AudioCues.Any(a => a.PlayerId == TargetGunnerId && a.Cue == OrdnanceAudioCue.HeliMasterCautionLowHealth),
                "Damaged plane (<=30% HP) triggers Master Caution alarm");

            // 3. Vanilla Fighter Jet (ID=140) & Sandpiper (ID=92) supported, and ExcludedVehicleIds opt-out works cleanly!
            AssertEx.Require(cfg.SupportsFlares(VehicleEngineKind.Plane, 140), "Vanilla Fighter Jet (140) supports flares");
            AssertEx.Require(cfg.SupportsFlares(VehicleEngineKind.Plane, 92), "Vanilla Sandpiper (92) supports flares by default");
            cfg.Flares.ExcludedVehicleIds.Add(92);
            AssertEx.Require(!cfg.SupportsFlares(VehicleEngineKind.Plane, 92), "ExcludedVehicleIds cleanly opts out a specific vanilla aircraft");
        }

        private static void TestGroundArmorAtgmLwrBeamAndIncomingMissileWarningAndSmokeSilence()
        {
            var adapter = new FakeGuidedWorldAdapter();
            var cfg = GuidedOrdnanceConfig.CreateDefault();
            var coord = new GuidedOrdnanceCoordinator(cfg, adapter);

            // 1. Occupied T-90 (18995, RU, has 902B Tucha smoke countermeasures) + plain car without countermeasures!
            var t90 = new TrackedVehicleSnapshot
            {
                InstanceId = 750, AssetId = 18995, DisplayName = "T-90",
                Engine = VehicleEngineKind.Car, HasSmokeCountermeasures = true,
                Position = new Vec3(0f, 2f, 400f),
                PilotSteamId = TargetPilotId, CrewSteamIds = new[] { TargetPilotId, TargetGunnerId }
            };
            var civilianCar = new TrackedVehicleSnapshot
            {
                InstanceId = 751, AssetId = 1, DisplayName = "Offroader",
                Engine = VehicleEngineKind.Car, HasSmokeCountermeasures = false,
                Position = new Vec3(0f, 2f, 405f),
                PilotSteamId = TargetPassengerId, CrewSteamIds = new[] { TargetPassengerId }
            };
            adapter.Vehicles.Add(t90);
            adapter.Vehicles.Add(civilianCar);

            // TOW-2 gunner toggles SHIFT guided mode ON and aims straight at T-90!
            var towGunner = adapter.AddShooter(GunnerId, weaponId: 24304, vehicleId: 19001, vehicleInstId: 20, seatIndex: 1,
                aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: true);
            for (var i = 0; i < 15; i++) coord.OnFixedTick(0.1f);

            AssertEx.Require(
                adapter.AudioCues.Any(a => a.PlayerId == TargetPilotId && a.Cue == OrdnanceAudioCue.RuGroundLwrBeamWarning && a.EffectId == 53087),
                "T-90 receives RU LWR beam warning when illuminated by ATGM SACLOS sight");
            AssertEx.Require(
                adapter.AudioCues.Any(a => a.PlayerId == TargetGunnerId && a.Cue == OrdnanceAudioCue.RuGroundLwrBeamWarning),
                "T-90 gunner ALSO receives LWR warning");
            AssertEx.Require(
                !adapter.AudioCues.Any(a => a.PlayerId == TargetPassengerId),
                "Civilian car without countermeasures receives ZERO ATGM warnings");

            // Launch guided TOW-2 ATGM toward T-90 -> urgent incoming ATGM alarm + chat alert!
            adapter.AudioCues.Clear();
            adapter.Notifications.Clear();
            AssertEx.Require(coord.OnProjectileFired(towGunner, new Vec3(0f, 3f, 5f), Vec3.Forward, out var towId), "TOW-2 launched");
            for (var i = 0; i < 8; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(
                adapter.AudioCues.Any(a => a.PlayerId == TargetPilotId && a.Cue == OrdnanceAudioCue.RuGroundLwrIncomingAtgm && a.EffectId == 53088),
                "T-90 receives urgent RU incoming ATGM launch alarm (53088)");
            AssertEx.Require(
                adapter.Notifications.Any(n => n.PlayerId == TargetPilotId && n.Message.Contains("ATGM", StringComparison.OrdinalIgnoreCase)),
                "T-90 driver receives ATGM smoke-screen prompt");

            // T-90 deploys smoke cloud between launcher & tank -> breaks TOW-2 guidance AND stops incoming ATGM alarm!
            coord.RegisterSmokeCloud(sourceVehicleInstanceId: 750, center: new Vec3(0f, 3f, 260f), radiusMeters: 18f, durationSeconds: 20f);
            coord.OnFixedTick(0.1f);
            var tow = coord.ActiveMissiles.First(m => m.MissileId == towId);
            AssertEx.Require(!tow.IsGuidanceActive && tow.GuidanceLostToSmoke, "Smoke breaks ATGM guidance");
            adapter.AudioCues.Clear();
            for (var i = 0; i < 10; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(
                !adapter.AudioCues.Any(a => a.PlayerId == TargetPilotId && a.Cue == OrdnanceAudioCue.RuGroundLwrIncomingAtgm),
                "Incoming ATGM alarm stops once smoke breaks guidance");
        }

        private static void TestTwoConeBoresightVsUncagedGimbalAndBehindBackDrop()
        {
            var adapter = new FakeGuidedWorldAdapter();
            var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);

            var plane = new TrackedVehicleSnapshot
            {
                InstanceId = 900, AssetId = 55000, DisplayName = "Su-25",
                Engine = VehicleEngineKind.Plane, Position = new Vec3(211f, 140f, 453f), PilotSteamId = TargetPilotId
            };
            adapter.Vehicles.Add(plane);

            var viperPilot = adapter.AddShooter(PilotId, weaponId: 49706, vehicleId: 12006, vehicleInstId: 77, seatIndex: 0,
                aimOrigin: new Vec3(0f, 140f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: true);
            viperPilot.IsDriver = true;

            for (var i = 0; i < 30; i++) coord.OnFixedTick(0.1f);
            AssertEx.Equal(0f, coord.GetPlayerLockElapsedSeconds(PilotId), "AIM-9M must NOT start lock outside ±9° boresight cone");

            viperPilot.AimForward = (plane.Position - viperPilot.AimOrigin).Normalized;
            for (var i = 0; i < 82; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(coord.IsPlayerLocked(PilotId), "AIM-9M locks when nose pointed within ±9°");

            viperPilot.AimForward = Vec3.Forward;
            coord.OnFixedTick(0.1f);
            AssertEx.Require(coord.IsPlayerLocked(PilotId), "Uncaged AIM-9M gimbal holds lock at 25° off-nose (within ±38°)");

            plane.Position = new Vec3(50f, 140f, -400f);
            coord.OnFixedTick(0.1f);
            AssertEx.Require(!coord.IsPlayerLocked(PilotId), "Target flying behind aircraft (>38° gimbal limit) drops lock immediately");
            AssertEx.Equal(0f, coord.GetPlayerLockElapsedSeconds(PilotId), "Lock timer resets to 0 when gimbal limit exceeded");
        }

        private static void TestOpusReview2FixesNoBoomerangAtgmReacquireAndSafeDefaults()
        {
            // P1-5: Fresh LoadDefaults() keeps new combat modules safe-off until operator opts in.
            var rootCfg = new GreenZone.ModExtensions.Configuration.GreenZoneModExtensionsConfiguration();
            rootCfg.LoadDefaults();
            AssertEx.Require(!rootCfg.EnableGuidedOrdnance, "LoadDefaults must leave EnableGuidedOrdnance=false (safe-off)");
            AssertEx.Require(!rootCfg.EnableMortarArtillery, "LoadDefaults must leave EnableMortarArtillery=false (safe-off)");

            // P1-2: In-flight SAM seeker gimbal check — if target passes behind missile (>42°), seeker drops lock (no boomerang!).
            var adapter = new FakeGuidedWorldAdapter();
            var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
            var jet = new TrackedVehicleSnapshot
            {
                InstanceId = 950, AssetId = 55000, DisplayName = "Fast Jet",
                Engine = VehicleEngineKind.Plane, Position = new Vec3(0f, 150f, 440f), PilotSteamId = TargetPilotId
            };
            adapter.Vehicles.Add(jet);
            var samGunner = adapter.AddShooter(GunnerId, weaponId: 31014, vehicleId: 47736, vehicleInstId: 10, seatIndex: 2,
                aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: (jet.Position - new Vec3(0f, 2f, 0f)).Normalized, guidanceKeyDown: true);
            for (var i = 0; i < 82; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(coord.IsPlayerLocked(GunnerId), "Avenger locks jet");
            AssertEx.Require(coord.OnProjectileFired(samGunner, samGunner.AimOrigin, samGunner.AimForward, out var samId), "SAM launched");
            var sam = coord.ActiveMissiles.First(m => m.MissileId == samId);
            coord.OnFixedTick(0.1f);
            AssertEx.Require(sam.IsGuidanceActive, "SAM actively tracking while target in forward gimbal");

            // Jet overshoots behind missile!
            jet.Position = new Vec3(0f, 150f, -200f);
            coord.OnFixedTick(0.1f);
            AssertEx.Require(!sam.IsGuidanceActive, "SAM drops guidance once target exceeds in-flight gimbal cone (no boomerang U-turn)");

            // P1-3: When AtgmDefaultBeamRiding=false & RequireGuidanceKeyForAtgm=true (admin opt-out), ATGM mid-flight SACLOS re-acquisition works via RMB ADS!
            var optOutCfg = GuidedOrdnanceConfig.CreateDefault();
            optOutCfg.AtgmDefaultBeamRiding = false;
            optOutCfg.Weapons.First(w => w.ProfileId == "tow2_digital_atgm").RequireGuidanceKeyForAtgm = true;
            var optOutAdapter = new FakeGuidedWorldAdapter();
            var optOutCoord = new GuidedOrdnanceCoordinator(optOutCfg, optOutAdapter);
            var towGunner = optOutAdapter.AddShooter(PilotId, weaponId: 24304, vehicleId: 47735, vehicleInstId: 50, seatIndex: 1,
                aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: false);
            optOutCoord.OnFixedTick(0.1f);
            AssertEx.Require(optOutCoord.OnProjectileFired(towGunner, new Vec3(0f, 3f, 5f), Vec3.Forward, out var towId), "Unguided TOW-2 launched when AtgmDefaultBeamRiding=false");
            var tow = optOutCoord.ActiveMissiles.First(m => m.MissileId == towId);
            AssertEx.Require(!tow.IsGuidanceActive, "TOW-2 starts unguided before ADS when AtgmDefaultBeamRiding=false");

            // Hold RMB ADS mid-flight -> guidance engages!
            towGunner.IsAimingDownSights = true;
            towGunner.AimForward = new Vec3(0.35f, 0f, 0.936f).Normalized;
            optOutCoord.OnFixedTick(0.1f);
            AssertEx.Require(tow.IsGuidanceActive, "Holding RMB ADS mid-flight re-acquires ATGM SACLOS guidance");

            // Release RMB ADS -> disengages; hold RMB ADS again -> recovers cleanly!
            towGunner.IsAimingDownSights = false;
            optOutCoord.OnFixedTick(0.1f);
            AssertEx.Require(!tow.IsGuidanceActive, "Releasing RMB ADS disengages manual SACLOS guidance");

            towGunner.IsAimingDownSights = true;
            optOutCoord.OnFixedTick(0.1f);
            AssertEx.Require(tow.IsGuidanceActive, "Re-engaging RMB ADS recovers ATGM guidance cleanly");
        }

        private static void TestAstraR2ProxFuseDetonatesAtProxPointAndRequiresClearLosToTarget()
        {
            // Case A (Astra R2 exact geometry): Armed Stinger flies z=189m -> z=199.8m (stepDist=10.8m) toward helicopter at z=200m
            // (prox sphere radius 5.5m => sphere entry at z=194.5m, step dist 5.5m). A wall sits at z=196.0m (step dist 7.0m) blocking LOS
            // between z=194.5m and target at z=200m. Proximity fuse MUST NOT trigger through the wall! Missile hits the wall at z=196.0m!
            {
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                var heli = adapter.AddHelicopter(960, 12006, "AH-1Z", new Vec3(0f, 2f, 200f), TargetPilotId);
                var gunner = adapter.AddShooter(GunnerId, weaponId: 31014, vehicleId: 47736, vehicleInstId: 10, seatIndex: 2,
                    aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: true);
                for (var i = 0; i < 82; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(coord.IsPlayerLocked(GunnerId), "Stinger locked onto heli");
                AssertEx.Require(coord.OnProjectileFired(gunner, new Vec3(0f, 2f, 0f), Vec3.Forward, out var samId), "Stinger launched");

                // Fly 73 * 2.6m = 189.8m (at 130 m/s: well past 16m arming distance, outside 5.5m prox sphere around z=200m).
                for (var i = 0; i < 73; i++) coord.OnFixedTick(0.02f);
                var sam = coord.ActiveMissiles.First(m => m.MissileId == samId);
                AssertEx.Require(Math.Abs(sam.Position.Z - 189.8f) < 0.1f, $"Stinger reached z=189.8m (actual={sam.Position.Z:F2})");
                AssertEx.Equal(0, adapter.Explosions.Count, "Not yet inside prox sphere at z=189.8m");

                // P2-2: Isolated LOS predicate — LOS is clear at missile start (z=189.8m) so SteerLockedTargetMissile keeps
                // IsGuidanceActive=true, while LOS is blocked specifically from candidateProxPoint (z=194.5m) to target (z=200m)!
                adapter.WorldLosPredicate = (from, to) => from.Z < 192.0f;
                adapter.ForcedHit = new MissileHitResult(true, new Vec3(0f, 2f, 196.0f), 0U, hitDistanceMeters: 6.2f);
                coord.OnFixedTick(0.08f); // step = 10.4m (189.8m -> 200.2m)

                AssertEx.Equal(1, adapter.Explosions.Count, "Missile detonates on physical wall at z=196m");
                AssertEx.Require(Math.Abs(adapter.Explosions[0].Pos.Z - 196.0f) < 0.05f,
                    $"P1-F residual: Wall hit detonates at z=196.0m (actual={adapter.Explosions[0].Pos.Z:F2}), NOT teleported behind wall to z=200m");
            }

            // Case B (Open air, clear LOS): Same geometry with WorldLosClear=true and no wall -> proximity fuse triggers
            // and detonates at locked target.Position (z = 200.0m) so Unturned linear blast falloff never strips ~59%
            // warhead damage on the outer 5.5m proximity sphere against fast-moving aircraft!
            {
                var adapter = new FakeGuidedWorldAdapter { WorldLosClear = true };
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                var heli = adapter.AddHelicopter(961, 12006, "AH-1Z", new Vec3(0f, 2f, 200f), TargetPilotId);
                var gunner = adapter.AddShooter(GunnerId, weaponId: 31014, vehicleId: 47736, vehicleInstId: 10, seatIndex: 2,
                    aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: true);
                for (var i = 0; i < 82; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(coord.OnProjectileFired(gunner, new Vec3(0f, 2f, 0f), Vec3.Forward, out var samId), "Stinger launched in open air");

                for (var i = 0; i < 73; i++) coord.OnFixedTick(0.02f);
                var sam = coord.ActiveMissiles.First(m => m.MissileId == samId);
                AssertEx.Require(Math.Abs(sam.Position.Z - 189.8f) < 0.1f, $"Open-air Stinger reached z=189.8m (actual={sam.Position.Z:F2})");
                AssertEx.Equal(0, adapter.Explosions.Count, "Open air before prox entry");

                coord.OnFixedTick(0.08f);
                AssertEx.Equal(1, adapter.Explosions.Count, "Open air prox fuse detonates");
                AssertEx.Require(Vec3.Distance(adapter.Explosions[0].Pos, heli.Position) < 0.01f,
                    $"v40 prox lethality: Open-air prox fuse detonates at locked target.Position z=200.0m (actual={adapter.Explosions[0].Pos.Z:F2}) for 100% warhead damage");
            }
        }

        private static void TestSplitLockTimersClassMatrixAndZeroIdAutoClassification()
        {
            // 1. Handheld MANPADS (Igla 49680, Stinger 49681) AND UAZ-452 pintle Igla (49440 on 47725) use AA_MANPADS = 6.0s!
            {
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                var heli = adapter.AddHelicopter(1001, 12004, "Mi-24V", new Vec3(0f, 120f, 440f), TargetPilotId);

                var igla = adapter.AddShooter(GunnerId, weaponId: 49680, vehicleId: 0, vehicleInstId: 0, seatIndex: 0,
                    aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: (heli.Position - new Vec3(0f, 2f, 0f)).Normalized, guidanceKeyDown: true);
                var uazIgla = adapter.AddShooter(PilotId, weaponId: 49440, vehicleId: 47725, vehicleInstId: 50, seatIndex: 1,
                    aimOrigin: new Vec3(10f, 2f, 0f), aimFwd: (heli.Position - new Vec3(10f, 2f, 0f)).Normalized, guidanceKeyDown: true);

                for (var i = 0; i < 55; i++) coord.OnFixedTick(0.1f); // 5.5s
                AssertEx.Require(!coord.IsPlayerLocked(GunnerId), "Handheld Igla must NOT lock at 5.5s (< 6.0s)");
                AssertEx.Require(!coord.IsPlayerLocked(PilotId), "UAZ-452 pintle Igla (AA_MANPADS) must NOT lock at 5.5s (< 6.0s)");

                for (var i = 0; i < 7; i++) coord.OnFixedTick(0.1f); // 6.2s
                AssertEx.Require(coord.IsPlayerLocked(GunnerId), "Handheld Igla locks cleanly at 6.0s");
                AssertEx.Require(coord.IsPlayerLocked(PilotId), "UAZ-452 pintle Igla locks cleanly at 6.0s");
            }

            // 2. Air-to-Ground Hellfire (49705, AGM_AIR_TO_GROUND): locks tanks/boats in 2.0s, STRICTLY REFUSES helicopters/planes!
            {
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                var enemyHeli = adapter.AddHelicopter(1010, 12004, "Mi-24V", new Vec3(0f, 140f, 500f), TargetPilotId);
                var enemyTank = new TrackedVehicleSnapshot
                {
                    InstanceId = 1011, AssetId = 18995, DisplayName = "T-90",
                    Engine = VehicleEngineKind.Car, HasSmokeCountermeasures = true,
                    Position = new Vec3(0f, 2f, 420f), PilotSteamId = TargetGunnerId, CrewSteamIds = new[] { TargetGunnerId }
                };
                adapter.Vehicles.Add(enemyTank);

                var apache = adapter.AddShooter(GunnerId, weaponId: 49705, vehicleId: 47720, vehicleInstId: 80, seatIndex: 1,
                    aimOrigin: new Vec3(0f, 140f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: true);
                apache.VehicleEngine = VehicleEngineKind.Helicopter;

                // Aim at enemy helicopter for 3.0s -> Hellfire MUST NOT lock aircraft!
                for (var i = 0; i < 30; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(!coord.IsPlayerLocked(GunnerId), "Hellfire (AGM_AIR_TO_GROUND) must NEVER lock helicopters/planes");
                AssertEx.Equal(0f, coord.GetPlayerLockElapsedSeconds(GunnerId), "Hellfire lock timer stays 0 on helicopter");

                // Aim down at enemy T-90 tank while holding RMB ADS -> locks in 2.0s (not at 1.5s) and fires locked missile that tracks T-90!
                apache.IsAimingDownSights = true;
                apache.AimForward = (enemyTank.Position - apache.AimOrigin).Normalized;
                for (var i = 0; i < 15; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(!coord.IsPlayerLocked(GunnerId), "Hellfire does NOT lock before 2.0s");
                for (var i = 0; i < 7; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(coord.IsPlayerLocked(GunnerId), "Hellfire locks T-90 tank cleanly at 2.0s");
                AssertEx.Require(adapter.HudUpdates.Any(h => h.State.IsLocked && h.State.StatusText == "LOCK · SHOOT"), "Hellfire digital HUD shows red LOCK · SHOOT pill");

                adapter.Notifications.Clear();
                AssertEx.Require(coord.OnProjectileFired(apache, apache.AimOrigin, apache.AimForward, out var hfId), "Locked Hellfire fires");
                var hf = coord.ActiveMissiles.First(m => m.MissileId == hfId);
                AssertEx.Equal(1011U, hf.TargetVehicleInstanceId, "Locked Hellfire binds to T-90 target instance");
                AssertEx.Require(!adapter.Notifications.Any(n => n.Message.Contains("Flares")), "Ground tank NEVER gets aircraft 'Deploy Flares' alert");

                // Smoke breaks locked Hellfire cleanly!
                coord.RegisterSmokeCloud(1011, new Vec3(0f, 70f, 250f), 25f, 20f);
                coord.OnFixedTick(0.1f);
                AssertEx.Require(!hf.IsGuidanceActive && hf.GuidanceLostToSmoke, "Smoke screen breaks locked Hellfire guidance");
            }

            // 3. Ground ATGM (TOW-2 24304, AT_GROUND_VEHICLE): locks BOTH tanks AND aircraft in 2.0s; IR flares do NOT decoy ATGM!
            {
                var adapter = new FakeGuidedWorldAdapter { FixedRandomValue = 0.0f };
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                var hoverHeli = adapter.AddHelicopter(1020, 12004, "Mi-24V", new Vec3(0f, 60f, 400f), TargetPilotId);
                var heliPilot = adapter.AddShooter(TargetPilotId, weaponId: 0, vehicleId: 12004, vehicleInstId: 1020, seatIndex: 0,
                    aimOrigin: hoverHeli.Position, aimFwd: Vec3.Forward, guidanceKeyDown: false);
                heliPilot.VehicleEngine = VehicleEngineKind.Helicopter;
                heliPilot.VehiclePosition = hoverHeli.Position;

                var bradley = adapter.AddShooter(GunnerId, weaponId: 24304, vehicleId: 19001, vehicleInstId: 85, seatIndex: 1,
                    aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: (hoverHeli.Position - new Vec3(0f, 3f, 0f)).Normalized, guidanceKeyDown: true);
                bradley.VehicleEngine = VehicleEngineKind.Car;

                for (var i = 0; i < 22; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(coord.IsPlayerLocked(GunnerId), "Ground TOW-2 (AT_GROUND_VEHICLE) locks hovering helicopter in 2.0s");
                AssertEx.Require(coord.OnProjectileFired(bradley, bradley.AimOrigin, bradley.AimForward, out var towId), "Locked TOW-2 launched at heli");
                AssertEx.Require(adapter.Notifications.Any(n => n.PlayerId == TargetPilotId && n.Message.Contains("ATGM") && !n.Message.Contains("Flares")),
                    "Helicopter warned of incoming ATGM with 'Evade / Break LOS' (not flares)");

                var tow = coord.ActiveMissiles.First(m => m.MissileId == towId);
                // Helicopter pops IR flares right in front of TOW-2 -> IRL: wire/laser ATGM is NOT decoyed by IR flares!
                heliPilot.FlareKeyDown = true;
                coord.OnFixedTick(0.05f);
                heliPilot.FlareKeyDown = false;
                tow.Position = hoverHeli.Position - (tow.Direction * 25f);
                coord.OnFixedTick(0.05f);
                AssertEx.Require(!tow.DivertedByFlare && tow.IsGuidanceActive, "IRL realism: IR flares do NOT decoy laser/wire ATGM");
            }

            // 4. Mi-24 9M114 Shturm-V (55834, AGM_AIR_ANTI_HELI): locks ground tanks + helicopters in 2.0s, REFUSES jets!
            {
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                var jet = new TrackedVehicleSnapshot
                {
                    InstanceId = 1030, AssetId = 55000, DisplayName = "F-16",
                    Engine = VehicleEngineKind.Plane, Position = new Vec3(0f, 150f, 500f), PilotSteamId = TargetPilotId
                };
                adapter.Vehicles.Add(jet);
                var mi24Gunner = adapter.AddShooter(GunnerId, weaponId: 55834, vehicleId: 12004, vehicleInstId: 90, seatIndex: 1,
                    aimOrigin: new Vec3(0f, 150f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: true);
                mi24Gunner.VehicleEngine = VehicleEngineKind.Helicopter;

                for (var i = 0; i < 25; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(!coord.IsPlayerLocked(GunnerId), "9M114 Shturm-V (AGM_AIR_ANTI_HELI) does NOT lock fast Planes");

                var heliTarget = adapter.AddHelicopter(1031, 12006, "AH-1Z", new Vec3(0f, 150f, 480f), TargetGunnerId);
                mi24Gunner.IsAimingDownSights = true;
                for (var i = 0; i < 22; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(coord.IsPlayerLocked(GunnerId), "9M114 Shturm-V (AGM_AIR_ANTI_HELI) DOES lock helicopters in 2.0s (IRL)");
            }

            // 5. ZERO-HARDCODED-ID Auto-Classifier: brand-new unlisted modded weapons work out-of-the-box via ClassMatrix!
            {
                var cfg = GuidedOrdnanceConfig.CreateDefault();
                cfg.HandheldLockDurationSeconds = 5.0f; // Custom operator config override!
                cfg.VehicleLockDurationSeconds = 1.5f;

                // 5a. Brand-new handheld Javelin (ID 61500, NOT in Weapons[]) -> AT_HANDHELD (5.0s custom, GroundAndAircraft)!
                var javShooter = new OrdnanceShooterSnapshot
                {
                    PlayerId = GunnerId, IsAlive = true, EquippedWeaponId = 61500,
                    EquippedWeaponAssetName = "fgm148_javelin", EquippedWeaponDisplayName = "FGM-148 Javelin ATGM",
                    EquippedWeaponIsProjectile = true, EquippedWeaponVehicleDamage = 4800f,
                    AimOrigin = new Vec3(0f, 2f, 0f), AimForward = Vec3.Forward
                };
                AssertEx.Require(GuidedWeaponClassifier.TryClassifyAuto(javShooter, cfg, out var javProf), "Auto-classifies brand-new handheld Javelin");
                AssertEx.Equal(GuidedWeaponClass.AtHandheld, javProf.WeaponClass, "Javelin -> AT_HANDHELD");
                AssertEx.Equal(5.0f, cfg.GetEffectiveLockDurationSeconds(javProf), "Javelin inherits custom handheldLockDurationSeconds (5.0s)");
                AssertEx.Equal(GuidedTargetFilter.GroundAndAircraft, cfg.GetEffectiveTargetFilter(javProf), "Javelin -> GroundAndAircraft");
                AssertEx.Equal(4800f, javProf.VehicleDamage, "Javelin inherits live ItemGunAsset vehicleDamage");

                // 5b. Brand-new handheld 9K333 Verba (ID 61501) -> AA_MANPADS (5.0s, AircraftOnly, Ru, AudioOnly)!
                var verbaShooter = new OrdnanceShooterSnapshot
                {
                    PlayerId = GunnerId, IsAlive = true, EquippedWeaponId = 61501,
                    EquippedWeaponAssetName = "manpads_verba_9k333", EquippedWeaponDisplayName = "ПЗРК 9К333 Верба",
                    EquippedWeaponIsProjectile = true
                };
                AssertEx.Require(GuidedWeaponClassifier.TryClassifyAuto(verbaShooter, cfg, out var verbaProf), "Auto-classifies brand-new Verba");
                AssertEx.Equal(GuidedWeaponClass.AaManpads, verbaProf.WeaponClass, "Verba -> AA_MANPADS");
                AssertEx.Equal(SeekerFaction.Ru, verbaProf.Faction, "Verba -> RU audio");
                AssertEx.Equal(GuidanceHudMode.AudioOnly, verbaProf.HudMode, "Verba -> AudioOnly");
                AssertEx.Equal(5.0f, cfg.GetEffectiveLockDurationSeconds(verbaProf), "Verba -> 5.0s handheld timer");

                // 5c. Brand-new pintle UAZ-Stinger (ID 61503 on Car without radar) -> AA_MANPADS (5.0s)!
                var uazStinger = new OrdnanceShooterSnapshot
                {
                    PlayerId = GunnerId, IsAlive = true, EquippedWeaponId = 61503,
                    EquippedWeaponAssetName = "turret_stinger_pintle", EquippedWeaponDisplayName = "FIM-92 Stinger MANPADS",
                    EquippedWeaponIsProjectile = true,
                    VehicleInstanceId = 555, VehicleAssetId = 61900, VehicleAssetName = "uaz469_aa", VehicleDisplayName = "UAZ-469",
                    VehicleEngine = VehicleEngineKind.Car, EquippedWeaponIsTurret = true
                };
                AssertEx.Require(GuidedWeaponClassifier.TryClassifyAuto(uazStinger, cfg, out var uazProf), "Auto-classifies pintle UAZ Stinger");
                AssertEx.Equal(GuidedWeaponClass.AaManpads, uazProf.WeaponClass, "Pintle UAZ Stinger -> AA_MANPADS (no radar/FLIR)");
                AssertEx.Equal(5.0f, cfg.GetEffectiveLockDurationSeconds(uazProf), "Pintle UAZ Stinger -> handheld MANPADS timer");

                // 5d. Brand-new Pantsir-S1 (ID 61502 on Car) -> AA_VEHICLE (1.5s, AircraftOnly, DigitalBrackets, Ru)!
                var pantsir = new OrdnanceShooterSnapshot
                {
                    PlayerId = GunnerId, IsAlive = true, EquippedWeaponId = 61502,
                    EquippedWeaponAssetName = "turret_57e6_sam", EquippedWeaponDisplayName = "57E6 SAM",
                    EquippedWeaponIsProjectile = true,
                    VehicleInstanceId = 556, VehicleAssetId = 61901, VehicleAssetName = "pantsir_s1", VehicleDisplayName = "Pantsir-S1",
                    VehicleEngine = VehicleEngineKind.Car, EquippedWeaponIsTurret = true
                };
                AssertEx.Require(GuidedWeaponClassifier.TryClassifyAuto(pantsir, cfg, out var pantProf), "Auto-classifies brand-new Pantsir-S1");
                AssertEx.Equal(GuidedWeaponClass.AaVehicle, pantProf.WeaponClass, "Pantsir -> AA_VEHICLE");
                AssertEx.Equal(1.5f, cfg.GetEffectiveLockDurationSeconds(pantProf), "Pantsir -> 1.5s custom vehicle timer");
                AssertEx.Equal(GuidanceHudMode.DigitalBrackets, pantProf.HudMode, "Pantsir -> DigitalBrackets");

                // 5e. Brand-new A-10 AGM-65 Maverick (ID 61505 on Plane) -> AGM_AIR_TO_GROUND (1.5s, GroundAndSeaOnly)!
                var maverick = new OrdnanceShooterSnapshot
                {
                    PlayerId = GunnerId, IsAlive = true, EquippedWeaponId = 61505,
                    EquippedWeaponAssetName = "agm65_maverick", EquippedWeaponDisplayName = "AGM-65 Maverick",
                    EquippedWeaponIsProjectile = true,
                    VehicleInstanceId = 557, VehicleAssetId = 61902, VehicleEngine = VehicleEngineKind.Plane, EquippedWeaponIsTurret = true
                };
                AssertEx.Require(GuidedWeaponClassifier.TryClassifyAuto(maverick, cfg, out var mavProf), "Auto-classifies brand-new Maverick");
                AssertEx.Equal(GuidedWeaponClass.AgmAirToGround, mavProf.WeaponClass, "Maverick -> AGM_AIR_TO_GROUND");
                AssertEx.Equal(GuidedTargetFilter.GroundAndSeaOnly, cfg.GetEffectiveTargetFilter(mavProf), "Maverick -> GroundAndSeaOnly");

                // 5f. Brand-new Ka-52 9K121 Vikhr (ID 61506 on Helicopter) -> AGM_AIR_ANTI_HELI (1.5s, GroundAndHelicopters)!
                var vikhr = new OrdnanceShooterSnapshot
                {
                    PlayerId = GunnerId, IsAlive = true, EquippedWeaponId = 61506,
                    EquippedWeaponAssetName = "turret_9k121_vikhr", EquippedWeaponDisplayName = "ПТУР 9К121 Вихрь",
                    EquippedWeaponIsProjectile = true,
                    VehicleInstanceId = 558, VehicleAssetId = 61903, VehicleDisplayName = "Ka-52", VehicleEngine = VehicleEngineKind.Helicopter, EquippedWeaponIsTurret = true
                };
                AssertEx.Require(GuidedWeaponClassifier.TryClassifyAuto(vikhr, cfg, out var vikhrProf), "Auto-classifies brand-new Ka-52 Vikhr");
                AssertEx.Equal(GuidedWeaponClass.AgmAirAntiHeli, vikhrProf.WeaponClass, "Vikhr -> AGM_AIR_ANTI_HELI");
                AssertEx.Equal(GuidedTargetFilter.GroundAndHelicopters, cfg.GetEffectiveTargetFilter(vikhrProf), "Vikhr -> GroundAndHelicopters");

                // 5g. Negative guards: RPG-7, Assault Rifle, M203, S-5K NAR, Apache Door MG, AND bullet-firing AA autocannon MUST NOT auto-classify!
                foreach (var (id, name, disp, proj, inVeh) in new (ushort, string, string, bool, bool)[]
                {
                    (61507, "rpg7", "Гранатомёт РПГ-7", true, false),
                    (61508, "ak12", "Штурмовая винтовка АК-12", false, false),
                    (61509, "m203_m406", "Подствольный гранатомёт M203", true, false),
                    (61510, "ub32_s5k", "57mm S-5K NAR", true, true),
                    (61511, "apache_door_mg", "AH-64D Apache Door MG", false, true),
                    (61512, "pantsir_2a38m_aa", "Pantsir 30mm AA Autocannon", false, true)
                })
                {
                    var neg = new OrdnanceShooterSnapshot
                    {
                        PlayerId = GunnerId, IsAlive = true, EquippedWeaponId = id,
                        EquippedWeaponAssetName = name, EquippedWeaponDisplayName = disp,
                        EquippedWeaponIsProjectile = proj,
                        VehicleInstanceId = inVeh ? 600U : 0U,
                        VehicleEngine = inVeh ? VehicleEngineKind.Helicopter : (VehicleEngineKind?)null
                    };
                    AssertEx.Require(!GuidedWeaponClassifier.TryClassifyAuto(neg, cfg, out _), $"Unguided '{disp}' MUST NOT auto-classify as guided");
                }
            }

            // 6. Config roundtrip + v3 -> v4 migration preserves custom bindings while applying 6s/2s + ClassMatrix!
            using (var scope = new TempDirectoryScope("guided-v4-matrix"))
            {
                var host = new RecordingHost(scope.DirectoryPath);
                var store = new GuidedOrdnanceConfigStore(scope.DirectoryPath);
                var custom = GuidedOrdnanceConfig.CreateDefault();
                custom.HandheldLockDurationSeconds = 5.5f;
                custom.VehicleLockDurationSeconds = 2.5f;
                custom.ClassMatrix.AgmAirAntiHeli.TargetFilter = GuidedTargetFilter.GroundAndSeaOnly;
                store.Save(custom, host);

                var reloaded = store.LoadOrCreate(host);
                AssertEx.Equal(5.5f, reloaded.HandheldLockDurationSeconds, "HandheldLockDurationSeconds roundtrips");
                AssertEx.Equal(2.5f, reloaded.VehicleLockDurationSeconds, "VehicleLockDurationSeconds roundtrips");
                AssertEx.Equal(GuidedTargetFilter.GroundAndSeaOnly, reloaded.ClassMatrix.AgmAirAntiHeli.TargetFilter, "ClassMatrix custom TargetFilter roundtrips");

                // v3 -> v5 migration
                File.WriteAllText(store.ConfigFilePath, "{\"schemaVersion\":3,\"flareKey\":{\"source\":\"Prone\",\"pluginKeyIndex\":0,\"toggleMode\":false}}", Encoding.UTF8);
                var mig = store.LoadOrCreate(host);
                AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, mig.SchemaVersion, "v3 migrated to v5");
                AssertEx.Equal(6.0f, mig.HandheldLockDurationSeconds, "v5 migration sets 6s handheld lock");
                AssertEx.Equal(2.0f, mig.VehicleLockDurationSeconds, "v5 migration sets 2s vehicle lock");
                AssertEx.Equal(OrdnanceKeySource.Prone, mig.FlareKey.Source, "v5 migration preserves custom non-default flare key (Prone)");
                AssertEx.Require(File.Exists(store.ConfigFilePath + ".v3.bak"), "v5 migration writes .v3.bak backup");
            }
        }

        private static void TestAstraR3Fixes_DisabledProfileAndFailClosed_PreLaunchFlares_InPlaceV3Migration_AndP2s()
        {
            // P1-1a: Explicitly disabled Hellfire (49705) MUST NOT be re-enabled by zero-ID GuidedWeaponClassifier!
            {
                var cfg = GuidedOrdnanceConfig.CreateDefault();
                var hfProfile = cfg.Weapons.First(w => w.ProfileId == "agm114_hellfire_atgm");
                hfProfile.Enabled = false;

                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(cfg, adapter);
                adapter.Vehicles.Add(new TrackedVehicleSnapshot
                {
                    InstanceId = 2001, AssetId = 18995, DisplayName = "T-90",
                    Engine = VehicleEngineKind.Car, Position = new Vec3(0f, 2f, 400f)
                });
                var apache = adapter.AddShooter(GunnerId, weaponId: 49705, vehicleId: 47720, vehicleInstId: 80, seatIndex: 1,
                    aimOrigin: new Vec3(0f, 100f, 0f), aimFwd: (new Vec3(0f, 2f, 400f) - new Vec3(0f, 100f, 0f)).Normalized, guidanceKeyDown: true);
                apache.VehicleEngine = VehicleEngineKind.Helicopter;
                apache.EquippedWeaponAssetName = "turret_agm114_hellfire";
                apache.EquippedWeaponDisplayName = "AGM-114 Hellfire ATGM";
                apache.EquippedWeaponIsProjectile = true;
                apache.EquippedWeaponIsTurret = true;

                for (var i = 0; i < 25; i++) coord.OnFixedTick(0.1f);
                AssertEx.Equal(0f, coord.GetPlayerLockElapsedSeconds(GunnerId), "P1-1: Disabled Hellfire does NOT acquire lock via auto-classifier");
                AssertEx.Require(!coord.OnProjectileFired(apache, apache.AimOrigin, apache.AimForward, out _),
                    "P1-1: Disabled Hellfire is NOT hijacked by auto-classifier on OnProjectileFired");

                // Also verify disabled handheld MANPADS (49680) held by a passenger inside a vehicle (!isTurret) is NOT re-enabled!
                cfg.Weapons.First(w => w.ProfileId == "manpads_igla_9k38_sam").Enabled = false;
                var heli = adapter.AddHelicopter(2002, 12004, "Mi-24V", new Vec3(0f, 120f, 450f), TargetPilotId);
                var passengerIgla = adapter.AddShooter(PilotId, weaponId: 49680, vehicleId: 47733, vehicleInstId: 81, seatIndex: 3,
                    aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: (heli.Position - new Vec3(0f, 3f, 0f)).Normalized, guidanceKeyDown: true);
                passengerIgla.EquippedWeaponIsTurret = false;
                passengerIgla.EquippedWeaponIsProjectile = true;
                passengerIgla.EquippedWeaponAssetName = "manpads_igla_9k38";
                passengerIgla.EquippedWeaponDisplayName = "ПЗРК Игла";
                for (var i = 0; i < 65; i++) coord.OnFixedTick(0.1f);
                AssertEx.Equal(0f, coord.GetPlayerLockElapsedSeconds(PilotId), "P1-1: Disabled handheld Igla held by vehicle passenger is NOT re-enabled");
                AssertEx.Require(!coord.OnProjectileFired(passengerIgla, passengerIgla.AimOrigin, passengerIgla.AimForward, out _),
                    "P1-1: Disabled handheld Igla held by passenger is NOT hijacked on fire");
            }

            // P1-1b: Corrupt JSON fails strictly CLOSED (AutoClassifyUnknownWeapons == false, GroundWarnings disabled)!
            using (var corruptScope = new TempDirectoryScope("guided-corrupt-failclosed"))
            {
                var host = new RecordingHost(corruptScope.DirectoryPath);
                var store = new GuidedOrdnanceConfigStore(corruptScope.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);
                File.WriteAllText(store.ConfigFilePath, "{ broken json !!!", Encoding.UTF8);
                var failClosed = store.LoadOrCreate(host);
                AssertEx.Require(!failClosed.AutoClassifyUnknownWeapons, "P1-1: Corrupt JSON disables AutoClassifyUnknownWeapons (fail-closed)");
                AssertEx.Require(!failClosed.Flares.Enabled && !failClosed.HelicopterWarnings.Enabled && !failClosed.GroundWarnings.Enabled,
                    "P1-1: Corrupt JSON disables flares & warnings");
                AssertEx.Equal(0, failClosed.Weapons.Count, "P1-1: Corrupt JSON yields empty weapons");
            }

            // P1-2: Pre-launch IR flares MUST NOT reset TOW-2 or Shturm-V lock (neither during acquisition nor after locked!),
            // while IR flares DO immediately reset IR SAM (Avenger Stinger) lock!
            {
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                var heli = adapter.AddHelicopter(2010, 12004, "Mi-24V", new Vec3(0f, 80f, 420f), TargetPilotId);
                var heliPilot = adapter.AddShooter(TargetPilotId, weaponId: 0, vehicleId: 12004, vehicleInstId: 2010, seatIndex: 0,
                    aimOrigin: heli.Position, aimFwd: Vec3.Forward, guidanceKeyDown: false);
                heliPilot.VehicleEngine = VehicleEngineKind.Helicopter;
                heliPilot.VehiclePosition = heli.Position;

                var bradley = adapter.AddShooter(GunnerId, weaponId: 24304, vehicleId: 19001, vehicleInstId: 85, seatIndex: 1,
                    aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: (heli.Position - new Vec3(0f, 3f, 0f)).Normalized, guidanceKeyDown: true);
                bradley.VehicleEngine = VehicleEngineKind.Car;

                var avenger = adapter.AddShooter(PilotId, weaponId: 31014, vehicleId: 47736, vehicleInstId: 86, seatIndex: 2,
                    aimOrigin: new Vec3(10f, 3f, 0f), aimFwd: (heli.Position - new Vec3(10f, 3f, 0f)).Normalized, guidanceKeyDown: true);
                avenger.VehicleEngine = VehicleEngineKind.Car;

                // Acquire 1.2s on both Bradley TOW-2 and Avenger Stinger, then pop IR flares during acquisition!
                for (var i = 0; i < 12; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(coord.GetPlayerLockElapsedSeconds(GunnerId) >= 1.15f, "TOW acquiring at 1.2s");
                AssertEx.Require(coord.GetPlayerLockElapsedSeconds(PilotId) >= 1.15f, "Stinger acquiring at 1.2s");

                heliPilot.FlareKeyDown = true;
                coord.OnFixedTick(0.1f);
                heliPilot.FlareKeyDown = false;
                AssertEx.Equal(0f, coord.GetPlayerLockElapsedSeconds(PilotId), "P1-2: IR flares immediately reset IR SAM (Avenger Stinger) acquisition");
                AssertEx.Require(coord.GetPlayerLockElapsedSeconds(GunnerId) >= 1.25f, "P1-2: IR flares do NOT reset TOW-2 acquisition");

                // Wait for TOW-2 to reach full 2.0s lock, wait out flare cooldown, pop flares again BEFORE launch -> TOW stays LOCKED!
                for (var i = 0; i < 10; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(coord.IsPlayerLocked(GunnerId), "TOW-2 locked at 2.0s");
                coord.RearmHelicopterFlares(2010);
                heliPilot.FlareKeyDown = true;
                coord.OnFixedTick(0.1f);
                heliPilot.FlareKeyDown = false;
                AssertEx.Require(coord.IsPlayerLocked(GunnerId), "P1-2: IR flares deployed BEFORE launch do NOT break locked TOW-2");
            }

            // P1-3: Full in-place v3 -> v4 migration preserves custom weapon profiles, custom stats, smoke rules, warnings & disabled flags;
            // and refuses to overwrite original file if backup write fails!
            using (var v3Scope = new TempDirectoryScope("guided-v3-inplace-mig"))
            {
                var host = new RecordingHost(v3Scope.DirectoryPath);
                var store = new GuidedOrdnanceConfigStore(v3Scope.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

                var fullV3 =
                    "{\n" +
                    "  \"schemaVersion\": 3,\n" +
                    "  \"flareKey\": {\"source\": \"Prone\", \"pluginKeyIndex\": 0, \"toggleMode\": false},\n" +
                    "  \"helicopterWarnings\": {\"enabled\": true, \"lowHealthThreshold01\": 0.42},\n" +
                    "  \"smokeLaunchers\": [{\"ruleId\": \"custom_smoke_999\", \"enabled\": true, \"launcherItemId\": 62999}],\n" +
                    "  \"weapons\": [\n" +
                    "    {\"profileId\": \"agm114_hellfire_atgm\", \"enabled\": true, \"weaponItemId\": 49705, \"guidanceKind\": \"AtgmSaclos\", \"lockDurationSeconds\": 8.0, \"maxRangeMeters\": 2400, \"vehicleDamage\": 5200, \"flightTrailEffectId\": 53105, \"explosionEffectId\": 53034},\n" +
                    "    {\"profileId\": \"uaz452_igla_sam\", \"enabled\": false, \"weaponItemId\": 49440, \"vehicleId\": 47725, \"guidanceKind\": \"SamAircraftOnly\", \"lockDurationSeconds\": 8.0},\n" +
                    "    {\"profileId\": \"custom_spg_missile\", \"enabled\": true, \"weaponItemId\": 62000, \"guidanceKind\": \"AtgmSaclos\", \"lockDurationSeconds\": 3.5, \"maxRangeMeters\": 420, \"vehicleDamage\": 7777}\n" +
                    "  ]\n" +
                    "}\n";
                File.WriteAllText(store.ConfigFilePath, fullV3, Encoding.UTF8);

                var mig = store.LoadOrCreate(host);
                AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, mig.SchemaVersion, "P1-3: Migrated v3 -> v5 in-place");
                AssertEx.Require(File.Exists(store.ConfigFilePath + ".v3.bak"), "P1-3: .v3.bak written");
                AssertEx.Equal(0.42f, mig.HelicopterWarnings.LowHealthThreshold01, "P1-3: Custom warning threshold preserved");
                AssertEx.Require(mig.SmokeLaunchers.Any(s => s.RuleId == "custom_smoke_999"), "P1-3: Custom smoke rule preserved");

                var migHf = mig.Weapons.First(w => w.ProfileId == "agm114_hellfire_atgm");
                AssertEx.Equal(5200f, migHf.VehicleDamage, "P1-3: Operator custom Hellfire vehicleDamage preserved");
                AssertEx.Equal(450f, migHf.MaxRangeMeters, "v9 migration caps oversized legacy Hellfire maxRangeMeters (2400 -> 450)");
                AssertEx.Equal(GuidedWeaponClass.AgmAirToGround, migHf.WeaponClass, "P1-3: Hellfire class upgraded to AgmAirToGround");
                AssertEx.Equal(2.0f, mig.GetEffectiveLockDurationSeconds(migHf), "P1-3: Legacy 8.0s reset to inherit 2.0s vehicle timer");

                var migUaz = mig.Weapons.First(w => w.ProfileId == "uaz452_igla_sam");
                AssertEx.Require(!migUaz.Enabled, "P1-3: Disabled built-in profile stays disabled");

                var migCustom = mig.Weapons.FirstOrDefault(w => w.ProfileId == "custom_spg_missile");
                AssertEx.Require(migCustom != null && migCustom.VehicleDamage == 7777f && migCustom.LockDurationSeconds == 3.5f && migCustom.MaxRangeMeters == 420f,
                    "P1-3: Custom operator weapon profile + custom damage + custom 3.5s timer + custom 420m range preserved intact");
            }

            // P1-3 backup failure safety: if .v3.bak path cannot be written (occupied by a directory), live v3 file MUST NOT be overwritten!
            using (var bakFailScope = new TempDirectoryScope("guided-v3-bakfail"))
            {
                var host = new RecordingHost(bakFailScope.DirectoryPath);
                var store = new GuidedOrdnanceConfigStore(bakFailScope.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);
                var originalV3 = "{\"schemaVersion\":3,\"weapons\":[{\"profileId\":\"custom_keep\",\"weaponItemId\":62001}]}";
                File.WriteAllText(store.ConfigFilePath, originalV3, Encoding.UTF8);
                Directory.CreateDirectory(store.ConfigFilePath + ".v3.bak"); // Forces AtomicWriteUtf8 to throw!

                var loaded = store.LoadOrCreate(host);
                AssertEx.Equal(3, loaded.SchemaVersion, "P1-3: Migration aborted safely when backup fails");
                AssertEx.Equal(originalV3, File.ReadAllText(store.ConfigFilePath, Encoding.UTF8),
                    "P1-3: Original v3 file left completely untouched when backup cannot be written");
            }

            // P2-3, P2-4, P2-5: SAM allowTargetLock=false, manual SACLOS SmokeBreaksGuidance=false, and passenger handheld Javelin = 6s!
            {
                var cfg = GuidedOrdnanceConfig.CreateDefault();
                // P2-5: Passenger seated in a truck holding a handheld Javelin (EquippedWeaponIsTurret == false) -> AT_HANDHELD (6s, BarricadeDamage=0)!
                var passengerJavelin = new OrdnanceShooterSnapshot
                {
                    PlayerId = GunnerId, IsAlive = true, EquippedWeaponId = 61550,
                    EquippedWeaponAssetName = "fgm148_javelin", EquippedWeaponDisplayName = "FGM-148 Javelin ATGM",
                    EquippedWeaponIsProjectile = true, EquippedWeaponIsTurret = false,
                    EquippedWeaponBarricadeDamage = 500f,
                    VehicleInstanceId = 777, VehicleAssetId = 47733, VehicleEngine = VehicleEngineKind.Car
                };
                AssertEx.Require(GuidedWeaponClassifier.TryClassifyAuto(passengerJavelin, cfg, out var pjProf), "P2-5: Passenger handheld Javelin classified");
                AssertEx.Equal(GuidedWeaponClass.AtHandheld, pjProf.WeaponClass, "P2-5: Passenger handheld Javelin -> AT_HANDHELD (not vehicle turret)");
                AssertEx.Equal(6.0f, cfg.GetEffectiveLockDurationSeconds(pjProf), "P2-5: Passenger handheld Javelin gets 6s handheld timer");
                AssertEx.Equal(0f, pjProf.BarricadeDamage, "P2-5: Passenger handheld Javelin keeps BarricadeDamage=0");

                // P2-3: SAM respects ClassMatrix.AaVehicle.AllowTargetLock == false!
                cfg.ClassMatrix.AaVehicle.AllowTargetLock = false;
                var samAdapter = new FakeGuidedWorldAdapter();
                var samCoord = new GuidedOrdnanceCoordinator(cfg, samAdapter);
                var h = samAdapter.AddHelicopter(2050, 12004, "Mi-24V", new Vec3(0f, 120f, 450f), TargetPilotId);
                samAdapter.AddShooter(GunnerId, weaponId: 31014, vehicleId: 47736, vehicleInstId: 10, seatIndex: 2,
                    aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: (h.Position - new Vec3(0f, 2f, 0f)).Normalized, guidanceKeyDown: true);
                for (var i = 0; i < 25; i++) samCoord.OnFixedTick(0.1f);
                AssertEx.Require(!samCoord.IsPlayerLocked(GunnerId), "P2-3: SAM respects AllowTargetLock=false");

                // P2-4: Manual SACLOS respects ClassMatrix.AtGroundVehicle.SmokeBreaksGuidance == false!
                cfg.ClassMatrix.AtGroundVehicle.SmokeBreaksGuidance = false;
                var saclosAdapter = new FakeGuidedWorldAdapter();
                var saclosCoord = new GuidedOrdnanceCoordinator(cfg, saclosAdapter);
                var g = saclosAdapter.AddShooter(GunnerId, weaponId: 24304, vehicleId: 19001, vehicleInstId: 20, seatIndex: 1,
                    aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: true);
                saclosCoord.OnFixedTick(0.1f);
                AssertEx.Require(saclosCoord.OnProjectileFired(g, new Vec3(0f, 3f, 5f), Vec3.Forward, out var mid), "SACLOS TOW fired");
                saclosCoord.RegisterSmokeCloud(99, new Vec3(0f, 3f, 60f), 20f, 20f);
                saclosCoord.OnFixedTick(0.1f);
                var towM = saclosCoord.ActiveMissiles.First(m => m.MissileId == mid);
                AssertEx.Require(towM.IsGuidanceActive && !towM.GuidanceLostToSmoke,
                    "P2-4: Manual SACLOS respects SmokeBreaksGuidance=false");
            }
        }

        private static void TestPlaytest4UnifiedAdsLockAllClassesZeroShiftConflictAndBtr90Konkurs()
        {
            // 1. Handheld AA_MANPADS (49680 Igla & 49681 Stinger) + AT_HANDHELD (auto-classified Javelin):
            //    RMB ADS (IsAimingDownSights) locks automatically; pressing SHIFT alone MUST NOT trigger acquisition!
            {
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                var heli = adapter.AddHelicopter(3001, 12004, "Mi-24V", new Vec3(0f, 120f, 450f), TargetPilotId);
                var tank = new TrackedVehicleSnapshot
                {
                    InstanceId = 3002, AssetId = 18995, DisplayName = "T-90",
                    Engine = VehicleEngineKind.Car, Position = new Vec3(0f, 2f, 350f)
                };
                adapter.Vehicles.Add(tank);

                var igla = adapter.AddShooter(GunnerId, weaponId: 49680, vehicleId: 0, vehicleInstId: 0, seatIndex: 0,
                    aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: (heli.Position - new Vec3(0f, 2f, 0f)).Normalized, guidanceKeyDown: false);
                igla.GuidanceKeyDown = true;
                igla.IsAimingDownSights = false;

                var stinger = adapter.AddShooter(PilotId, weaponId: 49681, vehicleId: 0, vehicleInstId: 0, seatIndex: 0,
                    aimOrigin: new Vec3(5f, 2f, 0f), aimFwd: (heli.Position - new Vec3(5f, 2f, 0f)).Normalized, guidanceKeyDown: false);
                stinger.GuidanceKeyDown = true;
                stinger.IsAimingDownSights = false;

                var javelin = adapter.AddShooter(76561198000010099UL, weaponId: 61500, vehicleId: 0, vehicleInstId: 0, seatIndex: 0,
                    aimOrigin: new Vec3(10f, 2f, 0f), aimFwd: (tank.Position - new Vec3(10f, 2f, 0f)).Normalized, guidanceKeyDown: false);
                javelin.EquippedWeaponIsProjectile = true;
                javelin.EquippedWeaponAssetName = "fgm148_javelin";
                javelin.EquippedWeaponDisplayName = "FGM-148 Javelin ATGM";
                javelin.GuidanceKeyDown = true;
                javelin.IsAimingDownSights = false;

                for (var i = 0; i < 65; i++) coord.OnFixedTick(0.1f);
                AssertEx.Equal(0f, coord.GetPlayerLockElapsedSeconds(GunnerId), "Handheld Igla (49680) MUST ignore SHIFT when not aiming down sights");
                AssertEx.Equal(0f, coord.GetPlayerLockElapsedSeconds(PilotId), "Handheld Stinger (49681) MUST ignore SHIFT when not aiming down sights");
                AssertEx.Equal(0f, coord.GetPlayerLockElapsedSeconds(76561198000010099UL), "Handheld Javelin (AT_HANDHELD) MUST ignore SHIFT when not aiming down sights");
                AssertEx.Equal(0, adapter.AudioCues.Count, "No seeker audio emitted from SHIFT alone on handheld launchers");

                // Hold RMB ADS (no Shift!) -> all 3 acquire & lock cleanly in 6.0s!
                igla.GuidanceKeyDown = false;
                igla.IsAimingDownSights = true;
                stinger.GuidanceKeyDown = false;
                stinger.IsAimingDownSights = true;
                javelin.GuidanceKeyDown = false;
                javelin.IsAimingDownSights = true;

                for (var i = 0; i < 62; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(coord.IsPlayerLocked(GunnerId), "Handheld Igla (49680) locks on RMB ADS without Shift");
                AssertEx.Require(coord.IsPlayerLocked(PilotId), "Handheld Stinger (49681) locks on RMB ADS without Shift");
                AssertEx.Require(coord.IsPlayerLocked(76561198000010099UL), "Handheld Javelin (AT_HANDHELD) locks on RMB ADS without Shift");

                // Releasing RMB ADS immediately resets lock AND stops lock audio!
                adapter.StoppedAudioCues.Clear();
                igla.IsAimingDownSights = false;
                stinger.IsAimingDownSights = false;
                javelin.IsAimingDownSights = false;
                coord.OnFixedTick(0.05f);
                AssertEx.Require(!coord.IsPlayerLocked(GunnerId), "Igla lock resets immediately on RMB release");
                AssertEx.Require(!coord.IsPlayerLocked(PilotId), "Stinger lock resets immediately on RMB release");
                AssertEx.Require(adapter.StoppedAudioCues.Any(s => s.PlayerId == GunnerId && s.EffectId == 53083), "Igla RU lock audio stopped on RMB release");
                AssertEx.Require(adapter.StoppedAudioCues.Any(s => s.PlayerId == PilotId && s.EffectId == 53081), "Stinger USA lock audio stopped on RMB release");
            }

            // 2. BTR-90 (403, Seat 1) Konkurs (49419) & Tunguska (47727, 49443):
            //    Unified RMB ADS locks cleanly in 2.0s; SHIFT alone does not conflict; admin opt-in Shift hold mode also works consistently without silent toggle-off!
            {
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                var targetTank = new TrackedVehicleSnapshot
                {
                    InstanceId = 3010, AssetId = 19002, DisplayName = "M1A2 Abrams",
                    Engine = VehicleEngineKind.Car, Position = new Vec3(0f, 2f, 400f)
                };
                var targetHeli = adapter.AddHelicopter(3011, 12006, "AH-1Z Viper", new Vec3(0f, 120f, 440f), TargetPilotId);
                adapter.Vehicles.Add(targetTank);

                var btr90 = adapter.AddShooter(GunnerId, weaponId: 49419, vehicleId: 403, vehicleInstId: 40, seatIndex: 1,
                    aimOrigin: new Vec3(0f, 2.5f, 0f), aimFwd: (targetTank.Position - new Vec3(0f, 2.5f, 0f)).Normalized, guidanceKeyDown: false);
                btr90.VehicleEngine = VehicleEngineKind.Car;
                btr90.GuidanceKeyDown = true;
                btr90.IsAimingDownSights = false;

                var tunguska = adapter.AddShooter(PilotId, weaponId: 49443, vehicleId: 47727, vehicleInstId: 41, seatIndex: 1,
                    aimOrigin: new Vec3(20f, 3f, 0f), aimFwd: (targetHeli.Position - new Vec3(20f, 3f, 0f)).Normalized, guidanceKeyDown: false);
                tunguska.VehicleEngine = VehicleEngineKind.Car;
                tunguska.GuidanceKeyDown = true;
                tunguska.IsAimingDownSights = false;

                for (var i = 0; i < 25; i++) coord.OnFixedTick(0.1f);
                AssertEx.Equal(0f, coord.GetPlayerLockElapsedSeconds(GunnerId), "BTR-90 Konkurs (49419) ignores Shift in unified RMB ADS default");
                AssertEx.Equal(0f, coord.GetPlayerLockElapsedSeconds(PilotId), "Tunguska (49443) ignores Shift in unified RMB ADS default");

                // Scope with RMB ADS -> both lock in 2.0s!
                btr90.GuidanceKeyDown = false;
                btr90.IsAimingDownSights = true;
                tunguska.GuidanceKeyDown = false;
                tunguska.IsAimingDownSights = true;

                for (var i = 0; i < 22; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(coord.IsPlayerLocked(GunnerId), "BTR-90 (403) Konkurs (49419) locks ground armor in 2.0s via RMB ADS");
                AssertEx.Require(coord.IsPlayerLocked(PilotId), "Tunguska (47727) 9M311 locks aircraft in 2.0s via RMB ADS");
                AssertEx.Require(coord.OnProjectileFired(btr90, btr90.AimOrigin, btr90.AimForward, out var konkursId), "BTR-90 fires locked Konkurs");
                var konkurs = coord.ActiveMissiles.First(m => m.MissileId == konkursId);
                AssertEx.Require(konkurs.IsGuidanceActive && konkurs.TargetVehicleInstanceId == 3010U, "Locked Konkurs missile tracks target M1A2 Abrams");

                // BTR-90 (403) Konkurs (49419) fired WITHOUT RMB/lock STILL flies in SACLOS beam-riding mode following live aim ray,
                // and drops SACLOS guidance cleanly when gunner V-switches away or exits vehicle!
                btr90.IsAimingDownSights = false;
                btr90.GuidanceKeyDown = false;
                btr90.AimForward = Vec3.Forward;
                coord.OnFixedTick(0.1f);
                AssertEx.Require(!coord.IsPlayerLocked(GunnerId), "Konkurs unlocked without RMB");
                AssertEx.Require(coord.OnProjectileFired(btr90, new Vec3(0f, 2.5f, 5f), Vec3.Forward, out var beamId),
                    "BTR-90 Konkurs fires cleanly WITHOUT RMB/lock");
                var beamMissile = coord.ActiveMissiles.First(m => m.MissileId == beamId);
                AssertEx.Require(beamMissile.IsGuidanceActive && beamMissile.TargetVehicleInstanceId == 0U,
                    "BTR-90 Konkurs fired without RMB/lock launches in always-on SACLOS beam-riding mode");
                btr90.AimForward = new Vec3(0.45f, 0f, 0.893f).Normalized;
                for (var i = 0; i < 12; i++) coord.OnFixedTick(0.08f);
                AssertEx.Require(beamMissile.Direction.X > 0.2f,
                    "BTR-90 Konkurs fired without RMB/lock steers smoothly via SACLOS toward live aim ray");

                // V-switch away from Konkurs to 2A42 30mm (15455) drops SACLOS beam-riding cleanly!
                btr90.EquippedWeaponId = 15455;
                coord.OnFixedTick(0.08f);
                AssertEx.Require(!beamMissile.IsGuidanceActive, "V-switch away from Konkurs cleanly drops active SACLOS beam-riding");

                // Admin opt-in Shift hold mode (AutoAcquireOnAds=false, AtgmToggleGuidanceOnPress=false): repeated Shift taps never silently toggle OFF while held!
                var shiftCfg = GuidedOrdnanceConfig.CreateDefault();
                var konkursProf = shiftCfg.Weapons.First(w => w.ProfileId == "konkurs_9m113_atgm");
                AssertEx.Require(!konkursProf.AtgmToggleGuidanceOnPress, "konkurs_9m113_atgm defaults to AtgmToggleGuidanceOnPress=false");
                konkursProf.AutoAcquireOnAds = false;
                konkursProf.IgnoreGuidanceKeyWhenAdsOnly = false;
                var shiftAdapter = new FakeGuidedWorldAdapter();
                shiftAdapter.Vehicles.Add(targetTank);
                var shiftCoord = new GuidedOrdnanceCoordinator(shiftCfg, shiftAdapter);
                var btrShift = shiftAdapter.AddShooter(GunnerId, weaponId: 49419, vehicleId: 403, vehicleInstId: 42, seatIndex: 1,
                    aimOrigin: new Vec3(0f, 2.5f, 0f), aimFwd: (targetTank.Position - new Vec3(0f, 2.5f, 0f)).Normalized, guidanceKeyDown: false);
                btrShift.GuidanceKeyDown = true;
                btrShift.IsAimingDownSights = false;
                shiftCoord.OnFixedTick(0.1f);
                btrShift.GuidanceKeyDown = false;
                shiftCoord.OnFixedTick(0.1f);
                btrShift.GuidanceKeyDown = true; // Second press MUST hold ON, NOT silently toggle OFF!
                for (var i = 0; i < 22; i++) shiftCoord.OnFixedTick(0.1f);
                AssertEx.Require(shiftCoord.IsPlayerLocked(GunnerId) && shiftCoord.IsPlayerAtgmGuidedActive(GunnerId),
                    "BTR-90 Konkurs in hold-Shift mode stays ON on repeated Shift holds (never silently toggles OFF)");
            }
        }

        private static void TestPlaytest4CleanLockAudioZeroOverlapCadenceAndImmediateStop()
        {
            var adapter = new FakeGuidedWorldAdapter();
            var cfg = GuidedOrdnanceConfig.CreateDefault();
            var coord = new GuidedOrdnanceCoordinator(cfg, adapter);
            var heli = adapter.AddHelicopter(3100, 12006, "AH-1Z Viper", new Vec3(0f, 120f, 440f), TargetPilotId);

            var tunguska = adapter.AddShooter(GunnerId, weaponId: 49443, vehicleId: 47727, vehicleInstId: 60, seatIndex: 1,
                aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: (heli.Position - new Vec3(0f, 3f, 0f)).Normalized, guidanceKeyDown: false);
            tunguska.IsAimingDownSights = true;

            // 1. Acquiring phase (0.0s .. 1.9s): clean 0.40s one-shot beep cadence ("пик-пик-пик"), ZERO lock tones!
            for (var i = 0; i < 19; i++) coord.OnFixedTick(0.1f);
            var seekerBeeps = adapter.AudioCues.Where(a => a.PlayerId == GunnerId && a.EffectId == 53082).ToList();
            var lockTonesBeforeLock = adapter.AudioCues.Where(a => a.PlayerId == GunnerId && a.EffectId == 53083).ToList();
            AssertEx.Require(seekerBeeps.Count >= 4 && seekerBeeps.Count <= 6,
                $"Acquiring emits crisp 0.40s beeps over 1.9s (expected 5, actual={seekerBeeps.Count})");
            AssertEx.Equal(0, lockTonesBeforeLock.Count, "Zero lock tones before 2.0s lock completes");

            // 2. Acquiring -> Locked transition at 2.0s: MUST immediately call StopPlayerAudioCue(53082) and trigger 53083 ONCE!
            adapter.AudioCues.Clear();
            adapter.StoppedAudioCues.Clear();
            coord.OnFixedTick(0.1f); // hits 2.0s -> Locked!
            AssertEx.Require(coord.IsPlayerLocked(GunnerId), "Tunguska locked at 2.0s");
            AssertEx.Require(adapter.StoppedAudioCues.Any(s => s.PlayerId == GunnerId && s.EffectId == 53082),
                "Transition Acquiring->Locked immediately clears seeker beep (53082)");
            AssertEx.Equal(1, adapter.AudioCues.Count(a => a.PlayerId == GunnerId && a.EffectId == 53083),
                "Transition Acquiring->Locked starts continuous lock tone (53083) ONCE");

            // 3. Hold steady lock for 20.0s (< LockAudioRefreshSeconds 25.0s) -> ZERO additional triggers (ZERO overlap / cacophony)!
            adapter.AudioCues.Clear();
            adapter.StoppedAudioCues.Clear();
            for (var i = 0; i < 200; i++) coord.OnFixedTick(0.1f);
            AssertEx.Equal(0, adapter.AudioCues.Count(a => a.PlayerId == GunnerId && (a.EffectId == 53082 || a.EffectId == 53083)),
                "Sustained lock over 20s emits ZERO duplicate lock triggers (ZERO overlap)");

            // 4. Advance past 25.0s LockAudioRefreshSeconds -> refreshes cleanly via Clear(53083) + Trigger(53083) ONCE!
            for (var i = 0; i < 55; i++) coord.OnFixedTick(0.1f); // 25.5s total since lock start
            AssertEx.Equal(1, adapter.StoppedAudioCues.Count(s => s.PlayerId == GunnerId && s.EffectId == 53083),
                "Lock tone past 25s clears old looping effect before refreshing");
            AssertEx.Equal(1, adapter.AudioCues.Count(a => a.PlayerId == GunnerId && a.EffectId == 53083),
                "Lock tone refreshes cleanly ONCE at 25s");

            // 5. Firing missile immediately silences lock tone!
            adapter.StoppedAudioCues.Clear();
            AssertEx.Require(coord.OnProjectileFired(tunguska, tunguska.AimOrigin, tunguska.AimForward, out _), "Tunguska fired locked SAM");
            AssertEx.Require(adapter.StoppedAudioCues.Any(s => s.PlayerId == GunnerId && s.EffectId == 53083),
                "Firing weapon immediately calls StopPlayerAudioCue(53083)");

            // 6. Re-lock and verify immediate silence on: (a) LOS break, (b) weapon V-switch, (c) vehicle exit, (d) death, (e) disconnect, (f) Shutdown!
            // (a) LOS break
            for (var i = 0; i < 22; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(coord.IsPlayerLocked(GunnerId), "Re-locked for LOS break test");
            adapter.StoppedAudioCues.Clear();
            adapter.WorldLosClear = false;
            coord.OnFixedTick(0.1f);
            AssertEx.Require(adapter.StoppedAudioCues.Any(s => s.PlayerId == GunnerId && s.EffectId == 53083), "LOS break immediately stops lock audio");
            adapter.WorldLosClear = true;

            // (b) Weapon swap (V-switch 49443 -> 49442 2A38M autocannon)
            for (var i = 0; i < 22; i++) coord.OnFixedTick(0.1f);
            adapter.StoppedAudioCues.Clear();
            tunguska.EquippedWeaponId = 49442;
            coord.OnFixedTick(0.1f);
            AssertEx.Require(adapter.StoppedAudioCues.Any(s => s.PlayerId == GunnerId && s.EffectId == 53083), "Weapon V-switch immediately stops lock audio");
            tunguska.EquippedWeaponId = 49443;

            // (c) Vehicle exit
            for (var i = 0; i < 22; i++) coord.OnFixedTick(0.1f);
            adapter.StoppedAudioCues.Clear();
            tunguska.VehicleInstanceId = 0;
            tunguska.VehicleAssetId = 0;
            tunguska.EquippedWeaponId = 0;
            coord.OnFixedTick(0.1f);
            AssertEx.Require(adapter.StoppedAudioCues.Any(s => s.PlayerId == GunnerId && s.EffectId == 53083), "Vehicle exit immediately stops lock audio");
            tunguska.VehicleInstanceId = 60;
            tunguska.VehicleAssetId = 47727;
            tunguska.EquippedWeaponId = 49443;

            // (d) Death
            for (var i = 0; i < 22; i++) coord.OnFixedTick(0.1f);
            adapter.StoppedAudioCues.Clear();
            tunguska.IsAlive = false;
            coord.OnFixedTick(0.1f);
            AssertEx.Require(adapter.StoppedAudioCues.Any(s => s.PlayerId == GunnerId && s.EffectId == 53083), "Player death immediately stops lock audio");
            tunguska.IsAlive = true;

            // (e) Disconnect (OnPlayerRemoved)
            for (var i = 0; i < 22; i++) coord.OnFixedTick(0.1f);
            adapter.StoppedAudioCues.Clear();
            coord.OnPlayerRemoved(GunnerId);
            AssertEx.Require(adapter.StoppedAudioCues.Any(s => s.PlayerId == GunnerId && s.EffectId == 53083), "Player disconnect immediately stops lock audio");

            // (f) Plugin Shutdown
            for (var i = 0; i < 22; i++) coord.OnFixedTick(0.1f);
            adapter.StoppedAudioCues.Clear();
            coord.Shutdown();
            AssertEx.Require(adapter.StoppedAudioCues.Any(s => s.PlayerId == GunnerId && s.EffectId == 53083), "Plugin Shutdown immediately stops lock audio");
        }

        private static void TestPlaytest4SpaceJumpFlareKeyAndBoardingHint()
        {
            var cfg = GuidedOrdnanceConfig.CreateDefault();
            AssertEx.Equal(OrdnanceKeySource.Jump, cfg.FlareKey.Source, "Default FlareKey is Jump (SPACE / keys[0])");
            AssertEx.Equal("SPACE", cfg.FlareKey.ToDisplayName(), "FlareKey display name is SPACE");

            var adapter = new FakeGuidedWorldAdapter();
            var coord = new GuidedOrdnanceCoordinator(cfg, adapter);
            var heli = adapter.AddHelicopter(3200, 12006, "AH-1Z Viper", new Vec3(0f, 150f, 300f), TargetPilotId, TargetGunnerId);

            var pilot = adapter.AddShooter(TargetPilotId, weaponId: 0, vehicleId: 12006, vehicleInstId: 3200, seatIndex: 0,
                aimOrigin: heli.Position, aimFwd: Vec3.Forward, guidanceKeyDown: false);
            pilot.VehicleEngine = VehicleEngineKind.Helicopter;
            pilot.VehiclePosition = heli.Position;
            pilot.VehicleForward = Vec3.Forward;

            var copilot = adapter.AddShooter(TargetGunnerId, weaponId: 0, vehicleId: 12006, vehicleInstId: 3200, seatIndex: 1,
                aimOrigin: heli.Position, aimFwd: Vec3.Forward, guidanceKeyDown: false);
            copilot.VehicleEngine = VehicleEngineKind.Helicopter;
            copilot.VehiclePosition = heli.Position;
            copilot.VehicleForward = Vec3.Forward;

            // Playtest #5: Boarding an aircraft MUST emit ZERO chat spam about flares (no boarding hint for pilot or gunner)!
            coord.OnFixedTick(0.1f);
            coord.OnFixedTick(0.1f);
            AssertEx.Equal(0, adapter.Notifications.Count,
                "Boarding aircraft emits ZERO flare chat notifications (no boarding spam)");

            // Gunner (Seat 1) pressing SPACE MUST NOT deploy flares!
            copilot.FlareKeyDown = true;
            coord.OnFixedTick(0.1f);
            copilot.FlareKeyDown = false;
            AssertEx.Equal(24, coord.GetRemainingFlares(3200), "Gunner Seat 1 pressing SPACE does NOT deploy flares");
            AssertEx.Equal(0, coord.ActiveFlares.Count, "No flares spawned by Seat 1 gunner");
            AssertEx.Equal(0, adapter.Notifications.Count, "Gunner Seat 1 pressing SPACE emits ZERO flare notifications");

            // Pilot (Seat 0) presses SPACE (FlareKeyDown) -> immediately dispenses Cartridge #0 and ripples remaining 3 at 0.11s cadence!
            pilot.FlareKeyDown = true;
            coord.OnFixedTick(0.1f);
            pilot.FlareKeyDown = false;
            AssertEx.Equal(20, coord.GetRemainingFlares(3200), "Pilot pressing SPACE (Jump) deploys 4 flares (24 -> 20)");
            AssertEx.Equal(1, coord.ActiveFlares.Count, "Cartridge #0 dispensed immediately on SPACE press");
            for (var i = 0; i < 4; i++) coord.OnFixedTick(0.1f);
            AssertEx.Equal(4, coord.ActiveFlares.Count, "All 4 IR flare decoys spawned across 0.11s staggered ripple");
            AssertEx.Equal(1, adapter.Notifications.Count(n => n.PlayerId == TargetPilotId && n.Message.Contains("20/24")),
                "Pilot receives deploy chat notification once when actually deploying flares");
        }

        private static void TestCarbonP12_GuidedOrdnanceV4ToV5MigrationPreservesCustomAndUpgradesDefaults()
        {
            // Case 1: Existing v4 config with legacy default FlareKey=LeanRight (or Crouch), atgmToggleGuidanceOnPress=true, missing Abrams 19002, and custom operator profile/damage
            using (var scope = new TempDirectoryScope("guided-v4-to-v5"))
            {
                var host = new RecordingHost(scope.DirectoryPath);
                var store = new GuidedOrdnanceConfigStore(scope.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

                var v4Json =
                    "{\n" +
                    "  \"schemaVersion\": 4,\n" +
                    "  \"flareKey\": {\"source\": \"LeanRight\", \"pluginKeyIndex\": 0, \"toggleMode\": false},\n" +
                    "  \"audioPulseIntervalSeconds\": 0.85,\n" +
                    "  \"groundWarnings\": {\"enabled\": true, \"countermeasureVehicleIds\": [403, 18995, 60123]},\n" +
                    "  \"weapons\": [\n" +
                    "    {\"profileId\": \"konkurs_9m113_atgm\", \"enabled\": true, \"weaponItemId\": 49419, \"guidanceKind\": \"AtgmSaclos\", \"atgmToggleGuidanceOnPress\": true, \"vehicleDamage\": 4444, \"flightTrailEffectId\": 53107, \"explosionEffectId\": 52971},\n" +
                    "    {\"profileId\": \"custom_operator_sam\", \"enabled\": true, \"weaponItemId\": 62111, \"guidanceKind\": \"SamAircraftOnly\", \"atgmToggleGuidanceOnPress\": true, \"vehicleDamage\": 2222}\n" +
                    "  ]\n" +
                    "}\n";
                File.WriteAllText(store.ConfigFilePath, v4Json, Encoding.UTF8);

                var mig = store.LoadOrCreate(host);
                AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, mig.SchemaVersion, "P1-2: Migrated v4 -> v6");
                AssertEx.Require(File.Exists(store.ConfigFilePath + ".v4.bak"), "P1-2: .v4.bak written before overwrite");
                AssertEx.Equal(OrdnanceKeySource.Jump, mig.FlareKey.Source, "P1-2: Legacy LeanRight flareKey upgraded to Jump (Space)");
                AssertEx.Require(mig.AtgmDefaultBeamRiding, "P1-2: AtgmDefaultBeamRiding enabled on v5 migration");
                AssertEx.Equal(0.40f, mig.SeekerPulseIntervalSeconds, "P1-2: SeekerPulseIntervalSeconds=0.40s applied");
                AssertEx.Equal(25.0f, mig.LockAudioRefreshSeconds, "P1-2: LockAudioRefreshSeconds=25.0s applied");
                AssertEx.Require(mig.GroundWarnings.CountermeasureVehicleIds.Contains(19002), "P1-2: M1A2 Abrams (19002) backfilled into CountermeasureVehicleIds");
                AssertEx.Require(mig.GroundWarnings.CountermeasureVehicleIds.Contains(60123), "P1-2: Custom operator countermeasure vehicle ID preserved");

                var konkurs = mig.Weapons.First(w => w.ProfileId == "konkurs_9m113_atgm");
                AssertEx.Equal(4444f, konkurs.VehicleDamage, "P1-2: Operator custom damage preserved on v4->v5 migration");
                AssertEx.Require(!konkurs.AtgmToggleGuidanceOnPress && konkurs.AutoAcquireOnAds && konkurs.IgnoreGuidanceKeyWhenAdsOnly,
                    "P1-2: Konkurs upgraded to unified RMB ADS & AtgmToggleGuidanceOnPress=false");

                var custom = mig.Weapons.FirstOrDefault(w => w.ProfileId == "custom_operator_sam");
                AssertEx.Require(custom != null && custom.VehicleDamage == 2222f, "P1-2: Custom operator profile preserved on v4->v5 migration");
            }

            // Case 2: Legacy Crouch flareKey ALSO migrates to Jump, while backup failure refuses overwrite!
            using (var bakFail = new TempDirectoryScope("guided-v4-bakfail"))
            {
                var host = new RecordingHost(bakFail.DirectoryPath);
                var store = new GuidedOrdnanceConfigStore(bakFail.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);
                var origV4 = "{\"schemaVersion\":4,\"flareKey\":{\"source\":\"Crouch\"}}";
                File.WriteAllText(store.ConfigFilePath, origV4, Encoding.UTF8);
                Directory.CreateDirectory(store.ConfigFilePath + ".v4.bak");

                var loaded = store.LoadOrCreate(host);
                AssertEx.Equal(4, loaded.SchemaVersion, "P1-2: Backup failure aborts v4->v5 migration safely");
                AssertEx.Equal(origV4, File.ReadAllText(store.ConfigFilePath, Encoding.UTF8), "P1-2: Original v4 file untouched on backup failure");
            }
        }

        private static void TestCarbonP23_HudClearsOnDigitalToAudioOnlySwitchAndEffectiveFlareKeyLabels()
        {
            var adapter = new FakeGuidedWorldAdapter();
            var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
            var heli = adapter.AddHelicopter(3300, 12004, "Mi-24V", new Vec3(0f, 150f, 500f), TargetPilotId);

            // 1. Pilot with custom `/gzkey flare e` (EffectiveFlareKeyLabel="E") gets [E] in BOTH boarding hint and missile launch alert!
            var pilot = adapter.AddShooter(TargetPilotId, weaponId: 0, vehicleId: 12004, vehicleInstId: 3300, seatIndex: 0,
                aimOrigin: heli.Position, aimFwd: Vec3.Forward, guidanceKeyDown: false);
            pilot.VehicleEngine = VehicleEngineKind.Helicopter;
            pilot.EffectiveFlareKeyLabel = "E";

            // Boarding without being locked emits ZERO chat spam even with custom /gzkey flare label!
            coord.OnFixedTick(0.1f);
            AssertEx.Equal(0, adapter.Notifications.Count(n => n.PlayerId == TargetPilotId),
                "Playtest #5: Boarding helicopter emits ZERO flare chat spam even with custom /gzkey flare label");

            var viperGunner = adapter.AddShooter(PilotId, weaponId: 49706, vehicleId: 12006, vehicleInstId: 3301, seatIndex: 1,
                aimOrigin: new Vec3(0f, 150f, 0f), aimFwd: (heli.Position - new Vec3(0f, 150f, 0f)).Normalized, guidanceKeyDown: false);
            viperGunner.IsAimingDownSights = true;

            for (var i = 0; i < 22; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(adapter.Notifications.Any(n => n.PlayerId == TargetPilotId && n.Message.Contains("(E)")),
                "v40: Lock warning displays player's effective /gzkey flare label (E)");

            adapter.Notifications.Clear();
            AssertEx.Require(coord.OnProjectileFired(viperGunner, viperGunner.AimOrigin, viperGunner.AimForward, out _), "SAM fired at pilot");
            AssertEx.Require(adapter.Notifications.Any(n => n.PlayerId == TargetPilotId && n.Message.Contains("Deploy Flares (E)!")),
                "P2-3: Missile launch warning displays player's effective /gzkey flare label (E)");

            // 2. DigitalBrackets HUD open (Sidewinder 49706 scanning empty sky) -> switch directly to AudioOnly (Igla 49680 on foot)
            //    MUST immediately clear the 53095 DigitalBrackets HUD so brackets never stick!
            adapter.Vehicles.Clear();
            coord.OnFixedTick(0.1f); // Viper Sidewinder scanning empty sky -> DigitalBrackets HUD is open!
            AssertEx.Require(adapter.HudUpdates.Any(h => h.PlayerId == PilotId && h.State.StatusText == "SCANNING AIR"),
                "DigitalBrackets HUD open while scanning empty sky");

            adapter.HudClears.Clear();
            viperGunner.EquippedWeaponId = 49680; // AudioOnly handheld Igla
            viperGunner.VehicleInstanceId = 0;
            viperGunner.VehicleAssetId = 0;
            viperGunner.EquippedWeaponIsTurret = false;
            coord.OnFixedTick(0.1f);
            AssertEx.Require(adapter.HudClears.Contains(PilotId),
                "P2-3: Switching from DigitalBrackets weapon directly to AudioOnly weapon immediately clears targeting HUD");
        }

        private static void TestPlaytest4V35_PilotOnlyFlaresOnApacheAndViperWithReliableVfx()
        {
            var cfg = GuidedOrdnanceConfig.CreateDefault();
            AssertEx.Equal((byte)0, cfg.Flares.MaxFlareOperatorSeatIndex, "Default MaxFlareOperatorSeatIndex is 0 (pilot-only)");

            foreach (var (heliAssetId, heliName, instId) in new (ushort, string, uint)[]
            {
                (47740, "AH-64D Apache", 4100U),
                (12006, "AH-1Z Viper", 4101U)
            })
            {
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(cfg, adapter);
                var heli = adapter.AddHelicopter(instId, heliAssetId, heliName, new Vec3(0f, 160f, 300f), TargetPilotId, TargetGunnerId);

                var pilot = adapter.AddShooter(TargetPilotId, weaponId: 0, vehicleId: heliAssetId, vehicleInstId: instId, seatIndex: 0,
                    aimOrigin: heli.Position, aimFwd: Vec3.Forward, guidanceKeyDown: false);
                pilot.VehicleEngine = VehicleEngineKind.Helicopter;
                pilot.VehiclePosition = heli.Position;
                pilot.VehicleForward = Vec3.Forward;

                var gunner = adapter.AddShooter(TargetGunnerId, weaponId: 49705, vehicleId: heliAssetId, vehicleInstId: instId, seatIndex: 1,
                    aimOrigin: heli.Position, aimFwd: Vec3.Forward, guidanceKeyDown: false);
                gunner.VehicleEngine = VehicleEngineKind.Helicopter;
                gunner.VehiclePosition = heli.Position;
                gunner.VehicleForward = Vec3.Forward;

                coord.OnFixedTick(0.1f);
                AssertEx.Equal(0, adapter.Notifications.Count(n => n.PlayerId == TargetPilotId),
                    $"{heliName} Seat 0 pilot receives ZERO boarding flare chat spam");
                AssertEx.Equal(0, adapter.Notifications.Count(n => n.PlayerId == TargetGunnerId),
                    $"{heliName} Seat 1 gunner receives ZERO boarding flare chat spam");

                // Seat 1 gunner presses Space -> strictly blocked!
                gunner.FlareKeyDown = true;
                coord.OnFixedTick(0.1f);
                gunner.FlareKeyDown = false;
                AssertEx.Equal(24, coord.GetRemainingFlares(instId), $"{heliName} Seat 1 gunner CANNOT deploy flares");
                AssertEx.Equal(0, coord.ActiveFlares.Count, $"{heliName} zero flare decoys spawned by gunner");

                // Seat 0 pilot presses Space -> dispenses Cartridge #0 immediately + ripples remaining 3 at 0.11s cadence (all RELIABLE 53096 VFX + 53097 pop audio)!
                adapter.WorldEffects.Clear();
                pilot.FlareKeyDown = true;
                coord.OnFixedTick(0.1f);
                pilot.FlareKeyDown = false;
                AssertEx.Equal(20, coord.GetRemainingFlares(instId), $"{heliName} Seat 0 pilot deploys 4 flares (24 -> 20)");
                AssertEx.Equal(1, adapter.Notifications.Count(n => n.PlayerId == TargetPilotId && n.Message.Contains("20/24")),
                    $"{heliName} Seat 0 pilot receives flare deploy notification");
                AssertEx.Equal(1, adapter.WorldEffects.Count(e => e.EffectId == 53096 && e.Reliable),
                    $"{heliName} pilot spawns Cartridge #0 RELIABLE 53096 immediately at t=0");
                for (var r = 0; r < 4; r++) coord.OnFixedTick(0.1f);
                AssertEx.Equal(4, adapter.WorldEffects.Count(e => e.EffectId == 53096 && e.Reliable),
                    $"{heliName} pilot spawns all 4 RELIABLE 53096 IR flare visual effects across 0.11s ripple");
                AssertEx.Equal(4, adapter.WorldEffects.Count(e => e.EffectId == 53097 && e.Reliable),
                    $"{heliName} pilot plays 4 RELIABLE 53097 IR flare dispenser pop audio effects");
            }
        }

        private static void TestPlaytest4V35_ApacheViperGunnerAndLinebackerStingerHudZeroDistanceZeroFlightTime()
        {
            var adapter = new FakeGuidedWorldAdapter { SimulatedLrfDistanceMeters = 456f };
            var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);

            var enemyHeli = adapter.AddHelicopter(4200, 12004, "Mi-24P Hind", new Vec3(0f, 120f, 440f), TargetPilotId);
            var enemyTank = new TrackedVehicleSnapshot
            {
                InstanceId = 4201, AssetId = 47727, DisplayName = "2K22 Tunguska",
                Engine = VehicleEngineKind.Car, Position = new Vec3(0f, 2f, 400f), HealthFraction01 = 1f
            };
            adapter.Vehicles.Add(enemyTank);

            // 1. M6 Linebacker (47730 Seat 1, Stinger 31014): idle READY -> SCANNING AIR -> red LOCK · SHOOT (NEVER "TOW"!)
            var linebacker = adapter.AddShooter(GunnerId, weaponId: 31014, vehicleId: 47730, vehicleInstId: 4210, seatIndex: 1,
                aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: (enemyHeli.Position - new Vec3(0f, 3f, 0f)).Normalized, guidanceKeyDown: false);
            linebacker.VehicleEngine = VehicleEngineKind.Car;

            coord.OnFixedTick(0.1f);
            var lbReady = adapter.HudUpdates.Last(h => h.PlayerId == GunnerId).State;
            AssertEx.Equal("FIM-92 STINGER", lbReady.TargetName, "Linebacker standby HUD displays FIM-92 STINGER");
            AssertEx.Equal("STINGER READY", lbReady.StatusText, "Linebacker standby HUD displays STINGER READY (NOT TOW!)");
            AssertEx.Require(!lbReady.StatusText.Contains("TOW", StringComparison.OrdinalIgnoreCase), "Linebacker HUD contains ZERO TOW text");
            AssertEx.Equal(-1, lbReady.BracketStageIndex, "Standby HUD hides closing brackets until RMB scanning");

            linebacker.IsAimingDownSights = true;
            coord.OnFixedTick(0.1f);
            var lbScan = adapter.HudUpdates.Last(h => h.PlayerId == GunnerId).State;
            AssertEx.Equal("SCANNING AIR", lbScan.StatusText, "Linebacker acquiring shows SCANNING AIR below HUD");
            for (var i = 0; i < 21; i++) coord.OnFixedTick(0.1f);
            var lbLock = adapter.HudUpdates.Last(h => h.PlayerId == GunnerId).State;
            AssertEx.Require(lbLock.IsLocked && lbLock.StatusText == "LOCK · SHOOT", "Linebacker lock switches status pill to LOCK · SHOOT");

            // 2. AH-64D Apache (47740 Seat 1, Hellfire 49705): idle HELLFIRE READY -> SCANNING GND -> LOCK · SHOOT!
            var apacheGunner = adapter.AddShooter(PilotId, weaponId: 49705, vehicleId: 47740, vehicleInstId: 4211, seatIndex: 1,
                aimOrigin: new Vec3(0f, 120f, 0f), aimFwd: (enemyTank.Position - new Vec3(0f, 120f, 0f)).Normalized, guidanceKeyDown: false);
            apacheGunner.VehicleEngine = VehicleEngineKind.Helicopter;

            coord.OnFixedTick(0.1f);
            var apReady = adapter.HudUpdates.Last(h => h.PlayerId == PilotId).State;
            AssertEx.Equal("AGM-114K HELLFIRE", apReady.TargetName, "Apache Seat 1 gunner gets AGM-114K HELLFIRE HUD immediately on standby");
            AssertEx.Equal("HELLFIRE READY", apReady.StatusText, "Apache Seat 1 gunner sees HELLFIRE READY");

            apacheGunner.IsAimingDownSights = true;
            coord.OnFixedTick(0.1f);
            AssertEx.Equal("SCANNING GND", adapter.HudUpdates.Last(h => h.PlayerId == PilotId).State.StatusText,
                "Apache Seat 1 gunner acquiring shows SCANNING GND below HUD");
            for (var i = 0; i < 21; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(adapter.HudUpdates.Last(h => h.PlayerId == PilotId).State.IsLocked &&
                             adapter.HudUpdates.Last(h => h.PlayerId == PilotId).State.StatusText == "LOCK · SHOOT",
                "Apache Seat 1 gunner lock switches to LOCK · SHOOT");

            // 3. AH-1Z Viper (12006 Seat 1, AIM-9M 49706): idle AIM-9M READY -> SCANNING AIR -> LOCK · SHOOT!
            const ulong viperGunnerId = 76561198000010777UL;
            var viperGunner = adapter.AddShooter(viperGunnerId, weaponId: 49706, vehicleId: 12006, vehicleInstId: 4212, seatIndex: 1,
                aimOrigin: new Vec3(0f, 120f, 0f), aimFwd: (enemyHeli.Position - new Vec3(0f, 120f, 0f)).Normalized, guidanceKeyDown: false);
            viperGunner.VehicleEngine = VehicleEngineKind.Helicopter;
            coord.OnFixedTick(0.1f);
            AssertEx.Equal("AIM-9M READY", adapter.HudUpdates.Last(h => h.PlayerId == viperGunnerId).State.StatusText,
                "Viper Seat 1 gunner sees AIM-9M READY standby HUD");
            viperGunner.IsAimingDownSights = true;
            for (var i = 0; i < 22; i++) coord.OnFixedTick(0.1f);
            AssertEx.Equal("LOCK · SHOOT", adapter.HudUpdates.Last(h => h.PlayerId == viperGunnerId).State.StatusText,
                "Viper Seat 1 gunner lock switches to LOCK · SHOOT");

            // 4. STRICT UX INVARIANT across EVERY HUD update and notification:
            //    ZERO "Locked <Distance>", ZERO "m)" distance suffix in StatusText, and ZERO flight-time ("TOF"/"TTI"/"ETA"/"s"/"сек")!
            foreach (var upd in adapter.HudUpdates)
            {
                var st = upd.State.StatusText ?? string.Empty;
                AssertEx.Require(!st.Contains("Locked ", StringComparison.OrdinalIgnoreCase), $"ZERO 'Locked <Dist>' in StatusText: '{st}'");
                AssertEx.Require(!st.Contains("TOF", StringComparison.OrdinalIgnoreCase) &&
                                 !st.Contains("TTI", StringComparison.OrdinalIgnoreCase) &&
                                 !st.Contains("ETA", StringComparison.OrdinalIgnoreCase) &&
                                 !st.Contains("сек", StringComparison.OrdinalIgnoreCase),
                    $"ZERO flight-time text in guided StatusText: '{st}'");
                AssertEx.Require(!System.Text.RegularExpressions.Regex.IsMatch(st, @"\d+\s*[mм]\b"),
                    $"ZERO distance numbers duplicated inside StatusText (distance belongs ONLY in unified LrfRangeText): '{st}'");
                AssertEx.Require(!System.Text.RegularExpressions.Regex.IsMatch(st, @"\d+(\.\d+)?s\b"),
                    $"ZERO countdown/flight-time seconds inside StatusText: '{st}'");
            }

            foreach (var note in adapter.Notifications)
            {
                AssertEx.Require(!note.Message.Contains("TOF", StringComparison.OrdinalIgnoreCase) &&
                                 !note.Message.Contains("ETA", StringComparison.OrdinalIgnoreCase) &&
                                 !note.Message.Contains("TTI", StringComparison.OrdinalIgnoreCase),
                    $"ZERO SAM/ATGM flight-time in notifications: '{note.Message}'");
            }
        }

        private static void TestPlaytest4V35_DeadAndExplodedVehiclesBlockedFromSamAndAtgmLockAndBreakMidFlight()
        {
            var adapter = new FakeGuidedWorldAdapter();
            var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);

            // 1. Dead/exploded helicopter & 0-HP tank MUST NEVER be locked by Stinger SAM OR TOW/Hellfire/Konkurs/Refleks ATGMs!
            var deadHeli = adapter.AddHelicopter(4300, 12004, "Destroyed Mi-24", new Vec3(0f, 120f, 440f), TargetPilotId);
            deadHeli.IsDead = true;
            var zeroHpTank = new TrackedVehicleSnapshot
            {
                InstanceId = 4301, AssetId = 18995, DisplayName = "Burning T-90",
                Engine = VehicleEngineKind.Car, Position = new Vec3(0f, 2f, 400f),
                IsDead = false, HealthFraction01 = 0f
            };
            adapter.Vehicles.Add(zeroHpTank);

            var stinger = adapter.AddShooter(GunnerId, weaponId: 31014, vehicleId: 47730, vehicleInstId: 4310, seatIndex: 1,
                aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: (deadHeli.Position - new Vec3(0f, 3f, 0f)).Normalized, guidanceKeyDown: true);
            var hellfire = adapter.AddShooter(PilotId, weaponId: 49705, vehicleId: 47740, vehicleInstId: 4311, seatIndex: 1,
                aimOrigin: new Vec3(0f, 120f, 0f), aimFwd: (zeroHpTank.Position - new Vec3(0f, 120f, 0f)).Normalized, guidanceKeyDown: true);
            var konkurs = adapter.AddShooter(76561198000010801UL, weaponId: 49419, vehicleId: 403, vehicleInstId: 4312, seatIndex: 1,
                aimOrigin: new Vec3(10f, 3f, 0f), aimFwd: (zeroHpTank.Position - new Vec3(10f, 3f, 0f)).Normalized, guidanceKeyDown: true);
            var tow = adapter.AddShooter(76561198000010802UL, weaponId: 24304, vehicleId: 19001, vehicleInstId: 4313, seatIndex: 1,
                aimOrigin: new Vec3(-10f, 3f, 0f), aimFwd: (zeroHpTank.Position - new Vec3(-10f, 3f, 0f)).Normalized, guidanceKeyDown: true);
            var refleks = adapter.AddShooter(76561198000010803UL, weaponId: 49429, vehicleId: 18995, vehicleInstId: 4314, seatIndex: 1,
                aimOrigin: new Vec3(20f, 3f, 0f), aimFwd: (zeroHpTank.Position - new Vec3(20f, 3f, 0f)).Normalized, guidanceKeyDown: true);

            for (var i = 0; i < 25; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(!coord.IsPlayerLocked(GunnerId) && coord.GetPlayerLockElapsedSeconds(GunnerId) == 0f,
                "Stinger SAM refuses to lock dead/exploded aircraft");
            AssertEx.Require(!coord.IsPlayerLocked(PilotId) && coord.GetPlayerLockElapsedSeconds(PilotId) == 0f,
                "Hellfire ATGM refuses to lock 0-HP destroyed tank");
            AssertEx.Require(!coord.IsPlayerLocked(76561198000010801UL) && !coord.IsPlayerLocked(76561198000010802UL) && !coord.IsPlayerLocked(76561198000010803UL),
                "Konkurs, TOW-2, and Refleks ATGMs ALL refuse to lock dead/0-HP vehicles");

            // 2. Revive targets, acquire full locks, fire missiles, then destroy targets -> locks break & homing stops IMMEDIATELY!
            deadHeli.IsDead = false;
            deadHeli.HealthFraction01 = 1f;
            zeroHpTank.IsDead = false;
            zeroHpTank.HealthFraction01 = 1f;

            for (var i = 0; i < 22; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(coord.IsPlayerLocked(GunnerId), "Stinger locked onto live heli");
            AssertEx.Require(coord.IsPlayerLocked(PilotId), "Hellfire locked onto live tank");
            AssertEx.Require(coord.OnProjectileFired(stinger, stinger.AimOrigin, stinger.AimForward, out var samId), "Stinger fired");
            AssertEx.Require(coord.OnProjectileFired(hellfire, hellfire.AimOrigin, hellfire.AimForward, out var hfId), "Hellfire fired");
            var sam = coord.ActiveMissiles.First(m => m.MissileId == samId);
            var hf = coord.ActiveMissiles.First(m => m.MissileId == hfId);
            AssertEx.Require(sam.IsGuidanceActive && hf.IsGuidanceActive, "Both missiles actively homing");

            // Re-acquire lock on Konkurs so we also verify mid-lock break on OnVehicleDestroyed!
            AssertEx.Require(coord.IsPlayerLocked(76561198000010801UL), "Konkurs locked onto live tank");
            deadHeli.IsDead = true;
            deadHeli.HealthFraction01 = 0f;
            zeroHpTank.IsDead = true;
            zeroHpTank.HealthFraction01 = 0f;
            coord.OnVehicleDestroyed(4300U);
            coord.OnVehicleDestroyed(4301U);
            coord.OnFixedTick(0.05f);

            AssertEx.Require(!coord.IsPlayerLocked(76561198000010801UL), "OnVehicleDestroyed immediately breaks active ATGM lock");
            AssertEx.Require(!sam.IsGuidanceActive, "Destroyed helicopter immediately terminates in-flight SAM homing");
            AssertEx.Require(!hf.IsGuidanceActive, "Destroyed tank immediately terminates in-flight Hellfire homing");
        }

        private static void TestPlaytest4V35_UnifiedLiveLaserRangefinderAllFcsAndGuidedZeroSpamAndTeardown()
        {
            // 1. Formatting boundary tests
            AssertEx.Equal("LRF 0642M", GuidedOrdnanceCoordinator.FormatLaserRangefinderText(642.2f, 2500f, 1), "Format 642.2m -> LRF 0642M");
            AssertEx.Equal("LRF 0045M", GuidedOrdnanceCoordinator.FormatLaserRangefinderText(45f, 2500f, 1), "Format 45m -> LRF 0045M");
            AssertEx.Equal("LRF 1250M", GuidedOrdnanceCoordinator.FormatLaserRangefinderText(1248f, 2500f, 5), "Rounding step 5m -> LRF 1250M");
            AssertEx.Equal("LRF ----M", GuidedOrdnanceCoordinator.FormatLaserRangefinderText(null, 2500f, 1), "Sky / miss -> LRF ----M");
            AssertEx.Equal("LRF ----M", GuidedOrdnanceCoordinator.FormatLaserRangefinderText(2600f, 2500f, 1), ">2500m -> LRF ----M");

            // 2. Per-vehicle / per-seat electronic FCS LRF eligibility across NATO & RU electronic optics!
            var cfg = GuidedOrdnanceConfig.CreateDefault();
            var electronicSeats = new (ushort VehicleId, byte SeatIndex, ushort WeaponId, string Label)[]
            {
                (19002, 1, 19993, "Abrams Seat 1 120mm GPS"),
                (19002, 2, 34703, "Abrams Seat 2 CROWS II"),
                (19001, 1, 13940, "Bradley Seat 1 25mm IBAS"),
                (19001, 1, 49713, "Bradley Seat 1 coax M240C IBAS"),
                (47730, 1, 13940, "Linebacker Seat 1 25mm IBAS"),
                (47730, 1, 49713, "Linebacker Seat 1 coax M240C IBAS"),
                (47740, 1, 49702, "Apache Seat 1 30mm M-TADS"),
                (12006, 1, 11940, "Viper Seat 1 20mm TSS"),
                (33023, 1, 31009, "Stryker MGS Seat 1 105mm GPS"),
                (5621,  1, 34703, "Stryker ICV Seat 1 CROWS II"),
                (47728, 1, 34703, "Stryker MC Seat 1 CROWS II"),
                (33013, 2, 34703, "HMMWV CROWS Seat 2"),
                (33017, 1, 34703, "M-ATV CROWS Seat 1"),
                (47729, 1, 49701, "LAV-AD Seat 1 GAU-12 FLIR"),
                (47736, 2, 34703, "Avenger Seat 2 M3P FLIR"),
                (18995, 1, 31016, "T-90 Seat 1 1G46"),
                (47716, 1, 49426, "T-72 Seat 1 TPD-K1"),
                (18994, 1, 20501, "BMP-3 Seat 1 1K13-2"),
                (403,   1, 15455, "BTR-90 Seat 1 BPK-M"),
                (47727, 1, 49442, "Tunguska Seat 1 2A38M FCS"),
                (23021, 1, 13131, "Shilka Seat 1 RPK-2")
            };
            foreach (var (vehId, seat, gunId, label) in electronicSeats)
            {
                AssertEx.Require(cfg.SupportsLaserRangefinder(vehId, seat, gunId, isVehicleMountedTurret: true, isDigitalGuidedWeapon: false),
                    $"Electronic FCS station '{label}' ({vehId}/S{seat}/W{gunId}) enables live LRF");
            }

            AssertEx.Require(!cfg.SupportsLaserRangefinder(47728, 2, 49703, isVehicleMountedTurret: true, isDigitalGuidedWeapon: false),
                "120mm Mortar turret (49703 on Stryker MC Seat 2) is excluded from LRF (uses MortarRightPanel)");
            AssertEx.Require(!cfg.SupportsLaserRangefinder(19002, 1, 19993, isVehicleMountedTurret: false, isDigitalGuidedWeapon: false),
                "Handheld non-turret gun does NOT get vehicle FCS LRF");

            // 3. Non-guided Abrams M256 (19993): displays ONLY LrfRangeText, ZERO guided HUD, 5 Hz dedupe, clean teardown on exit!
            var adapter = new FakeGuidedWorldAdapter { SimulatedLrfDistanceMeters = 642f };
            var coord = new GuidedOrdnanceCoordinator(cfg, adapter);
            var abrams = adapter.AddShooter(GunnerId, weaponId: 19993, vehicleId: 19002, vehicleInstId: 4400, seatIndex: 1,
                aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: false);

            coord.OnFixedTick(0.05f);
            AssertEx.Equal(0, adapter.HudUpdates.Count, "Non-guided Abrams M256 emits ZERO guided lock HUD updates");
            AssertEx.Equal(1, adapter.LrfUpdates.Count, "Abrams M256 immediately displays live LRF on entry");
            AssertEx.Equal("LRF 0642M", adapter.LrfUpdates[0].RangeText, "Abrams LRF displays LRF 0642M");

            // 20 ticks (2.0s) with UNCHANGED distance -> ZERO redundant LRF RPCs!
            for (var i = 0; i < 20; i++) coord.OnFixedTick(0.1f);
            AssertEx.Equal(1, adapter.LrfUpdates.Count, "Unchanged distance emits ZERO duplicate LRF RPCs");

            // Aim moves to sky (null raycast) -> updates cleanly to LRF ----M after 0.20s interval!
            adapter.SimulatedLrfDistanceMeters = null;
            coord.OnFixedTick(0.1f);
            coord.OnFixedTick(0.1f);
            AssertEx.Equal(2, adapter.LrfUpdates.Count, "Sky aim updates LRF cleanly");
            AssertEx.Equal("LRF ----M", adapter.LrfUpdates.Last().RangeText, "Sky aim displays LRF ----M");

            // Exit Abrams -> LRF clears cleanly!
            adapter.Shooters.Clear();
            coord.OnFixedTick(0.1f);
            AssertEx.Require(adapter.LrfClears.Contains(GunnerId), "Exiting Abrams turret cleanly clears LRF HUD");

            // 4. Guided Linebacker Stinger (31014): unified LRF shows LIVE target distance while StatusText shows ONLY SCANNING AIR / LOCK · SHOOT!
            adapter.LrfUpdates.Clear();
            adapter.HudUpdates.Clear();
            adapter.SimulatedLrfDistanceMeters = null; // sky behind helicopter
            var heli = adapter.AddHelicopter(4401, 12004, "Mi-24P", new Vec3(0f, 120f, 440f), TargetPilotId);
            var lb = adapter.AddShooter(PilotId, weaponId: 31014, vehicleId: 47730, vehicleInstId: 4402, seatIndex: 1,
                aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: (heli.Position - new Vec3(0f, 3f, 0f)).Normalized, guidanceKeyDown: true);
            for (var i = 0; i < 22; i++) coord.OnFixedTick(0.1f);

            var expectedDist = (int)Math.Round(Vec3.Distance(lb.AimOrigin, heli.Position));
            AssertEx.Equal($"LRF {expectedDist:D4}M", adapter.LrfUpdates.Last(u => u.PlayerId == PilotId).RangeText,
                "Unified LRF slot reports exact live distance to locked helicopter even against open sky");
            AssertEx.Equal("LOCK · SHOOT", adapter.HudUpdates.Last(h => h.PlayerId == PilotId).State.StatusText,
                "Guided status pill shows LOCK · SHOOT without duplicating distance");
        }

        private static void TestPlaytest4V35_GuidedOrdnanceV5ToV6MigrationPilotOnlyFlaresAndLrfBackfill()
        {
            using var scope = new TempDirectoryScope("guided-v5-to-v6");
            var host = new RecordingHost(scope.DirectoryPath);
            var store = new GuidedOrdnanceConfigStore(scope.DirectoryPath);
            Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

            var v5Json =
                "{\n" +
                "  \"schemaVersion\": 5,\n" +
                "  \"flares\": {\"enabled\": true, \"maxFlareOperatorSeatIndex\": 1, \"salvoCooldownSeconds\": 18},\n" +
                "  \"weapons\": [\n" +
                "    {\"profileId\": \"custom_sam_v5\", \"enabled\": true, \"weaponItemId\": 62222, \"guidanceKind\": \"SamAircraftOnly\", \"vehicleDamage\": 2500}\n" +
                "  ]\n" +
                "}\n";
            File.WriteAllText(store.ConfigFilePath, v5Json, Encoding.UTF8);

            var mig = store.LoadOrCreate(host);
            AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, mig.SchemaVersion, "v5 -> v7 migration bumped schemaVersion to 7");
            AssertEx.Require(File.Exists(store.ConfigFilePath + ".v5.bak"), "v5 -> v7 migration wrote .v5.bak");
            AssertEx.Equal((byte)0, mig.Flares.MaxFlareOperatorSeatIndex, "v5 -> v6 upgraded legacy maxFlareOperatorSeatIndex=1 to pilot-only 0");
            AssertEx.Equal(18f, mig.Flares.SalvoCooldownSeconds, "v5 -> v6 preserved custom flare cooldown");
            AssertEx.Require(mig.LaserRangefinder != null && mig.LaserRangefinder.Enabled &&
                mig.LaserRangefinder.RequireExplicitSeatRule &&
                mig.SupportsLaserRangefinder(19001, 1, 49713, true, false) &&
                !mig.SupportsLaserRangefinder(19001, 1, 49708, true, false) &&
                !mig.SupportsLaserRangefinder(11990, 2, 49708, true, false),
                "v5 -> v12 backfilled strict electronic-only LaserRangefinderConfig (Bradley M240C 49713 ON, open M240 49708 OFF)");
            AssertEx.Require(mig.Weapons.Any(w => w.ProfileId == "custom_sam_v5" && w.VehicleDamage == 2500f),
                "v5 -> v6 preserved custom operator profile");
        }

        private static void TestPlaytest4V35_AllAtgmsPlainLmbAlwaysSaclosWithoutRmbAndV6ToV7Migration()
        {
            // 1. ALL default AtgmSaclos profiles have AtgmDefaultBeamRiding == true AND RequireGuidanceKeyForAtgm == false!
            var cfg = GuidedOrdnanceConfig.CreateDefault();
            AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, cfg.SchemaVersion, "GuidedOrdnance schema version is current (v9)");
            AssertEx.Require(cfg.AtgmDefaultBeamRiding, "AtgmDefaultBeamRiding defaults to true");
            var atgmProfiles = cfg.Weapons.Where(w => w.GuidanceKind == WeaponGuidanceKind.AtgmSaclos).ToList();
            AssertEx.Require(atgmProfiles.Count >= 7, "All 7 built-in ATGM profiles present");
            AssertEx.Require(atgmProfiles.All(w => !w.RequireGuidanceKeyForAtgm),
                "EVERY built-in AtgmSaclos profile has RequireGuidanceKeyForAtgm == false");

            // Auto-classified future modded ATGM also gets RequireGuidanceKeyForAtgm == false!
            var futureAtgm = new OrdnanceShooterSnapshot
            {
                PlayerId = GunnerId, IsAlive = true, EquippedWeaponId = 61599,
                EquippedWeaponAssetName = "kornet_em_atgm", EquippedWeaponDisplayName = "ПТРК Корнет-ЭМ",
                EquippedWeaponIsProjectile = true
            };
            AssertEx.Require(GuidedWeaponClassifier.TryClassifyAuto(futureAtgm, cfg, out var autoAtgm) && !autoAtgm.RequireGuidanceKeyForAtgm,
                "Auto-classified future ATGM defaults to RequireGuidanceKeyForAtgm == false");

            // 2. Plain LMB WITHOUT RMB (even without prior lock) on Hellfire, TOW-2, Konkurs, Shturm-V, Bastion, Refleks
            //    IMMEDIATELY launches guided SACLOS missile steering continuously toward player's cursor / aim ray!
            var matrix = new (string Name, ushort WeaponId, ushort VehicleId, byte Seat)[]
            {
                ("Hellfire (Apache)", 49705, 47740, 1),
                ("TOW-2 (Bradley)", 24304, 19001, 1),
                ("Konkurs (BTR-90)", 49419, 403, 1),
                ("Shturm-V (Mi-24V)", 55834, 12004, 1),
                ("Bastion (BMP-3)", 49413, 18994, 1),
                ("Refleks (T-90)", 49429, 18995, 1)
            };

            foreach (var (name, weaponId, vehicleId, seat) in matrix)
            {
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                var shooter = adapter.AddShooter(GunnerId, weaponId: weaponId, vehicleId: vehicleId, vehicleInstId: 5000U + weaponId, seatIndex: seat,
                    aimOrigin: new Vec3(0f, 5f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: false);
                shooter.IsAimingDownSights = false;
                shooter.GuidanceKeyDown = false;

                // Fire plain LMB with ZERO RMB held!
                AssertEx.Require(coord.OnProjectileFired(shooter, new Vec3(0f, 5f, 5f), Vec3.Forward, out var mid),
                    $"{name}: plain LMB launches guided ATGM without holding RMB");
                var m = coord.ActiveMissiles.First(x => x.MissileId == mid);
                AssertEx.Require(m.IsGuidanceActive && m.TargetVehicleInstanceId == 0U,
                    $"{name}: missile launches immediately in SACLOS beam-riding mode (IsGuidanceActive=true)");

                // Move cursor/aim ray right (+X) WITHOUT ever pressing RMB -> missile smoothly follows cursor!
                shooter.AimForward = new Vec3(0.42f, 0f, 0.907f).Normalized;
                for (var i = 0; i < 14; i++) coord.OnFixedTick(0.08f);
                AssertEx.Require(m.IsGuidanceActive && m.Direction.X > 0.18f,
                    $"{name}: plain-LMB missile steers continuously toward player cursor without holding RMB (dir.X={m.Direction.X:F3})");
            }

            // 3. Holding RMB on a live tank still acquires SCANNING GND -> red LOCK · SHOOT and fires locked Hellfire
            //    while STILL rejecting dead/exploded tanks!
            {
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                var deadTank = new TrackedVehicleSnapshot
                {
                    InstanceId = 5100, AssetId = 18995, DisplayName = "Wrecked T-90",
                    Engine = VehicleEngineKind.Car, Position = new Vec3(0f, 2f, 400f),
                    IsDead = true, HealthFraction01 = 0f
                };
                adapter.Vehicles.Add(deadTank);

                var apache = adapter.AddShooter(GunnerId, weaponId: 49705, vehicleId: 47740, vehicleInstId: 5101, seatIndex: 1,
                    aimOrigin: new Vec3(0f, 120f, 0f), aimFwd: (deadTank.Position - new Vec3(0f, 120f, 0f)).Normalized, guidanceKeyDown: false);
                apache.VehicleEngine = VehicleEngineKind.Helicopter;
                apache.IsAimingDownSights = true;

                for (var i = 0; i < 25; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(!coord.IsPlayerLocked(GunnerId), "Hellfire RMB lock still rejects dead/exploded tank");

                deadTank.IsDead = false;
                deadTank.HealthFraction01 = 1f;
                coord.OnFixedTick(0.1f);
                AssertEx.Equal("SCANNING GND", adapter.HudUpdates.Last().State.StatusText, "Hellfire RMB on live tank shows SCANNING GND");
                for (var i = 0; i < 21; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(coord.IsPlayerLocked(GunnerId) && adapter.HudUpdates.Last().State.StatusText == "LOCK · SHOOT",
                    "Hellfire RMB locks live tank -> red LOCK · SHOOT");
                AssertEx.Require(coord.OnProjectileFired(apache, apache.AimOrigin, apache.AimForward, out var lockId), "Locked Hellfire fires");
                var lockedM = coord.ActiveMissiles.First(x => x.MissileId == lockId);
                AssertEx.Require(lockedM.IsGuidanceActive && lockedM.TargetVehicleInstanceId == 5100U,
                    "Locked Hellfire homes onto live tank instance");
            }

            // 4. v6 -> v7 non-destructive migration upgrades all AtgmSaclos profiles to RequireGuidanceKeyForAtgm=false, sets AtgmDefaultBeamRiding=true, writes .v6.bak!
            using (var scope = new TempDirectoryScope("guided-v6-to-v7"))
            {
                var host = new RecordingHost(scope.DirectoryPath);
                var store = new GuidedOrdnanceConfigStore(scope.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

                var v6Json =
                    "{\n" +
                    "  \"schemaVersion\": 6,\n" +
                    "  \"atgmDefaultBeamRiding\": false,\n" +
                    "  \"weapons\": [\n" +
                    "    {\"profileId\": \"agm114_hellfire_atgm\", \"enabled\": true, \"weaponItemId\": 49705, \"guidanceKind\": \"AtgmSaclos\", \"requireGuidanceKeyForAtgm\": true, \"vehicleDamage\": 4900, \"flightTrailEffectId\": 53105, \"explosionEffectId\": 53034},\n" +
                    "    {\"profileId\": \"custom_atgm_v6\", \"enabled\": true, \"weaponItemId\": 62333, \"guidanceKind\": \"AtgmSaclos\", \"requireGuidanceKeyForAtgm\": true, \"vehicleDamage\": 3333}\n" +
                    "  ]\n" +
                    "}\n";
                File.WriteAllText(store.ConfigFilePath, v6Json, Encoding.UTF8);

                var mig = store.LoadOrCreate(host);
                AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, mig.SchemaVersion, "v6 -> current migrated cleanly");
                AssertEx.Require(File.Exists(store.ConfigFilePath + ".v6.bak"), "v6 -> v7 wrote .v6.bak backup");
                AssertEx.Require(mig.AtgmDefaultBeamRiding, "v6 -> v7 set AtgmDefaultBeamRiding=true");

                var hf = mig.Weapons.First(w => w.ProfileId == "agm114_hellfire_atgm");
                AssertEx.Require(!hf.RequireGuidanceKeyForAtgm, "v6 -> v7 set RequireGuidanceKeyForAtgm=false on Hellfire");
                AssertEx.Equal(4900f, hf.VehicleDamage, "v6 -> v7 preserved operator custom Hellfire damage");

                var custom = mig.Weapons.First(w => w.ProfileId == "custom_atgm_v6");
                AssertEx.Require(!custom.RequireGuidanceKeyForAtgm && custom.VehicleDamage == 3333f,
                    "v6 -> v7 upgraded custom AtgmSaclos RequireGuidanceKeyForAtgm=false while preserving custom profile");
            }
        }

        private static void TestAstraFixes_A1SendFail_A2UnresolvedSeat_A3ContextBinding_A4FailClosedLrf_A5IdempotentMigrations_A12AimCache()
        {
            // A1: Failed HUD / LRF send MUST NOT mark session HudOpen / LrfOpen; once transport recovers, HUD & LRF retry cleanly!
            {
                var adapter = new FakeGuidedWorldAdapter { SimulateHudSendSuccess = false, SimulatedLrfDistanceMeters = 710f };
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                var gunner = adapter.AddShooter(GunnerId, weaponId: 31014, vehicleId: 47730, vehicleInstId: 9010, seatIndex: 1,
                    aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: false);
                gunner.IsAimingDownSights = false;

                coord.OnFixedTick(0.1f);
                AssertEx.Equal(0, adapter.HudUpdates.Count, "A1: Failed targeting HUD send recorded nothing");
                AssertEx.Equal(0, adapter.LrfUpdates.Count, "A1: Failed LRF send recorded nothing");

                // Next tick with transport working -> BOTH targeting HUD and LRF must immediately resend!
                adapter.SimulateHudSendSuccess = true;
                coord.OnFixedTick(0.1f);
                AssertEx.Equal(1, adapter.HudUpdates.Count, "A1: Targeting HUD retried immediately after send failure");
                AssertEx.Equal(1, adapter.LrfUpdates.Count, "A1: LRF HUD retried immediately after send failure");
                AssertEx.Equal("LRF 0710M", adapter.LrfUpdates[0].RangeText, "A1: LRF value sent cleanly on retry");
            }

            // A2: Unresolved seat (HasResolvedSeat=false) and non-driver Seat 0 (IsDriver=false) MUST NOT operate flares, LRF, or turret lock!
            {
                var adapter = new FakeGuidedWorldAdapter { SimulatedLrfDistanceMeters = 520f };
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                var targetHeli = adapter.AddHelicopter(9020, 12004, "Mi-24V", new Vec3(0f, 120f, 500f), TargetPilotId);

                // Case 1: Unresolved passenger defaulting seatIndex=0 on Apache (47740) -> NO flares, NO flare hint, NO LRF, NO lock!
                var unresolved = adapter.AddShooter(PilotId, weaponId: 31014, vehicleId: 47740, vehicleInstId: 9021, seatIndex: 0,
                    aimOrigin: new Vec3(0f, 120f, 0f), aimFwd: (targetHeli.Position - new Vec3(0f, 120f, 0f)).Normalized, guidanceKeyDown: true);
                unresolved.VehicleEngine = VehicleEngineKind.Helicopter;
                unresolved.HasResolvedSeat = false;
                unresolved.IsDriver = false;
                unresolved.FlareKeyDown = true;

                coord.OnFixedTick(0.1f);
                AssertEx.Equal(24, coord.GetRemainingFlares(9021), "A2: Unresolved seat passenger CANNOT deploy flares");
                AssertEx.Equal(0, adapter.Notifications.Count, "A2: Unresolved seat passenger receives NO flare boarding hint");
                AssertEx.Equal(0, adapter.LrfUpdates.Count, "A2: Unresolved seat skips LRF");
                AssertEx.Equal(0f, coord.GetPlayerLockElapsedSeconds(PilotId), "A2: Unresolved seat skips turret lock");

                // Case 2: SeatIndex=0 with HasResolvedSeat=true but IsDriver=false -> STILL blocked on pilot-only flares!
                unresolved.HasResolvedSeat = true;
                unresolved.IsDriver = false;
                unresolved.FlareKeyDown = false;
                coord.OnFixedTick(0.05f);
                unresolved.FlareKeyDown = true;
                coord.OnFixedTick(0.05f);
                AssertEx.Equal(24, coord.GetRemainingFlares(9021), "A2: Non-driver Seat 0 CANNOT deploy pilot-only flares");

                // Case 3: True pilot (HasResolvedSeat=true, SeatIndex=0, IsDriver=true) deploys cleanly!
                unresolved.IsDriver = true;
                unresolved.FlareKeyDown = false;
                coord.OnFixedTick(0.05f);
                unresolved.FlareKeyDown = true;
                coord.OnFixedTick(0.05f);
                AssertEx.Equal(20, coord.GetRemainingFlares(9021), "A2: Resolved pilot (Seat 0, IsDriver=true) deploys flares cleanly");
            }

            // A3: Strict Lock & SACLOS Context Binding (OnProjectileFired context check + HasActiveMissileForShooter filter + seat/weapon SACLOS drop)
            {
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                var enemyHeli = adapter.AddHelicopter(9030, 12004, "Mi-24V", new Vec3(0f, 120f, 500f), TargetPilotId);

                var viperGunner = adapter.AddShooter(GunnerId, weaponId: 49706, vehicleId: 12006, vehicleInstId: 9031, seatIndex: 1,
                    aimOrigin: new Vec3(0f, 120f, 0f), aimFwd: (enemyHeli.Position - new Vec3(0f, 120f, 0f)).Normalized, guidanceKeyDown: true);
                viperGunner.VehicleEngine = VehicleEngineKind.Helicopter;

                // Lock enemy heli with AIM-9M (49706) in Viper Seat 1.
                for (var i = 0; i < 22; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(coord.IsPlayerLocked(GunnerId), "A3 setup: AIM-9M locked");

                // Mutate weapon to Hellfire (49705) BEFORE next FixedTick -> OnProjectileFired MUST NOT inherit AIM-9M's stale lock!
                viperGunner.EquippedWeaponId = 49705;
                AssertEx.Require(coord.OnProjectileFired(viperGunner, viperGunner.AimOrigin, viperGunner.AimForward, out var hfId),
                    "A3: Hellfire fires via SACLOS");
                var hfMissile = coord.ActiveMissiles.First(m => m.MissileId == hfId);
                AssertEx.Equal(0U, hfMissile.TargetVehicleInstanceId,
                    "A3 CRITICAL: Hellfire fired after weapon switch before FixedTick MUST NOT inherit AIM-9M's stale lock");

                // Reset and fire a real locked AIM-9M SAM, then switch to Hellfire -> Hellfire HUD MUST NOT show SACLOS GUIDING!
                coord.OnVehicleDestroyed(9030);
                var enemyHeli2 = adapter.AddHelicopter(9032, 12004, "Mi-24V #2", new Vec3(0f, 120f, 500f), TargetPilotId);
                viperGunner.EquippedWeaponId = 49706;
                viperGunner.AimForward = (enemyHeli2.Position - viperGunner.AimOrigin).Normalized;
                viperGunner.IsAimingDownSights = true;
                for (var i = 0; i < 22; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(coord.IsPlayerLocked(GunnerId), "A3 setup: AIM-9M locked onto heli #2");
                AssertEx.Require(coord.OnProjectileFired(viperGunner, viperGunner.AimOrigin, viperGunner.AimForward, out var samId), "AIM-9M launched");
                AssertEx.Require(coord.ActiveMissiles.Any(m => m.MissileId == samId && m.IsGuidanceActive), "AIM-9M SAM actively guiding");

                viperGunner.EquippedWeaponId = 49705;
                viperGunner.IsAimingDownSights = false;
                adapter.HudUpdates.Clear();
                coord.OnFixedTick(0.1f);
                AssertEx.Require(adapter.HudUpdates.Count > 0 && adapter.HudUpdates.Last().State.StatusText == "HELLFIRE READY",
                    $"A3 CRITICAL: Active SAM in flight must NOT leak 'SACLOS GUIDING' onto Hellfire HUD (got '{adapter.HudUpdates.LastOrDefault().State?.StatusText}')");

                // Fire manual SACLOS Hellfire from Seat 1, then move player to Seat 0 -> SACLOS guidance MUST sever immediately!
                AssertEx.Require(coord.OnProjectileFired(viperGunner, viperGunner.AimOrigin, Vec3.Forward, out var saclosId), "Hellfire SACLOS launched");
                var saclosM = coord.ActiveMissiles.First(m => m.MissileId == saclosId);
                AssertEx.Require(saclosM.IsGuidanceActive, "SACLOS initially active");
                viperGunner.SeatIndex = 0;
                coord.OnFixedTick(0.05f);
                AssertEx.Require(!saclosM.IsGuidanceActive, "A3: Changing seats severs SACLOS guidance immediately");
            }

            // A4: Disabled fallback config on JSON parse failure MUST also disable LaserRangefinder!
            using (var scope = new TempDirectoryScope("guided-a4-corrupt"))
            {
                var host = new RecordingHost(scope.DirectoryPath);
                var store = new GuidedOrdnanceConfigStore(scope.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);
                File.WriteAllText(store.ConfigFilePath, "{ broken json ::: ", Encoding.UTF8);

                var fallback = store.LoadOrCreate(host);
                AssertEx.Require(fallback.LaserRangefinder != null && !fallback.LaserRangefinder.Enabled,
                    "A4 CRITICAL: Corrupt guided-ordnance config must fail closed with LaserRangefinder.Enabled == false");
            }

            // A5: Idempotent versioned migrations: v6 -> v7 preserves v6 operator overrides & custom LRF whitelists while appending 49708 to standard list!
            using (var scope = new TempDirectoryScope("guided-a5-v6-idempotent"))
            {
                var host = new RecordingHost(scope.DirectoryPath);
                var store = new GuidedOrdnanceConfigStore(scope.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

                var v6WithOverrides =
                    "{\n" +
                    "  \"schemaVersion\": 6,\n" +
                    "  \"flareKey\": {\"source\": \"LeanRight\", \"pluginKeyIndex\": 0, \"toggleMode\": false},\n" +
                    "  \"laserRangefinder\": {\"enabled\": true, \"enabledTurretWeaponIds\": [19993, 31009, 13940, 49701, 49702, 11940, 49704, 34703]},\n" +
                    "  \"weapons\": [\n" +
                    "    {\"profileId\": \"agm114_hellfire_atgm\", \"enabled\": true, \"weaponItemId\": 49705, \"guidanceKind\": \"AtgmSaclos\", \"atgmToggleGuidanceOnPress\": true, \"autoAcquireOnAds\": false, \"ignoreGuidanceKeyWhenAdsOnly\": false, \"requireGuidanceKeyForAtgm\": true}\n" +
                    "  ]\n" +
                    "}\n";
                File.WriteAllText(store.ConfigFilePath, v6WithOverrides, Encoding.UTF8);

                var mig = store.LoadOrCreate(host);
                AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, mig.SchemaVersion, "A5: Migrated v6 -> current");
                AssertEx.Equal(OrdnanceKeySource.LeanRight, mig.FlareKey.Source, "A5: v6 -> v7 preserved operator LeanRight flareKey (did NOT re-run v4->v5 override)");
                var hf = mig.Weapons.First(w => w.ProfileId == "agm114_hellfire_atgm");
                AssertEx.Require(hf.AtgmToggleGuidanceOnPress, "A5: v6 -> v7 preserved operator AtgmToggleGuidanceOnPress=true");
                AssertEx.Require(!hf.AutoAcquireOnAds && !hf.IgnoreGuidanceKeyWhenAdsOnly, "A5: v6 -> v7 preserved operator ADS overrides");
                AssertEx.Require(!hf.RequireGuidanceKeyForAtgm, "A5: v6 -> v7 still applied v7 RequireGuidanceKeyForAtgm=false");
                AssertEx.Require(mig.LaserRangefinder.EnabledTurretWeaponIds.Contains(49713) &&
                    !mig.LaserRangefinder.EnabledTurretWeaponIds.Contains(49708),
                    "A5: v6 -> v12 migrated M240C to split digital coax ID 49713 in standard Stage4 LRF gun list");

                // Custom narrow LRF whitelist must NOT be modified!
                var customLrfJson =
                    "{\n" +
                    "  \"schemaVersion\": 6,\n" +
                    "  \"laserRangefinder\": {\"enabled\": true, \"enabledTurretWeaponIds\": [19993, 13940]},\n" +
                    "  \"weapons\": []\n" +
                    "}\n";
                File.WriteAllText(store.ConfigFilePath, customLrfJson, Encoding.UTF8);
                var migCustom = store.LoadOrCreate(host);
                AssertEx.Equal(2, migCustom.LaserRangefinder.EnabledTurretWeaponIds.Count,
                    "A5: Custom narrow LRF whitelist not clobbered by v6 -> v12 migration");
                AssertEx.Require(!migCustom.LaserRangefinder.EnabledTurretWeaponIds.Contains(49708) &&
                    !migCustom.LaserRangefinder.EnabledTurretWeaponIds.Contains(49713),
                    "A5: Neither 49708 nor 49713 injected into custom narrow LRF whitelist");
            }

            // A12: Per-tick aim raycast cache deduplicates HUD + SACLOS steering raycasts within the same FixedTick!
            {
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                var bradley = adapter.AddShooter(GunnerId, weaponId: 24304, vehicleId: 19001, vehicleInstId: 9040, seatIndex: 1,
                    aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: false);
                bradley.IsAimingDownSights = false;

                AssertEx.Require(coord.OnProjectileFired(bradley, new Vec3(0f, 3f, 4f), Vec3.Forward, out _), "TOW-2 launched");
                adapter.AimRaycastCalls = 0;

                // One FixedTick runs BOTH ProcessAtgmMode (HUD) AND SteerAtgmMissile (SACLOS) -> MUST issue only 1 raycast!
                coord.OnFixedTick(0.05f);
                AssertEx.Equal(1, adapter.AimRaycastCalls,
                    "A12: HUD + SACLOS steering share per-tick aim raycast cache (1 raycast instead of 2)");
            }
        }

        private static void TestPlaytest5_FlareNotificationsZeroBoardingSpamDeployAndSeatedRearmOnly()
        {
            var cfg = GuidedOrdnanceConfig.CreateDefault();
            var adapter = new FakeGuidedWorldAdapter();
            var coord = new GuidedOrdnanceCoordinator(cfg, adapter);

            var apache = adapter.AddHelicopter(6001, 47740, "AH-64D Apache", new Vec3(0f, 150f, 300f), TargetPilotId, TargetGunnerId);
            var pilot = adapter.AddShooter(TargetPilotId, weaponId: 0, vehicleId: 47740, vehicleInstId: 6001, seatIndex: 0,
                aimOrigin: apache.Position, aimFwd: Vec3.Forward, guidanceKeyDown: false);
            pilot.VehicleEngine = VehicleEngineKind.Helicopter;
            pilot.VehiclePosition = apache.Position;
            pilot.VehicleForward = Vec3.Forward;

            var gunner = adapter.AddShooter(TargetGunnerId, weaponId: 49705, vehicleId: 47740, vehicleInstId: 6001, seatIndex: 1,
                aimOrigin: apache.Position, aimFwd: Vec3.Forward, guidanceKeyDown: false);
            gunner.VehicleEngine = VehicleEngineKind.Helicopter;
            gunner.VehiclePosition = apache.Position;
            gunner.VehicleForward = Vec3.Forward;

            // 1. Repeated boarding, flying, exiting, and re-boarding MUST emit ZERO flare chat spam!
            for (var i = 0; i < 10; i++) coord.OnFixedTick(0.1f);
            pilot.VehicleInstanceId = 0;
            pilot.VehicleEngine = null;
            pilot.IsDriver = false;
            coord.OnFixedTick(0.1f);
            pilot.VehicleInstanceId = 6001;
            pilot.VehicleEngine = VehicleEngineKind.Helicopter;
            pilot.IsDriver = true;
            for (var i = 0; i < 10; i++) coord.OnFixedTick(0.1f);
            AssertEx.Equal(0, adapter.Notifications.Count, "Playtest #5: Boarding and re-boarding helicopter emits ZERO chat spam");

            // 2. Pilot deploys flares -> notifies ONLY pilot in chat (20/24).
            pilot.FlareKeyDown = true;
            coord.OnFixedTick(0.1f);
            pilot.FlareKeyDown = false;
            AssertEx.Equal(20, coord.GetRemainingFlares(6001), "Pilot deploy consumes 4 flares (24 -> 20)");
            AssertEx.Equal(1, adapter.Notifications.Count(n => n.PlayerId == TargetPilotId && n.Message.Contains("20/24")),
                "Pilot receives flare deploy notification");
            AssertEx.Equal(0, adapter.Notifications.Count(n => n.PlayerId == TargetGunnerId),
                "Gunner receives ZERO flare deploy notification");

            // 3. Passing 25s (> 20s salvo cooldown, < 45s auto-rearm) emits ZERO rearm notifications.
            adapter.Notifications.Clear();
            for (var i = 0; i < 100; i++) coord.OnFixedTick(0.25f); // 25s
            AssertEx.Equal(20, coord.GetRemainingFlares(6001), "No cartridges restored yet at 25s (< 45s)");
            AssertEx.Equal(0, adapter.Notifications.Count, "Zero chat notifications before cartridges actually rearm");

            // 4. Advancing remaining 20s (total 45s) while pilot IS seated restores 20 -> 24 and notifies ONLY seated pilot ONCE!
            for (var i = 0; i < 82; i++) coord.OnFixedTick(0.25f); // +20.5s -> 45.5s
            AssertEx.Equal(24, coord.GetRemainingFlares(6001), "Auto-rearm restores 20 -> 24 cartridges");
            AssertEx.Equal(1, adapter.Notifications.Count(n => n.PlayerId == TargetPilotId && n.Message.Contains("rearmed") && n.Message.Contains("24/24")),
                "Seated pilot receives EXACTLY 1 rearm notification when cartridges replenish (24/24)");
            AssertEx.Equal(0, adapter.Notifications.Count(n => n.PlayerId == TargetGunnerId),
                "Non-operator Seat 1 gunner receives ZERO rearm notification");

            // 5. Staying at full 24/24 for another 90s emits ZERO notifications (only fires when next > prev).
            adapter.Notifications.Clear();
            for (var i = 0; i < 360; i++) coord.OnFixedTick(0.25f); // 90s
            AssertEx.Equal(0, adapter.Notifications.Count, "Full flare rack (24/24) emits ZERO rearm spam");

            // 6. Deploy flares (24 -> 20), then pilot EXITS helicopter -> empty parked heli rearms silently with ZERO chat spam!
            pilot.FlareKeyDown = true;
            coord.OnFixedTick(0.1f);
            pilot.FlareKeyDown = false;
            AssertEx.Equal(20, coord.GetRemainingFlares(6001), "Second deploy drops 24 -> 20");
            adapter.Notifications.Clear();

            pilot.VehicleInstanceId = 0;
            pilot.VehicleEngine = null;
            pilot.IsDriver = false;
            apache.PilotSteamId = 0UL;
            apache.CrewSteamIds = Array.Empty<ulong>();
            for (var i = 0; i < 200; i++) coord.OnFixedTick(0.25f); // 50s elapsed while unoccupied
            AssertEx.Equal(24, coord.GetRemainingFlares(6001), "Unoccupied parked helicopter still replenishes flares silently (20 -> 24)");
            AssertEx.Equal(0, adapter.Notifications.Count, "Empty/unoccupied parked helicopter emits ZERO rearm chat spam");
        }

        private static void TestPlaytest5_LodVisibilityLockRangeCapsAndStrictSeekerCones()
        {
            var cfg = GuidedOrdnanceConfig.CreateDefault();
            AssertEx.Equal(450f, cfg.MaxGroundTargetLockRangeMeters, "Default MaxGroundTargetLockRangeMeters = 450m (Layer 26 <= 512m)");
            AssertEx.Equal(500f, cfg.MaxAircraftTargetLockRangeMeters, "Default MaxAircraftTargetLockRangeMeters = 500m (Layer 26 <= 512m)");
            AssertEx.Equal(420f, cfg.ClassMatrix.AtHandheld.DefaultMaxRangeMeters, "AtHandheld class max range = 420m");
            AssertEx.Equal(450f, cfg.ClassMatrix.AtGroundVehicle.DefaultMaxRangeMeters, "AtGroundVehicle class max range = 450m");
            AssertEx.Equal(450f, cfg.ClassMatrix.AgmAirToGround.DefaultMaxRangeMeters, "AgmAirToGround class max range = 450m");
            AssertEx.Equal(500f, cfg.ClassMatrix.AgmAirAntiHeli.DefaultMaxRangeMeters, "AgmAirAntiHeli class max range = 500m");
            AssertEx.Equal(500f, cfg.ClassMatrix.AaManpads.DefaultMaxRangeMeters, "AaManpads class max range = 500m");
            AssertEx.Equal(500f, cfg.ClassMatrix.AaVehicle.DefaultMaxRangeMeters, "AaVehicle class max range = 500m");
            AssertEx.Equal(4.5f, cfg.ClassMatrix.AtHandheld.DefaultSeekerConeHalfAngleDeg, "AtHandheld cone = 4.5 deg");
            AssertEx.Equal(4.5f, cfg.ClassMatrix.AtGroundVehicle.DefaultSeekerConeHalfAngleDeg, "AtGroundVehicle cone = 4.5 deg");
            AssertEx.Equal(5.0f, cfg.ClassMatrix.AgmAirToGround.DefaultSeekerConeHalfAngleDeg, "AgmAirToGround cone = 5.0 deg");
            AssertEx.Equal(5.0f, cfg.ClassMatrix.AgmAirAntiHeli.DefaultSeekerConeHalfAngleDeg, "AgmAirAntiHeli cone = 5.0 deg");
            AssertEx.Equal(6.0f, cfg.ClassMatrix.AaManpads.DefaultSeekerConeHalfAngleDeg, "AaManpads cone = 6.0 deg");
            AssertEx.Equal(6.0f, cfg.ClassMatrix.AaVehicle.DefaultSeekerConeHalfAngleDeg, "AaVehicle cone = 6.0 deg");

            // 1. Ground target > 450m CANNOT be locked even when profile.MaxRangeMeters is raised to 1500m!
            {
                var cappedCfg = GuidedOrdnanceConfig.CreateDefault();
                cappedCfg.Weapons.First(w => w.ProfileId == "tow2_digital_atgm").MaxRangeMeters = 1500f;
                cappedCfg.Weapons.First(w => w.ProfileId == "agm114_hellfire_atgm").MaxRangeMeters = 2000f;
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(cappedCfg, adapter);

                var farTank = new TrackedVehicleSnapshot
                {
                    InstanceId = 6101, AssetId = 18995, DisplayName = "Distant T-90",
                    Engine = VehicleEngineKind.Car, Position = new Vec3(0f, 2f, 470f)
                };
                adapter.Vehicles.Add(farTank);

                var bradley = adapter.AddShooter(GunnerId, weaponId: 24304, vehicleId: 19001, vehicleInstId: 6110, seatIndex: 1,
                    aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: (farTank.Position - new Vec3(0f, 3f, 0f)).Normalized, guidanceKeyDown: true);
                var apache = adapter.AddShooter(PilotId, weaponId: 49705, vehicleId: 47740, vehicleInstId: 6111, seatIndex: 1,
                    aimOrigin: new Vec3(0f, 100f, 0f), aimFwd: (farTank.Position - new Vec3(0f, 100f, 0f)).Normalized, guidanceKeyDown: true);

                for (var i = 0; i < 25; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(!coord.IsPlayerLocked(GunnerId) && coord.GetPlayerLockElapsedSeconds(GunnerId) == 0f,
                    "TOW-2 CANNOT lock ground vehicle at 470m (> 450m Layer-26 cap) even if profile.MaxRangeMeters=1500");
                AssertEx.Require(!coord.IsPlayerLocked(PilotId) && coord.GetPlayerLockElapsedSeconds(PilotId) == 0f,
                    "Hellfire CANNOT lock ground vehicle at >450m Layer-26 cap even if profile.MaxRangeMeters=2000");

                // Bring tank inside 450m LOD visibility cap (410m from Bradley, 421.5m from Apache) -> locks cleanly!
                farTank.Position = new Vec3(0f, 2f, 410f);
                bradley.AimForward = (farTank.Position - bradley.AimOrigin).Normalized;
                apache.AimForward = (farTank.Position - apache.AimOrigin).Normalized;
                for (var i = 0; i < 22; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(coord.IsPlayerLocked(GunnerId), "TOW-2 locks ground vehicle inside 450m LOD cap with clear LOS");
                AssertEx.Require(coord.IsPlayerLocked(PilotId), "Hellfire locks ground vehicle inside 450m LOD cap with clear LOS");
            }

            // 2. Aircraft target > 500m CANNOT be locked even when profile.MaxRangeMeters is raised to 1800m;
            //    valid aircraft inside 500m locks cleanly, and launched missile keeps +150m flight pursuit budget (650m)!
            {
                var cappedCfg = GuidedOrdnanceConfig.CreateDefault();
                cappedCfg.Weapons.First(w => w.ProfileId == "tunguska_9m311_sam").MaxRangeMeters = 1800f;
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(cappedCfg, adapter);

                var farJet = new TrackedVehicleSnapshot
                {
                    InstanceId = 6201, AssetId = 55000, DisplayName = "Distant Su-25",
                    Engine = VehicleEngineKind.Plane, Position = new Vec3(0f, 120f, 520f), PilotSteamId = TargetPilotId
                };
                adapter.Vehicles.Add(farJet);

                var tunguska = adapter.AddShooter(GunnerId, weaponId: 49443, vehicleId: 47727, vehicleInstId: 6210, seatIndex: 1,
                    aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: (farJet.Position - new Vec3(0f, 3f, 0f)).Normalized, guidanceKeyDown: true);
                for (var i = 0; i < 25; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(!coord.IsPlayerLocked(GunnerId) && coord.GetPlayerLockElapsedSeconds(GunnerId) == 0f,
                    "SAM CANNOT lock aircraft at >500m Layer-26 LOD cap even if profile.MaxRangeMeters=1800");

                // Default v16 profile (500m max lock): aircraft at ~465m locks cleanly; launched SAM gets 1.75x = 875m tail-chase pursuit budget!
                var defAdapter = new FakeGuidedWorldAdapter();
                var defCoord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), defAdapter);
                var jetInRange = new TrackedVehicleSnapshot
                {
                    InstanceId = 6202, AssetId = 55000, DisplayName = "Su-25",
                    Engine = VehicleEngineKind.Plane, Position = new Vec3(0f, 120f, 450f), PilotSteamId = TargetPilotId
                };
                defAdapter.Vehicles.Add(jetInRange);
                var samGunner = defAdapter.AddShooter(GunnerId, weaponId: 49443, vehicleId: 47727, vehicleInstId: 6211, seatIndex: 1,
                    aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: (jetInRange.Position - new Vec3(0f, 3f, 0f)).Normalized, guidanceKeyDown: true);
                for (var i = 0; i < 22; i++) defCoord.OnFixedTick(0.1f);
                AssertEx.Require(defCoord.IsPlayerLocked(GunnerId), "Tunguska locks aircraft at ~465m (<= 500m Layer-26 cap)");
                AssertEx.Require(defCoord.OnProjectileFired(samGunner, samGunner.AimOrigin, samGunner.AimForward, out var mid), "Tunguska fires locked SAM");
                var launchedSam = defCoord.ActiveMissiles.First(m => m.MissileId == mid);
                AssertEx.Equal(875f, launchedSam.MaxRangeMeters, "In-flight SAM keeps scaled tail-chase pursuit travel budget (500 * 1.75 = 875m)");

                // Handheld MANPADS (500m cap) also locks cleanly at ~465m and rejects at >500m!
                var igla = defAdapter.AddShooter(PilotId, weaponId: 49680, vehicleId: 0, vehicleInstId: 0, seatIndex: 0,
                    aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: (jetInRange.Position - new Vec3(0f, 2f, 0f)).Normalized, guidanceKeyDown: true);
                for (var i = 0; i < 62; i++) defCoord.OnFixedTick(0.1f);
                AssertEx.Require(defCoord.IsPlayerLocked(PilotId), "MANPADS Igla locks aircraft inside 500m (~465m)");
            }

            // 3. Tightened seeker cone (4.5 deg on ATGM): off-axis target at 6.0 deg MUST NOT be grabbed blindly!
            {
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                // 300m forward, 31.5m sideways -> atan2(31.5, 300) = 6.0 deg (> 4.5 deg cone!)
                var offAxisTank = new TrackedVehicleSnapshot
                {
                    InstanceId = 6301, AssetId = 18995, DisplayName = "Off-Axis T-90",
                    Engine = VehicleEngineKind.Car, Position = new Vec3(31.5f, 3f, 300f)
                };
                adapter.Vehicles.Add(offAxisTank);
                var bradley = adapter.AddShooter(GunnerId, weaponId: 24304, vehicleId: 19001, vehicleInstId: 6310, seatIndex: 1,
                    aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: true);

                for (var i = 0; i < 25; i++) coord.OnFixedTick(0.1f);
                AssertEx.Equal(0f, coord.GetPlayerLockElapsedSeconds(GunnerId),
                    "Tightened 4.5 deg ATGM seeker cone rejects unseen off-axis ground vehicle at 6.0 deg");

                // Bring target to 3.5 deg off-axis (18.3m sideways at 300m) -> locks cleanly!
                offAxisTank.Position = new Vec3(18.3f, 3f, 300f);
                for (var i = 0; i < 22; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(coord.IsPlayerLocked(GunnerId), "ATGM locks target inside tightened 4.5 deg seeker cone (3.5 deg)");
            }
        }

        private static void TestPlaytest5_V7ToV8ConfigMigrationAndIdempotency()
        {
            using (var scope = new TempDirectoryScope("guided-v7-to-v9"))
            {
                var host = new RecordingHost(scope.DirectoryPath);
                var store = new GuidedOrdnanceConfigStore(scope.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

                var v7Json =
                    "{\n" +
                    "  \"schemaVersion\": 7,\n" +
                    "  \"flareKey\": {\"source\": \"LeanRight\", \"pluginKeyIndex\": 0, \"toggleMode\": false},\n" +
                    "  \"classMatrix\": {\n" +
                    "    \"AT_GROUND_VEHICLE\": {\"enabled\": true, \"defaultMaxRangeMeters\": 1650, \"defaultSeekerConeHalfAngleDeg\": 8.5}\n" +
                    "  },\n" +
                    "  \"groundWarnings\": {\"enabled\": true, \"maxWarningDistanceMeters\": 1800},\n" +
                    "  \"laserRangefinder\": {\"enabled\": true, \"maxRangeMeters\": 2500, \"enabledTurretWeaponIds\": [19993, 13940]},\n" +
                    "  \"weapons\": [\n" +
                    "    {\"profileId\": \"tow2_digital_atgm\", \"enabled\": true, \"weaponItemId\": 24304, \"weaponClass\": \"AtGroundVehicle\", \"guidanceKind\": \"AtgmSaclos\", \"maxRangeMeters\": 1600, \"seekerConeHalfAngleDeg\": 8.5, \"vehicleDamage\": 4123, \"flightTrailEffectId\": 53104, \"explosionEffectId\": 53033},\n" +
                    "    {\"profileId\": \"agm114_hellfire_atgm\", \"enabled\": true, \"weaponItemId\": 49705, \"weaponClass\": \"AgmAirToGround\", \"guidanceKind\": \"AtgmSaclos\", \"maxRangeMeters\": 2000, \"seekerConeHalfAngleDeg\": 9.5, \"vehicleDamage\": 4600, \"flightTrailEffectId\": 53105, \"explosionEffectId\": 53034},\n" +
                    "    {\"profileId\": \"tunguska_9m311_sam\", \"enabled\": true, \"weaponItemId\": 49443, \"vehicleId\": 47727, \"weaponClass\": \"AaVehicle\", \"guidanceKind\": \"SamAircraftOnly\", \"maxRangeMeters\": 1800, \"seekerConeHalfAngleDeg\": 10.5, \"flightTrailEffectId\": 53100, \"explosionEffectId\": 52999},\n" +
                    "    {\"profileId\": \"custom_short_atgm\", \"enabled\": true, \"weaponItemId\": 62444, \"weaponClass\": \"AtGroundVehicle\", \"guidanceKind\": \"AtgmSaclos\", \"maxRangeMeters\": 380, \"seekerConeHalfAngleDeg\": 3.5, \"vehicleDamage\": 6666}\n" +
                    "  ]\n" +
                    "}\n";
                File.WriteAllText(store.ConfigFilePath, v7Json, Encoding.UTF8);

                var mig = store.LoadOrCreate(host);
                AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, mig.SchemaVersion, "v7 -> current bumped schemaVersion");
                AssertEx.Require(File.Exists(store.ConfigFilePath + ".v7.bak"), "v7 -> v9 wrote .v7.bak backup");
                AssertEx.Equal(450f, mig.MaxGroundTargetLockRangeMeters, "v7 -> v9 set MaxGroundTargetLockRangeMeters = 450m");
                AssertEx.Equal(500f, mig.MaxAircraftTargetLockRangeMeters, "v7 -> v9 set MaxAircraftTargetLockRangeMeters = 500m");
                AssertEx.Equal(850f, mig.GroundWarnings.MaxWarningDistanceMeters, "v7 -> v9 capped GroundWarnings.MaxWarningDistanceMeters to 850m");
                AssertEx.Equal(1500f, mig.LaserRangefinder.MaxRangeMeters, "v7 -> v9 capped LaserRangefinder.MaxRangeMeters to 1500m");
                AssertEx.Equal(2, mig.LaserRangefinder.EnabledTurretWeaponIds.Count, "v7 -> v9 preserved custom narrow LRF list");
                AssertEx.Equal(OrdnanceKeySource.LeanRight, mig.FlareKey.Source, "v7 -> v9 preserved custom flare key");
                AssertEx.Equal(450f, mig.ClassMatrix.AtGroundVehicle.DefaultMaxRangeMeters, "v7 -> v9 capped oversized ClassMatrix defaultMaxRangeMeters to 450m");
                AssertEx.Equal(4.5f, mig.ClassMatrix.AtGroundVehicle.DefaultSeekerConeHalfAngleDeg, "v7 -> v9 tightened oversized ClassMatrix cone");

                var tow = mig.Weapons.First(w => w.ProfileId == "tow2_digital_atgm");
                AssertEx.Equal(450f, tow.MaxRangeMeters, "v7 -> v9 capped TOW-2 MaxRangeMeters to 450m");
                AssertEx.Equal(4.5f, tow.SeekerConeHalfAngleDeg, "v7 -> v9 tightened TOW-2 SeekerConeHalfAngleDeg to 4.5 deg");
                AssertEx.Equal(4123f, tow.VehicleDamage, "v7 -> v9 preserved custom TOW-2 damage");

                var hf = mig.Weapons.First(w => w.ProfileId == "agm114_hellfire_atgm");
                AssertEx.Equal(450f, hf.MaxRangeMeters, "v7 -> v9 capped Hellfire MaxRangeMeters to 450m");
                AssertEx.Equal(5.0f, hf.SeekerConeHalfAngleDeg, "v7 -> v9 tightened Hellfire SeekerConeHalfAngleDeg to 5.0 deg");

                var tung = mig.Weapons.First(w => w.ProfileId == "tunguska_9m311_sam");
                AssertEx.Equal(500f, tung.MaxRangeMeters, "v7 -> v9 capped Tunguska MaxRangeMeters to 500m");
                AssertEx.Equal(6.0f, tung.SeekerConeHalfAngleDeg, "v7 -> v9 tightened Tunguska SeekerConeHalfAngleDeg to 6.0 deg");

                var customShort = mig.Weapons.First(w => w.ProfileId == "custom_short_atgm");
                AssertEx.Equal(380f, customShort.MaxRangeMeters, "v7 -> v9 preserved custom shorter MaxRangeMeters (380m)");
                AssertEx.Equal(3.5f, customShort.SeekerConeHalfAngleDeg, "v7 -> v9 preserved custom tighter SeekerConeHalfAngleDeg (3.5 deg)");
                AssertEx.Equal(6666f, customShort.VehicleDamage, "v7 -> v9 preserved custom damage");

                // Idempotent reload on already-migrated current file + operator override preservation!
                var reloaded = store.LoadOrCreate(host);
                AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, reloaded.SchemaVersion, "Reloading current schema file remains current");
                AssertEx.Require(!File.Exists(store.ConfigFilePath + $".v{GuidedOrdnanceConfig.CurrentSchemaVersion}.bak"), "Reloading current does NOT re-run migration");
                AssertEx.Equal(450f, reloaded.MaxGroundTargetLockRangeMeters, "v9 reload preserves MaxGroundTargetLockRangeMeters");
                AssertEx.Equal(500f, reloaded.MaxAircraftTargetLockRangeMeters, "v9 reload preserves MaxAircraftTargetLockRangeMeters");

                reloaded.MaxGroundTargetLockRangeMeters = 480f;
                reloaded.MaxAircraftTargetLockRangeMeters = 510f;
                store.Save(reloaded, host);
                var customV9 = store.LoadOrCreate(host);
                AssertEx.Equal(480f, customV9.MaxGroundTargetLockRangeMeters, "Operator v9 custom MaxGroundTargetLockRangeMeters survives reload");
                AssertEx.Equal(510f, customV9.MaxAircraftTargetLockRangeMeters, "Operator v9 custom MaxAircraftTargetLockRangeMeters survives reload");
            }

            // Backup failure aborts v7 -> v9 cleanly without clobbering original file.
            using (var bakFail = new TempDirectoryScope("guided-v7-bakfail"))
            {
                var host = new RecordingHost(bakFail.DirectoryPath);
                var store = new GuidedOrdnanceConfigStore(bakFail.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);
                var origV7 = "{\"schemaVersion\":7,\"weapons\":[]}";
                File.WriteAllText(store.ConfigFilePath, origV7, Encoding.UTF8);
                Directory.CreateDirectory(store.ConfigFilePath + ".v7.bak");

                var loaded = store.LoadOrCreate(host);
                AssertEx.Equal(7, loaded.SchemaVersion, "Backup failure aborts v7 -> v9 migration safely");
                AssertEx.Equal(origV7, File.ReadAllText(store.ConfigFilePath, Encoding.UTF8), "Original v7 file left untouched on backup failure");
            }
        }

        private static void TestPlaytest5_PerVehiclePerSeatElectronicLrfGatingExcludes11990AndMechanicalMounts()
        {
            var cfg = GuidedOrdnanceConfig.CreateDefault();
            AssertEx.Require(cfg.LaserRangefinder.RequireExplicitSeatRule, "RequireExplicitSeatRule defaults to true");
            AssertEx.Require(cfg.LaserRangefinder.ExcludedVehicleIds.Contains(11990), "11990 UH-1H Utility explicitly excluded from LRF");
            AssertEx.Require(cfg.LaserRangefinder.ExcludedVehicleIds.Contains(33043), "33043 M1117 ASV explicitly excluded from LRF");

            // 1. ALL open mechanical / pintle / non-electronic turrets MUST NEVER receive LRF — even when sharing weapon IDs (49708 M240, 34703 M2HB)!
            var nonElectronicMounts = new (ushort VehicleId, byte SeatIndex, ushort WeaponId, bool IsDigitalGuided, string Label)[]
            {
                (11990, 2, 49708, false, "UH-1H Utility (11990) Seat 2 door M240D"),
                (11990, 3, 49708, false, "UH-1H Utility (11990) Seat 3 door M240D"),
                (19002, 3, 49708, false, "M1A2 Abrams (19002) Seat 3 open-hatch loader M240B"),
                (19002, 2, 31019, false, "M1A2 Abrams (19002) Seat 2 M257 smoke launcher"),
                (33043, 1, 49704, false, "M1117 ASV (33043) Seat 1 Mk19"),
                (33043, 1, 34703, false, "M1117 ASV (33043) Seat 1 CROWS M2HB"),
                (33043, 1, 49712, false, "M1117 ASV (33043) Seat 1 open M2HB"),
                (33003, 2, 34703, false, "HMMWV GMV (33003) Seat 2 open M2HB"),
                (47733, 2, 34703, false, "HMMWV M1025 (47733) Seat 2 open M2HB"),
                (47732, 2, 34703, false, "HMMWV OGPK (47732) Seat 2 open M2HB"),
                (33023, 2, 49712, false, "Stryker M1128 MGS (33023) Seat 2 excluded non-CROWS 49712"),
                (33023, 2, 31019, false, "Stryker M1128 MGS (33023) Seat 2 M257 smoke"),
                (47728, 2, 49703, false, "Stryker M1129 MC (47728) Seat 2 120mm Mortar"),
                (18995, 2, 49431, false, "T-90 (18995) Seat 2 optical AA Kord"),
                (47716, 2, 49428, false, "T-72 (47716) Seat 2 NSVT"),
                (18994, 3, 49416, false, "BMP-3 (18994) Seat 3 bow PKT"),
                (47725, 2, 49440, false, "UAZ-452 Igla (47725) Seat 2 open pintle Igla"),
                (47713, 1, 49421, false, "BRDM-2 Konkurs (47713) Seat 1 optical Konkurs"),
                (12003, 1, 55834, false, "Mi-24P (12003) Seat 1 optical Shturm-V"),
                (12004, 1, 55834, false, "Mi-24V (12004) Seat 1 optical Shturm-V"),
                (12006, 0, 34700, false, "AH-1Z Viper (12006) Seat 0 unguided Hydra-70"),
                (47740, 0, 34700, false, "AH-64D Apache (47740) Seat 0 unguided Hydra-70")
            };
            foreach (var (vehId, seat, gunId, isDig, label) in nonElectronicMounts)
            {
                AssertEx.Require(!cfg.SupportsLaserRangefinder(vehId, seat, gunId, isVehicleMountedTurret: true, isDigitalGuidedWeapon: isDig),
                    $"Non-electronic mount '{label}' ({vehId}/S{seat}/W{gunId}) MUST NOT get LRF");
            }

            // 2. Runtime coordinator verification: UH-1H (11990) door gunner gets ZERO LRF;
            //    Bradley (19001 Seat 1) coax M240C (SAME gun ID 49708!) DOES get LRF;
            //    Abrams Seat 1 -> Seat 3 swap IMMEDIATELY clears LRF; UAZ-452 Igla (AudioOnly guided) gets ZERO LRF!
            {
                var adapter = new FakeGuidedWorldAdapter { SimulatedLrfDistanceMeters = 325f };
                var coord = new GuidedOrdnanceCoordinator(cfg, adapter);

                // UH-1H Utility (11990) Seat 2 & Seat 3 with M240D (49708)
                var hueyDoor = adapter.AddShooter(GunnerId, weaponId: 49708, vehicleId: 11990, vehicleInstId: 7100, seatIndex: 2,
                    aimOrigin: new Vec3(0f, 30f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: false);
                hueyDoor.VehicleEngine = VehicleEngineKind.Helicopter;

                // Bradley (19001) Seat 1 with digital coax M240C (49713)
                var bradleyCoax = adapter.AddShooter(PilotId, weaponId: 49713, vehicleId: 19001, vehicleInstId: 7101, seatIndex: 1,
                    aimOrigin: new Vec3(10f, 3f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: false);
                bradleyCoax.VehicleEngine = VehicleEngineKind.Car;

                // UAZ-452 Igla (47725) Seat 2 with AudioOnly guided Igla (49440)
                const ulong uazGunnerId = 76561198000077001UL;
                var uazIgla = adapter.AddShooter(uazGunnerId, weaponId: 49440, vehicleId: 47725, vehicleInstId: 7102, seatIndex: 2,
                    aimOrigin: new Vec3(20f, 3f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: false);
                uazIgla.VehicleEngine = VehicleEngineKind.Car;

                coord.OnFixedTick(0.1f);
                AssertEx.Equal(0, adapter.LrfUpdates.Count(u => u.PlayerId == GunnerId),
                    "UH-1H Utility (11990) Seat 2 door M240D (49708) emits ZERO LRF HUD updates");
                AssertEx.Equal(1, adapter.LrfUpdates.Count(u => u.PlayerId == PilotId),
                    "M2A3 Bradley (19001) Seat 1 IBAS coax M240C (49713) DOES display live LRF");
                AssertEx.Equal(0, adapter.LrfUpdates.Count(u => u.PlayerId == uazGunnerId),
                    "UAZ-452 pintle Igla (47725, AudioOnly) emits ZERO LRF HUD updates");

                // Abrams Seat 1 (19993 GPS -> LRF ON) swaps to Seat 3 (49708 open loader -> LRF MUST IMMEDIATELY CLEAR)!
                const ulong abramsCrewId = 76561198000077002UL;
                var abramsCrew = adapter.AddShooter(abramsCrewId, weaponId: 19993, vehicleId: 19002, vehicleInstId: 7103, seatIndex: 1,
                    aimOrigin: new Vec3(30f, 3f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: false);
                coord.OnFixedTick(0.1f);
                AssertEx.Equal(1, adapter.LrfUpdates.Count(u => u.PlayerId == abramsCrewId), "Abrams Seat 1 GPS opens LRF");

                abramsCrew.SeatIndex = 3;
                abramsCrew.EquippedWeaponId = 49708;
                adapter.LrfClears.Clear();
                coord.OnFixedTick(0.1f);
                AssertEx.Require(adapter.LrfClears.Contains(abramsCrewId),
                    "Switching from Abrams Seat 1 (GPS) to Seat 3 (open-hatch M240B) immediately clears LRF HUD");
            }

            // 3. JSON serialization roundtrip + v7 -> v8 migration backfills EnabledVehicleSeats & ExcludedVehicleIds (incl. 11990 & 33043)!
            using (var scope = new TempDirectoryScope("guided-lrf-seat-roundtrip"))
            {
                var host = new RecordingHost(scope.DirectoryPath);
                var store = new GuidedOrdnanceConfigStore(scope.DirectoryPath);
                var created = store.LoadOrCreate(host);
                var reloaded = store.LoadOrCreate(host);
                AssertEx.Require(reloaded.LaserRangefinder.RequireExplicitSeatRule, "RequireExplicitSeatRule roundtrips");
                AssertEx.Equal(created.LaserRangefinder.EnabledVehicleSeats.Count, reloaded.LaserRangefinder.EnabledVehicleSeats.Count,
                    "EnabledVehicleSeats count survives JSON roundtrip");
                AssertEx.Require(reloaded.LaserRangefinder.ExcludedVehicleIds.Contains(11990), "11990 ExcludedVehicleId survives roundtrip");
                AssertEx.Require(reloaded.LaserRangefinder.ExcludedVehicleIds.Contains(33043), "33043 ExcludedVehicleId survives roundtrip");

                // Simulate legacy v7 config (had no enabledVehicleSeats / excludedVehicleIds) -> v8 migration enables strict seat gating!
                File.WriteAllText(store.ConfigFilePath,
                    "{\"schemaVersion\":7,\"laserRangefinder\":{\"enabled\":true,\"maxRangeMeters\":2500,\"enabledTurretWeaponIds\":[19993,49708,34703]}}",
                    Encoding.UTF8);
                var mig = store.LoadOrCreate(host);
                AssertEx.Require(mig.LaserRangefinder.RequireExplicitSeatRule, "v7 -> v8 sets RequireExplicitSeatRule=true");
                AssertEx.Require(mig.LaserRangefinder.EnabledVehicleSeats.Count >= 20, "v7 -> v8 backfills explicit electronic FCS seat rules");
                AssertEx.Require(mig.LaserRangefinder.ExcludedVehicleIds.Contains(11990), "v7 -> v8 excludes 11990 UH-1H Utility");
                AssertEx.Require(!mig.SupportsLaserRangefinder(11990, 2, 49708, true, false), "Migrated v8 config blocks LRF on 11990 UH-1H");
                AssertEx.Require(!mig.SupportsLaserRangefinder(19001, 1, 49708, true, false), "Migrated config blocks open 49708 even on Bradley Seat 1");
                AssertEx.Require(mig.SupportsLaserRangefinder(19001, 1, 49713, true, false), "Migrated config preserves LRF on Bradley Seat 1 digital coax M240C (49713)");
            }
        }

        private static void TestPlaytest5_StaggeredLiveHullFlareRippleWithVelocityInheritanceAndDestroyCleanup()
        {
            var cfg = GuidedOrdnanceConfig.CreateDefault();
            var adapter = new FakeGuidedWorldAdapter();
            var coord = new GuidedOrdnanceCoordinator(cfg, adapter);

            var apache = adapter.AddHelicopter(7500, 47740, "AH-64D Apache", new Vec3(0f, 150f, 100f), TargetPilotId);
            apache.Velocity = new Vec3(0f, 0f, 30f);
            apache.Forward = Vec3.Forward;
            apache.Right = new Vec3(1f, 0f, 0f);
            apache.Up = Vec3.Up;

            var pilot = adapter.AddShooter(TargetPilotId, weaponId: 0, vehicleId: 47740, vehicleInstId: 7500, seatIndex: 0,
                aimOrigin: apache.Position, aimFwd: Vec3.Forward, guidanceKeyDown: false);
            pilot.VehicleEngine = VehicleEngineKind.Helicopter;
            pilot.VehiclePosition = apache.Position;
            pilot.VehicleForward = Vec3.Forward;
            pilot.VehicleRight = new Vec3(1f, 0f, 0f);
            pilot.VehicleUp = Vec3.Up;
            pilot.VehicleVelocity = new Vec3(0f, 0f, 30f);

            // SAM actively acquiring Apache -> pressing flare key MUST break SAM lock immediately at t = 0.00s!
            var samGunner = adapter.AddShooter(GunnerId, weaponId: 31014, vehicleId: 47736, vehicleInstId: 7501, seatIndex: 2,
                aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: (apache.Position - new Vec3(0f, 3f, 0f)).Normalized, guidanceKeyDown: true);
            for (var i = 0; i < 12; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(coord.GetPlayerLockElapsedSeconds(GunnerId) >= 1.15f, "SAM actively acquiring Apache before flare deploy");

            // Deploy salvo at t = 0.00s -> ONLY Cartridge #0 spawns on tick 0, flush at starboard cheek (+0.92m), breaking SAM lock immediately!
            adapter.WorldEffects.Clear();
            adapter.Notifications.Clear();
            pilot.FlareKeyDown = true;
            coord.OnFixedTick(0.1f);
            pilot.FlareKeyDown = false;

            AssertEx.Equal(0f, coord.GetPlayerLockElapsedSeconds(GunnerId), "Active IR SAM lock broken immediately at t = 0.00s");
            AssertEx.Equal(20, coord.GetRemainingFlares(7500), "Full salvo of 4 cartridges deducted at t = 0.00s");
            AssertEx.Equal(1, adapter.Notifications.Count(n => n.PlayerId == TargetPilotId && n.Message.Contains("20/24")),
                "Deploy chat notification emitted exactly ONCE for the staggered salvo");
            AssertEx.Equal(1, coord.ActiveFlares.Count, "Only Cartridge #0 dispensed at t = 0.00s (no static 4-flare cluster dump)");
            var fx0 = adapter.WorldEffects.First(e => e.EffectId == 53096);
            AssertEx.Require(Math.Abs(fx0.Pos.X - 0.92f) < 0.05f, $"Cartridge #0 flush starboard cheek X=+0.92m (actual={fx0.Pos.X:F2})");
            AssertEx.Require(Math.Abs(fx0.Pos.Y - (150f - 0.35f)) < 0.05f, $"Cartridge #0 below hull Y=-0.35m (actual={fx0.Pos.Y:F2})");
            AssertEx.Require(fx0.Dir.Z > 0.35f && fx0.Dir.X > 0.35f && fx0.Dir.Y < -0.25f,
                $"Cartridge #0 inherits aircraft +Z velocity while ejecting +X outward and -Y downward (dir={fx0.Dir})");

            // Move helicopter forward at 30 m/s (+3m per 0.1s tick) while remaining 3 ripple cartridges fire at 0.11s intervals!
            for (var step = 1; step <= 4; step++)
            {
                var nextPos = new Vec3(0f, 150f, 100f + (step * 3.0f));
                apache.Position = nextPos;
                pilot.VehiclePosition = nextPos;
                pilot.AimOrigin = nextPos;
                coord.OnFixedTick(0.1f);
            }

            var visualPops = adapter.WorldEffects.Where(e => e.EffectId == 53096 && e.Reliable).ToList();
            AssertEx.Equal(4, visualPops.Count, "All 4 cartridges dispensed across 0.11s live-hull ripple");
            AssertEx.Equal(4, coord.ActiveFlares.Count, "All 4 ActiveFlareDecoy instances spawned");
            // Verify distinct live world Z positions along flight path & alternating starboard/port cheeks (+0.92 / -0.92 / +0.92 / -0.92)!
            AssertEx.Require(visualPops[1].Pos.Z > visualPops[0].Pos.Z + 1.5f &&
                             visualPops[2].Pos.Z > visualPops[1].Pos.Z + 1.5f &&
                             visualPops[3].Pos.Z > visualPops[2].Pos.Z + 1.5f,
                $"Each staggered flare spawns at advancing live hull Z ({visualPops[0].Pos.Z:F1} < {visualPops[1].Pos.Z:F1} < {visualPops[2].Pos.Z:F1} < {visualPops[3].Pos.Z:F1})");
            AssertEx.Require(visualPops[0].Pos.X > 0.5f && visualPops[1].Pos.X < -0.5f &&
                             visualPops[2].Pos.X > 0.5f && visualPops[3].Pos.X < -0.5f,
                "Cheek dispenser alternates starboard (+0.92m) and port (-0.92m) per cartridge");

            // Mid-ripple destruction cleanup: destroy helicopter right after Cartridge #0 -> ZERO remaining queued cartridges spawn!
            coord.RearmHelicopterFlares(7500);
            adapter.WorldEffects.Clear();
            pilot.FlareKeyDown = true;
            coord.OnFixedTick(0.1f);
            pilot.FlareKeyDown = false;
            AssertEx.Equal(1, adapter.WorldEffects.Count(e => e.EffectId == 53096), "Second salvo Cartridge #0 fired");

            coord.OnVehicleDestroyed(7500);
            apache.IsDead = true;
            apache.HealthFraction01 = 0f;
            for (var i = 0; i < 6; i++) coord.OnFixedTick(0.1f);
            AssertEx.Equal(1, adapter.WorldEffects.Count(e => e.EffectId == 53096),
                "OnVehicleDestroyed immediately cancels pending flare ripple (zero ghost flares spawned from empty sky)");
        }

        private static void TestPlaytest5_V8ToV9MigrationAndStrictFailClosedLrfContract()
        {
            var cfg = GuidedOrdnanceConfig.CreateDefault();

            // 1. Strict fail-closed LRF contract (Recon #1 §3.1-3.3 + Recon #2 §10b + User Konkurs rule):
            AssertEx.Require(cfg.LaserRangefinder.RequireExplicitSeatRule, "v9 RequireExplicitSeatRule = true");
            AssertEx.Require(!cfg.LaserRangefinder.EnableForAllGuidedVehicleWeapons, "v9 EnableForAllGuidedVehicleWeapons = false");
            foreach (var exWid in new ushort[] { 49703, 24301, 31019, 49432, 49730 })
            {
                AssertEx.Require(cfg.LaserRangefinder.ExcludedWeaponIds.Contains(exWid), $"v9 ExcludedWeaponIds contains {exWid}");
            }

            // Viper Seat 0 (pilot) removed -> ZERO LRF even for DigitalBrackets AIM-9M 49706!
            AssertEx.Require(!cfg.SupportsLaserRangefinder(12006, 0, 49706, true, isDigitalGuidedWeapon: true),
                "AH-1Z Viper Seat 0 (pilot) MUST NOT get LRF even for DigitalBrackets AIM-9M");
            AssertEx.Require(cfg.SupportsLaserRangefinder(12006, 1, 49706, true, isDigitalGuidedWeapon: true),
                "AH-1Z Viper Seat 1 (gunner TSS) DOES get LRF");

            // Fail-open fallthrough fixed: even if EnableForAllGuidedVehicleWeapons is manually toggled true,
            // RequireExplicitSeatRule=true STILL fails closed on unlisted vehicle/seat!
            var strictCfg = GuidedOrdnanceConfig.CreateDefault();
            strictCfg.LaserRangefinder.EnableForAllGuidedVehicleWeapons = true;
            strictCfg.LaserRangefinder.RequireExplicitSeatRule = true;
            AssertEx.Require(!strictCfg.SupportsLaserRangefinder(12006, 0, 49706, true, isDigitalGuidedWeapon: true),
                "Fail-closed: RequireExplicitSeatRule=true NEVER falls through to EnableForAllGuidedVehicleWeapons");
            AssertEx.Require(!strictCfg.SupportsLaserRangefinder(62999, 1, 49705, true, isDigitalGuidedWeapon: true),
                "Fail-closed: Unlisted vehicle with digital guided weapon gets ZERO LRF when RequireExplicitSeatRule=true");

            // Smoke launchers rejected even if a seat rule had empty AllowedWeaponIds!
            var emptyAllowCfg = GuidedOrdnanceConfig.CreateDefault();
            emptyAllowCfg.LaserRangefinder.EnabledVehicleSeats.Add(new LaserRangefinderSeatRule { VehicleId = 62888, SeatIndex = 1 });
            AssertEx.Require(!emptyAllowCfg.SupportsLaserRangefinder(62888, 1, 24301, true, false), "Smoke 24301 blocked even with empty AllowedWeaponIds");
            AssertEx.Require(!emptyAllowCfg.SupportsLaserRangefinder(62888, 1, 31019, true, false), "Smoke 31019 blocked even with empty AllowedWeaponIds");
            AssertEx.Require(!emptyAllowCfg.SupportsLaserRangefinder(62888, 1, 49432, true, false), "Smoke 49432 blocked even with empty AllowedWeaponIds");
            AssertEx.Require(!emptyAllowCfg.SupportsLaserRangefinder(62888, 1, 49730, true, false), "Periscope 49730 blocked even with empty AllowedWeaponIds");

            // User Konkurs rule: ZERO LRF on ALL Konkurs ATGMs (49419 on BTR-90/BMD-3K/BMP-2/BMP-2D, and 49421 on BRDM-2)!
            foreach (var vehId in new ushort[] { 403, 24724, 24725, 24726 })
            {
                AssertEx.Require(!cfg.SupportsLaserRangefinder(vehId, 1, 49419, true, false),
                    $"Konkurs ATGM (49419) on vehicle {vehId} MUST NOT have LRF");
                AssertEx.Require(cfg.SupportsLaserRangefinder(vehId, 1, 15455, true, false),
                    $"30mm 2A42 (15455) on vehicle {vehId} keeps electronic sight LRF");
            }
            AssertEx.Require(!cfg.SupportsLaserRangefinder(47713, 1, 49421, true, false), "BRDM-2 Konkurs (47713/49421) MUST NOT have LRF");

            // UH-1Y Venom F4 Commander FLIR (4406, Seat 3, 49709) -> LRF ON; Seats 0/1/2 and legacy 49730 -> LRF OFF!
            AssertEx.Require(cfg.SupportsLaserRangefinder(4406, 3, 49709, true, false), "UH-1Y Venom F4 Commander FLIR (4406/S3/49709) gets LRF");
            AssertEx.Require(!cfg.SupportsLaserRangefinder(4406, 3, 49730, true, false), "UH-1Y Venom legacy periscope (4406/S3/49730) has ZERO LRF");
            AssertEx.Require(!cfg.SupportsLaserRangefinder(4406, 0, 34700, true, false), "UH-1Y Venom pilot Hydra (4406/S0) has ZERO LRF");
            AssertEx.Require(!cfg.SupportsLaserRangefinder(4406, 1, 6130, true, false), "UH-1Y Venom door minigun (4406/S1) has ZERO LRF");
            AssertEx.Require(!cfg.SupportsLaserRangefinder(4406, 2, 6130, true, false), "UH-1Y Venom door minigun (4406/S2) has ZERO LRF");

            // 2. Idempotent v8 -> v9 migration updates 450/500m caps, fail-closed LRF, removes Viper S0 & Konkurs 49419, adds Venom F4 49709!
            using (var scope = new TempDirectoryScope("guided-v8-to-v9"))
            {
                var host = new RecordingHost(scope.DirectoryPath);
                var store = new GuidedOrdnanceConfigStore(scope.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

                var v8Json =
                    "{\n" +
                    "  \"schemaVersion\": 8,\n" +
                    "  \"maxGroundTargetLockRangeMeters\": 500,\n" +
                    "  \"maxAircraftTargetLockRangeMeters\": 850,\n" +
                    "  \"laserRangefinder\": {\n" +
                    "    \"enabled\": true,\n" +
                    "    \"maxRangeMeters\": 1500,\n" +
                    "    \"enableForAllGuidedVehicleWeapons\": true,\n" +
                    "    \"requireExplicitSeatRule\": true,\n" +
                    "    \"enabledVehicleSeats\": [\n" +
                    "      {\"vehicleId\": 12006, \"seatIndex\": 0, \"allowedWeaponIds\": [49706]},\n" +
                    "      {\"vehicleId\": 403, \"seatIndex\": 1, \"allowedWeaponIds\": [15455, 49419]}\n" +
                    "    ],\n" +
                    "    \"excludedVehicleIds\": [11990],\n" +
                    "    \"excludedWeaponIds\": [49703]\n" +
                    "  },\n" +
                    "  \"weapons\": [\n" +
                    "    {\"profileId\": \"tow2_digital_atgm\", \"enabled\": true, \"weaponItemId\": 24304, \"weaponClass\": \"AtGroundVehicle\", \"guidanceKind\": \"AtgmSaclos\", \"maxRangeMeters\": 500, \"seekerConeHalfAngleDeg\": 4.5, \"vehicleDamage\": 4050},\n" +
                    "    {\"profileId\": \"tunguska_9m311_sam\", \"enabled\": true, \"weaponItemId\": 49443, \"vehicleId\": 47727, \"weaponClass\": \"AaVehicle\", \"guidanceKind\": \"SamAircraftOnly\", \"maxRangeMeters\": 850, \"seekerConeHalfAngleDeg\": 6.0}\n" +
                    "  ]\n" +
                    "}\n";
                File.WriteAllText(store.ConfigFilePath, v8Json, Encoding.UTF8);

                var mig = store.LoadOrCreate(host);
                AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, mig.SchemaVersion, "v8 -> current bumped schemaVersion");
                AssertEx.Require(File.Exists(store.ConfigFilePath + ".v8.bak"), "v8 -> v9 wrote .v8.bak backup");
                AssertEx.Equal(450f, mig.MaxGroundTargetLockRangeMeters, "v8 -> v9 lowered MaxGroundTargetLockRangeMeters to 450m");
                AssertEx.Equal(500f, mig.MaxAircraftTargetLockRangeMeters, "v8 -> v9 lowered MaxAircraftTargetLockRangeMeters to 500m");
                AssertEx.Require(!mig.LaserRangefinder.EnableForAllGuidedVehicleWeapons, "v8 -> v9 set EnableForAllGuidedVehicleWeapons=false");
                AssertEx.Require(mig.LaserRangefinder.RequireExplicitSeatRule, "v8 -> v9 preserved RequireExplicitSeatRule=true");
                AssertEx.Require(!mig.SupportsLaserRangefinder(12006, 0, 49706, true, true), "v8 -> v9 removed Viper Seat 0 from LRF");
                AssertEx.Require(!mig.SupportsLaserRangefinder(403, 1, 49419, true, false), "v8 -> v9 removed Konkurs 49419 from LRF");
                AssertEx.Require(mig.SupportsLaserRangefinder(4406, 3, 49709, true, false), "v8 -> v9 added Venom F4 FLIR (4406/S3/49709)");
                AssertEx.Require(mig.LaserRangefinder.ExcludedWeaponIds.Contains(49730) && mig.LaserRangefinder.ExcludedWeaponIds.Contains(31019),
                    "v8 -> v9 backfilled ExcludedWeaponIds (smoke + periscope)");

                var tow = mig.Weapons.First(w => w.ProfileId == "tow2_digital_atgm");
                AssertEx.Equal(450f, tow.MaxRangeMeters, "v8 -> v9 capped TOW-2 MaxRangeMeters 500 -> 450m");
                AssertEx.Equal(4050f, tow.VehicleDamage, "v8 -> v9 preserved custom operator damage");
                var tung = mig.Weapons.First(w => w.ProfileId == "tunguska_9m311_sam");
                AssertEx.Equal(500f, tung.MaxRangeMeters, "v8 -> v9 capped Tunguska MaxRangeMeters 850 -> 500m");

                // Reloading current schema is strictly idempotent!
                var reloaded = store.LoadOrCreate(host);
                AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, reloaded.SchemaVersion, "current reload stays current");
                AssertEx.Require(!File.Exists(store.ConfigFilePath + $".v{GuidedOrdnanceConfig.CurrentSchemaVersion}.bak"), "current reload creates no .bak");
            }
        }

        private static void TestPlaytest6V37_AtgmDamageAlignmentAndV9ToV10MigrationAndStrykerSmokeLrfContract()
        {
            var cfg = GuidedOrdnanceConfig.CreateDefault();
            AssertEx.Require(GuidedOrdnanceConfig.CurrentSchemaVersion >= 10, "v37+ GuidedOrdnance schema version is >= 10");

            // 1. Verify v37 aligned ATGM damages (+23..+25% proportional to Hydra-70 +25%):
            AssertEx.Equal(4550f, cfg.Weapons.First(w => w.ProfileId == "konkurs_9m113_atgm").VehicleDamage, "Konkurs 49419 = 4550");
            AssertEx.Equal(4550f, cfg.Weapons.First(w => w.ProfileId == "brdm2_konkurs_9m113_atgm").VehicleDamage, "BRDM-2 Konkurs 49421 = 4550");
            AssertEx.Equal(4680f, cfg.Weapons.First(w => w.ProfileId == "bastion_9m117_atgm").VehicleDamage, "Bastion 49413 = 4680");
            AssertEx.Equal(4850f, cfg.Weapons.First(w => w.ProfileId == "tow2_digital_atgm").VehicleDamage, "TOW-2 24304 = 4850");
            AssertEx.Equal(5120f, cfg.Weapons.First(w => w.ProfileId == "refleks_9m119_atgm").VehicleDamage, "Refleks 49429 = 5120");
            AssertEx.Equal(5200f, cfg.Weapons.First(w => w.ProfileId == "shturm_v_9m114_atgm").VehicleDamage, "Shturm-V 55834 = 5200");
            AssertEx.Equal(5700f, cfg.Weapons.First(w => w.ProfileId == "agm114_hellfire_atgm").VehicleDamage, "Hellfire 49705 = 5700");

            // ClassMatrix AT/AGM defaults aligned proportionally:
            AssertEx.Equal(4250f, cfg.ClassMatrix.AtHandheld.DefaultVehicleDamage, "ClassMatrix.AtHandheld = 4250");
            AssertEx.Equal(4800f, cfg.ClassMatrix.AtGroundVehicle.DefaultVehicleDamage, "ClassMatrix.AtGroundVehicle = 4800");
            AssertEx.Equal(5200f, cfg.ClassMatrix.AgmAirAntiHeli.DefaultVehicleDamage, "ClassMatrix.AgmAirAntiHeli = 5200");
            AssertEx.Equal(5700f, cfg.ClassMatrix.AgmAirToGround.DefaultVehicleDamage, "ClassMatrix.AgmAirToGround = 5700");

            // 2. Stryker M1126 ICV (5621) & M1128 MGS (33023) smoke LWR + zero LRF conflict on M257 smoke (31019):
            AssertEx.Require(cfg.GroundWarnings.CountermeasureVehicleIds.Contains(5621), "5621 Stryker ICV in GroundWarnings.CountermeasureVehicleIds");
            AssertEx.Require(cfg.GroundWarnings.CountermeasureVehicleIds.Contains(33023), "33023 Stryker MGS in GroundWarnings.CountermeasureVehicleIds");
            AssertEx.Require(cfg.FindSmokeRule(31019) != null, "M257 smoke 31019 wired in SmokeLaunchers");
            AssertEx.Require(cfg.SupportsLaserRangefinder(5621, 1, 34703, true, false), "Stryker ICV Seat 1 CROWS II M2HB (34703) keeps LRF");
            AssertEx.Require(!cfg.SupportsLaserRangefinder(5621, 1, 31019, true, false), "Stryker ICV Seat 1 M257 smoke (31019) has ZERO LRF");
            AssertEx.Require(cfg.SupportsLaserRangefinder(33023, 1, 31009, true, false), "Stryker MGS Seat 1 105mm GPS (31009) keeps LRF");
            AssertEx.Require(cfg.SupportsLaserRangefinder(33023, 2, 34703, true, false), "Stryker MGS Seat 2 digital CROWS II M2HB (34703) has LRF");
            AssertEx.Require(!cfg.SupportsLaserRangefinder(33023, 2, 31019, true, false), "Stryker MGS Seat 2 M257 smoke (31019) has ZERO LRF");

            // 3. v9 -> v10 migration upgrades unmodified legacy ATGM defaults, backfills Stryker 5621/33023 LWR, preserves custom operator damage!
            using (var scope = new TempDirectoryScope("guided-v9-to-v10"))
            {
                var host = new RecordingHost(scope.DirectoryPath);
                var store = new GuidedOrdnanceConfigStore(scope.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

                var v9Json =
                    "{\n" +
                    "  \"schemaVersion\": 9,\n" +
                    "  \"groundWarnings\": {\"enabled\": true, \"countermeasureVehicleIds\": [19001, 19002]},\n" +
                    "  \"weapons\": [\n" +
                    "    {\"profileId\": \"konkurs_9m113_atgm\", \"enabled\": true, \"weaponItemId\": 49419, \"weaponClass\": \"AtGroundVehicle\", \"guidanceKind\": \"AtgmSaclos\", \"vehicleDamage\": 3650},\n" +
                    "    {\"profileId\": \"brdm2_konkurs_9m113_atgm\", \"enabled\": true, \"weaponItemId\": 49421, \"vehicleId\": 47713, \"weaponClass\": \"AtGroundVehicle\", \"guidanceKind\": \"AtgmSaclos\", \"vehicleDamage\": 3650},\n" +
                    "    {\"profileId\": \"bastion_9m117_atgm\", \"enabled\": true, \"weaponItemId\": 49413, \"weaponClass\": \"AtGroundVehicle\", \"guidanceKind\": \"AtgmSaclos\", \"vehicleDamage\": 3750},\n" +
                    "    {\"profileId\": \"tow2_digital_atgm\", \"enabled\": true, \"weaponItemId\": 24304, \"weaponClass\": \"AtGroundVehicle\", \"guidanceKind\": \"AtgmSaclos\", \"vehicleDamage\": 3950},\n" +
                    "    {\"profileId\": \"refleks_9m119_atgm\", \"enabled\": true, \"weaponItemId\": 49429, \"weaponClass\": \"AtGroundVehicle\", \"guidanceKind\": \"AtgmSaclos\", \"vehicleDamage\": 4100},\n" +
                    "    {\"profileId\": \"shturm_v_9m114_atgm\", \"enabled\": true, \"weaponItemId\": 55834, \"weaponClass\": \"AgmAirAntiHeli\", \"guidanceKind\": \"AtgmSaclos\", \"vehicleDamage\": 4150},\n" +
                    "    {\"profileId\": \"agm114_hellfire_atgm\", \"enabled\": true, \"weaponItemId\": 49705, \"weaponClass\": \"AgmAirToGround\", \"guidanceKind\": \"AtgmSaclos\", \"vehicleDamage\": 4600},\n" +
                    "    {\"profileId\": \"custom_operator_atgm\", \"enabled\": true, \"weaponItemId\": 62901, \"weaponClass\": \"AtGroundVehicle\", \"guidanceKind\": \"AtgmSaclos\", \"vehicleDamage\": 3333}\n" +
                    "  ]\n" +
                    "}\n";
                File.WriteAllText(store.ConfigFilePath, v9Json, Encoding.UTF8);

                var mig = store.LoadOrCreate(host);
                AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, mig.SchemaVersion, "v9 -> current bumped schemaVersion");
                AssertEx.Require(File.Exists(store.ConfigFilePath + ".v9.bak"), "v9 -> current wrote .v9.bak rollback backup");
                AssertEx.Equal(4550f, mig.Weapons.First(w => w.ProfileId == "konkurs_9m113_atgm").VehicleDamage, "v9 -> v10 upgraded Konkurs 3650 -> 4550");
                AssertEx.Equal(4550f, mig.Weapons.First(w => w.ProfileId == "brdm2_konkurs_9m113_atgm").VehicleDamage, "v9 -> v10 upgraded BRDM-2 Konkurs 3650 -> 4550");
                AssertEx.Equal(4680f, mig.Weapons.First(w => w.ProfileId == "bastion_9m117_atgm").VehicleDamage, "v9 -> v10 upgraded Bastion 3750 -> 4680");
                AssertEx.Equal(4850f, mig.Weapons.First(w => w.ProfileId == "tow2_digital_atgm").VehicleDamage, "v9 -> v10 upgraded TOW-2 3950 -> 4850");
                AssertEx.Equal(5120f, mig.Weapons.First(w => w.ProfileId == "refleks_9m119_atgm").VehicleDamage, "v9 -> v10 upgraded Refleks 4100 -> 5120");
                AssertEx.Equal(5200f, mig.Weapons.First(w => w.ProfileId == "shturm_v_9m114_atgm").VehicleDamage, "v9 -> v10 upgraded Shturm-V 4150 -> 5200");
                AssertEx.Equal(5700f, mig.Weapons.First(w => w.ProfileId == "agm114_hellfire_atgm").VehicleDamage, "v9 -> v10 upgraded Hellfire 4600 -> 5700");
                AssertEx.Equal(3333f, mig.Weapons.First(w => w.ProfileId == "custom_operator_atgm").VehicleDamage, "v9 -> v10 preserved custom operator ATGM damage");
                AssertEx.Require(mig.GroundWarnings.CountermeasureVehicleIds.Contains(5621) && mig.GroundWarnings.CountermeasureVehicleIds.Contains(33023),
                    "v9 -> v10 backfilled Stryker 5621 & 33023 into GroundWarnings.CountermeasureVehicleIds");

                var reloaded = store.LoadOrCreate(host);
                AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, reloaded.SchemaVersion, "current reload stays current");
                AssertEx.Require(!File.Exists(store.ConfigFilePath + $".v{GuidedOrdnanceConfig.CurrentSchemaVersion}.bak"), "current reload does NOT re-run migration");
            }

            // Custom operator damage on built-in ATGM profile MUST be preserved during v9 -> v10!
            using (var customScope = new TempDirectoryScope("guided-v9-to-v10-custom"))
            {
                var host = new RecordingHost(customScope.DirectoryPath);
                var store = new GuidedOrdnanceConfigStore(customScope.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

                var customV9Json =
                    "{\n" +
                    "  \"schemaVersion\": 9,\n" +
                    "  \"weapons\": [\n" +
                    "    {\"profileId\": \"agm114_hellfire_atgm\", \"enabled\": true, \"weaponItemId\": 49705, \"weaponClass\": \"AgmAirToGround\", \"guidanceKind\": \"AtgmSaclos\", \"vehicleDamage\": 5151}\n" +
                    "  ]\n" +
                    "}\n";
                File.WriteAllText(store.ConfigFilePath, customV9Json, Encoding.UTF8);

                var mig = store.LoadOrCreate(host);
                AssertEx.Equal(5151f, mig.Weapons.First(w => w.ProfileId == "agm114_hellfire_atgm").VehicleDamage,
                    "v9 -> v10 preserved custom operator override (5151) on built-in Hellfire profile");
            }
        }

        private static void TestPlaytest7V38_Tow2AndAllAtgmsPointBlankDetonationSelfIgnoreSpawnBacktrackAndV10ToV11Migration()
        {
            var cfg = GuidedOrdnanceConfig.CreateDefault();
            AssertEx.Require(GuidedOrdnanceConfig.CurrentSchemaVersion >= 13, "v38+ GuidedOrdnance schema version >= 13");

            // 1. All 4 ATGM/AGM ClassMatrix rules and all 7 built-in ATGM profiles use 2.5m arming distance,
            //    while AA SAM classes keep 14-16m proximity airburst safety!
            AssertEx.Equal(2.5f, cfg.ClassMatrix.AtHandheld.DefaultArmingDistanceMeters, "ClassMatrix.AtHandheld arming = 2.5m");
            AssertEx.Equal(2.5f, cfg.ClassMatrix.AtGroundVehicle.DefaultArmingDistanceMeters, "ClassMatrix.AtGroundVehicle arming = 2.5m");
            AssertEx.Equal(2.5f, cfg.ClassMatrix.AgmAirToGround.DefaultArmingDistanceMeters, "ClassMatrix.AgmAirToGround arming = 2.5m");
            AssertEx.Equal(2.5f, cfg.ClassMatrix.AgmAirAntiHeli.DefaultArmingDistanceMeters, "ClassMatrix.AgmAirAntiHeli arming = 2.5m");
            AssertEx.Equal(16f, cfg.ClassMatrix.AaManpads.DefaultArmingDistanceMeters, "ClassMatrix.AaManpads keeps 16m safety arming");
            AssertEx.Equal(14f, cfg.ClassMatrix.AaVehicle.DefaultArmingDistanceMeters, "ClassMatrix.AaVehicle keeps 14m safety arming");

            foreach (var atgmId in new[]
            {
                "tow2_digital_atgm",
                "agm114_hellfire_atgm",
                "shturm_v_9m114_atgm",
                "konkurs_9m113_atgm",
                "brdm2_konkurs_9m113_atgm",
                "bastion_9m117_atgm",
                "refleks_9m119_atgm"
            })
            {
                var p = cfg.Weapons.First(w => w.ProfileId == atgmId);
                AssertEx.Equal(2.5f, p.ArmingDistanceMeters, $"{atgmId} ArmingDistanceMeters = 2.5m");
            }

            AssertEx.Equal(14f, cfg.Weapons.First(w => w.ProfileId == "tunguska_9m311_sam").ArmingDistanceMeters, "Tunguska SAM keeps 14m arming");
            AssertEx.Equal(16f, cfg.Weapons.First(w => w.ProfileId == "manpads_igla_9k38_sam").ArmingDistanceMeters, "Igla MANPADS keeps 16m arming");
            AssertEx.Equal(16f, cfg.Weapons.First(w => w.ProfileId == "manpads_stinger_fim92_sam").ArmingDistanceMeters, "Stinger MANPADS keeps 16m arming");

            // 2. Bradley (19001) TOW-2 (24304) firing unguided / SACLOS without lock at 2m, 5m, 10m, 15m, and 120m
            //    MUST detonate cleanly with full 4850 vehicle damage and ZERO duds for BOTH enemy vehicles AND static obstacles!
            const uint bradleyInstId = 190010U;
            const uint enemyTankInstId = 290099U;
            foreach (var targetRangeMeters in new[] { 2f, 5f, 10f, 15f, 120f })
            {
                foreach (var hitVehicleId in new uint[] { enemyTankInstId, 0U })
                {
                    var adapter = new FakeGuidedWorldAdapter();
                    var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                    var bradleyGunner = adapter.AddShooter(
                        GunnerId,
                        weaponId: 24304,
                        vehicleId: 19001,
                        vehicleInstId: bradleyInstId,
                        seatIndex: 1,
                        aimOrigin: new Vec3(0f, 3f, 0f),
                        aimFwd: Vec3.Forward,
                        guidanceKeyDown: false);
                    bradleyGunner.VehicleEngine = VehicleEngineKind.Car;
                    bradleyGunner.VehiclePosition = new Vec3(0f, 2f, 0f);

                    var enemyPos = new Vec3(0f, 3f, targetRangeMeters);
                    adapter.ProbeMissileStepHandler = (from, to, radius, ignoreVehId, ignorePlayerId) =>
                    {
                        AssertEx.Equal(bradleyInstId, ignoreVehId, "ProbeMissileStep passes Bradley SourceVehicleInstanceId to ignore self");
                        AssertEx.Equal(GunnerId, ignorePlayerId, "ProbeMissileStep passes ShooterPlayerId to ignore self");
                        if (Vec3.TrySegmentSphereEntryDistance(from, to, enemyPos, radius + 0.5f, out var entryDist))
                        {
                            var dir = (to - from).Normalized;
                            var hitPt = from + (dir * entryDist);
                            return new MissileHitResult(true, hitPt, hitVehicleId, entryDist);
                        }

                        return new MissileHitResult(false, to, 0U);
                    };

                    // Fire directly without lock (MinRangeMeters=15m must ONLY gate lock acquisition, never firing/detonating!)
                    AssertEx.Require(
                        coord.OnProjectileFired(bradleyGunner, new Vec3(0f, 3f, 0f), Vec3.Forward, out var towId) && towId != 0UL,
                        $"Bradley TOW-2 launches cleanly at {targetRangeMeters}m (hitVeh={hitVehicleId})");

                    for (var step = 0; step < 140 && coord.ActiveMissiles.Count > 0; step++)
                    {
                        coord.OnFixedTick(0.02f);
                    }

                    AssertEx.Equal(0, coord.ActiveMissiles.Count, $"TOW-2 finished impact at {targetRangeMeters}m (hitVeh={hitVehicleId})");
                    AssertEx.Equal(1, adapter.Explosions.Count, $"TOW-2 detonated with ZERO duds at {targetRangeMeters}m (hitVeh={hitVehicleId})");
                    AssertEx.Equal(4850f, adapter.ExplosionDetails[0].VehicleDamage, $"TOW-2 applied full 4850 vehicle damage at {targetRangeMeters}m (hitVeh={hitVehicleId})");
                    AssertEx.Equal((ushort)53033, adapter.ExplosionDetails[0].EffectId, $"TOW-2 triggered TOW explosion VFX 53033 at {targetRangeMeters}m");
                    AssertEx.Require(
                        Math.Abs(adapter.ExplosionDetails[0].Pos.Z - targetRangeMeters) <= 1.0f,
                        $"TOW-2 detonated at target depth ~{targetRangeMeters}m (actual Z={adapter.ExplosionDetails[0].Pos.Z:F2})");
                }
            }

            // 3. Bumper-to-bumper enemy vehicle at 0.8m (< 1.5m & < 2.5m) AND initial spawn-offset anti-tunneling
            //    (muzzle spawns 2.5m ahead of AimOrigin at lateral pod X=-1.2m while enemy sits at Z=2.0m)!
            {
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                var bradleyGunner = adapter.AddShooter(
                    GunnerId,
                    weaponId: 24304,
                    vehicleId: 19001,
                    vehicleInstId: bradleyInstId,
                    seatIndex: 1,
                    aimOrigin: new Vec3(0f, 3f, 0f),
                    aimFwd: Vec3.Forward,
                    guidanceKeyDown: false);
                bradleyGunner.VehicleEngine = VehicleEngineKind.Car;

                // Enemy sits at Z=2.0m while Unturned spawned the rocket at (-1.2, 3, 2.5) — 0.5m PAST the target!
                var closeEnemy = new Vec3(-1.2f, 3f, 2.0f);
                var probedFromZeroPlane = false;
                adapter.ProbeMissileStepHandler = (from, to, radius, ignoreVehId, ignorePlayerId) =>
                {
                    if (from.Z <= 0.05f && Math.Abs(from.X - (-1.2f)) < 0.05f)
                    {
                        probedFromZeroPlane = true;
                    }

                    // Bradley's own hull sits at Z=0..2.2m; adapter ignores SourceVehicleInstanceId just like UnturnedGuidedOrdnanceAdapter!
                    if (ignoreVehId != bradleyInstId)
                    {
                        return new MissileHitResult(true, from, bradleyInstId, 0f);
                    }

                    if (Vec3.TrySegmentSphereEntryDistance(from, to, closeEnemy, 0.35f, out var entryDist))
                    {
                        var hitPt = from + ((to - from).Normalized * entryDist);
                        return new MissileHitResult(true, hitPt, enemyTankInstId, entryDist);
                    }

                    return new MissileHitResult(false, to, 0U);
                };

                AssertEx.Require(
                    coord.OnProjectileFired(bradleyGunner, new Vec3(-1.2f, 3f, 2.5f), Vec3.Forward, out _),
                    "Bradley TOW-2 spawned with +2.5m forward pod offset");
                coord.OnFixedTick(0.02f);

                AssertEx.Require(probedFromZeroPlane, "First simulation step backtracked probe to AimOrigin depth plane while preserving pod lateral X=-1.2m");
                AssertEx.Equal(1, adapter.Explosions.Count, "Point-blank enemy at Z=2.0m behind +2.5m spawn offset was NOT tunneled and detonated cleanly");
                AssertEx.Equal(4850f, adapter.ExplosionDetails[0].VehicleDamage, "Anti-tunneling point-blank hit applied full 4850 damage");

                // Also verify bumper-to-bumper enemy at 0.8m (Z=0.8m) detonates immediately via direct enemy vehicle hit!
                adapter.Explosions.Clear();
                adapter.ExplosionDetails.Clear();
                closeEnemy = new Vec3(0f, 3f, 0.8f);
                AssertEx.Require(
                    coord.OnProjectileFired(bradleyGunner, new Vec3(0f, 3f, 0f), Vec3.Forward, out _),
                    "Bradley TOW-2 fired bumper-to-bumper at 0.8m");
                coord.OnFixedTick(0.02f);
                AssertEx.Equal(1, adapter.Explosions.Count, "Bumper-to-bumper direct enemy vehicle hit at 0.8m detonates cleanly");
                AssertEx.Equal(4850f, adapter.ExplosionDetails[0].VehicleDamage, "Bumper-to-bumper hit applies full 4850 damage");
            }

            // 4. Verify SourceVehicleInstanceId self-ignore prevents self-detonation on Bradley's own hull/turret!
            {
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                var bradleyGunner = adapter.AddShooter(
                    GunnerId,
                    weaponId: 24304,
                    vehicleId: 19001,
                    vehicleInstId: bradleyInstId,
                    seatIndex: 1,
                    aimOrigin: new Vec3(0f, 3f, 0f),
                    aimFwd: Vec3.Forward,
                    guidanceKeyDown: false);
                bradleyGunner.VehicleEngine = VehicleEngineKind.Car;

                var selfHullColliderZ = 1.5f;
                var distantEnemyZ = 10.0f;
                var sawSelfHullSkip = false;
                adapter.ProbeMissileStepHandler = (from, to, radius, ignoreVehId, ignorePlayerId) =>
                {
                    // Simulate Bradley's own hull collider sitting right at Z=1.5m along the ray!
                    if (Vec3.TrySegmentSphereEntryDistance(from, to, new Vec3(0f, 3f, selfHullColliderZ), 1.0f, out _))
                    {
                        if (ignoreVehId == bradleyInstId)
                        {
                            sawSelfHullSkip = true;
                        }
                        else
                        {
                            return new MissileHitResult(true, new Vec3(0f, 3f, selfHullColliderZ), bradleyInstId, 0.5f);
                        }
                    }

                    if (Vec3.TrySegmentSphereEntryDistance(from, to, new Vec3(0f, 3f, distantEnemyZ), 0.5f, out var hitD))
                    {
                        return new MissileHitResult(true, from + ((to - from).Normalized * hitD), enemyTankInstId, hitD);
                    }

                    return new MissileHitResult(false, to, 0U);
                };

                AssertEx.Require(coord.OnProjectileFired(bradleyGunner, new Vec3(0f, 3f, 2.0f), Vec3.Forward, out _), "TOW-2 launched past own hull");
                coord.OnFixedTick(0.01f); // Backtracks 0 -> 3.95m (sweeps right through Bradley hull at 1.5m!)
                AssertEx.Require(sawSelfHullSkip, "Bradley own hull collider at Z=1.5m was explicitly skipped via ignoreSourceVehicleId");
                AssertEx.Equal(0, adapter.Explosions.Count, "No self-detonation on Bradley own hull/turret");

                for (var step = 0; step < 10 && coord.ActiveMissiles.Count > 0; step++)
                {
                    coord.OnFixedTick(0.02f);
                }

                AssertEx.Equal(1, adapter.Explosions.Count, "Missile flew cleanly past own hull and detonated on enemy at 10m");
                AssertEx.Require(adapter.ExplosionDetails[0].Pos.Z >= 9.0f, "Explosion occurred at enemy (10m), NOT on Bradley hull (1.5m)");
            }

            // 5. v10 -> v11 config migration updates legacy 14m/16m ATGM arming distances to 2.5m while preserving custom overrides & SAM arming!
            using (var scope = new TempDirectoryScope("guided-v10-to-v11"))
            {
                var host = new RecordingHost(scope.DirectoryPath);
                var store = new GuidedOrdnanceConfigStore(scope.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

                var v10Json =
                    "{\n" +
                    "  \"schemaVersion\": 10,\n" +
                    "  \"classMatrix\": {\n" +
                    "    \"AA_MANPADS\": {\"defaultArmingDistanceMeters\": 16},\n" +
                    "    \"AA_VEHICLE\": {\"defaultArmingDistanceMeters\": 14},\n" +
                    "    \"AT_HANDHELD\": {\"defaultArmingDistanceMeters\": 16},\n" +
                    "    \"AT_GROUND_VEHICLE\": {\"defaultArmingDistanceMeters\": 14},\n" +
                    "    \"AGM_AIR_TO_GROUND\": {\"defaultArmingDistanceMeters\": 14},\n" +
                    "    \"AGM_AIR_ANTI_HELI\": {\"defaultArmingDistanceMeters\": 14}\n" +
                    "  },\n" +
                    "  \"weapons\": [\n" +
                    "    {\"profileId\": \"tow2_digital_atgm\", \"enabled\": true, \"weaponItemId\": 24304, \"weaponClass\": \"AtGroundVehicle\", \"guidanceKind\": \"AtgmSaclos\", \"armingDistanceMeters\": 14, \"vehicleDamage\": 4850},\n" +
                    "    {\"profileId\": \"konkurs_9m113_atgm\", \"enabled\": true, \"weaponItemId\": 49419, \"weaponClass\": \"AtGroundVehicle\", \"guidanceKind\": \"AtgmSaclos\", \"armingDistanceMeters\": 14, \"vehicleDamage\": 4550},\n" +
                    "    {\"profileId\": \"brdm2_konkurs_9m113_atgm\", \"enabled\": true, \"weaponItemId\": 49421, \"vehicleId\": 47713, \"weaponClass\": \"AtGroundVehicle\", \"guidanceKind\": \"AtgmSaclos\", \"armingDistanceMeters\": 14, \"vehicleDamage\": 4550},\n" +
                    "    {\"profileId\": \"bastion_9m117_atgm\", \"enabled\": true, \"weaponItemId\": 49413, \"weaponClass\": \"AtGroundVehicle\", \"guidanceKind\": \"AtgmSaclos\", \"armingDistanceMeters\": 14, \"vehicleDamage\": 4680},\n" +
                    "    {\"profileId\": \"refleks_9m119_atgm\", \"enabled\": true, \"weaponItemId\": 49429, \"weaponClass\": \"AtGroundVehicle\", \"guidanceKind\": \"AtgmSaclos\", \"armingDistanceMeters\": 14, \"vehicleDamage\": 5120},\n" +
                    "    {\"profileId\": \"shturm_v_9m114_atgm\", \"enabled\": true, \"weaponItemId\": 55834, \"weaponClass\": \"AgmAirAntiHeli\", \"guidanceKind\": \"AtgmSaclos\", \"armingDistanceMeters\": 14, \"vehicleDamage\": 5200},\n" +
                    "    {\"profileId\": \"agm114_hellfire_atgm\", \"enabled\": true, \"weaponItemId\": 49705, \"weaponClass\": \"AgmAirToGround\", \"guidanceKind\": \"AtgmSaclos\", \"armingDistanceMeters\": 9.5, \"vehicleDamage\": 5700},\n" +
                    "    {\"profileId\": \"custom_handheld_atgm\", \"enabled\": true, \"weaponItemId\": 62910, \"handheldOnly\": true, \"weaponClass\": \"AtHandheld\", \"guidanceKind\": \"AtgmSaclos\", \"armingDistanceMeters\": 16, \"vehicleDamage\": 4250},\n" +
                    "    {\"profileId\": \"tunguska_9m311_sam\", \"enabled\": true, \"weaponItemId\": 49443, \"vehicleId\": 47727, \"weaponClass\": \"AaVehicle\", \"guidanceKind\": \"SamAircraftOnly\", \"armingDistanceMeters\": 14},\n" +
                    "    {\"profileId\": \"manpads_igla_9k38_sam\", \"enabled\": true, \"weaponItemId\": 49680, \"handheldOnly\": true, \"weaponClass\": \"AaManpads\", \"guidanceKind\": \"SamAircraftOnly\", \"armingDistanceMeters\": 16}\n" +
                    "  ]\n" +
                    "}\n";
                File.WriteAllText(store.ConfigFilePath, v10Json, Encoding.UTF8);

                var mig = store.LoadOrCreate(host);
                AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, mig.SchemaVersion, "v10 -> current bumped schemaVersion");
                AssertEx.Require(File.Exists(store.ConfigFilePath + ".v10.bak"), "v10 -> current wrote .v10.bak rollback backup");

                AssertEx.Equal(2.5f, mig.ClassMatrix.AtHandheld.DefaultArmingDistanceMeters, "v10 -> v11 migrated ClassMatrix.AtHandheld 16 -> 2.5");
                AssertEx.Equal(2.5f, mig.ClassMatrix.AtGroundVehicle.DefaultArmingDistanceMeters, "v10 -> v11 migrated ClassMatrix.AtGroundVehicle 14 -> 2.5");
                AssertEx.Equal(2.5f, mig.ClassMatrix.AgmAirToGround.DefaultArmingDistanceMeters, "v10 -> v11 migrated ClassMatrix.AgmAirToGround 14 -> 2.5");
                AssertEx.Equal(2.5f, mig.ClassMatrix.AgmAirAntiHeli.DefaultArmingDistanceMeters, "v10 -> v11 migrated ClassMatrix.AgmAirAntiHeli 14 -> 2.5");
                AssertEx.Equal(16f, mig.ClassMatrix.AaManpads.DefaultArmingDistanceMeters, "v10 -> v11 kept ClassMatrix.AaManpads = 16");
                AssertEx.Equal(14f, mig.ClassMatrix.AaVehicle.DefaultArmingDistanceMeters, "v10 -> v11 kept ClassMatrix.AaVehicle = 14");

                AssertEx.Equal(2.5f, mig.Weapons.First(w => w.ProfileId == "tow2_digital_atgm").ArmingDistanceMeters, "v10 -> v11 migrated TOW-2 14 -> 2.5");
                AssertEx.Equal(2.5f, mig.Weapons.First(w => w.ProfileId == "konkurs_9m113_atgm").ArmingDistanceMeters, "v10 -> v11 migrated Konkurs 14 -> 2.5");
                AssertEx.Equal(2.5f, mig.Weapons.First(w => w.ProfileId == "brdm2_konkurs_9m113_atgm").ArmingDistanceMeters, "v10 -> v11 migrated BRDM-2 Konkurs 14 -> 2.5");
                AssertEx.Equal(2.5f, mig.Weapons.First(w => w.ProfileId == "bastion_9m117_atgm").ArmingDistanceMeters, "v10 -> v11 migrated Bastion 14 -> 2.5");
                AssertEx.Equal(2.5f, mig.Weapons.First(w => w.ProfileId == "refleks_9m119_atgm").ArmingDistanceMeters, "v10 -> v11 migrated Refleks 14 -> 2.5");
                AssertEx.Equal(2.5f, mig.Weapons.First(w => w.ProfileId == "shturm_v_9m114_atgm").ArmingDistanceMeters, "v10 -> v11 migrated Shturm-V 14 -> 2.5");
                AssertEx.Equal(2.5f, mig.Weapons.First(w => w.ProfileId == "custom_handheld_atgm").ArmingDistanceMeters, "v10 -> v11 migrated legacy handheld ATGM 16 -> 2.5");
                AssertEx.Equal(9.5f, mig.Weapons.First(w => w.ProfileId == "agm114_hellfire_atgm").ArmingDistanceMeters, "v10 -> v11 preserved operator custom override (9.5m) on Hellfire");
                AssertEx.Equal(14f, mig.Weapons.First(w => w.ProfileId == "tunguska_9m311_sam").ArmingDistanceMeters, "v10 -> v11 preserved Tunguska SAM 14m arming");
                AssertEx.Equal(16f, mig.Weapons.First(w => w.ProfileId == "manpads_igla_9k38_sam").ArmingDistanceMeters, "v10 -> v11 preserved Igla MANPADS 16m arming");

                var reloaded = store.LoadOrCreate(host);
                AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, reloaded.SchemaVersion, "current reload remains current");
                AssertEx.Require(!File.Exists(store.ConfigFilePath + $".v{GuidedOrdnanceConfig.CurrentSchemaVersion}.bak"), "current reload does NOT re-run migration");
                AssertEx.Equal(9.5f, reloaded.Weapons.First(w => w.ProfileId == "agm114_hellfire_atgm").ArmingDistanceMeters, "v12 reload preserves custom Hellfire arming");
            }
        }

        private static void TestStaticSourceContractNoHarmonyNoReflection()
        {
            var srcDir = Path.GetFullPath(Path.Combine(
                AppContext.BaseDirectory, "..", "..", "..", "..", "..",
                "src", "GreenZoneModExtensions", "Modules", "GuidedOrdnance"));
            AssertEx.Require(Directory.Exists(srcDir), $"GuidedOrdnance source dir exists: {srcDir}");
            foreach (var file in Directory.GetFiles(srcDir, "*.cs", SearchOption.AllDirectories))
            {
                var txt = File.ReadAllText(file, Encoding.UTF8);
                var name = Path.GetFileName(file);
                AssertEx.Require(!txt.Contains("HarmonyLib", StringComparison.Ordinal), $"{name} must not use HarmonyLib");
                AssertEx.Require(!txt.Contains("System.Reflection", StringComparison.Ordinal), $"{name} must not use System.Reflection");
                AssertEx.Require(!txt.Contains("BindingFlags", StringComparison.Ordinal), $"{name} must not use BindingFlags");
                if (string.Equals(name, "UnturnedGuidedOrdnanceAdapter.cs", StringComparison.Ordinal))
                {
                    foreach (var maskToken in new[]
                    {
                        "RayMasks.GROUND", "RayMasks.GROUND2", "RayMasks.LARGE", "RayMasks.MEDIUM",
                        "RayMasks.SMALL", "RayMasks.RESOURCE", "RayMasks.BARRICADE", "RayMasks.STRUCTURE",
                        "RayMasks.ENVIRONMENT"
                    })
                    {
                        AssertEx.Require(txt.Contains(maskToken, StringComparison.Ordinal),
                            $"UnturnedGuidedOrdnanceAdapter WorldLosMask must include {maskToken}");
                    }
                }
            }
        }

        private static void TestPlaytest7V38_WeaponZoomSplitsLrfRulesAndV11ToV12Migration()
        {
            var cfg = GuidedOrdnanceConfig.CreateDefault();
            AssertEx.Require(GuidedOrdnanceConfig.CurrentSchemaVersion >= 13, "v38+ weapon zoom split schema version >= 13");

            // Digital splits KEEP LRF; open mechanical splits NEVER get LRF even on vehicle seats!
            AssertEx.Require(cfg.SupportsLaserRangefinder(19001, 1, 49713, true, false), "Bradley S1 digital coax M240C (49713) has LRF");
            AssertEx.Require(cfg.SupportsLaserRangefinder(47730, 1, 49713, true, false), "Linebacker S1 digital coax M240C (49713) has LRF");
            AssertEx.Require(!cfg.SupportsLaserRangefinder(19001, 1, 49708, true, false), "Open M240 (49708) excluded from LRF even on Bradley S1");
            AssertEx.Require(!cfg.SupportsLaserRangefinder(47730, 1, 49708, true, false), "Open M240 (49708) excluded from LRF even on Linebacker S1");
            AssertEx.Require(!cfg.SupportsLaserRangefinder(33023, 2, 49712, true, false), "Stryker MGS S2 open M2HB (49712) has ZERO LRF");
            AssertEx.Require(!cfg.SupportsLaserRangefinder(33043, 1, 49712, true, false), "M1117 ASV S1 open M2HB (49712) has ZERO LRF");
            AssertEx.Require(cfg.SupportsLaserRangefinder(19002, 2, 34703, true, false), "Abrams S2 CROWS M2HB (34703) keeps LRF");
            AssertEx.Require(cfg.SupportsLaserRangefinder(5621, 1, 34703, true, false), "Stryker ICV S1 CROWS M2HB (34703) keeps LRF");
            AssertEx.Require(cfg.LaserRangefinder.ExcludedWeaponIds.Contains(49708), "49708 excluded in ExcludedWeaponIds");
            AssertEx.Require(cfg.LaserRangefinder.ExcludedWeaponIds.Contains(49712), "49712 excluded in ExcludedWeaponIds");

            // v11 -> v12 migration replaces 49708 -> 49713 on Bradley/Linebacker S1 and excludes 49708/49712, writing .v11.bak.
            using var scope = new TempDirectoryScope("guided-v11-to-v12");
            var host = new RecordingHost(scope.DirectoryPath);
            var store = new GuidedOrdnanceConfigStore(scope.DirectoryPath);
            Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

            var v11Json = @"{
  ""schemaVersion"": 11,
  ""laserRangefinder"": {
    ""enabled"": true,
    ""requireExplicitSeatRule"": true,
    ""enabledVehicleSeats"": [
      { ""vehicleId"": 19001, ""seatIndex"": 1, ""allowedWeaponIds"": [13940, 49708, 24304] },
      { ""vehicleId"": 47730, ""seatIndex"": 1, ""allowedWeaponIds"": [13940, 49708, 31014] },
      { ""vehicleId"": 19002, ""seatIndex"": 2, ""allowedWeaponIds"": [34703] },
      { ""vehicleId"": 61999, ""seatIndex"": 1, ""allowedWeaponIds"": [61234] }
    ],
    ""enabledTurretWeaponIds"": [19993, 13940, 49708],
    ""excludedWeaponIds"": [49703, 24301, 31019, 49432, 49730]
  },
  ""weapons"": []
}";
            File.WriteAllText(store.ConfigFilePath, v11Json, Encoding.UTF8);

            var mig = store.LoadOrCreate(host);
            AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, mig.SchemaVersion, "v11 -> current bumped schemaVersion");
            AssertEx.Require(File.Exists(store.ConfigFilePath + ".v11.bak"), "v11 -> v12 created .v11.bak rollback backup");
            AssertEx.Require(mig.SupportsLaserRangefinder(19001, 1, 49713, true, false), "v11 -> v12 migrated Bradley S1 coax LRF to 49713");
            AssertEx.Require(!mig.SupportsLaserRangefinder(19001, 1, 49708, true, false), "v11 -> v12 removed 49708 from Bradley S1 LRF");
            AssertEx.Require(mig.SupportsLaserRangefinder(47730, 1, 49713, true, false), "v11 -> v12 migrated Linebacker S1 coax LRF to 49713");
            AssertEx.Require(mig.SupportsLaserRangefinder(19002, 2, 34703, true, false), "v11 -> v12 preserved Abrams S2 CROWS 34703 LRF");
            AssertEx.Require(mig.SupportsLaserRangefinder(61999, 1, 61234, true, false), "v11 -> v12 preserved custom admin LRF seat rule");
            AssertEx.Require(mig.LaserRangefinder.EnabledTurretWeaponIds.Contains(49713) && !mig.LaserRangefinder.EnabledTurretWeaponIds.Contains(49708),
                "v11 -> v12 migrated EnabledTurretWeaponIds 49708 -> 49713");
            AssertEx.Require(mig.LaserRangefinder.ExcludedWeaponIds.Contains(49708) && mig.LaserRangefinder.ExcludedWeaponIds.Contains(49712),
                "v11 -> v12 appended 49708 & 49712 to ExcludedWeaponIds");
        }

        private static void TestPlaytest7V38_SamRebalanceAndV12ToV13Migration()
        {
            var cfg = GuidedOrdnanceConfig.CreateDefault();
            AssertEx.Require(GuidedOrdnanceConfig.CurrentSchemaVersion >= 13, "v38+ SAM rebalance schema version >= 13");
            AssertEx.Equal(850f, cfg.Weapons.First(w => w.ProfileId == "manpads_igla_9k38_sam").VehicleDamage, "Igla MANPADS 850");
            AssertEx.Equal(900f, cfg.Weapons.First(w => w.ProfileId == "manpads_stinger_fim92_sam").VehicleDamage, "Stinger MANPADS 900");
            AssertEx.Equal(950f, cfg.Weapons.First(w => w.ProfileId == "uaz452_igla_sam").VehicleDamage, "UAZ Igla 950");
            AssertEx.Equal(1000f, cfg.Weapons.First(w => w.ProfileId == "avenger_stinger_sam").VehicleDamage, "Avenger Stinger 1000");
            AssertEx.Equal(1080f, cfg.Weapons.First(w => w.ProfileId == "tunguska_9m311_sam").VehicleDamage, "Tunguska 9M311 1080");
            AssertEx.Equal(1120f, cfg.Weapons.First(w => w.ProfileId == "viper_aim9_sidewinder_sam").VehicleDamage, "Viper AIM-9M 1120");
            AssertEx.Equal(120f, cfg.Weapons.First(w => w.ProfileId == "tunguska_9m311_sam").BarricadeDamage, "Tunguska BD 120");
            AssertEx.Equal(80f, cfg.Weapons.First(w => w.ProfileId == "viper_aim9_sidewinder_sam").BarricadeDamage, "AIM-9M BD 80");

            using var scope = new TempDirectoryScope("guided-v12-to-v13");
            var host = new RecordingHost(scope.DirectoryPath);
            var store = new GuidedOrdnanceConfigStore(scope.DirectoryPath);
            Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

            var v12Json = @"{
  ""schemaVersion"": 12,
  ""classMatrix"": {
    ""aaManpads"": { ""defaultVehicleDamage"": 1450 },
    ""aaVehicle"": { ""defaultVehicleDamage"": 1750, ""defaultBarricadeDamage"": 240 }
  },
  ""weapons"": [
    { ""profileId"": ""manpads_igla_9k38_sam"", ""weaponItemId"": 49680, ""handheldOnly"": true, ""weaponClass"": ""AaManpads"", ""guidanceKind"": ""SamAircraftOnly"", ""vehicleDamage"": 1350, ""barricadeDamage"": 0 },
    { ""profileId"": ""tunguska_9m311_sam"", ""weaponItemId"": 49443, ""vehicleId"": 47727, ""weaponClass"": ""AaVehicle"", ""guidanceKind"": ""SamAircraftOnly"", ""vehicleDamage"": 1850, ""barricadeDamage"": 360 },
    { ""profileId"": ""viper_aim9_sidewinder_sam"", ""weaponItemId"": 49706, ""vehicleId"": 12006, ""weaponClass"": ""AaVehicle"", ""guidanceKind"": ""SamAircraftOnly"", ""vehicleDamage"": 2222, ""barricadeDamage"": 55 }
  ]
}";
            File.WriteAllText(store.ConfigFilePath, v12Json, Encoding.UTF8);

            var mig = store.LoadOrCreate(host);
            AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, mig.SchemaVersion, "v12 -> current bumped schemaVersion");
            AssertEx.Require(File.Exists(store.ConfigFilePath + ".v12.bak"), "v12 -> current wrote .v12.bak");
            AssertEx.Equal(850f, mig.Weapons.First(w => w.ProfileId == "manpads_igla_9k38_sam").VehicleDamage, "v12 -> v13 migrated Igla 1350 -> 850");
            AssertEx.Equal(1080f, mig.Weapons.First(w => w.ProfileId == "tunguska_9m311_sam").VehicleDamage, "v12 -> v13 migrated Tunguska 1850 -> 1080");
            AssertEx.Equal(120f, mig.Weapons.First(w => w.ProfileId == "tunguska_9m311_sam").BarricadeDamage, "v12 -> v13 migrated Tunguska BD 360 -> 120");
            AssertEx.Equal(2222f, mig.Weapons.First(w => w.ProfileId == "viper_aim9_sidewinder_sam").VehicleDamage, "v12 -> v13 preserved custom operator AIM-9M VD 2222");
            AssertEx.Equal(55f, mig.Weapons.First(w => w.ProfileId == "viper_aim9_sidewinder_sam").BarricadeDamage, "v12 -> v13 preserved custom operator AIM-9M BD 55");
            AssertEx.Equal(900f, mig.ClassMatrix.AaManpads.DefaultVehicleDamage, "v12 -> v13 migrated ClassMatrix.AaManpads 1450 -> 900");
            AssertEx.Equal(1050f, mig.ClassMatrix.AaVehicle.DefaultVehicleDamage, "v12 -> v13 migrated ClassMatrix.AaVehicle 1750 -> 1050");
            AssertEx.Equal(80f, mig.ClassMatrix.AaVehicle.DefaultBarricadeDamage, "v12 -> v13 migrated ClassMatrix.AaVehicle BD 240 -> 80");
        }

        private static void TestPlaytest8V39_Lav25LwrCoaxLrfAndStrykerMgsCrowsLrfV13ToV14Migration()
        {
            var cfg = GuidedOrdnanceConfig.CreateDefault();
            AssertEx.Require(GuidedOrdnanceConfig.CurrentSchemaVersion >= 14, "v39+ GuidedOrdnance schema version >= 14");

            // 1. Default v14+: LAV-25 (5802) LWR + LRF [13940, 49713], Stryker MGS (33023) S2 CROWS LRF [34703], M1117 (33043) optical M2HB (49712) ZERO LRF.
            AssertEx.Require(cfg.GroundWarnings.CountermeasureVehicleIds.Contains(5802), "LAV-25 (5802) present in GroundWarnings.CountermeasureVehicleIds");
            AssertEx.Require(cfg.SupportsLaserRangefinder(5802, 1, 13940, true, false), "LAV-25 S1 M242 (13940) has LRF");
            AssertEx.Require(cfg.SupportsLaserRangefinder(5802, 1, 49713, true, false), "LAV-25 S1 coax M240C (49713) has LRF");
            AssertEx.Require(!cfg.SupportsLaserRangefinder(5802, 1, 31019, true, false), "LAV-25 S1 M257 smoke (31019) has ZERO LRF");
            AssertEx.Require(!cfg.SupportsLaserRangefinder(5802, 2, 49708, true, false), "LAV-25 S2 open pintle M240G (49708) has ZERO LRF");
            AssertEx.Require(cfg.SupportsLaserRangefinder(33023, 1, 31009, true, false), "Stryker MGS S1 105mm (31009) has LRF");
            AssertEx.Require(cfg.SupportsLaserRangefinder(33023, 2, 34703, true, false), "Stryker MGS S2 digital CROWS II M2HB (34703) has LRF");
            AssertEx.Require(!cfg.SupportsLaserRangefinder(33023, 2, 31019, true, false), "Stryker MGS S2 M257 smoke (31019) has ZERO LRF");
            AssertEx.Require(!cfg.SupportsLaserRangefinder(33023, 2, 49712, true, false), "Stryker MGS S2 excluded 49712 has ZERO LRF");
            AssertEx.Require(!cfg.SupportsLaserRangefinder(33043, 1, 49704, true, false), "M1117 ASV S1 optical Mk19 (49704) has ZERO LRF");
            AssertEx.Require(!cfg.SupportsLaserRangefinder(33043, 1, 49712, true, false), "M1117 ASV S1 optical coax M2HB (49712) has ZERO LRF");

            // 2. v13 -> v14 in-place migration: writes .v13.bak, adds 5802 LWR, appends 49713 to (5802, S1), adds (33023, S2 -> 34703), preserves custom rules!
            using (var scope = new TempDirectoryScope("guided-v13-to-v14"))
            {
                var host = new RecordingHost(scope.DirectoryPath);
                var store = new GuidedOrdnanceConfigStore(scope.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

                var v13Json = @"{
  ""schemaVersion"": 13,
  ""groundWarnings"": {
    ""enabled"": true,
    ""countermeasureVehicleIds"": [403, 5621, 19001, 19002, 33023]
  },
  ""laserRangefinder"": {
    ""enabled"": true,
    ""requireExplicitSeatRule"": true,
    ""enabledVehicleSeats"": [
      { ""vehicleId"": 5802, ""seatIndex"": 1, ""allowedWeaponIds"": [13940] },
      { ""vehicleId"": 33023, ""seatIndex"": 1, ""allowedWeaponIds"": [31009] },
      { ""vehicleId"": 61998, ""seatIndex"": 1, ""allowedWeaponIds"": [61235] }
    ],
    ""excludedVehicleIds"": [11990, 33043],
    ""excludedWeaponIds"": [49703, 24301, 31019, 49432, 49730, 49708, 49712]
  },
  ""weapons"": []
}";
                File.WriteAllText(store.ConfigFilePath, v13Json, Encoding.UTF8);

                var mig = store.LoadOrCreate(host);
                AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, mig.SchemaVersion, "v13 -> current bumped schemaVersion");
                AssertEx.Require(File.Exists(store.ConfigFilePath + ".v13.bak"), "v13 -> current wrote .v13.bak rollback backup");
                AssertEx.Require(mig.GroundWarnings.CountermeasureVehicleIds.Contains(5802), "v13 -> v14 added 5802 to GroundWarnings.CountermeasureVehicleIds");
                AssertEx.Require(mig.SupportsLaserRangefinder(5802, 1, 13940, true, false), "v13 -> v14 preserved LAV-25 S1 M242 LRF");
                AssertEx.Require(mig.SupportsLaserRangefinder(5802, 1, 49713, true, false), "v13 -> v14 added coax M240C (49713) to LAV-25 S1 LRF");
                AssertEx.Require(!mig.SupportsLaserRangefinder(5802, 1, 31019, true, false), "v13 -> v14 kept M257 smoke excluded from LAV-25 S1 LRF");
                AssertEx.Require(mig.SupportsLaserRangefinder(33023, 2, 34703, true, false), "v13 -> v14 added Stryker MGS S2 CROWS II (34703) LRF");
                AssertEx.Require(mig.SupportsLaserRangefinder(61998, 1, 61235, true, false), "v13 -> v14 preserved custom admin LRF rule");
                AssertEx.Require(!mig.SupportsLaserRangefinder(33043, 1, 49712, true, false), "v13 -> v14 kept M1117 optical coax M2HB excluded from LRF");

                var reloaded = store.LoadOrCreate(host);
                AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, reloaded.SchemaVersion, "current reload stays current");
                AssertEx.Require(!File.Exists(store.ConfigFilePath + $".v{GuidedOrdnanceConfig.CurrentSchemaVersion}.bak"), "current reload does NOT re-run migration");
            }

            // 3. Backup failure MUST abort v13 -> current migration cleanly!
            using (var bakFail = new TempDirectoryScope("guided-v13-to-v14-bakfail"))
            {
                var host = new RecordingHost(bakFail.DirectoryPath);
                var store = new GuidedOrdnanceConfigStore(bakFail.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);
                const string origV13 = "{\"schemaVersion\":13,\"weapons\":[]}";
                File.WriteAllText(store.ConfigFilePath, origV13, Encoding.UTF8);
                Directory.CreateDirectory(store.ConfigFilePath + ".v13.bak");

                var loaded = store.LoadOrCreate(host);
                AssertEx.Equal(13, loaded.SchemaVersion, "Backup failure aborts GuidedOrdnance v13 -> current migration");
                AssertEx.Equal(origV13, File.ReadAllText(store.ConfigFilePath, Encoding.UTF8), "Original v13 file untouched on backup failure");
            }
        }

        private static void TestPlaytest9V40_ReliableImmediateAircraftRwrSpo15AudioAndChatOnStingerLock()
        {
            // 1. Verify ALL 14 warning & lock audio cues are marked reliable = true in UnturnedGuidedOrdnanceAdapter,
            //    and relevantDistance = 1024f is explicitly set in TriggerPlayerAudioCue!
            var reliableCues = new[]
            {
                OrdnanceAudioCue.UsaSamLock,
                OrdnanceAudioCue.RuSamLock,
                OrdnanceAudioCue.AtgmGuidanceEngaged,
                OrdnanceAudioCue.RwrAcquisitionPulse,
                OrdnanceAudioCue.RwrLockWarning,
                OrdnanceAudioCue.RuSpo15LockWarning,
                OrdnanceAudioCue.RwrMissileLaunch,
                OrdnanceAudioCue.RuSpo15MissileLaunch,
                OrdnanceAudioCue.GroundLwrBeamWarning,
                OrdnanceAudioCue.RuGroundLwrBeamWarning,
                OrdnanceAudioCue.GroundLwrIncomingAtgm,
                OrdnanceAudioCue.RuGroundLwrIncomingAtgm,
                OrdnanceAudioCue.HeliMasterCautionLowHealth,
                OrdnanceAudioCue.HeliLowFlaresAlert
            };
            foreach (var cue in reliableCues)
            {
                AssertEx.Require(
                    GuidedOrdnanceConfig.IsReliableAudioCue(cue),
                    $"v40: TriggerPlayerAudioCue MUST send {cue} with reliable=true");
            }

            var adapterPath = Path.GetFullPath(Path.Combine(
                AppContext.BaseDirectory, "..", "..", "..", "..", "..",
                "src", "GreenZoneModExtensions", "Modules", "GuidedOrdnance", "UnturnedGuidedOrdnanceAdapter.cs"));
            var adapterSource = File.ReadAllText(adapterPath, Encoding.UTF8);
            AssertEx.Require(adapterSource.Contains("relevantDistance = 1024f", StringComparison.Ordinal),
                "v40: TriggerPlayerAudioCue MUST set relevantDistance = 1024f");
            AssertEx.Require(adapterSource.Contains("reliable = GuidedOrdnanceConfig.IsReliableAudioCue(cue)", StringComparison.Ordinal),
                "v40: TriggerPlayerAudioCue MUST wire reliable = GuidedOrdnanceConfig.IsReliableAudioCue(cue)");

            // 2. Verify expanded RussianHelicopterIds default includes all RU airframes.
            var cfg = GuidedOrdnanceConfig.CreateDefault();
            foreach (var ruAirId in new ushort[] { 135, 12003, 12004, 47744, 47745, 47746, 12315, 47742, 47743 })
            {
                AssertEx.Require(cfg.HelicopterWarnings.RussianHelicopterIds.Contains(ruAirId),
                    $"v40: RussianHelicopterIds must contain {ruAirId}");
            }

            // 3. Handheld FIM-92 Stinger (49681) locking onto Mi-24P (12003) with pilot + gunner crew:
            //    Immediate СПО-15 audio (53087) + chat alert at threshold (t=1.2s = 20% of 6s), immediate LOCK alert at t=6.0s, launch alert (53088) on fire!
            {
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                var mi24p = adapter.AddHelicopter(9100, 12003, "Mi-24P", new Vec3(0f, 120f, 380f), TargetPilotId, TargetGunnerId);
                var stinger = adapter.AddShooter(GunnerId, weaponId: 49681, vehicleId: 0, vehicleInstId: 0, seatIndex: 0,
                    aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: (mi24p.Position - new Vec3(0f, 2f, 0f)).Normalized, guidanceKeyDown: false);
                stinger.EquippedWeaponIsTurret = false;
                stinger.IsAimingDownSights = true;

                // At t=1.1s (below 0.20 * 6s = 1.2s): no RWR yet.
                for (var i = 0; i < 11; i++) coord.OnFixedTick(0.1f);
                AssertEx.Equal(0, adapter.AudioCues.Count(a => a.PlayerId == TargetPilotId), "No RWR audio before 0.20 threshold");
                AssertEx.Equal(0, adapter.Notifications.Count(n => n.PlayerId == TargetPilotId), "No RWR chat before 0.20 threshold");

                // Tick 12 -> t=1.2s (crosses 0.20 threshold!): IMMEDIATE audio (53087) + chat for BOTH pilot & gunner (zero extra 1.15s delay!).
                coord.OnFixedTick(0.1f);
                AssertEx.Require(
                    adapter.AudioCues.Any(a => a.PlayerId == TargetPilotId && a.EffectId == 53087 && a.Cue == OrdnanceAudioCue.RwrAcquisitionPulse),
                    "Mi-24P pilot receives IMMEDIATE СПО-15 (53087) audio at t=1.2s");
                AssertEx.Require(
                    adapter.AudioCues.Any(a => a.PlayerId == TargetGunnerId && a.EffectId == 53087 && a.Cue == OrdnanceAudioCue.RwrAcquisitionPulse),
                    "Mi-24P gunner receives IMMEDIATE СПО-15 (53087) audio at t=1.2s");
                AssertEx.Require(
                    adapter.Notifications.Any(n => n.PlayerId == TargetPilotId && n.Message == "[СПО-15] ВНИМАНИЕ: ОБЛУЧЕНИЕ / ЗАХВАТ ПВО! Готовьте ЛТЦ (SPACE)!"),
                    "Mi-24P pilot receives IMMEDIATE СПО-15 acquiring chat alert at t=1.2s");
                AssertEx.Require(
                    adapter.Notifications.Any(n => n.PlayerId == TargetGunnerId && n.Message == "[СПО-15] ВНИМАНИЕ: ОБЛУЧЕНИЕ / ЗАХВАТ ПВО! Готовьте ЛТЦ (SPACE)!"),
                    "Mi-24P gunner receives IMMEDIATE СПО-15 acquiring chat alert at t=1.2s");

                // Advance to t=6.1s (61 * 0.1f avoids IEEE-754 5.9999995f rounding) -> lock completes! Immediate LOCK audio + LOCK chat alert!
                adapter.AudioCues.Clear();
                adapter.Notifications.Clear();
                for (var i = 0; i < 49; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(coord.IsPlayerLocked(GunnerId), "Handheld Stinger completes 6s lock on Mi-24P");
                AssertEx.Require(
                    adapter.AudioCues.Any(a => a.PlayerId == TargetPilotId && a.EffectId == 53087 && a.Cue == OrdnanceAudioCue.RuSpo15LockWarning),
                    "Mi-24P pilot receives immediate СПО-15 LOCK audio (53087)");
                AssertEx.Require(
                    adapter.Notifications.Any(n => n.PlayerId == TargetPilotId && n.Message == "[СПО-15] ТРЕВОГА: ЗАХВАТ ЦЕЛИ! Отстрелите ЛТЦ (SPACE)!"),
                    "Mi-24P pilot receives immediate СПО-15 LOCK chat alert");
                AssertEx.Require(
                    adapter.Notifications.Any(n => n.PlayerId == TargetGunnerId && n.Message == "[СПО-15] ТРЕВОГА: ЗАХВАТ ЦЕЛИ! Отстрелите ЛТЦ (SPACE)!"),
                    "Mi-24P gunner receives immediate СПО-15 LOCK chat alert");

                // Launch missile -> immediate СПО-15 launch alert (53088)!
                adapter.AudioCues.Clear();
                AssertEx.Require(coord.OnProjectileFired(stinger, stinger.AimOrigin, stinger.AimForward, out _), "Stinger fired at Mi-24P");
                AssertEx.Require(
                    adapter.AudioCues.Any(a => a.PlayerId == TargetPilotId && a.EffectId == 53088 && a.Cue == OrdnanceAudioCue.RuSpo15MissileLaunch),
                    "Mi-24P pilot receives СПО-15 launch alert (53088) on Stinger fire");
                AssertEx.Require(
                    adapter.AudioCues.Any(a => a.PlayerId == TargetGunnerId && a.EffectId == 53088 && a.Cue == OrdnanceAudioCue.RuSpo15MissileLaunch),
                    "Mi-24P gunner receives СПО-15 launch alert (53088) on Stinger fire");
            }

            // 4. NATO aircraft (AH-64D Apache 47740) receives NATO RWR tones (53084) + NATO chat; synthetic bot crew receives ZERO alerts!
            {
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                const ulong botPilotId = 1001UL; // Non-individual SteamID -> synthetic bot!
                var apache = adapter.AddHelicopter(9101, 47740, "AH-64D Apache", new Vec3(0f, 120f, 380f), TargetPilotId, botPilotId);
                var tunguska = adapter.AddShooter(GunnerId, weaponId: 49443, vehicleId: 47727, vehicleInstId: 9102, seatIndex: 1,
                    aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: (apache.Position - new Vec3(0f, 3f, 0f)).Normalized, guidanceKeyDown: false);
                tunguska.IsAimingDownSights = true;

                // At t=0.4s (0.20 * 2s vehicle FCS): immediate NATO RWR alert!
                for (var i = 0; i < 4; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(
                    adapter.AudioCues.Any(a => a.PlayerId == TargetPilotId && a.EffectId == 53084 && a.Cue == OrdnanceAudioCue.RwrAcquisitionPulse),
                    "Apache pilot receives immediate NATO RWR (53084) at t=0.4s");
                AssertEx.Require(
                    adapter.Notifications.Any(n => n.PlayerId == TargetPilotId && n.Message == "[RWR] CAUTION: SAM TRACKING! Prepare Flares (SPACE)!"),
                    "Apache pilot receives immediate NATO RWR acquiring chat alert");
                AssertEx.Equal(0, adapter.AudioCues.Count(a => a.PlayerId == botPilotId), "Synthetic bot crew receives ZERO RWR audio");
                AssertEx.Equal(0, adapter.Notifications.Count(n => n.PlayerId == botPilotId), "Synthetic bot crew receives ZERO RWR chat");

                // At t=2.1s: immediate NATO LOCK chat!
                for (var i = 0; i < 17; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(
                    adapter.Notifications.Any(n => n.PlayerId == TargetPilotId && n.Message == "[RWR] WARNING: MISSILE LOCK! Deploy Flares (SPACE)!"),
                    "Apache pilot receives immediate NATO RWR LOCK chat alert");
            }

            // 5. Name-prefix detection for ka50/ka52/ka60/su25/su34/su39 (even with unlisted custom IDs).
            foreach (var ruName in new[] { "ka50_shark", "ka52_alligator", "ka60_kasatka", "su25_frogfoot", "su34_fullback", "su39_frogfoot" })
            {
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                var ac = new TrackedVehicleSnapshot
                {
                    InstanceId = 9150, AssetId = 61555, DisplayName = ruName,
                    Engine = ruName.StartsWith("su", StringComparison.Ordinal) ? VehicleEngineKind.Plane : VehicleEngineKind.Helicopter,
                    Position = new Vec3(0f, 120f, 380f), PilotSteamId = TargetPilotId, CrewSteamIds = new[] { TargetPilotId }
                };
                adapter.Vehicles.Add(ac);
                var avenger = adapter.AddShooter(GunnerId, weaponId: 31014, vehicleId: 47736, vehicleInstId: 9151, seatIndex: 2,
                    aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: (ac.Position - new Vec3(0f, 3f, 0f)).Normalized, guidanceKeyDown: false);
                avenger.IsAimingDownSights = true;
                for (var i = 0; i < 4; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(
                    adapter.AudioCues.Any(a => a.PlayerId == TargetPilotId && a.EffectId == 53087),
                    $"Prefix '{ruName}' auto-classified as RU СПО-15 (53087)");
            }
        }

        private static void TestPlaytest9V40_FastClimbingMi24PFlaresBreakStingerLockStopAudioAndSuppressRelockFor45Seconds()
        {
            var adapter = new FakeGuidedWorldAdapter();
            var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);

            var mi24p = adapter.AddHelicopter(9200, 12003, "Mi-24P", new Vec3(0f, 60f, 320f), TargetPilotId);
            mi24p.Velocity = new Vec3(0f, 25f, 0f);
            var pilot = adapter.AddShooter(TargetPilotId, weaponId: 0, vehicleId: 12003, vehicleInstId: 9200, seatIndex: 0,
                aimOrigin: mi24p.Position, aimFwd: Vec3.Forward, guidanceKeyDown: false);
            pilot.VehicleEngine = VehicleEngineKind.Helicopter;
            pilot.VehiclePosition = mi24p.Position;
            pilot.VehicleForward = Vec3.Forward;
            pilot.VehicleVelocity = mi24p.Velocity;

            var stinger = adapter.AddShooter(GunnerId, weaponId: 49681, vehicleId: 0, vehicleInstId: 0, seatIndex: 0,
                aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: (mi24p.Position - new Vec3(0f, 2f, 0f)).Normalized, guidanceKeyDown: false);
            stinger.EquippedWeaponIsTurret = false;
            stinger.IsAimingDownSights = true;

            // 1. Stinger acquires full 6.0s lock on Mi-24P (steady lock tone 53081 playing).
            for (var i = 0; i < 61; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(coord.IsPlayerLocked(GunnerId), "Stinger locked onto Mi-24P");
            AssertEx.Require(adapter.AudioCues.Any(a => a.PlayerId == GunnerId && a.EffectId == 53081 && a.Cue == OrdnanceAudioCue.UsaSamLock),
                "Stinger lock tone (53081) active before flares");

            // 2. Pilot fires flares while climbing at +25 m/s vertical!
            adapter.StoppedAudioCues.Clear();
            adapter.Notifications.Clear();
            pilot.FlareKeyDown = true;
            coord.OnFixedTick(0.1f);
            pilot.FlareKeyDown = false;

            AssertEx.Require(!coord.IsPlayerLocked(GunnerId), "Flares IMMEDIATELY break active Stinger lock");
            AssertEx.Equal(0f, coord.GetPlayerLockElapsedSeconds(GunnerId), "Flares immediately zero Stinger lock progress");
            AssertEx.Require(adapter.StoppedAudioCues.Any(s => s.PlayerId == GunnerId && s.EffectId == 53081),
                "Flares immediately call StopPlayerAudioCue(53081) on Stinger gunner");
            AssertEx.Require(adapter.Notifications.Any(n => n.PlayerId == GunnerId && n.Message.Contains("тепловыми ловушками")),
                "Stinger gunner receives clear lock-broken-by-flares feedback");

            // 3. Mi-24P climbs continuously at +25 m/s for 4.3s (flares drop > 100m below the climbing Mi-24P!).
            //    Stinger tracks Mi-24P continuously -> MUST NOT re-acquire lock during the entire 4.5s suppression window!
            for (var step = 0; step < 43; step++)
            {
                mi24p.Position = mi24p.Position + new Vec3(0f, 2.5f, 0f);
                pilot.VehiclePosition = mi24p.Position;
                pilot.AimOrigin = mi24p.Position;
                stinger.AimForward = (mi24p.Position - stinger.AimOrigin).Normalized;
                coord.OnFixedTick(0.1f);
                AssertEx.Equal(0f, coord.GetPlayerLockElapsedSeconds(GunnerId),
                    $"Stinger CANNOT re-acquire lock during 4.5s flare suppression window (step={step + 1})");
            }

            // Verify flares are genuinely > 60m away from the climbing helicopter (proving suppression window, not just distance, blocked re-lock!)
            AssertEx.Require(
                coord.ActiveFlares.All(f => Vec3.Distance(f.Position, mi24p.Position) > 60f),
                "All flares have separated > 60m below the fast-climbing Mi-24P");

            // 4. Advance past the 4.5s suppression window -> Stinger can now cleanly begin acquiring again!
            for (var step = 0; step < 5; step++)
            {
                stinger.AimForward = (mi24p.Position - stinger.AimOrigin).Normalized;
                coord.OnFixedTick(0.1f);
            }
            AssertEx.Require(coord.GetPlayerLockElapsedSeconds(GunnerId) > 0f,
                "Stinger cleanly resumes lock acquisition once 4.5s flare suppression expires");

            // 5. Also verify digital-HUD SAM (Avenger 47736) receives DECOYED (FLARES) HUD feedback when flares break its lock!
            {
                var ad2 = new FakeGuidedWorldAdapter();
                var c2 = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), ad2);
                var h2 = ad2.AddHelicopter(9210, 12003, "Mi-24P", new Vec3(0f, 100f, 300f), TargetPilotId);
                var p2 = ad2.AddShooter(TargetPilotId, weaponId: 0, vehicleId: 12003, vehicleInstId: 9210, seatIndex: 0,
                    aimOrigin: h2.Position, aimFwd: Vec3.Forward, guidanceKeyDown: false);
                p2.VehicleEngine = VehicleEngineKind.Helicopter;
                p2.VehiclePosition = h2.Position;
                var avenger = ad2.AddShooter(GunnerId, weaponId: 31014, vehicleId: 47736, vehicleInstId: 9211, seatIndex: 2,
                    aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: (h2.Position - new Vec3(0f, 3f, 0f)).Normalized, guidanceKeyDown: false);
                avenger.IsAimingDownSights = true;

                for (var i = 0; i < 22; i++) c2.OnFixedTick(0.1f);
                AssertEx.Require(c2.IsPlayerLocked(GunnerId), "Avenger locked onto Mi-24P");
                ad2.HudUpdates.Clear();
                p2.FlareKeyDown = true;
                c2.OnFixedTick(0.1f);
                p2.FlareKeyDown = false;
                AssertEx.Require(!c2.IsPlayerLocked(GunnerId), "Flares break Avenger lock");
                AssertEx.Require(ad2.HudUpdates.Any(h => h.PlayerId == GunnerId && h.State.StatusText == "DECOYED (FLARES)"),
                    "Digital SAM HUD displays DECOYED (FLARES) when flares break lock");
            }
        }

        private static void TestPlaytest9V40_ModernGroundLwrMatrixImmediateAlertsAndColdWarExclusion()
        {
            var cfg = GuidedOrdnanceConfig.CreateDefault();
            AssertEx.Require(!cfg.GroundWarnings.AutoDetectSmokeTurrets, "AutoDetectSmokeTurrets defaults to false");
            AssertEx.Equal(12, cfg.GroundWarnings.CountermeasureVehicleIds.Count, "Exact 12 IRL modern ground LWR vehicles in default config");

            // 1. Modern LWR matrix: 4 RU + 8 NATO = 12 vehicles -> IMMEDIATE audio + chat on first ATGM lock/lasing tick AND incoming ATGM!
            var modernMatrix = new (ushort Id, string Name, bool IsRu, bool HasSmoke)[]
            {
                (18995, "T-90", true, true),
                (18994, "BMP-3", true, true),
                (403,   "BTR-90", true, true),
                (47727, "2K22 Tunguska", true, false),
                (19002, "M1A2 SEP Abrams", false, true),
                (19001, "M2A3 Bradley", false, true),
                (47730, "M6 Linebacker", false, true),
                (5621,  "M1126 Stryker ICV", false, true),
                (33023, "M1128 Stryker MGS", false, true),
                (5802,  "LAV-25", false, true),
                (47729, "LAV-AD", false, true),
                (47736, "HMMWV M1097 Avenger", false, false)
            };

            foreach (var entry in modernMatrix)
            {
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                var veh = new TrackedVehicleSnapshot
                {
                    InstanceId = 9300U + entry.Id,
                    AssetId = entry.Id,
                    DisplayName = entry.Name,
                    Engine = VehicleEngineKind.Car,
                    HasSmokeCountermeasures = entry.HasSmoke,
                    Position = new Vec3(0f, 2f, 320f),
                    PilotSteamId = TargetPilotId,
                    CrewSteamIds = new[] { TargetPilotId, TargetGunnerId }
                };
                adapter.Vehicles.Add(veh);

                var tow = adapter.AddShooter(GunnerId, weaponId: 24304, vehicleId: 19001, vehicleInstId: 93999, seatIndex: 1,
                    aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: false);
                tow.IsAimingDownSights = true;

                // Single 0.1s tick -> MUST emit LWR audio + chat IMMEDIATELY (not after 1.15s delay!).
                coord.OnFixedTick(0.1f);
                var expectedBeamFx = entry.IsRu ? (ushort)53087 : (ushort)53084;
                var expectedBeamCue = entry.IsRu ? OrdnanceAudioCue.RuGroundLwrBeamWarning : OrdnanceAudioCue.GroundLwrBeamWarning;
                var expectedBeamMsg = entry.IsRu
                    ? (entry.HasSmoke
                        ? "[ШТОРА/СПЗ] ВНИМАНИЕ: ЛАЗЕРНОЕ ОБЛУЧЕНИЕ / ЗАХВАТ ПТУР! Поставьте дымы!"
                        : "[ШТОРА/СПЗ] ВНИМАНИЕ: ЛАЗЕРНОЕ ОБЛУЧЕНИЕ / ЗАХВАТ ПТУР!")
                    : (entry.HasSmoke
                        ? "[LWR] WARNING: LASER / ATGM LOCK DETECTED! Deploy Smoke!"
                        : "[LWR] WARNING: LASER / ATGM LOCK DETECTED!");

                AssertEx.Require(
                    adapter.AudioCues.Any(a => a.PlayerId == TargetPilotId && a.EffectId == expectedBeamFx && a.Cue == expectedBeamCue),
                    $"{entry.Name} ({entry.Id}) driver receives IMMEDIATE LWR beam audio ({expectedBeamFx}) on tick 1");
                AssertEx.Require(
                    adapter.AudioCues.Any(a => a.PlayerId == TargetGunnerId && a.EffectId == expectedBeamFx && a.Cue == expectedBeamCue),
                    $"{entry.Name} ({entry.Id}) gunner receives IMMEDIATE LWR beam audio ({expectedBeamFx}) on tick 1");
                AssertEx.Require(
                    adapter.Notifications.Any(n => n.PlayerId == TargetPilotId && n.Message == expectedBeamMsg),
                    $"{entry.Name} ({entry.Id}) driver receives exact immediate LWR beam chat alert");
                AssertEx.Require(
                    adapter.Notifications.Any(n => n.PlayerId == TargetGunnerId && n.Message == expectedBeamMsg),
                    $"{entry.Name} ({entry.Id}) gunner receives exact immediate LWR beam chat alert");

                // Incoming ATGM launch -> immediate incoming audio + localized crew alert!
                adapter.AudioCues.Clear();
                adapter.Notifications.Clear();
                AssertEx.Require(coord.OnProjectileFired(tow, new Vec3(0f, 3f, 5f), Vec3.Forward, out _), $"TOW fired at {entry.Name}");
                coord.OnFixedTick(0.1f);
                var expectedIncomingFx = entry.IsRu ? (ushort)53088 : (ushort)53085;
                var expectedIncomingCue = entry.IsRu ? OrdnanceAudioCue.RuGroundLwrIncomingAtgm : OrdnanceAudioCue.GroundLwrIncomingAtgm;
                AssertEx.Require(
                    adapter.AudioCues.Any(a => a.PlayerId == TargetPilotId && a.EffectId == expectedIncomingFx && a.Cue == expectedIncomingCue),
                    $"{entry.Name} ({entry.Id}) receives exact incoming ATGM audio ({expectedIncomingFx})");
                AssertEx.Require(
                    adapter.Notifications.Any(n => n.PlayerId == TargetPilotId && n.Message.Contains("ATGM", StringComparison.OrdinalIgnoreCase)),
                    $"{entry.Name} ({entry.Id}) receives incoming ATGM chat alert");
            }

            // 2. Cold-War & unequipped hulls -> STRICTLY ZERO LWR audio and ZERO LWR chat during lock, lasing, AND incoming ATGM!
            var coldWarExcluded = new (ushort Id, string Name, bool HasSmoke)[]
            {
                (47715, "T-55", false),
                (47716, "T-72", true),
                (47717, "T-34-85", false),
                (402,   "BTR-60", false),
                (4401,  "BRDM-2", false),
                (47713, "BRDM-2 Konkurs", false),
                (24725, "BMP-2", true),
                (24726, "BMP-2D", true),
                (24724, "BMD-3K", true),
                (23021, "ZSU-23-4 Shilka", false),
                (47718, "MT-LB", false)
            };

            foreach (var excluded in coldWarExcluded)
            {
                AssertEx.Require(
                    !cfg.SupportsGroundAtgmWarnings(VehicleEngineKind.Car, excluded.Id, excluded.HasSmoke),
                    $"Cold-War '{excluded.Name}' ({excluded.Id}) MUST NOT have LWR even if HasSmokeCountermeasures={excluded.HasSmoke}");

                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                var hull = new TrackedVehicleSnapshot
                {
                    InstanceId = 9400U + excluded.Id,
                    AssetId = excluded.Id,
                    DisplayName = excluded.Name,
                    Engine = VehicleEngineKind.Car,
                    HasSmokeCountermeasures = excluded.HasSmoke,
                    Position = new Vec3(0f, 2f, 320f),
                    PilotSteamId = TargetPilotId,
                    CrewSteamIds = new[] { TargetPilotId, TargetGunnerId }
                };
                adapter.Vehicles.Add(hull);

                var tow = adapter.AddShooter(GunnerId, weaponId: 24304, vehicleId: 19001, vehicleInstId: 94999, seatIndex: 1,
                    aimOrigin: new Vec3(0f, 3f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: false);
                tow.IsAimingDownSights = true;

                // Acquire full lock + fire TOW at the Cold-War hull -> ZERO LWR audio and ZERO LWR chat!
                for (var i = 0; i < 22; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(coord.OnProjectileFired(tow, new Vec3(0f, 3f, 5f), Vec3.Forward, out _), $"TOW fired at {excluded.Name}");
                for (var i = 0; i < 6; i++) coord.OnFixedTick(0.1f);

                AssertEx.Equal(0, adapter.AudioCues.Count(a => a.PlayerId == TargetPilotId || a.PlayerId == TargetGunnerId),
                    $"Cold-War '{excluded.Name}' ({excluded.Id}) receives ZERO LWR audio");
                AssertEx.Equal(0, adapter.Notifications.Count(n => n.PlayerId == TargetPilotId || n.PlayerId == TargetGunnerId),
                    $"Cold-War '{excluded.Name}' ({excluded.Id}) receives ZERO LWR chat");
            }
        }

        private static void TestPlaytest9V40_SchemaV14ToV15MigrationAndRoundtripPreservesCustomOperatorSettings()
        {
            // 1. Default v14 -> v15 migration: writes .v14.bak, upgrades untouched defaults, removes Cold-War LWR IDs, adds 47727/47736, preserves custom ID!
            using (var scope = new TempDirectoryScope("guided-v14-to-v15"))
            {
                var host = new RecordingHost(scope.DirectoryPath);
                var store = new GuidedOrdnanceConfigStore(scope.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

                var v14Json = @"{
  ""schemaVersion"": 14,
  ""flares"": {
    ""enabled"": true,
    ""decoyRadiusMeters"": 45,
    ""seekerDivertChance"": 0.75
  },
  ""helicopterWarnings"": {
    ""enabled"": true,
    ""rwrAcquisitionThreshold01"": 0.35,
    ""russianHelicopterIds"": [135, 12003, 12004, 61901]
  },
  ""groundWarnings"": {
    ""enabled"": true,
    ""autoDetectSmokeTurrets"": true,
    ""countermeasureVehicleIds"": [403, 5621, 5802, 18994, 18995, 19001, 19002, 24724, 24725, 24726, 33023, 47716, 47729, 47730, 61999]
  },
  ""weapons"": []
}";
                File.WriteAllText(store.ConfigFilePath, v14Json, Encoding.UTF8);

                var mig = store.LoadOrCreate(host);
                AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, mig.SchemaVersion, "v14 -> current bumped schemaVersion");
                AssertEx.Require(File.Exists(store.ConfigFilePath + ".v14.bak"), "v14 -> v15 wrote .v14.bak rollback backup");
                AssertEx.Equal(4.5f, mig.Flares.FlareLockSuppressionSeconds, "v14 -> v15 backfilled FlareLockSuppressionSeconds = 4.5s");
                AssertEx.Equal(60.0f, mig.Flares.DecoyRadiusMeters, "v14 -> v15 upgraded untouched DecoyRadiusMeters 45 -> 60");
                AssertEx.Equal(0.90f, mig.Flares.SeekerDivertChance, "v14 -> v15 upgraded untouched SeekerDivertChance 0.75 -> 0.90");
                AssertEx.Equal(0.20f, mig.HelicopterWarnings.RwrAcquisitionThreshold01, "v14 -> v15 upgraded untouched RwrAcquisitionThreshold01 0.35 -> 0.20");
                foreach (var ruId in new ushort[] { 135, 12003, 12004, 47744, 47745, 47746, 12315, 47742, 47743, 61901 })
                {
                    AssertEx.Require(mig.HelicopterWarnings.RussianHelicopterIds.Contains(ruId),
                        $"v14 -> v15 RussianHelicopterIds contains {ruId}");
                }

                AssertEx.Require(!mig.GroundWarnings.AutoDetectSmokeTurrets, "v14 -> v15 set GroundWarnings.AutoDetectSmokeTurrets = false");
                foreach (var coldWarId in new ushort[] { 47716, 24724, 24725, 24726 })
                {
                    AssertEx.Require(!mig.GroundWarnings.CountermeasureVehicleIds.Contains(coldWarId),
                        $"v14 -> v15 removed Cold-War vehicle {coldWarId} from GroundWarnings");
                }
                foreach (var modernId in new ushort[] { 403, 5621, 5802, 18994, 18995, 19001, 19002, 33023, 47727, 47729, 47730, 47736, 61999 })
                {
                    AssertEx.Require(mig.GroundWarnings.CountermeasureVehicleIds.Contains(modernId),
                        $"v14 -> v15 GroundWarnings contains modern/custom vehicle {modernId}");
                }
                AssertEx.Equal(13, mig.GroundWarnings.CountermeasureVehicleIds.Count, "v14 -> v15 yields exact 12 modern vehicles + 1 custom operator vehicle");

                // Roundtrip reload stays v15 and preserves flareLockSuppressionSeconds cleanly!
                var reloaded = store.LoadOrCreate(host);
                AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, reloaded.SchemaVersion, "current reload stays current");
                AssertEx.Require(!File.Exists(store.ConfigFilePath + ".v15.bak"), "v15 reload does NOT re-run migration");
                AssertEx.Equal(4.5f, reloaded.Flares.FlareLockSuppressionSeconds, "flareLockSuppressionSeconds survives JSON roundtrip");
            }

            // 2. Custom operator flare/RWR overrides MUST be preserved during v14 -> v15!
            using (var customScope = new TempDirectoryScope("guided-v14-to-v15-custom"))
            {
                var host = new RecordingHost(customScope.DirectoryPath);
                var store = new GuidedOrdnanceConfigStore(customScope.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

                var customV14Json = @"{
  ""schemaVersion"": 14,
  ""flares"": {
    ""enabled"": true,
    ""decoyRadiusMeters"": 52,
    ""seekerDivertChance"": 0.60,
    ""flareLockSuppressionSeconds"": 7.25
  },
  ""helicopterWarnings"": {
    ""enabled"": true,
    ""rwrAcquisitionThreshold01"": 0.50
  },
  ""weapons"": []
}";
                File.WriteAllText(store.ConfigFilePath, customV14Json, Encoding.UTF8);

                var mig = store.LoadOrCreate(host);
                AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, mig.SchemaVersion, "custom v14 -> current bumped schemaVersion");
                AssertEx.Equal(52f, mig.Flares.DecoyRadiusMeters, "v14 -> v15 preserved custom DecoyRadiusMeters=52");
                AssertEx.Equal(0.60f, mig.Flares.SeekerDivertChance, "v14 -> v15 preserved custom SeekerDivertChance=0.60");
                AssertEx.Equal(7.25f, mig.Flares.FlareLockSuppressionSeconds, "v14 -> v15 preserved custom FlareLockSuppressionSeconds=7.25");
                AssertEx.Equal(0.50f, mig.HelicopterWarnings.RwrAcquisitionThreshold01, "v14 -> v15 preserved custom RwrAcquisitionThreshold01=0.50");

                var reloaded = store.LoadOrCreate(host);
                AssertEx.Equal(7.25f, reloaded.Flares.FlareLockSuppressionSeconds, "custom FlareLockSuppressionSeconds survives JSON roundtrip");
            }

            // 3. Backup failure MUST abort v14 -> v15 migration cleanly!
            using (var bakFail = new TempDirectoryScope("guided-v14-to-v15-bakfail"))
            {
                var host = new RecordingHost(bakFail.DirectoryPath);
                var store = new GuidedOrdnanceConfigStore(bakFail.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);
                const string origV14 = "{\"schemaVersion\":14,\"weapons\":[]}";
                File.WriteAllText(store.ConfigFilePath, origV14, Encoding.UTF8);
                Directory.CreateDirectory(store.ConfigFilePath + ".v14.bak");

                var loaded = store.LoadOrCreate(host);
                AssertEx.Equal(14, loaded.SchemaVersion, "Backup failure aborts GuidedOrdnance v14 -> v15 migration");
                AssertEx.Equal(origV14, File.ReadAllText(store.ConfigFilePath, Encoding.UTF8), "Original v14 file untouched on backup failure");
            }
        }

        private static void TestPlaytest9V40_ManpadsProxFuseDetonatesAtTargetCenterFullSamDamageAndWallBlock()
        {
            var ballistics = new VehicleBallisticsPolicy(VehicleBallisticsConfig.CreateDefault());

            // 1. Both handheld Igla (49680 -> 850 * 1.20 = 1020 HP) and Stinger (49681 -> 900 * 1.20 = 1080 HP)
            //    intercepting a fast-flying UH-1Y Venom (4406, 1750 HP, flying at 28 m/s) MUST detonate at target.Position
            //    (within 0.01m, NOT 5.0m away at outer prox sphere!) inside OrdnanceShellCategory.Sam scope even after shooter swaps weapons!
            var cases = new (ushort WeaponId, string Name, ushort ExpectedRawDamage, ushort ExpectedScaledHeliDamage)[]
            {
                (49680, "9K38 Igla", 850, 1020),
                (49681, "FIM-92 Stinger", 900, 1080)
            };

            foreach (var tc in cases)
            {
                var adapter = new FakeGuidedWorldAdapter { WorldLosClear = true };
                OrdnanceShellCategory capturedScopeCategory = OrdnanceShellCategory.Neutral;
                var hadActiveScope = false;
                ushort evaluatedDamageOnVenom = 0;
                ushort evaluatedDamageOnPlane = 0;

                adapter.OnTriggerExplosionCallback = (pos, radius, vd) =>
                {
                    hadActiveScope = OrdnanceBallisticsScopeContext.TryGetCurrent(out capturedScopeCategory);
                    // Simulate shooter already having swapped weapons / empty FiredShotDescriptor: ambient scope MUST still apply 1.20x!
                    var heliEval = ballistics.EvaluateVehicleDamage(
                        (ushort)Math.Round(vd),
                        FiredShotDescriptor.Empty,
                        BallisticsDamageOriginKind.RocketExplosion,
                        "HELICOPTER",
                        targetVehicleIsArmored: true);
                    evaluatedDamageOnVenom = heliEval.AdjustedDamage;

                    var planeEval = ballistics.EvaluateVehicleDamage(
                        (ushort)Math.Round(vd),
                        FiredShotDescriptor.Empty,
                        BallisticsDamageOriginKind.RocketExplosion,
                        "PLANE",
                        targetVehicleIsArmored: true);
                    evaluatedDamageOnPlane = planeEval.AdjustedDamage;
                };

                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                var venom = adapter.AddHelicopter(9600U + tc.WeaponId, 4406, "UH-1Y Venom", new Vec3(0f, 110f, 260f), TargetPilotId);
                venom.Velocity = new Vec3(28f, 0f, 0f);

                var shooter = adapter.AddShooter(GunnerId, weaponId: tc.WeaponId, vehicleId: 0, vehicleInstId: 0, seatIndex: 0,
                    aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: (venom.Position - new Vec3(0f, 2f, 0f)).Normalized, guidanceKeyDown: false);
                shooter.EquippedWeaponIsTurret = false;
                shooter.IsAimingDownSights = true;

                // Acquire 6.0s MANPADS lock while tracking moving Venom.
                for (var i = 0; i < 61; i++)
                {
                    venom.Position = venom.Position + (venom.Velocity * 0.1f);
                    shooter.AimForward = (venom.Position - shooter.AimOrigin).Normalized;
                    coord.OnFixedTick(0.1f);
                }

                AssertEx.Require(coord.IsPlayerLocked(GunnerId), $"{tc.Name} locked onto flying UH-1Y Venom");
                AssertEx.Require(coord.OnProjectileFired(shooter, shooter.AimOrigin, shooter.AimForward, out _), $"{tc.Name} launched at flying Venom");

                // Player immediately switches away from MANPADS mid-flight (verifies OrdnanceBallisticsScopeContext doesn't depend on equipped weapon!).
                shooter.EquippedWeaponId = 0;
                shooter.IsAimingDownSights = false;

                Vec3 venomPosAtExplosion = Vec3.Zero;
                for (var step = 0; step < 300 && coord.ActiveMissiles.Count > 0; step++)
                {
                    venom.Position = venom.Position + (venom.Velocity * 0.02f);
                    coord.OnFixedTick(0.02f);
                    if (adapter.Explosions.Count > 0)
                    {
                        venomPosAtExplosion = venom.Position;
                        break;
                    }
                }

                AssertEx.Equal(1, adapter.Explosions.Count, $"{tc.Name} intercepted fast-flying 28 m/s Venom via proximity fuse");
                AssertEx.Require(
                    Vec3.Distance(adapter.Explosions[0].Pos, venomPosAtExplosion) < 0.01f,
                    $"{tc.Name} prox fuse detonated at Venom hull center (dist={Vec3.Distance(adapter.Explosions[0].Pos, venomPosAtExplosion):F3}m, NOT 5.0m away!)");
                AssertEx.Require(hadActiveScope && capturedScopeCategory == OrdnanceShellCategory.Sam,
                    $"{tc.Name} TriggerExplosion executed inside OrdnanceShellCategory.Sam scope");
                AssertEx.Equal((float)tc.ExpectedRawDamage, adapter.ExplosionDetails[0].VehicleDamage,
                    $"{tc.Name} raw VehicleDamage = {tc.ExpectedRawDamage}");
                AssertEx.Equal(tc.ExpectedScaledHeliDamage, evaluatedDamageOnVenom,
                    $"{tc.Name} scaled damage on Venom HELICOPTER = {tc.ExpectedScaledHeliDamage} (1.20x)");
                AssertEx.Equal(tc.ExpectedScaledHeliDamage, evaluatedDamageOnPlane,
                    $"{tc.Name} scaled damage on PLANE = {tc.ExpectedScaledHeliDamage} (1.20x)");
                AssertEx.Require(evaluatedDamageOnVenom * 2 >= 1750,
                    $"{tc.Name} kills 1750 HP UH-1Y Venom in 2 hits ({evaluatedDamageOnVenom * 2} >= 1750)");
                AssertEx.Require(evaluatedDamageOnVenom * 3 >= 2800,
                    $"{tc.Name} kills 2800 HP heavy gunship in 3 hits ({evaluatedDamageOnVenom * 3} >= 2800)");
            }

            // 2. Verify unguided fallback classification (without ambient scope) ALSO grants 1.20x SAM aircraft multiplier for Igla & Stinger!
            var iglaUnguided = new FiredShotDescriptor(49680, "manpads_igla_9k38", "9K38 Igla", 49682, "manpads_igla_9m39_mag", "9M39 Igla Rocket", false, true, true);
            var stingerUnguided = new FiredShotDescriptor(49681, "manpads_stinger_fim92", "FIM-92 Stinger", 49683, "manpads_stinger_mag", "FIM-92 Stinger Missile", false, true, true);
            var iglaEval = ballistics.EvaluateVehicleDamage(850, iglaUnguided, BallisticsDamageOriginKind.RocketExplosion, "HELICOPTER", true);
            var stingerEval = ballistics.EvaluateVehicleDamage(900, stingerUnguided, BallisticsDamageOriginKind.RocketExplosion, "PLANE", true);
            AssertEx.Equal(OrdnanceShellCategory.Sam, iglaEval.Category, "Unguided Igla classifies as Sam");
            AssertEx.Equal((ushort)1020, iglaEval.AdjustedDamage, "Unguided Igla scales 850 -> 1020 on HELICOPTER");
            AssertEx.Equal(OrdnanceShellCategory.Sam, stingerEval.Category, "Unguided Stinger classifies as Sam");
            AssertEx.Equal((ushort)1080, stingerEval.AdjustedDamage, "Unguided Stinger scales 900 -> 1080 on PLANE");

            // 3. Proximity fuse STILL MUST NOT detonate through a solid wall (HasWorldLineOfSight == false)!
            {
                var adapter = new FakeGuidedWorldAdapter();
                var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
                var venom = adapter.AddHelicopter(9699, 4406, "UH-1Y Venom", new Vec3(0f, 2f, 200f), TargetPilotId);
                var stinger = adapter.AddShooter(GunnerId, weaponId: 49681, vehicleId: 0, vehicleInstId: 0, seatIndex: 0,
                    aimOrigin: new Vec3(0f, 2f, 0f), aimFwd: Vec3.Forward, guidanceKeyDown: false);
                stinger.EquippedWeaponIsTurret = false;
                stinger.IsAimingDownSights = true;
                for (var i = 0; i < 61; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(coord.OnProjectileFired(stinger, new Vec3(0f, 2f, 0f), Vec3.Forward, out _), "Stinger fired before wall test");

                // Fly to z=189.8m (at 130 m/s: outside 5.0m prox sphere), then block LOS behind a wall at z=197m!
                for (var i = 0; i < 73; i++) coord.OnFixedTick(0.02f);
                adapter.WorldLosPredicate = (from, to) => from.Z < 192.0f;
                adapter.ForcedHit = new MissileHitResult(true, new Vec3(0f, 2f, 197.0f), 0U, hitDistanceMeters: 7.2f);
                coord.OnFixedTick(0.08f);

                AssertEx.Equal(1, adapter.Explosions.Count, "Stinger hits solid wall instead of prox-detonating through it");
                AssertEx.Require(Math.Abs(adapter.Explosions[0].Pos.Z - 197.0f) < 0.05f,
                    $"Wall blocks prox detonation: explosion at wall z=197.0m (actual={adapter.Explosions[0].Pos.Z:F2}), NOT target z=200.0m");
            }
        }

        private sealed class FakeGuidedWorldAdapter : IGuidedOrdnanceWorldAdapter
        {
            public bool IsWorldLoaded { get; set; } = true;
            public bool WorldLosClear { get; set; } = true;
            public Func<Vec3, Vec3, bool> WorldLosPredicate { get; set; }
            public bool SimulateImmediateProbeHit { get; set; }
            public bool SimulateHudSendSuccess { get; set; } = true;
            public int AimRaycastCalls { get; set; }
            public MissileHitResult? ForcedHit { get; set; }
            public Func<Vec3, Vec3, float, uint, ulong, MissileHitResult> ProbeMissileStepHandler { get; set; }
            public Action<Vec3, float, float> OnTriggerExplosionCallback { get; set; }
            public float FixedRandomValue { get; set; } = 0.5f;

            public List<OrdnanceShooterSnapshot> Shooters { get; } = new();
            public List<TrackedVehicleSnapshot> Vehicles { get; } = new();
            public List<(ulong PlayerId, ushort EffectId, OrdnanceAudioCue Cue)> AudioCues { get; } = new();
            public List<(ulong PlayerId, ushort EffectId)> StoppedAudioCues { get; } = new();
            public List<(ulong PlayerId, HudBracketState State)> HudUpdates { get; } = new();
            public List<ulong> HudClears { get; } = new();
            public List<(ulong PlayerId, string RangeText)> LrfUpdates { get; } = new();
            public List<ulong> LrfClears { get; } = new();
            public float? SimulatedLrfDistanceMeters { get; set; } = 642f;
            public List<(ushort EffectId, Vec3 Pos, Vec3 Dir, bool Reliable)> WorldEffects { get; } = new();
            public List<(Vec3 Pos, ulong Instigator, ushort EffectId)> Explosions { get; } = new();
            public List<(Vec3 Pos, float BlastRadius, ulong Instigator, ushort EffectId, float VehicleDamage)> ExplosionDetails { get; } = new();
            public List<(ulong PlayerId, string Message)> Notifications { get; } = new();

            public TrackedVehicleSnapshot AddHelicopter(uint instId, ushort assetId, string name, Vec3 pos, ulong pilotId, ulong gunnerId = 0UL)
            {
                var crew = gunnerId != 0UL ? new[] { pilotId, gunnerId } : (pilotId != 0UL ? new[] { pilotId } : Array.Empty<ulong>());
                var v = new TrackedVehicleSnapshot
                {
                    InstanceId = instId, AssetId = assetId, DisplayName = name,
                    Engine = VehicleEngineKind.Helicopter, Position = pos,
                    PilotSteamId = pilotId, CrewSteamIds = crew, HealthFraction01 = 1f
                };
                Vehicles.Add(v);
                return v;
            }

            public OrdnanceShooterSnapshot AddShooter(ulong playerId, ushort weaponId, ushort vehicleId, uint vehicleInstId, byte seatIndex, Vec3 aimOrigin, Vec3 aimFwd, bool guidanceKeyDown)
            {
                var s = new OrdnanceShooterSnapshot
                {
                    PlayerId = playerId, IsAlive = true, EquippedWeaponId = weaponId,
                    EquippedWeaponIsTurret = vehicleInstId != 0 && weaponId != 0,
                    VehicleAssetId = vehicleId, VehicleInstanceId = vehicleInstId, SeatIndex = seatIndex,
                    HasResolvedSeat = true,
                    IsDriver = vehicleInstId != 0 && seatIndex == 0,
                    AimOrigin = aimOrigin, AimForward = aimFwd, AimUp = Vec3.Up,
                    AimRight = Vec3.Cross(Vec3.Up, aimFwd).Normalized,
                    GuidanceKeyDown = guidanceKeyDown,
                    IsAimingDownSights = guidanceKeyDown
                };
                Shooters.Add(s);
                return s;
            }

            public IReadOnlyList<OrdnanceShooterSnapshot> GetActiveShooters() => Shooters;
            public IReadOnlyList<TrackedVehicleSnapshot> GetTrackedVehicles() => Vehicles;
            public bool HasWorldLineOfSight(Vec3 from, Vec3 to, uint ignoreSourceVehicleId, uint ignoreTargetVehicleId) =>
                WorldLosPredicate != null ? WorldLosPredicate(from, to) : WorldLosClear;
            public Vec3 RaycastAimPoint(Vec3 origin, Vec3 forward, float maxDistanceMeters, uint ignoreVehicleId)
            {
                AimRaycastCalls++;
                return origin + (forward.Normalized * 500f);
            }
            public bool TryRaycastLaserRange(Vec3 origin, Vec3 forward, float maxDistanceMeters, uint ignoreVehicleId, out float distanceMeters)
            {
                if (SimulatedLrfDistanceMeters.HasValue && SimulatedLrfDistanceMeters.Value <= maxDistanceMeters)
                {
                    distanceMeters = SimulatedLrfDistanceMeters.Value;
                    return true;
                }

                distanceMeters = 0f;
                return false;
            }
            public MissileHitResult ProbeMissileStep(Vec3 from, Vec3 to, float radiusMeters, uint ignoreSourceVehicleId, ulong ignoreShooterPlayerId) =>
                ProbeMissileStepHandler != null
                    ? ProbeMissileStepHandler(from, to, radiusMeters, ignoreSourceVehicleId, ignoreShooterPlayerId)
                    : (ForcedHit.HasValue ? ForcedHit.Value : (SimulateImmediateProbeHit ? new MissileHitResult(true, to, 0U) : new MissileHitResult(false, to, 0U)));
            public void TriggerWorldEffect(ushort effectId, Vec3 position, Vec3 direction, float relevantDistance, bool reliable) => WorldEffects.Add((effectId, position, direction, reliable));
            public void TriggerPlayerAudioCue(ulong playerId, ushort effectId, OrdnanceAudioCue cue) => AudioCues.Add((playerId, effectId, cue));
            public void StopPlayerAudioCue(ulong playerId, ushort effectId) => StoppedAudioCues.Add((playerId, effectId));
            public bool UpdateTargetingHud(ulong playerId, HudBracketState state)
            {
                if (!SimulateHudSendSuccess) return false;
                HudUpdates.Add((playerId, state));
                return true;
            }
            public void ClearTargetingHud(ulong playerId) => HudClears.Add(playerId);
            public bool UpdateLaserRangefinderHud(ulong playerId, string rangeText)
            {
                if (!SimulateHudSendSuccess) return false;
                LrfUpdates.Add((playerId, rangeText));
                return true;
            }
            public void ClearLaserRangefinderHud(ulong playerId) => LrfClears.Add(playerId);
            public void TriggerExplosion(Vec3 pos, float r, ulong inst, ushort fxId, float pd, float zd, float vd, float bd, float sd)
            {
                OnTriggerExplosionCallback?.Invoke(pos, r, vd);
                Explosions.Add((pos, inst, fxId));
                ExplosionDetails.Add((pos, r, inst, fxId, vd));
            }
            public void NotifyPlayer(ulong playerId, string message) => Notifications.Add((playerId, message));
            public float NextRandom01() => FixedRandomValue;
        }
    }
}
