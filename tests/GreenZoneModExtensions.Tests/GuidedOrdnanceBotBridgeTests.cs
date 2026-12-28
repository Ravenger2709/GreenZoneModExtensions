using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using GreenZone.ModExtensions.Modules.GuidedOrdnance;

namespace GreenZone.ModExtensions.Tests
{
    internal static class GuidedOrdnanceBotBridgeTests
    {
        private const ulong AnonBotId = 117093594606600326UL;
        private const ulong LegacyBotId = 76561198000000001UL;
        private const ulong RealHumanPilotId = 76561197980515532UL;
        private const ulong RealHumanGunnerId = 76561197980515533UL;

        // Exact delegate signatures used by UnturnedPvEBots (U3CombatVehicleRuntimeAdapter.GuidedOrdnanceRuntimeBridge).
        private delegate bool TryClassifyHandheldWeaponDelegate(
            ushort weaponItemId,
            out int targetMask,
            out bool isSam,
            out bool requiresLock,
            out bool allowTargetLock,
            out float lockDurationSeconds,
            out float minRangeMeters,
            out float maxRangeMeters,
            out float seekerHalfAngleDeg);

        private delegate bool TryGetShooterGuidanceStateDelegate(
            ulong playerId,
            out ushort weaponItemId,
            out uint trackingVehicleInstanceId,
            out uint lockedVehicleInstanceId,
            out bool isAcquiring,
            out bool isLocked,
            out float lockProgress01,
            out bool hasActiveSaclosMissile,
            out bool blockedBySmoke);

        public static void RunAll()
        {
            TestV1ContractSignaturesAndDelegateBinding();
            TestIsReadyLifecycleAttachDetachShutdownAndReload();
            TestTryClassifyHandheldWeaponAllClassesCapsAndExclusions();
            TestTryGetShooterGuidanceStateLifecycleSmokeFlareAndSaclos();
            TestSyntheticBotEndToEndZeroClientRpcsAndHumanTargetRwr();
            TestBlimpLockAcquisitionAndNonDefaultConfigOverrides();
            TestStaticBridgeAndModuleContracts();
        }

        private static void TestV1ContractSignaturesAndDelegateBinding()
        {
            var bridgeType = typeof(GuidedOrdnanceBotBridge);
            AssertEx.Equal(
                "GreenZone.ModExtensions.Modules.GuidedOrdnance.GuidedOrdnanceBotBridge",
                bridgeType.FullName,
                "Bridge full type name must match UnturnedPvEBots lookup letter-for-letter");

            AssertEx.Equal(1 << 0, GuidedOrdnanceBotBridge.TargetMaskGround, "TargetMaskGround == 1 << 0");
            AssertEx.Equal(1 << 1, GuidedOrdnanceBotBridge.TargetMaskSea, "TargetMaskSea == 1 << 1");
            AssertEx.Equal(1 << 2, GuidedOrdnanceBotBridge.TargetMaskHelicopter, "TargetMaskHelicopter == 1 << 2");
            AssertEx.Equal(1 << 3, GuidedOrdnanceBotBridge.TargetMaskPlane, "TargetMaskPlane == 1 << 3");
            AssertEx.Equal(1, GuidedOrdnanceBotBridge.ContractVersion, "ContractVersion == 1");

            // Replicate UnturnedPvEBots's exact reflection + Delegate.CreateDelegate binding sequence!
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
            var versionProp = bridgeType.GetProperty("ContractVersion", flags);
            AssertEx.Require(versionProp != null, "ContractVersion public static property must exist");
            AssertEx.Equal(1, versionProp!.GetValue(null, null) is int v ? v : 0, "ContractVersion via reflection == 1");

            // GetMethod without parameter array must NOT throw AmbiguousMatchException (exactly one public static overload).
            var isReadyMethod = bridgeType.GetMethod("IsReady", flags, null, Type.EmptyTypes, null);
            var classifyMethod = bridgeType.GetMethod("TryClassifyHandheldWeapon", flags);
            var shooterMethod = bridgeType.GetMethod("TryGetShooterGuidanceState", flags);
            AssertEx.Require(isReadyMethod != null, "Public static IsReady() method must exist");
            AssertEx.Require(classifyMethod != null, "Public static TryClassifyHandheldWeapon method must exist");
            AssertEx.Require(shooterMethod != null, "Public static TryGetShooterGuidanceState method must exist");

            var isReadyDel = Delegate.CreateDelegate(typeof(Func<bool>), isReadyMethod!, throwOnBindFailure: false) as Func<bool>;
            var classifyDel = Delegate.CreateDelegate(typeof(TryClassifyHandheldWeaponDelegate), classifyMethod!, throwOnBindFailure: false) as TryClassifyHandheldWeaponDelegate;
            var shooterDel = Delegate.CreateDelegate(typeof(TryGetShooterGuidanceStateDelegate), shooterMethod!, throwOnBindFailure: false) as TryGetShooterGuidanceStateDelegate;

            AssertEx.Require(isReadyDel != null, "IsReady must bind cleanly to Func<bool>");
            AssertEx.Require(classifyDel != null, "TryClassifyHandheldWeapon must bind cleanly to UnturnedPvEBots delegate");
            AssertEx.Require(shooterDel != null, "TryGetShooterGuidanceState must bind cleanly to UnturnedPvEBots delegate");

            // Verify bound delegates execute cleanly against live coordinator.
            var adapter = new FakeBotBridgeAdapter();
            var coord = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter);
            try
            {
                GuidedOrdnanceBotBridge.Detach();
                AssertEx.Require(!isReadyDel!(), "Bound IsReady delegate returns false before Attach");

                GuidedOrdnanceBotBridge.Attach(coord);
                AssertEx.Require(isReadyDel(), "Bound IsReady delegate returns true after Attach");

                var classified = classifyDel!(
                    49680,
                    out var mask,
                    out var isSam,
                    out var requiresLock,
                    out var allowTargetLock,
                    out var lockDur,
                    out var minR,
                    out var maxR,
                    out var halfCone);
                AssertEx.Require(classified, "Bound TryClassifyHandheldWeapon classifies 49680 Igla");
                AssertEx.Equal(GuidedOrdnanceBotBridge.TargetMaskHelicopter | GuidedOrdnanceBotBridge.TargetMaskPlane, mask, "Igla mask via delegate");
                AssertEx.Require(isSam && requiresLock && allowTargetLock, "Igla flags via delegate");
                AssertEx.Equal(6.0f, lockDur, "Igla lock duration via delegate");
                AssertEx.Require(minR > 0f && maxR == 500f && halfCone == 6.0f, "Igla range/cone via delegate");

                var hasState = shooterDel!(AnonBotId, out _, out _, out _, out _, out _, out _, out _, out _);
                AssertEx.Require(!hasState, "Bound TryGetShooterGuidanceState returns false for idle bot");
            }
            finally
            {
                GuidedOrdnanceBotBridge.Detach();
            }
        }

        private static void TestIsReadyLifecycleAttachDetachShutdownAndReload()
        {
            var adapter1 = new FakeBotBridgeAdapter();
            var coord1 = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter1);
            var adapter2 = new FakeBotBridgeAdapter();
            var coord2 = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), adapter2);

            try
            {
                GuidedOrdnanceBotBridge.Detach();
                AssertEx.Require(!GuidedOrdnanceBotBridge.IsReady(), "IsReady false before Attach");

                // Unready bridge returns false and zeroes all out parameters.
                AssertEx.Require(
                    !GuidedOrdnanceBotBridge.TryClassifyHandheldWeapon(
                        49680,
                        out var mask,
                        out var isSam,
                        out var reqLock,
                        out var allowLock,
                        out var lockDur,
                        out var minR,
                        out var maxR,
                        out var cone),
                    "TryClassifyHandheldWeapon returns false when !IsReady()");
                AssertEx.Require(mask == 0 && !isSam && !reqLock && !allowLock && lockDur == 0f && minR == 0f && maxR == 0f && cone == 0f,
                    "All TryClassifyHandheldWeapon out params zeroed when !IsReady()");

                // Attach coordinator 1 -> IsReady true.
                GuidedOrdnanceBotBridge.Attach(coord1);
                AssertEx.Require(GuidedOrdnanceBotBridge.IsReady(), "IsReady true after Attach(coord1)");

                // Simulate reload: coord2 replaces coord1; stale Detach(coord1) must NOT clear coord2!
                GuidedOrdnanceBotBridge.Attach(coord2);
                AssertEx.Require(GuidedOrdnanceBotBridge.IsReady(), "IsReady true after reload Attach(coord2)");
                GuidedOrdnanceBotBridge.Detach(coord1);
                AssertEx.Require(GuidedOrdnanceBotBridge.IsReady(), "Stale Detach(coord1) must not clear active coord2");

                // Calling coord2.Shutdown() immediately clears IsReady()!
                coord2.Shutdown();
                AssertEx.Require(!GuidedOrdnanceBotBridge.IsReady(), "IsReady immediately false after coordinator.Shutdown()");

                // Re-attaching an already-shutdown coordinator must NOT mark bridge ready!
                GuidedOrdnanceBotBridge.Attach(coord2);
                AssertEx.Require(!GuidedOrdnanceBotBridge.IsReady(), "Cannot attach an already-shutdown coordinator");

                // Attach fresh coordinator then Detach(fresh) -> IsReady false immediately.
                var coord3 = new GuidedOrdnanceCoordinator(GuidedOrdnanceConfig.CreateDefault(), new FakeBotBridgeAdapter());
                GuidedOrdnanceBotBridge.Attach(coord3);
                AssertEx.Require(GuidedOrdnanceBotBridge.IsReady(), "IsReady true after Attach(coord3)");
                GuidedOrdnanceBotBridge.Detach(coord3);
                AssertEx.Require(!GuidedOrdnanceBotBridge.IsReady(), "IsReady immediately false after Detach(coord3)");
            }
            finally
            {
                GuidedOrdnanceBotBridge.Detach();
            }
        }

        private static void TestTryClassifyHandheldWeaponAllClassesCapsAndExclusions()
        {
            var cfg = GuidedOrdnanceConfig.CreateDefault();

            // Add explicit AtHandheld SACLOS profile + lock-required fire-and-forget AtHandheld profile + target filter variants.
            cfg.Weapons.Add(new GuidedWeaponProfile
            {
                ProfileId = "test_kornet_saclos_handheld",
                Enabled = true,
                WeaponItemId = 61901,
                HandheldOnly = true,
                WeaponClass = GuidedWeaponClass.AtHandheld,
                GuidanceKind = WeaponGuidanceKind.AtgmSaclos,
                UseClassTargetFilter = true,
                AllowTargetLock = true,
                RequireLockToGuide = false,
                AllowUnguidedShotWithoutLock = true,
                MinRangeMeters = 45f,
                MaxRangeMeters = 600f, // Exceeds MaxGroundTargetLockRangeMeters (450m) -> must be capped to 450m!
                SeekerConeHalfAngleDeg = 4.5f
            });
            cfg.Weapons.Add(new GuidedWeaponProfile
            {
                ProfileId = "test_javelin_ff_handheld",
                Enabled = true,
                WeaponItemId = 61902,
                HandheldOnly = true,
                WeaponClass = GuidedWeaponClass.AtHandheld,
                GuidanceKind = WeaponGuidanceKind.SamAircraftOnly,
                UseClassTargetFilter = false,
                TargetFilter = GuidedTargetFilter.GroundAndSeaOnly,
                AllowTargetLock = true,
                RequireLockToGuide = true,
                AllowUnguidedShotWithoutLock = false,
                LockDurationSeconds = 4.5f,
                MinRangeMeters = 50f,
                MaxRangeMeters = 550f,
                SeekerConeHalfAngleDeg = 5.0f
            });
            cfg.Weapons.Add(new GuidedWeaponProfile
            {
                ProfileId = "test_at_heli_filter_handheld",
                Enabled = true,
                WeaponItemId = 61903,
                HandheldOnly = true,
                WeaponClass = GuidedWeaponClass.AtHandheld,
                GuidanceKind = WeaponGuidanceKind.AtgmSaclos,
                UseClassTargetFilter = false,
                TargetFilter = GuidedTargetFilter.GroundAndHelicopters,
                AllowTargetLock = false,
                RequireLockToGuide = false,
                AllowUnguidedShotWithoutLock = true,
                MinRangeMeters = 35f,
                MaxRangeMeters = 400f,
                SeekerConeHalfAngleDeg = 4.0f
            });

            // Probe resolver simulating Unturned Assets.find for unlisted weapons (RPG, rifle, auto-classified handheld ATGM, turret).
            Func<ushort, OrdnanceShooterSnapshot> resolver = id => id switch
            {
                519 => new OrdnanceShooterSnapshot
                {
                    EquippedWeaponId = 519,
                    EquippedWeaponAssetName = "RocketLauncher",
                    EquippedWeaponDisplayName = "RPG-7",
                    EquippedWeaponIsProjectile = true,
                    EquippedWeaponIsTurret = false
                },
                363 => new OrdnanceShooterSnapshot
                {
                    EquippedWeaponId = 363,
                    EquippedWeaponAssetName = "Maplestrike",
                    EquippedWeaponDisplayName = "Maplestrike Rifle",
                    EquippedWeaponIsProjectile = false,
                    EquippedWeaponIsTurret = false
                },
                61950 => new OrdnanceShooterSnapshot
                {
                    EquippedWeaponId = 61950,
                    EquippedWeaponAssetName = "FGM148_Javelin_ATGM",
                    EquippedWeaponDisplayName = "FGM-148 Javelin ATGM",
                    EquippedWeaponIsProjectile = true,
                    EquippedWeaponIsTurret = false
                },
                61951 => new OrdnanceShooterSnapshot
                {
                    EquippedWeaponId = 61951,
                    EquippedWeaponAssetName = "9K333_Verba_MANPADS",
                    EquippedWeaponDisplayName = "9K333 Verba MANPADS",
                    EquippedWeaponIsProjectile = true,
                    EquippedWeaponIsTurret = false
                },
                61952 => new OrdnanceShooterSnapshot
                {
                    EquippedWeaponId = 61952,
                    EquippedWeaponAssetName = "Turret_Igla_Pod",
                    EquippedWeaponDisplayName = "Vehicle MANPADS Pod",
                    EquippedWeaponIsProjectile = true,
                    EquippedWeaponIsTurret = true // Turret flag MUST reject!
                },
                _ => null
            };

            var coord = new GuidedOrdnanceCoordinator(cfg, new FakeBotBridgeAdapter());
            try
            {
                GuidedOrdnanceBotBridge.Attach(coord, resolver);

                // 1. 49680 (Igla) and 49681 (Stinger): isSam=true, requiresLock=true EVEN WHEN AllowUnguidedShotWithoutLock=true!
                foreach (var manpadsId in new ushort[] { 49680, 49681 })
                {
                    var profile = cfg.Weapons.First(w => w.WeaponItemId == manpadsId);
                    AssertEx.Require(profile.AllowUnguidedShotWithoutLock, $"Precondition: {manpadsId} allows unguided shot for humans");

                    AssertEx.Require(
                        GuidedOrdnanceBotBridge.TryClassifyHandheldWeapon(
                            manpadsId,
                            out var mask,
                            out var isSam,
                            out var reqLock,
                            out var allowLock,
                            out var lockDur,
                            out var minR,
                            out var maxR,
                            out var cone),
                        $"MANPADS {manpadsId} must classify as handheld guided");
                    AssertEx.Equal(GuidedOrdnanceBotBridge.TargetMaskHelicopter | GuidedOrdnanceBotBridge.TargetMaskPlane, mask,
                        $"MANPADS {manpadsId} targetMask = Helicopter|Plane");
                    AssertEx.Require(isSam, $"MANPADS {manpadsId} isSam=true");
                    AssertEx.Require(reqLock, $"MANPADS {manpadsId} requiresLock MUST be true for bots despite AllowUnguidedShotWithoutLock=true");
                    AssertEx.Require(allowLock, $"MANPADS {manpadsId} allowTargetLock=true");
                    AssertEx.Equal(6.0f, lockDur, $"MANPADS {manpadsId} lockDuration=6.0s");
                    AssertEx.Equal(20f, minR, $"MANPADS {manpadsId} minRange=20m");
                    AssertEx.Equal(500f, maxR, $"MANPADS {manpadsId} maxRange=500m");
                    AssertEx.Equal(6.0f, cone, $"MANPADS {manpadsId} seekerHalfAngle=6.0deg");
                }

                // Verify global MaxAircraftTargetLockRangeMeters cap applies dynamically!
                cfg.MaxAircraftTargetLockRangeMeters = 375f;
                AssertEx.Require(GuidedOrdnanceBotBridge.TryClassifyHandheldWeapon(49680, out _, out _, out _, out _, out _, out _, out var cappedAirMax, out _),
                    "Igla classifies with lowered aircraft cap");
                AssertEx.Equal(375f, cappedAirMax, "Igla maxRangeMeters respects MaxAircraftTargetLockRangeMeters cap");
                cfg.MaxAircraftTargetLockRangeMeters = GuidedOrdnanceConfig.DefaultMaxAircraftTargetLockRangeMeters;

                // 2. Explicit AtHandheld SACLOS profile (61901): GroundAndAircraft mask, isSam=false, requiresLock=false, capped at 450m!
                AssertEx.Require(
                    GuidedOrdnanceBotBridge.TryClassifyHandheldWeapon(
                        61901,
                        out var kornetMask,
                        out var kornetSam,
                        out var kornetReqLock,
                        out var kornetAllowLock,
                        out var kornetDur,
                        out var kornetMin,
                        out var kornetMax,
                        out var kornetCone),
                    "AtHandheld SACLOS 61901 must classify");
                AssertEx.Equal(
                    GuidedOrdnanceBotBridge.TargetMaskGround | GuidedOrdnanceBotBridge.TargetMaskSea |
                    GuidedOrdnanceBotBridge.TargetMaskHelicopter | GuidedOrdnanceBotBridge.TargetMaskPlane,
                    kornetMask,
                    "GroundAndAircraft maps to Ground|Sea|Helicopter|Plane");
                AssertEx.Require(!kornetSam, "AtHandheld isSam=false");
                AssertEx.Require(!kornetReqLock, "SACLOS AtHandheld requiresLock=false");
                AssertEx.Require(kornetAllowLock, "SACLOS AtHandheld allowTargetLock=true");
                AssertEx.Equal(6.0f, kornetDur, "AtHandheld inherits 6.0s handheld lock duration");
                AssertEx.Equal(45f, kornetMin, "AtHandheld minRange=45m");
                AssertEx.Equal(450f, kornetMax, "AtHandheld maxRange capped by MaxGroundTargetLockRangeMeters (450m)");
                AssertEx.Equal(4.5f, kornetCone, "AtHandheld seekerHalfAngle=4.5deg");

                // 3. Explicit lock-required fire-and-forget AtHandheld (61902): GroundAndSeaOnly mask, requiresLock=true, custom 4.5s timer!
                AssertEx.Require(
                    GuidedOrdnanceBotBridge.TryClassifyHandheldWeapon(
                        61902,
                        out var javMask,
                        out var javSam,
                        out var javReqLock,
                        out var javAllowLock,
                        out var javDur,
                        out var javMin,
                        out var javMax,
                        out var javCone),
                    "Fire-and-forget AtHandheld 61902 must classify");
                AssertEx.Equal(GuidedOrdnanceBotBridge.TargetMaskGround | GuidedOrdnanceBotBridge.TargetMaskSea, javMask,
                    "GroundAndSeaOnly maps to Ground|Sea");
                AssertEx.Require(!javSam, "Fire-and-forget AtHandheld isSam=false");
                AssertEx.Require(javReqLock, "Lock-required AtHandheld without unguided fallback has requiresLock=true");
                AssertEx.Require(javAllowLock, "Fire-and-forget AtHandheld allowTargetLock=true");
                AssertEx.Equal(4.5f, javDur, "Per-profile lock duration override honored");
                AssertEx.Equal(50f, javMin, "minRange=50m");
                AssertEx.Equal(450f, javMax, "GroundAndSeaOnly maxRange capped at 450m");
                AssertEx.Equal(5.0f, javCone, "seekerHalfAngle=5.0deg");

                // 4. GroundAndHelicopters filter + pure SACLOS (AllowTargetLock=false) profile (61903)
                AssertEx.Require(
                    GuidedOrdnanceBotBridge.TryClassifyHandheldWeapon(
                        61903,
                        out var ghMask,
                        out var ghSam,
                        out var ghReqLock,
                        out var ghAllowLock,
                        out _,
                        out _,
                        out var ghMax,
                        out _),
                    "GroundAndHelicopters AtHandheld 61903 must classify");
                AssertEx.Equal(
                    GuidedOrdnanceBotBridge.TargetMaskGround | GuidedOrdnanceBotBridge.TargetMaskSea | GuidedOrdnanceBotBridge.TargetMaskHelicopter,
                    ghMask,
                    "GroundAndHelicopters maps to Ground|Sea|Helicopter");
                AssertEx.Require(!ghSam && !ghReqLock && !ghAllowLock, "Pure SACLOS ATGM: isSam=false, requiresLock=false, allowTargetLock=false");
                AssertEx.Equal(400f, ghMax, "Profile maxRange below cap stays 400m");

                // 5. Auto-classified unlisted handheld weapons via GuidedWeaponClassifier (61950 Javelin, 61951 Verba)!
                AssertEx.Require(
                    GuidedOrdnanceBotBridge.TryClassifyHandheldWeapon(61950, out var autoJavMask, out var autoJavSam, out var autoJavReq, out var autoJavAllow, out var autoJavDur, out _, out var autoJavMax, out var autoJavCone),
                    "Auto-classified handheld Javelin 61950 must classify");
                AssertEx.Require(!autoJavSam && !autoJavReq && autoJavAllow && autoJavDur == 6.0f && autoJavMax == 420f && autoJavCone == 4.5f &&
                                 autoJavMask == (GuidedOrdnanceBotBridge.TargetMaskGround | GuidedOrdnanceBotBridge.TargetMaskSea | GuidedOrdnanceBotBridge.TargetMaskHelicopter | GuidedOrdnanceBotBridge.TargetMaskPlane),
                    "Auto-classified handheld ATGM matches AtHandheld class matrix");

                AssertEx.Require(
                    GuidedOrdnanceBotBridge.TryClassifyHandheldWeapon(61951, out var autoVerbaMask, out var autoVerbaSam, out var autoVerbaReq, out var autoVerbaAllow, out var autoVerbaDur, out _, out var autoVerbaMax, out var autoVerbaCone),
                    "Auto-classified handheld Verba MANPADS 61951 must classify");
                AssertEx.Require(autoVerbaSam && autoVerbaReq && autoVerbaAllow && autoVerbaDur == 6.0f && autoVerbaMax == 500f && autoVerbaCone == 6.0f &&
                                 autoVerbaMask == (GuidedOrdnanceBotBridge.TargetMaskHelicopter | GuidedOrdnanceBotBridge.TargetMaskPlane),
                    "Auto-classified handheld MANPADS has isSam=true and requiresLock=true");

                // 6. Exclusions: RPG (519), rifle (363), smoke launchers, ALL vehicle turrets, turret-flagged probe, ID 0 -> ALL false + zeroed outs!
                var rejectedIds = new ushort[]
                {
                    0, 519, 363,
                    GuidedOrdnanceConfig.Tucha902VLauncherItemId,
                    GuidedOrdnanceConfig.Tucha902BTankLauncherItemId,
                    GuidedOrdnanceConfig.M257SmokeLauncherItemId,
                    49443, // Tunguska 9M311 turret
                    31014, // Avenger/LAV-AD/Linebacker Stinger turret
                    49706, // Viper AIM-9M turret
                    49440, // UAZ-452 pintle Igla turret
                    24304, // Bradley/HMMWV TOW-2 turret
                    49705, // Apache/Viper Hellfire turret
                    55834, // Mi-24 Shturm-V turret
                    49419, // BMP/BTR Konkurs turret
                    49421, // BRDM-2 Konkurs turret
                    49413, // BMP-3 Bastion turret
                    49429, // T-90 Refleks turret
                    61952  // Auto-probe flagged EquippedWeaponIsTurret=true
                };

                foreach (var badId in rejectedIds)
                {
                    var ok = GuidedOrdnanceBotBridge.TryClassifyHandheldWeapon(
                        badId,
                        out var m,
                        out var s,
                        out var r,
                        out var a,
                        out var ld,
                        out var mn,
                        out var mx,
                        out var cn);
                    AssertEx.Require(!ok, $"Weapon ID {badId} MUST NOT classify as handheld guided");
                    AssertEx.Require(m == 0 && !s && !r && !a && ld == 0f && mn == 0f && mx == 0f && cn == 0f,
                        $"Weapon ID {badId} must zero all out parameters on false");
                }

                // 7. Disabled AaManpads class rule -> MANPADS returns false!
                cfg.ClassMatrix.AaManpads.Enabled = false;
                AssertEx.Require(!GuidedOrdnanceBotBridge.TryClassifyHandheldWeapon(49680, out _, out _, out _, out _, out _, out _, out _, out _),
                    "Disabled AaManpads class rule must reject 49680");
            }
            finally
            {
                GuidedOrdnanceBotBridge.Detach();
            }
        }

        private static void TestTryGetShooterGuidanceStateLifecycleSmokeFlareAndSaclos()
        {
            var cfg = GuidedOrdnanceConfig.CreateDefault();
            cfg.Weapons.Add(new GuidedWeaponProfile
            {
                ProfileId = "test_handheld_saclos",
                Enabled = true,
                WeaponItemId = 61910,
                HandheldOnly = true,
                WeaponClass = GuidedWeaponClass.AtHandheld,
                GuidanceKind = WeaponGuidanceKind.AtgmSaclos,
                UseClassTargetFilter = true,
                AllowTargetLock = true,
                RequireLockToGuide = false,
                AllowUnguidedShotWithoutLock = true,
                MinRangeMeters = 30f,
                MaxRangeMeters = 420f,
                SeekerConeHalfAngleDeg = 5.0f,
                MissileSpeedMps = 180f,
                MaxTurnRateDegPerSec = 30f,
                ArmingDistanceMeters = 10f,
                ProximityFuseMeters = 2.0f,
                ExplosionEffectId = 53033,
                BlastRadiusMeters = 8f,
                VehicleDamage = 3400f
            });

            var adapter = new FakeBotBridgeAdapter();
            var coord = new GuidedOrdnanceCoordinator(cfg, adapter);

            const uint heliNativeInstanceId = 420123U;
            const uint tankNativeInstanceId = 880456U;

            var heli = adapter.AddHelicopter(heliNativeInstanceId, 12006, "AH-1Z Viper", new Vec3(0f, 110f, 360f), RealHumanPilotId);
            var heliPilot = adapter.AddShooter(RealHumanPilotId, weaponId: 0, vehicleId: 12006, vehicleInstId: heliNativeInstanceId, seatIndex: 0,
                aimOrigin: heli.Position, aimFwd: Vec3.Forward, isAds: false, isSynthetic: false);
            heliPilot.VehicleEngine = VehicleEngineKind.Helicopter;
            heliPilot.VehiclePosition = heli.Position;
            heliPilot.VehicleForward = Vec3.Forward;
            heliPilot.VehicleRight = new Vec3(1f, 0f, 0f);
            heliPilot.VehicleUp = Vec3.Up;

            var tank = new TrackedVehicleSnapshot
            {
                InstanceId = tankNativeInstanceId,
                AssetId = 19002,
                DisplayName = "M1A2 Abrams",
                Engine = VehicleEngineKind.Car,
                Position = new Vec3(0f, 2f, 220f),
                HealthFraction01 = 1f
            };
            adapter.Vehicles.Add(tank);

            try
            {
                GuidedOrdnanceBotBridge.Attach(coord);

                // 1. Unknown / idle shooter returns false and zeroes all out params.
                AssertEx.Require(
                    !GuidedOrdnanceBotBridge.TryGetShooterGuidanceState(
                        AnonBotId,
                        out var w0,
                        out var trk0,
                        out var lck0,
                        out var acq0,
                        out var locked0,
                        out var prog0,
                        out var saclos0,
                        out var smoke0),
                    "TryGetShooterGuidanceState returns false before bot has a session");
                AssertEx.Require(w0 == 0 && trk0 == 0U && lck0 == 0U && !acq0 && !locked0 && prog0 == 0f && !saclos0 && !smoke0,
                    "All out params zeroed when idle");

                // Add bot holding Igla NOT aiming -> still idle -> returns false!
                var bot = adapter.AddShooter(AnonBotId, weaponId: 49680, vehicleId: 0, vehicleInstId: 0, seatIndex: 0,
                    aimOrigin: new Vec3(0f, 2f, 0f),
                    aimFwd: (heli.Position - new Vec3(0f, 2f, 0f)).Normalized,
                    isAds: false,
                    isSynthetic: true);
                coord.OnFixedTick(0.1f);
                AssertEx.Require(
                    !GuidedOrdnanceBotBridge.TryGetShooterGuidanceState(AnonBotId, out _, out _, out _, out _, out _, out _, out _, out _),
                    "Idle bot holding Igla without ADS returns false (keeps bot in guided_waiting_ads)");

                // 2. Bot holds ADS -> acquiring state with uint Unturned instanceID and climbing lockProgress01!
                bot.IsAimingDownSights = true;
                for (var i = 0; i < 30; i++) coord.OnFixedTick(0.1f); // 3.0s / 6.0s = 0.50

                AssertEx.Require(
                    GuidedOrdnanceBotBridge.TryGetShooterGuidanceState(
                        AnonBotId,
                        out var wAcq,
                        out var trkAcq,
                        out var lckAcq,
                        out var isAcq,
                        out var isLck,
                        out var progAcq,
                        out var saclosAcq,
                        out var smokeAcq),
                    "Acquiring bot returns true");
                AssertEx.Equal((ushort)49680, wAcq, "weaponItemId == 49680");
                AssertEx.Equal(heliNativeInstanceId, trkAcq, "trackingVehicleInstanceId == uint Unturned instanceID");
                AssertEx.Equal(0U, lckAcq, "lockedVehicleInstanceId == 0 while still acquiring");
                AssertEx.Require(isAcq && !isLck, "isAcquiring=true, isLocked=false during 6s acquisition");
                AssertEx.Require(Math.Abs(progAcq - 0.5f) < 0.03f, $"lockProgress01 ~= 0.50 at 3.0s (actual={progAcq:F3})");
                AssertEx.Require(!saclosAcq && !smokeAcq, "hasActiveSaclosMissile=false, blockedBySmoke=false");

                // 3. Complete 6.0s acquisition -> transitions to isLocked=true, isAcquiring=false, lockProgress01=1.0!
                for (var i = 0; i < 32; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(
                    GuidedOrdnanceBotBridge.TryGetShooterGuidanceState(
                        AnonBotId,
                        out var wLck,
                        out var trkLck,
                        out var lckId,
                        out var isAcq2,
                        out var isLck2,
                        out var progLck,
                        out var saclosLck,
                        out var smokeLck),
                    "Locked bot returns true");
                AssertEx.Equal((ushort)49680, wLck, "Locked weaponItemId == 49680");
                AssertEx.Equal(heliNativeInstanceId, trkLck, "trackingVehicleInstanceId preserved on lock");
                AssertEx.Equal(heliNativeInstanceId, lckId, "lockedVehicleInstanceId == uint Unturned instanceID");
                AssertEx.Require(!isAcq2 && isLck2, "isAcquiring=false, isLocked=true once locked");
                AssertEx.Equal(1.0f, progLck, "lockProgress01 == 1.0f on lock");
                AssertEx.Require(!saclosLck && !smokeLck, "SAM lock has hasActiveSaclosMissile=false, blockedBySmoke=false");

                // 4. Smoke screen between bot and helicopter -> breaks lock & exposes blockedBySmoke=true!
                var smokeMid = (bot.AimOrigin + heli.Position) * 0.5f;
                coord.RegisterSmokeCloud(sourceVehicleInstanceId: 999U, center: smokeMid, radiusMeters: 25f, durationSeconds: 2.0f);
                coord.OnFixedTick(0.1f);
                AssertEx.Require(
                    GuidedOrdnanceBotBridge.TryGetShooterGuidanceState(
                        AnonBotId,
                        out var wSmk,
                        out var trkSmk,
                        out var lckSmk,
                        out var acqSmk,
                        out var isLckSmk,
                        out var progSmk,
                        out var saclosSmk,
                        out var blockedSmk),
                    "Smoke-blocked bot returns true so UnturnedPvEBots sees blockedBySmoke");
                AssertEx.Equal((ushort)49680, wSmk, "Smoke-blocked weaponItemId == 49680");
                AssertEx.Equal(0U, trkSmk, "trackingVehicleInstanceId cleared on smoke break");
                AssertEx.Equal(0U, lckSmk, "lockedVehicleInstanceId cleared on smoke break");
                AssertEx.Require(!acqSmk && !isLckSmk && progSmk == 0f && !saclosSmk && blockedSmk,
                    "blockedBySmoke=true, isLocked=false, isAcquiring=false, lockProgress01=0");

                // Wait for smoke to dissipate -> re-acquire full 6s lock!
                for (var i = 0; i < 22; i++) coord.OnFixedTick(0.1f);
                for (var i = 0; i < 62; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(
                    GuidedOrdnanceBotBridge.TryGetShooterGuidanceState(AnonBotId, out _, out _, out var relockedId, out _, out var relocked, out _, out _, out var smkCleared) &&
                    relocked && relockedId == heliNativeInstanceId && !smkCleared,
                    "Bot cleanly re-locks after smoke expires");

                // 5. Helicopter pops IR flares -> resets bot's lock!
                heliPilot.FlareKeyDown = true;
                coord.OnFixedTick(0.1f);
                heliPilot.FlareKeyDown = false;
                var afterFlare = GuidedOrdnanceBotBridge.TryGetShooterGuidanceState(
                    AnonBotId,
                    out _,
                    out var trkFlare,
                    out var lckFlare,
                    out var acqFlare,
                    out var isLckFlare,
                    out var progFlare,
                    out _,
                    out _);
                AssertEx.Require(!afterFlare && trkFlare == 0U && lckFlare == 0U && !acqFlare && !isLckFlare && progFlare == 0f,
                    "Helicopter IR flares immediately reset bot lock (isLocked=false, lockProgress01=0)");

                // 6. Handheld SACLOS ATGM (61910): hasActiveSaclosMissile=true during manual SACLOS flight until detonation!
                bot.EquippedWeaponId = 61910;
                bot.AimForward = (tank.Position - bot.AimOrigin).Normalized;
                bot.IsAimingDownSights = false;
                coord.OnFixedTick(0.1f);

                AssertEx.Require(coord.OnProjectileFired(bot, bot.AimOrigin + (bot.AimForward * 2f), bot.AimForward, out var saclosId) && saclosId != 0UL,
                    "Handheld SACLOS ATGM launches");
                AssertEx.Require(
                    GuidedOrdnanceBotBridge.TryGetShooterGuidanceState(
                        AnonBotId,
                        out var wSac,
                        out _,
                        out _,
                        out _,
                        out _,
                        out _,
                        out var hasSaclos1,
                        out var sacSmk1) &&
                    wSac == 61910 && hasSaclos1 && !sacSmk1,
                    "TryGetShooterGuidanceState exposes hasActiveSaclosMissile=true immediately after SACLOS launch");

                // Fly mid-air for 0.5s (~90m) -> still active SACLOS!
                for (var i = 0; i < 5; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(
                    GuidedOrdnanceBotBridge.TryGetShooterGuidanceState(AnonBotId, out _, out _, out _, out _, out _, out _, out var hasSaclosMid, out _) && hasSaclosMid,
                    "hasActiveSaclosMissile stays true during SACLOS flight");

                // Detonate on impact -> hasActiveSaclosMissile immediately returns to false!
                adapter.SimulateImmediateProbeHit = true;
                coord.OnFixedTick(0.1f);
                adapter.SimulateImmediateProbeHit = false;
                AssertEx.Equal(0, coord.ActiveMissiles.Count, "SACLOS missile detonated and removed");
                var afterDet = GuidedOrdnanceBotBridge.TryGetShooterGuidanceState(
                    AnonBotId, out _, out _, out _, out _, out _, out _, out var hasSaclosAfter, out _);
                AssertEx.Require(!afterDet && !hasSaclosAfter, "hasActiveSaclosMissile becomes false immediately after detonation");

                // 7. Smoke severing active SACLOS flight immediately sets hasActiveSaclosMissile=false and blockedBySmoke=true!
                bot.IsAimingDownSights = true;
                coord.OnFixedTick(0.1f);
                AssertEx.Require(coord.OnProjectileFired(bot, bot.AimOrigin + (bot.AimForward * 2f), bot.AimForward, out var saclosId2) && saclosId2 != 0UL,
                    "Second SACLOS ATGM launches");
                coord.RegisterSmokeCloud(tankNativeInstanceId, new Vec3(0f, 2f, 60f), 20f, 10f);
                coord.OnFixedTick(0.1f);
                AssertEx.Require(
                    GuidedOrdnanceBotBridge.TryGetShooterGuidanceState(AnonBotId, out _, out _, out _, out _, out _, out _, out var saclosAfterSmoke, out var blockedAfterSmoke) &&
                    !saclosAfterSmoke && blockedAfterSmoke,
                    "Smoke severing SACLOS drops hasActiveSaclosMissile=false and sets blockedBySmoke=true");
            }
            finally
            {
                GuidedOrdnanceBotBridge.Detach();
            }
        }

        private static void TestSyntheticBotEndToEndZeroClientRpcsAndHumanTargetRwr()
        {
            var cfg = GuidedOrdnanceConfig.CreateDefault();
            // Add a DigitalBrackets handheld profile to also prove even digital-HUD weapons send ZERO HUD/LRF RPCs to bots!
            cfg.Weapons.Add(new GuidedWeaponProfile
            {
                ProfileId = "test_digital_bot_sam",
                Enabled = true,
                WeaponItemId = 61920,
                HandheldOnly = true,
                WeaponClass = GuidedWeaponClass.AaManpads,
                GuidanceKind = WeaponGuidanceKind.SamAircraftOnly,
                HudMode = GuidanceHudMode.DigitalBrackets,
                AutoAcquireOnAds = true,
                IgnoreGuidanceKeyWhenAdsOnly = true,
                LockDurationSeconds = 2.0f,
                MinRangeMeters = 20f,
                MaxRangeMeters = 500f,
                SeekerConeHalfAngleDeg = 6.0f,
                MissileSpeedMps = 260f,
                MaxTurnRateDegPerSec = 42f,
                ArmingDistanceMeters = 10f,
                ProximityFuseMeters = 5.0f,
                FlightTrailEffectId = 53103,
                ExplosionEffectId = 52995,
                BlastRadiusMeters = 8.5f,
                VehicleDamage = 1350f
            });

            var adapter = new FakeBotBridgeAdapter();
            var coord = new GuidedOrdnanceCoordinator(cfg, adapter);

            const uint heliId = 55100U;
            var heli = adapter.AddHelicopter(heliId, 12004, "Mi-24V", new Vec3(0f, 100f, 300f), RealHumanPilotId, RealHumanGunnerId);
            var pilot = adapter.AddShooter(RealHumanPilotId, weaponId: 0, vehicleId: 12004, vehicleInstId: heliId, seatIndex: 0,
                aimOrigin: heli.Position, aimFwd: Vec3.Forward, isAds: false, isSynthetic: false);
            pilot.VehicleEngine = VehicleEngineKind.Helicopter;
            pilot.VehiclePosition = heli.Position;
            pilot.VehicleForward = Vec3.Forward;
            pilot.VehicleRight = new Vec3(1f, 0f, 0f);
            pilot.VehicleUp = Vec3.Up;

            // Bot #1: native anonymous SteamID PvE bot holding Igla (49680)
            var anonBot = adapter.AddShooter(AnonBotId, weaponId: 49680, vehicleId: 0, vehicleInstId: 0, seatIndex: 0,
                aimOrigin: new Vec3(0f, 2f, 0f),
                aimFwd: (heli.Position - new Vec3(0f, 2f, 0f)).Normalized,
                isAds: true,
                isSynthetic: true);

            // Bot #2: legacy individual Steam64 PvE bot with IsSyntheticPlayer=true holding DigitalBrackets SAM (61920)
            var legacyBot = adapter.AddShooter(LegacyBotId, weaponId: 61920, vehicleId: 0, vehicleInstId: 0, seatIndex: 0,
                aimOrigin: new Vec3(15f, 2f, 0f),
                aimFwd: (heli.Position - new Vec3(15f, 2f, 0f)).Normalized,
                isAds: true,
                isSynthetic: true);

            try
            {
                GuidedOrdnanceBotBridge.Attach(coord);

                // Tick 6.2s -> both bots acquire lock; human helicopter crew MUST receive RU СПО-15 RWR alerts!
                for (var i = 0; i < 62; i++) coord.OnFixedTick(0.1f);

                AssertEx.Require(
                    GuidedOrdnanceBotBridge.TryGetShooterGuidanceState(AnonBotId, out _, out _, out var anonLockedId, out _, out var anonLocked, out var anonProg, out _, out _) &&
                    anonLocked && anonLockedId == heliId && anonProg == 1.0f,
                    "Anonymous PvE bot acquires full 6s Igla lock");
                AssertEx.Require(
                    GuidedOrdnanceBotBridge.TryGetShooterGuidanceState(LegacyBotId, out _, out _, out var legLockedId, out _, out var legLocked, out _, out _, out _) &&
                    legLocked && legLockedId == heliId,
                    "Legacy synthetic PvE bot acquires DigitalBrackets SAM lock");

                AssertEx.Require(
                    adapter.AudioCues.Any(a => a.PlayerId == RealHumanPilotId && a.Cue == OrdnanceAudioCue.RuSpo15LockWarning),
                    "Real human pilot inside targeted helicopter still receives RWR lock warning from bot seeker");
                AssertEx.Require(
                    adapter.AudioCues.Any(a => a.PlayerId == RealHumanGunnerId && a.Cue == OrdnanceAudioCue.RuSpo15LockWarning),
                    "Real human gunner inside targeted helicopter still receives RWR lock warning from bot seeker");

                // Human pilot pops flares -> BOTH bots' IR locks reset!
                pilot.FlareKeyDown = true;
                coord.OnFixedTick(0.1f);
                pilot.FlareKeyDown = false;
                AssertEx.Require(!coord.IsPlayerLocked(AnonBotId) && !coord.IsPlayerLocked(LegacyBotId),
                    "Helicopter flares break locks for BOTH synthetic bots");

                // Wait for flares to expire, then re-lock and fire guided Igla from anonymous bot!
                for (var i = 0; i < 50; i++) coord.OnFixedTick(0.1f);
                for (var i = 0; i < 62; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(coord.IsPlayerLocked(AnonBotId), "Anonymous bot re-acquires 6s Igla lock after flares fade");

                var launched = coord.OnProjectileFired(anonBot, anonBot.AimOrigin + (anonBot.AimForward * 2f), anonBot.AimForward, out var missileId);
                AssertEx.Require(launched && missileId != 0UL, "Anonymous bot Igla shot spawns server-authoritative guided SAM");
                AssertEx.Require(
                    adapter.Notifications.Any(n => n.PlayerId == RealHumanPilotId && n.Message.Contains("MISSILE LAUNCH", StringComparison.OrdinalIgnoreCase)),
                    "Real human pilot receives missile launch warning when bot fires locked Igla");

                // Fly missile until proximity detonation on helicopter (~316m / 120 m/s = 2.64s)!
                for (var i = 0; i < 45 && coord.ActiveMissiles.Count > 0; i++) coord.OnFixedTick(0.1f);
                AssertEx.Require(adapter.Explosions.Any(e => e.Instigator == AnonBotId),
                    "Bot-fired guided SAM detonates with damage credited to bot SteamID");

                // Clean up both bots via OnPlayerRemoved + Shutdown!
                coord.OnPlayerRemoved(AnonBotId);
                coord.OnPlayerRemoved(LegacyBotId);
                coord.Shutdown();

                // CRITICAL ASSERTION: ZERO client-targeted UI/HUD/LRF/audio/chat calls for EITHER synthetic bot!
                foreach (var botId in new[] { AnonBotId, LegacyBotId })
                {
                    AssertEx.Equal(0, adapter.AudioCues.Count(a => a.PlayerId == botId), $"Bot {botId} received ZERO audio RPCs");
                    AssertEx.Equal(0, adapter.StoppedAudioCues.Count(a => a.PlayerId == botId), $"Bot {botId} received ZERO stop-audio RPCs");
                    AssertEx.Equal(0, adapter.HudUpdates.Count(h => h.PlayerId == botId), $"Bot {botId} received ZERO targeting HUD RPCs");
                    AssertEx.Equal(0, adapter.HudClears.Count(id => id == botId), $"Bot {botId} received ZERO HUD clear RPCs");
                    AssertEx.Equal(0, adapter.LrfUpdates.Count(l => l.PlayerId == botId), $"Bot {botId} received ZERO LRF HUD RPCs");
                    AssertEx.Equal(0, adapter.LrfClears.Count(id => id == botId), $"Bot {botId} received ZERO LRF clear RPCs");
                    AssertEx.Equal(0, adapter.Notifications.Count(n => n.PlayerId == botId), $"Bot {botId} received ZERO chat notifications");
                }
            }
            finally
            {
                GuidedOrdnanceBotBridge.Detach();
            }
        }

        private static void TestBlimpLockAcquisitionAndNonDefaultConfigOverrides()
        {
            // 1. VehicleEngineKind.Blimp locks cleanly with AaManpads (49680/49681), exposes uint instanceID via bridge,
            //    and sends launch warning to human blimp pilot on fire (zero deadlock with TargetMaskHelicopter!).
            {
                var cfg = GuidedOrdnanceConfig.CreateDefault();
                var adapter = new FakeBotBridgeAdapter();
                var coord = new GuidedOrdnanceCoordinator(cfg, adapter);

                const uint blimpInstanceId = 773311U;
                var blimp = new TrackedVehicleSnapshot
                {
                    InstanceId = blimpInstanceId,
                    AssetId = 9001,
                    DisplayName = "Recon Blimp",
                    Engine = VehicleEngineKind.Blimp,
                    Position = new Vec3(0f, 120f, 320f),
                    PilotSteamId = RealHumanPilotId,
                    CrewSteamIds = new[] { RealHumanPilotId },
                    HealthFraction01 = 1f
                };
                adapter.Vehicles.Add(blimp);

                var bot = adapter.AddShooter(
                    AnonBotId,
                    weaponId: 49681,
                    vehicleId: 0,
                    vehicleInstId: 0,
                    seatIndex: 0,
                    aimOrigin: new Vec3(0f, 2f, 0f),
                    aimFwd: (blimp.Position - new Vec3(0f, 2f, 0f)).Normalized,
                    isAds: true,
                    isSynthetic: true);

                try
                {
                    GuidedOrdnanceBotBridge.Attach(coord);

                    for (var i = 0; i < 30; i++) coord.OnFixedTick(0.1f);
                    AssertEx.Require(
                        GuidedOrdnanceBotBridge.TryGetShooterGuidanceState(
                            AnonBotId,
                            out var wAcq,
                            out var trkAcq,
                            out var lckAcq,
                            out var isAcq,
                            out var isLck,
                            out var progAcq,
                            out _,
                            out _) &&
                        wAcq == 49681 && trkAcq == blimpInstanceId && lckAcq == 0U &&
                        isAcq && !isLck && progAcq > 0.45f && progAcq < 0.55f,
                        "Synthetic bot with 49681 Stinger acquires lock on VehicleEngineKind.Blimp");

                    for (var i = 0; i < 32; i++) coord.OnFixedTick(0.1f);
                    AssertEx.Require(
                        GuidedOrdnanceBotBridge.TryGetShooterGuidanceState(
                            AnonBotId,
                            out var wLck,
                            out var trkLck,
                            out var lckId,
                            out var isAcq2,
                            out var isLck2,
                            out var progLck,
                            out _,
                            out _) &&
                        wLck == 49681 && trkLck == blimpInstanceId && lckId == blimpInstanceId &&
                        !isAcq2 && isLck2 && progLck == 1.0f,
                        "Synthetic bot completes 6s lock on VehicleEngineKind.Blimp with native uint instanceID");

                    var fired = coord.OnProjectileFired(bot, bot.AimOrigin + (bot.AimForward * 2f), bot.AimForward, out var samId);
                    AssertEx.Require(fired && samId != 0UL, "Bot fires locked Stinger at Blimp");
                    AssertEx.Require(
                        adapter.Notifications.Any(n => n.PlayerId == RealHumanPilotId && n.Message.Contains("MISSILE LAUNCH", StringComparison.OrdinalIgnoreCase)),
                        "Human pilot of Blimp receives SAM launch warning");
                    AssertEx.Equal(0, adapter.AudioCues.Count(a => a.PlayerId == AnonBotId), "Blimp test: zero audio RPCs to bot");
                    AssertEx.Equal(0, adapter.Notifications.Count(n => n.PlayerId == AnonBotId), "Blimp test: zero chat notifications to bot");
                }
                finally
                {
                    GuidedOrdnanceBotBridge.Detach();
                }
            }

            // 2. Non-default admin override: profile.AutoAcquireOnAds == false -> synthetic bot holding ADS STILL acquires lock!
            {
                var cfg = GuidedOrdnanceConfig.CreateDefault();
                var iglaProfile = cfg.Weapons.First(w => w.WeaponItemId == 49680);
                iglaProfile.AutoAcquireOnAds = false;
                iglaProfile.IgnoreGuidanceKeyWhenAdsOnly = false;

                var adapter = new FakeBotBridgeAdapter();
                var coord = new GuidedOrdnanceCoordinator(cfg, adapter);

                const uint heliId = 774422U;
                var heli = adapter.AddHelicopter(heliId, 12006, "AH-1Z Viper", new Vec3(0f, 110f, 340f), RealHumanPilotId);
                adapter.AddShooter(
                    AnonBotId,
                    weaponId: 49680,
                    vehicleId: 0,
                    vehicleInstId: 0,
                    seatIndex: 0,
                    aimOrigin: new Vec3(0f, 2f, 0f),
                    aimFwd: (heli.Position - new Vec3(0f, 2f, 0f)).Normalized,
                    isAds: true,
                    isSynthetic: true); // GuidanceKeyDown == false, only ADS held!

                try
                {
                    GuidedOrdnanceBotBridge.Attach(coord);
                    for (var i = 0; i < 62; i++) coord.OnFixedTick(0.1f);
                    AssertEx.Require(
                        GuidedOrdnanceBotBridge.TryGetShooterGuidanceState(
                            AnonBotId,
                            out var w,
                            out _,
                            out var lckId,
                            out var acq,
                            out var locked,
                            out var prog,
                            out _,
                            out _) &&
                        w == 49680 && lckId == heliId && !acq && locked && prog == 1.0f,
                        "Synthetic bot holding ADS acquires 6s lock even when admin sets AutoAcquireOnAds=false");
                }
                finally
                {
                    GuidedOrdnanceBotBridge.Detach();
                }
            }

            // 3. Non-default admin override: SamAircraftOnly profile with AllowTargetLock == false -> TryClassifyHandheldWeapon returns false!
            {
                var cfg = GuidedOrdnanceConfig.CreateDefault();
                var iglaProfile = cfg.Weapons.First(w => w.WeaponItemId == 49680);
                iglaProfile.AllowTargetLock = false;
                cfg.Weapons.Add(new GuidedWeaponProfile
                {
                    ProfileId = "test_sam_kind_at_no_lock",
                    Enabled = true,
                    WeaponItemId = 61930,
                    HandheldOnly = true,
                    WeaponClass = GuidedWeaponClass.AtHandheld,
                    GuidanceKind = WeaponGuidanceKind.SamAircraftOnly,
                    AllowTargetLock = false,
                    RequireLockToGuide = true,
                    AllowUnguidedShotWithoutLock = false
                });

                var coord = new GuidedOrdnanceCoordinator(cfg, new FakeBotBridgeAdapter());
                try
                {
                    GuidedOrdnanceBotBridge.Attach(coord);

                    AssertEx.Require(
                        !GuidedOrdnanceBotBridge.TryClassifyHandheldWeapon(
                            49680,
                            out var m1,
                            out var s1,
                            out var r1,
                            out var a1,
                            out var d1,
                            out var mn1,
                            out var mx1,
                            out var c1),
                        "AaManpads (49680) with AllowTargetLock=false must return false instead of deadlocking requiresLock=true");
                    AssertEx.Require(m1 == 0 && !s1 && !r1 && !a1 && d1 == 0f && mn1 == 0f && mx1 == 0f && c1 == 0f,
                        "All out params zeroed when SamAircraftOnly has AllowTargetLock=false");

                    AssertEx.Require(
                        !GuidedOrdnanceBotBridge.TryClassifyHandheldWeapon(
                            61930,
                            out _, out _, out _, out _, out _, out _, out _, out _),
                        "SamAircraftOnly AtHandheld with AllowTargetLock=false must return false");

                    // 49681 Stinger still has AllowTargetLock=true -> still classifies with requiresLock=true!
                    AssertEx.Require(
                        GuidedOrdnanceBotBridge.TryClassifyHandheldWeapon(
                            49681,
                            out _, out var s2, out var r2, out var a2, out _, out _, out _, out _) &&
                        s2 && r2 && a2,
                        "Lock-capable 49681 Stinger still classifies with isSam=true, requiresLock=true, allowTargetLock=true");
                }
                finally
                {
                    GuidedOrdnanceBotBridge.Detach();
                }
            }
        }

        private static void TestStaticBridgeAndModuleContracts()
        {
            var pluginRoot = ResolvePluginRoot();
            var guidedDir = Path.Combine(pluginRoot, "src", "GreenZoneModExtensions", "Modules", "GuidedOrdnance");
            var coreDir = Path.Combine(pluginRoot, "src", "GreenZoneModExtensions", "Core");

            var bridgeTxt = File.ReadAllText(Path.Combine(guidedDir, "GuidedOrdnanceBotBridge.cs"), Encoding.UTF8);
            AssertEx.Require(!bridgeTxt.Contains("HarmonyLib", StringComparison.Ordinal), "GuidedOrdnanceBotBridge has zero Harmony");
            AssertEx.Require(!bridgeTxt.Contains("System.Reflection", StringComparison.Ordinal), "GuidedOrdnanceBotBridge has zero System.Reflection");
            AssertEx.Require(!bridgeTxt.Contains("BindingFlags", StringComparison.Ordinal), "GuidedOrdnanceBotBridge has zero BindingFlags");

            var moduleTxt = File.ReadAllText(Path.Combine(guidedDir, "GuidedOrdnanceModule.cs"), Encoding.UTF8);
            AssertEx.Require(moduleTxt.Contains("GuidedOrdnanceBotBridge.Attach(", StringComparison.Ordinal), "GuidedOrdnanceModule attaches bridge on Initialize");
            AssertEx.Require(moduleTxt.Contains("GuidedOrdnanceBotBridge.Detach(", StringComparison.Ordinal), "GuidedOrdnanceModule detaches bridge on Shutdown");
            AssertEx.Require(moduleTxt.Contains("IDisposable", StringComparison.Ordinal) && moduleTxt.Contains("Dispose()", StringComparison.Ordinal),
                "GuidedOrdnanceModule implements IDisposable -> Shutdown");
            AssertEx.Require(moduleTxt.Contains("if (!isEnabled)", StringComparison.Ordinal),
                "GuidedOrdnanceModule guards Initialize when disabled in config");
            AssertEx.Require(moduleTxt.Contains("SyntheticPlayerGuard.TryResolvePlayerOrBot(", StringComparison.Ordinal),
                "GuidedOrdnanceModule resolves bots in projectile/death callbacks");

            var adapterTxt = File.ReadAllText(Path.Combine(guidedDir, "UnturnedGuidedOrdnanceAdapter.cs"), Encoding.UTF8);
            AssertEx.Require(adapterTxt.Contains("SyntheticPlayerGuard.TryResolvePlayerOrBot(", StringComparison.Ordinal),
                "UnturnedGuidedOrdnanceAdapter resolves bots in GetActiveShooters and ProbeMissileStep");
            AssertEx.Require(adapterTxt.Contains("sp.transportConnection == null || SyntheticPlayerGuard.ShouldExclude(sp)", StringComparison.Ordinal),
                "UnturnedGuidedOrdnanceAdapter guards client RPCs against synthetic players and null transportConnection");

            var guardTxt = File.ReadAllText(Path.Combine(coreDir, "SyntheticPlayerGuard.cs"), Encoding.UTF8);
            AssertEx.Require(guardTxt.Contains("TryResolvePlayerOrBot(", StringComparison.Ordinal),
                "SyntheticPlayerGuard provides TryResolvePlayerOrBot helper");
            AssertEx.Require(guardTxt.Contains("TryResolveRealPlayer(", StringComparison.Ordinal) && guardTxt.Contains("ShouldExclude(", StringComparison.Ordinal),
                "SyntheticPlayerGuard preserves TryResolveRealPlayer and ShouldExclude");

            var hudTransportTxt = File.ReadAllText(Path.Combine(coreDir, "UnturnedCombatHud53095Transport.cs"), Encoding.UTF8);
            AssertEx.Require(hudTransportTxt.Contains("sp.transportConnection == null || SyntheticPlayerGuard.ShouldExclude(sp)", StringComparison.Ordinal),
                "UnturnedCombatHud53095Transport guards against null transportConnection and synthetic players");
        }

        private static string ResolvePluginRoot([CallerFilePath] string sourceFile = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourceFile)!, "..", ".."));

        private sealed class FakeBotBridgeAdapter : IGuidedOrdnanceWorldAdapter
        {
            public bool IsWorldLoaded { get; set; } = true;
            public bool WorldLosClear { get; set; } = true;
            public bool SimulateImmediateProbeHit { get; set; }
            public float FixedRandomValue { get; set; } = 0.5f;

            public List<OrdnanceShooterSnapshot> Shooters { get; } = new();
            public List<TrackedVehicleSnapshot> Vehicles { get; } = new();
            public List<(ulong PlayerId, ushort EffectId, OrdnanceAudioCue Cue)> AudioCues { get; } = new();
            public List<(ulong PlayerId, ushort EffectId)> StoppedAudioCues { get; } = new();
            public List<(ulong PlayerId, HudBracketState State)> HudUpdates { get; } = new();
            public List<ulong> HudClears { get; } = new();
            public List<(ulong PlayerId, string RangeText)> LrfUpdates { get; } = new();
            public List<ulong> LrfClears { get; } = new();
            public List<(ushort EffectId, Vec3 Pos, Vec3 Dir, bool Reliable)> WorldEffects { get; } = new();
            public List<(Vec3 Pos, ulong Instigator, ushort EffectId)> Explosions { get; } = new();
            public List<(ulong PlayerId, string Message)> Notifications { get; } = new();

            public TrackedVehicleSnapshot AddHelicopter(uint instId, ushort assetId, string name, Vec3 pos, ulong pilotId, ulong gunnerId = 0UL)
            {
                var crew = gunnerId != 0UL ? new[] { pilotId, gunnerId } : (pilotId != 0UL ? new[] { pilotId } : Array.Empty<ulong>());
                var v = new TrackedVehicleSnapshot
                {
                    InstanceId = instId,
                    AssetId = assetId,
                    DisplayName = name,
                    Engine = VehicleEngineKind.Helicopter,
                    Position = pos,
                    PilotSteamId = pilotId,
                    CrewSteamIds = crew,
                    HealthFraction01 = 1f
                };
                Vehicles.Add(v);
                return v;
            }

            public OrdnanceShooterSnapshot AddShooter(
                ulong playerId,
                ushort weaponId,
                ushort vehicleId,
                uint vehicleInstId,
                byte seatIndex,
                Vec3 aimOrigin,
                Vec3 aimFwd,
                bool isAds,
                bool isSynthetic)
            {
                var s = new OrdnanceShooterSnapshot
                {
                    PlayerId = playerId,
                    IsAlive = true,
                    IsSyntheticPlayer = isSynthetic,
                    EquippedWeaponId = weaponId,
                    EquippedWeaponIsTurret = vehicleInstId != 0 && weaponId != 0,
                    VehicleAssetId = vehicleId,
                    VehicleInstanceId = vehicleInstId,
                    SeatIndex = seatIndex,
                    HasResolvedSeat = true,
                    IsDriver = vehicleInstId != 0 && seatIndex == 0,
                    AimOrigin = aimOrigin,
                    AimForward = aimFwd,
                    AimUp = Vec3.Up,
                    AimRight = Vec3.Cross(Vec3.Up, aimFwd).Normalized,
                    GuidanceKeyDown = false,
                    IsAimingDownSights = isAds
                };
                Shooters.Add(s);
                return s;
            }

            public IReadOnlyList<OrdnanceShooterSnapshot> GetActiveShooters() => Shooters;
            public IReadOnlyList<TrackedVehicleSnapshot> GetTrackedVehicles() => Vehicles;
            public bool HasWorldLineOfSight(Vec3 from, Vec3 to, uint ignoreSourceVehicleId, uint ignoreTargetVehicleId) => WorldLosClear;
            public Vec3 RaycastAimPoint(Vec3 origin, Vec3 forward, float maxDistanceMeters, uint ignoreVehicleId) =>
                origin + (forward.Normalized * 500f);
            public bool TryRaycastLaserRange(Vec3 origin, Vec3 forward, float maxDistanceMeters, uint ignoreVehicleId, out float distanceMeters)
            {
                distanceMeters = 350f;
                return true;
            }
            public MissileHitResult ProbeMissileStep(Vec3 from, Vec3 to, float radiusMeters, uint ignoreSourceVehicleId, ulong ignoreShooterPlayerId) =>
                SimulateImmediateProbeHit ? new MissileHitResult(true, to, 0U) : new MissileHitResult(false, to, 0U);
            public void TriggerWorldEffect(ushort effectId, Vec3 position, Vec3 direction, float relevantDistance, bool reliable) =>
                WorldEffects.Add((effectId, position, direction, reliable));
            public void TriggerPlayerAudioCue(ulong playerId, ushort effectId, OrdnanceAudioCue cue) =>
                AudioCues.Add((playerId, effectId, cue));
            public void StopPlayerAudioCue(ulong playerId, ushort effectId) =>
                StoppedAudioCues.Add((playerId, effectId));
            public bool UpdateTargetingHud(ulong playerId, HudBracketState state)
            {
                HudUpdates.Add((playerId, state));
                return true;
            }
            public void ClearTargetingHud(ulong playerId) => HudClears.Add(playerId);
            public bool UpdateLaserRangefinderHud(ulong playerId, string rangeText)
            {
                LrfUpdates.Add((playerId, rangeText));
                return true;
            }
            public void ClearLaserRangefinderHud(ulong playerId) => LrfClears.Add(playerId);
            public void TriggerExplosion(Vec3 pos, float r, ulong inst, ushort fxId, float pd, float zd, float vd, float bd, float sd) =>
                Explosions.Add((pos, inst, fxId));
            public void NotifyPlayer(ulong playerId, string message) => Notifications.Add((playerId, message));
            public float NextRandom01() => FixedRandomValue;
        }
    }
}
