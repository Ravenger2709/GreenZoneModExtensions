using System.Collections.Generic;
using GreenZone.ModExtensions.Configuration;
using GreenZone.ModExtensions.Modules.VehicleBallistics;

namespace GreenZone.ModExtensions.Tests
{
    internal static class VehicleBallisticsTests
    {
        public static void RunAll()
        {
            DefaultConfig_HasExpectedMultipliersAndCrewProtection();
            ConfigStore_RoundTripsCustomMultipliersAndSeatExclusions();
            GeneralizedClassifier_ClassifiesNewUnknownModdedAmmoWithoutHardcodedIds();
            GeneralizedClassifier_RespectsTokenBoundaries_NoFalseMatchesOnApacheOrHelicopter();
            AuditFixes_HeatAndYakBNotPenalized_ZisS53AndShturmovayaNotMisclassified_SeparatedBulletProjectileSlots();
            Multipliers_HeMinus20_ApPlus20_SamMinus20ArmorPlus20Air_RpgAndAtgmNoPenalty();
            AmbientScopeContext_OverridesForGuidedSamAtgmAndMortarHe();
            CrewExplosionProtection_ShieldsArmoredCrew_AllowsUnarmoredAndOwnExplosion();
            CrewExplosionProtection_SupportsConfigurableSpallMultiplierMinHealthAndSeatExclusions();
            AuditFixes_SpallCompensatesEngineArmor_CooldownLimitsAutocannonInjuries_GlassCarsExcluded_ApcProtected();
            RootConfig_EnablesVehicleBallisticsByDefaultAndSupportsDisable();
        }

        private static void DefaultConfig_HasExpectedMultipliersAndCrewProtection()
        {
            var cfg = VehicleBallisticsConfig.CreateDefault();
            cfg.Normalize();

            AssertEx.Equal(0.80f, cfg.HeVehicleDamageMultiplier, "Default HE vehicle multiplier = 0.80 (-20%)");
            AssertEx.Equal(1.20f, cfg.ApVehicleDamageMultiplier, "Default AP vehicle multiplier = 1.20 (+20%)");
            AssertEx.Equal(0.80f, cfg.SamArmorDamageMultiplier, "Default SAM armor multiplier = 0.80 (-20%)");
            AssertEx.Equal(1.20f, cfg.SamAircraftDamageMultiplier, "Default SAM aircraft multiplier = 1.20 (+20%)");
            AssertEx.Equal(1.00f, cfg.AtgmVehicleDamageMultiplier, "Default ATGM multiplier = 1.00");
            AssertEx.Equal(1.00f, cfg.RpgVehicleDamageMultiplier, "Default RPG multiplier = 1.00");
            AssertEx.Require(cfg.AutoClassifyExplosiveTurretAmmoAsHe, "Auto HE fallback enabled by default");
            AssertEx.Equal(0, cfg.OverrideApItemIds.Count, "Zero hardcoded AP item IDs");
            AssertEx.Equal(0, cfg.OverrideHeItemIds.Count, "Zero hardcoded HE item IDs");
            AssertEx.Equal(0, cfg.OverrideSamItemIds.Count, "Zero hardcoded SAM item IDs");
            AssertEx.Require(cfg.CrewExplosionProtection.Enabled, "Crew explosion protection enabled by default");
            AssertEx.Require(cfg.CrewExplosionProtection.ProtectOnlyArmoredVehicles, "Armored-only by default");
            AssertEx.Equal(0.0f, cfg.CrewExplosionProtection.CrewExplosionDamageMultiplier, "Zero exterior splash on intact armor by default");
            AssertEx.Equal(20.0f, cfg.CrewExplosionProtection.LowHealthSpallThresholdPercent, "Default low-HP spall threshold = 20%");
            AssertEx.Equal(0.15f, cfg.CrewExplosionProtection.LowHealthCrewExplosionDamageMultiplier, "Default low-HP spall multiplier = 0.15");
            AssertEx.Equal(0.25f, cfg.CrewExplosionProtection.SpallBleedingChance, "Default spall bleeding chance = 0.25");
            AssertEx.Equal(0.15f, cfg.CrewExplosionProtection.SpallBrokenBonesChance, "Default spall broken bones chance = 0.15");
        }

        private static void ConfigStore_RoundTripsCustomMultipliersAndSeatExclusions()
        {
            using var scope = new TempDirectoryScope("veh_ballistics");
            var store = new VehicleBallisticsConfigStore(scope.DirectoryPath, "vehicle-ballistics");
            var cfg = VehicleBallisticsConfig.CreateDefault();
            cfg.HeVehicleDamageMultiplier = 0.75f;
            cfg.ApVehicleDamageMultiplier = 1.30f;
            cfg.SamArmorDamageMultiplier = 0.70f;
            cfg.SamAircraftDamageMultiplier = 1.35f;
            cfg.OverrideApItemIds = new List<ushort> { 60001 };
            cfg.CrewExplosionProtection.CrewExplosionDamageMultiplier = 0.05f;
            cfg.CrewExplosionProtection.LowHealthSpallThresholdPercent = 25f;
            cfg.CrewExplosionProtection.LowHealthCrewExplosionDamageMultiplier = 0.20f;
            cfg.CrewExplosionProtection.SpallBleedingChance = 0.40f;
            cfg.CrewExplosionProtection.SpallBrokenBonesChance = 0.30f;
            cfg.CrewExplosionProtection.ExcludedVehicleIds = new List<ushort> { 47722 };
            cfg.CrewExplosionProtection.ExcludedVehicleSeats = new Dictionary<ushort, List<int>>
            {
                [47718] = new List<int> { 1, 2 }
            };

            store.Save(cfg, null);
            var reloaded = store.LoadOrCreate(null);

            AssertEx.Equal(0.75f, reloaded.HeVehicleDamageMultiplier, "Reloaded HE mult");
            AssertEx.Equal(1.30f, reloaded.ApVehicleDamageMultiplier, "Reloaded AP mult");
            AssertEx.Equal(0.70f, reloaded.SamArmorDamageMultiplier, "Reloaded SAM armor mult");
            AssertEx.Equal(1.35f, reloaded.SamAircraftDamageMultiplier, "Reloaded SAM air mult");
            AssertEx.Equal(1, reloaded.OverrideApItemIds.Count, "Reloaded override AP count");
            AssertEx.Equal((ushort)60001, reloaded.OverrideApItemIds[0], "Reloaded override AP id");
            AssertEx.Equal(0.05f, reloaded.CrewExplosionProtection.CrewExplosionDamageMultiplier, "Reloaded intact crew mult");
            AssertEx.Equal(25f, reloaded.CrewExplosionProtection.LowHealthSpallThresholdPercent, "Reloaded low-HP spall threshold");
            AssertEx.Equal(0.20f, reloaded.CrewExplosionProtection.LowHealthCrewExplosionDamageMultiplier, "Reloaded low-HP spall mult");
            AssertEx.Equal(0.40f, reloaded.CrewExplosionProtection.SpallBleedingChance, "Reloaded spall bleeding chance");
            AssertEx.Equal(0.30f, reloaded.CrewExplosionProtection.SpallBrokenBonesChance, "Reloaded spall broken bones chance");
            AssertEx.Require(reloaded.CrewExplosionProtection.ExcludedVehicleIds.Contains(47722), "Reloaded excluded vehicle");
            AssertEx.Require(reloaded.CrewExplosionProtection.ExcludedVehicleSeats[47718].Contains(2), "Reloaded excluded seat");
        }

        private static void GeneralizedClassifier_ClassifiesNewUnknownModdedAmmoWithoutHardcodedIds()
        {
            var policy = new VehicleBallisticsPolicy(VehicleBallisticsConfig.CreateDefault());

            // Brand-new hypothetical modded 125mm APFSDS (even if Explosive=true for impact sparks!)
            var futureAp = new FiredShotDescriptor(61001, "future_tank_gun", "T-14 Armata 125mm", 61002, "ammo_125mm_apfsds_new", "125mm Vacuum-1 APFSDS", true, true, false);
            AssertEx.Equal(OrdnanceShellCategory.Ap, policy.ClassifyShot(futureAp, BallisticsDamageOriginKind.BulletExplosion), "Brand-new APFSDS classified as AP despite Explosive=true");

            // Brand-new hypothetical Russian APHE shell
            var futureAphe = new FiredShotDescriptor(61003, "tank_gun", "85mm Cannon", 61004, "ammo_85_br365", "85mm Бронебойный ББ снаряд", true, true, false);
            AssertEx.Equal(OrdnanceShellCategory.Ap, policy.ClassifyShot(futureAphe, BallisticsDamageOriginKind.BulletExplosion), "Brand-new Russian AP classified as AP");

            // Brand-new hypothetical modded vehicle explosive turret shell with generic name -> auto HE fallback!
            var futureUnknownExplosiveTurret = new FiredShotDescriptor(61010, "custom_autocannon", "Future 40mm Autocannon", 61011, "custom_box_40mm", "40mm Box", true, true, false);
            AssertEx.Equal(OrdnanceShellCategory.He, policy.ClassifyShot(futureUnknownExplosiveTurret, BallisticsDamageOriginKind.BulletExplosion), "Unknown explosive turret ammo auto-classified as HE");

            // Brand-new hypothetical SAM launcher
            var futureSam = new FiredShotDescriptor(61020, "turret_tor_sam", "Tor-M2 SAM Launcher", 61021, "ammo_9m331", "9M331 ЗУР", true, true, true);
            AssertEx.Equal(OrdnanceShellCategory.Sam, policy.ClassifyShot(futureSam, BallisticsDamageOriginKind.RocketExplosion), "Brand-new SAM classified as SAM");

            // Brand-new hypothetical ATGM
            var futureAtgm = new FiredShotDescriptor(61030, "turret_kornet", "Kornet-EM ATGM", 61031, "ammo_9m133", "9M133 ПТУР Корнет", true, true, true);
            AssertEx.Equal(OrdnanceShellCategory.Atgm, policy.ClassifyShot(futureAtgm, BallisticsDamageOriginKind.RocketExplosion), "Brand-new ATGM classified as ATGM");

            // Unguided handheld RPG
            var rpg = new FiredShotDescriptor(28020, "Rpg-7", "Гранатомет РПГ-7в", 28021, "Rpg-7_Rocket", "Ракета к РПГ-7в", false, false, true);
            AssertEx.Equal(OrdnanceShellCategory.Rpg, policy.ClassifyShot(rpg, BallisticsDamageOriginKind.RocketExplosion), "RPG classified as RPG");

            // Regular infantry rifle -> Neutral (never touched!)
            var rifle = new FiredShotDescriptor(13300, "ak74m", "AK-74M", 13310, "mag_545", "5.45x39 Magazine", false, false, false);
            AssertEx.Equal(OrdnanceShellCategory.Neutral, policy.ClassifyShot(rifle, BallisticsDamageOriginKind.UseableGun), "Infantry rifle stays Neutral");
        }

        private static void GeneralizedClassifier_RespectsTokenBoundaries_NoFalseMatchesOnApacheOrHelicopter()
        {
            var policy = new VehicleBallisticsPolicy(VehicleBallisticsConfig.CreateDefault());

            // "Apache" contains "ap" and "Helicopter" contains "he" — must NOT false-match AP or HE!
            var nonExplosiveMg = new FiredShotDescriptor(
                62001, "apache_door_mg", "AH-64D Apache Helicopter Door MG",
                62002, "box_762_shell", "7.62mm Belt",
                true, false, false);
            AssertEx.Equal(OrdnanceShellCategory.Neutral, policy.ClassifyShot(nonExplosiveMg, BallisticsDamageOriginKind.UseableGun), "No false AP/HE match on Apache/Helicopter/Shell");
        }

        private static void AuditFixes_HeatAndYakBNotPenalized_ZisS53AndShturmovayaNotMisclassified_SeparatedBulletProjectileSlots()
        {
            var policy = new VehicleBallisticsPolicy(VehicleBallisticsConfig.CreateDefault());

            // P1-2: 125mm 3BK29 HEAT-FS (49540, Explosive=true) MUST classify as Heat (1.00x), NOT HE (0.80x)!
            var heat125 = new FiredShotDescriptor(31016, "2a46m2_125mm", "125mm 2A46M-2", 49540, "ammo_crate_125mm_heat", "125mm 3BK29 HEAT-FS", true, true, false);
            var heatEval = policy.EvaluateVehicleDamage(2350, heat125, BallisticsDamageOriginKind.BulletExplosion, "CAR", true);
            AssertEx.Equal(OrdnanceShellCategory.Heat, heatEval.Category, "P1-2: 3BK29 HEAT-FS classified as Heat");
            AssertEx.Equal((ushort)2350, heatEval.AdjustedDamage, "P1-2: 3BK29 HEAT-FS takes 1.00x (no HE penalty)");

            var heat120 = new FiredShotDescriptor(49460, "m256_120mm", "120mm M256", 18998, "ammo_crate_120mm_m830a1_heat", "120mm M830A1 HEAT-MP", true, true, false);
            AssertEx.Equal(OrdnanceShellCategory.Heat, policy.ClassifyShot(heat120, BallisticsDamageOriginKind.BulletExplosion), "P1-2: 120mm M830A1 HEAT classified as Heat");

            // P1-2: Mi-24V YakB-12.7mm (55824, Explosive=true for dust VFX) MUST stay Neutral (1.00x), NOT HE (0.80x)!
            var yakb = new FiredShotDescriptor(55823, "yakb_127", "ЯкБ-12,7 12.7mm", 55824, "ammo_box_yakb_127", "Лента ЯкБ-12,7", true, true, false);
            var yakbEval = policy.EvaluateVehicleDamage(40, yakb, BallisticsDamageOriginKind.BulletExplosion, "CAR", true);
            AssertEx.Equal(OrdnanceShellCategory.Neutral, yakbEval.Category, "P1-2: YakB-12.7 excluded from AutoClassifyExplosiveTurretAmmoAsHe");
            AssertEx.Equal((ushort)40, yakbEval.AdjustedDamage, "P1-2: YakB-12.7 deals 1.00x without HE penalty");

            // P1-3: T-34-85 "ZiS-S-53" must NOT false-match "s-5" as HE; "Штурмовая винтовка" must NOT false-match "штурм" as ATGM!
            var t34Ap = new FiredShotDescriptor(49422, "zis_s53_85mm", "85mm ZiS-S-53", 49520, "ammo_85mm_br365", "85mm BR-365 APHE", true, true, false);
            AssertEx.Equal(OrdnanceShellCategory.Ap, policy.ClassifyShot(t34Ap, BallisticsDamageOriginKind.BulletExplosion), "P1-3: ZiS-S-53 APHE classified as AP");
            var t34Generic = new FiredShotDescriptor(49422, "zis_s53_85mm", "85mm ZiS-S-53", 49521, "ammo_85mm_solid", "85mm Solid Shot", true, false, false);
            AssertEx.Equal(OrdnanceShellCategory.Neutral, policy.ClassifyShot(t34Generic, BallisticsDamageOriginKind.UseableGun), "P1-3: ZiS-S-53 never false-matches 's-5' as HE");

            var assaultRifle = new FiredShotDescriptor(13301, "ak12_rifle", "Штурмовая винтовка АК-12", 13310, "mag_545", "Магазин 5.45", false, false, false);
            AssertEx.Equal(OrdnanceShellCategory.Neutral, policy.ClassifyShot(assaultRifle, BallisticsDamageOriginKind.UseableGun), "P1-3: Штурмовая винтовка never false-matches 'штурм' as ATGM");

            // Real S-5K, 9M114 Штурм-В, 3BM42, AIM-9M MUST still match!
            var s5k = new FiredShotDescriptor(55832, "ub32_s5", "S-5K Rocket Pod", 55833, "ammo_s5k", "57mm S-5K NAR", true, true, true);
            AssertEx.Equal(OrdnanceShellCategory.He, policy.ClassifyShot(s5k, BallisticsDamageOriginKind.RocketExplosion), "P1-3: Real S-5K NAR still matches HE");
            var shturmRu = new FiredShotDescriptor(55834, "turret_shturm", "ПТРК 9М114 Штурм-В", 55835, "ammo_shturm", "Ракета Штурм-В", true, true, true);
            AssertEx.Equal(OrdnanceShellCategory.Atgm, policy.ClassifyShot(shturmRu, BallisticsDamageOriginKind.RocketExplosion), "P1-3: Real Штурм-В still matches ATGM");
            var aim9m = new FiredShotDescriptor(49706, "turret_aim9m", "AIM-9M Sidewinder", 49710, "ammo_tube_aim9m_sidewinder", "AIM-9M", true, true, true);
            AssertEx.Equal(OrdnanceShellCategory.Sam, policy.ClassifyShot(aim9m, BallisticsDamageOriginKind.RocketExplosion), "P1-3: Real AIM-9M still matches SAM");

            // P1-E: Russian Mk 19 "40-мм автоматический гранатомёт Mk 19" + M430 HEDP MUST classify as HE (-20%), NOT RPG!
            var mk19Ru = new FiredShotDescriptor(49704, "turret_mk19_40mm", "40-мм автоматический гранатомёт Mk 19", 49570, "ammo_box_mk19_40mm", "Лента 40-мм Mk19 M430 HEDP", true, true, false);
            var mk19Eval = policy.EvaluateVehicleDamage(56, mk19Ru, BallisticsDamageOriginKind.BulletExplosion, "CAR", true);
            AssertEx.Equal(OrdnanceShellCategory.He, mk19Eval.Category, "P1-E: Russian Mk 19 grenade launcher classifies as HE, NOT RPG");
            AssertEx.Equal((ushort)45, mk19Eval.AdjustedDamage, "P1-E: Russian Mk 19 M430 HEDP gets -20% HE scaling (56 -> 45)");

            // P2: EN & RU M203 M406 40mm underbarrel grenades MUST BOTH classify as HE!
            var m203En = new FiredShotDescriptor(49621, "m4_m203_gl", "M203 40mm Grenade Launcher", 49622, "m406_he", "40x46mm M406 HE Grenade", false, true, true);
            var m203Ru = new FiredShotDescriptor(49621, "m4_m203_gl", "Подствольный гранатомёт M203", 49622, "m406_ru", "Граната 40x46мм M406 ОФ (M203)", false, true, true);
            AssertEx.Equal(OrdnanceShellCategory.He, policy.ClassifyShot(m203En, BallisticsDamageOriginKind.RocketExplosion), "P2: EN M203 M406 classifies as HE");
            AssertEx.Equal(OrdnanceShellCategory.He, policy.ClassifyShot(m203Ru, BallisticsDamageOriginKind.RocketExplosion), "P2: RU M203 M406 classifies as HE");

            var gp25Ru = new FiredShotDescriptor(49611, "ak74_gp25_gl", "Подствольный гранатомёт ГП-25", 49612, "vog25", "Граната ВОГ-25", false, true, true);
            AssertEx.Equal(OrdnanceShellCategory.He, policy.ClassifyShot(gp25Ru, BallisticsDamageOriginKind.RocketExplosion), "P1-E: Russian UBGL ГП-25 classifies as HE, NOT RPG");

            var rpgNoHyphen = new FiredShotDescriptor(28020, "RPG7", "РПГ7", 28021, "PG7V", "ПГ-7В", false, false, true);
            AssertEx.Equal(OrdnanceShellCategory.Rpg, policy.ClassifyShot(rpgNoHyphen, BallisticsDamageOriginKind.RocketExplosion), "P1-E: RPG7 without hyphen still classifies as RPG");

            // P1-4: Switching from NAR rockets (HE 0.80x) to AP cannon (AP 1.20x) via V MUST NOT overwrite in-flight rocket multiplier!
            const ulong pilotId = 76561198000055555UL;
            var apCannon = new FiredShotDescriptor(55830, "gsh30_2k", "30mm GSh-30-2K", 49510, "ammo_30mm_ap", "30mm AP-T", true, false, false);
            policy.RecordProjectileShot(pilotId, s5k, nowSeconds: 10d);
            policy.RecordBulletShot(pilotId, apCannon, nowSeconds: 10.2d);

            AssertEx.Require(policy.TryGetRecentShot(pilotId, BallisticsDamageOriginKind.RocketExplosion, 11d, out var resolvedRocket), "Rocket shot retained separately");
            AssertEx.Equal(OrdnanceShellCategory.He, policy.EvaluateVehicleDamage(100, resolvedRocket, BallisticsDamageOriginKind.RocketExplosion, "CAR", true).Category,
                "P1-4: In-flight NAR keeps HE (0.80x) after switching to AP cannon");
            AssertEx.Require(policy.TryGetRecentShot(pilotId, BallisticsDamageOriginKind.UseableGun, 11d, out var resolvedBullet), "Bullet shot retained separately");
            AssertEx.Equal(OrdnanceShellCategory.Ap, policy.EvaluateVehicleDamage(100, resolvedBullet, BallisticsDamageOriginKind.UseableGun, "CAR", true).Category,
                "P1-4: AP cannon bullet gets AP (1.20x)");
        }

        private static void AuditFixes_SpallCompensatesEngineArmor_CooldownLimitsAutocannonInjuries_GlassCarsExcluded_ApcProtected()
        {
            // P0-2 & P1-A: Full ComputeCompensatedCrewDamage matrix (real Player.ApplyExplosionDamage IL + non-explosion caps!)
            const float timesT90 = 0.06f * 0.85f * 0.70f;
            var compensated = VehicleBallisticsPolicy.ComputeCompensatedCrewDamage(160f, timesT90, passengerExplosionArmor: 0.06f, targetMultiplier: 0.15f);
            var effectiveHp = (int)System.Math.Floor(compensated * timesT90);
            AssertEx.Require(effectiveHp >= 10 && effectiveHp <= 24,
                $"P0-2: T-90 compensated spall yields ~14 HP (actual={effectiveHp})");

            // P1-A: Direct non-explosion paths where times > passengerExplosionArmor MUST NOT over-amplify to 200 or 400 HP!
            var directHalf = VehicleBallisticsPolicy.ComputeCompensatedCrewDamage(160f, 0.50f, passengerExplosionArmor: 0.06f, targetMultiplier: 0.15f);
            AssertEx.Equal(12, (int)System.Math.Floor(directHalf * 0.50f), "P1-A: times=0.50 yields 12 HP (never 200)");
            var directFull = VehicleBallisticsPolicy.ComputeCompensatedCrewDamage(160f, 1.00f, passengerExplosionArmor: 0.06f, targetMultiplier: 0.15f);
            AssertEx.Equal(24, (int)System.Math.Floor(directFull * 1.00f), "P1-A: times=1.00 yields 24 HP (never 400)");

            // P1-A: Tiny real positive times (0.005) still guarantees Floor >= 1 HP; zero/negative/NaN returns 0!
            var tinyComp = VehicleBallisticsPolicy.ComputeCompensatedCrewDamage(5f, 0.005f, passengerExplosionArmor: 0.06f, targetMultiplier: 0.15f);
            AssertEx.Require((int)System.Math.Floor(tinyComp * 0.005f) >= 1, "P1-A: times=0.005 still yields >= 1 HP");
            AssertEx.Equal(0f, VehicleBallisticsPolicy.ComputeCompensatedCrewDamage(5f, 0f, 0.06f, 0.15f), "P1-A: times=0 yields 0");
            AssertEx.Equal(0f, VehicleBallisticsPolicy.ComputeCompensatedCrewDamage(5f, -0.5f, 0.06f, 0.15f), "P1-A: negative times yields 0");
            AssertEx.Equal(0f, VehicleBallisticsPolicy.ComputeCompensatedCrewDamage(5f, float.NaN, 0.06f, 0.15f), "P1-A: NaN times yields 0");

            // P1-B: Cooldown starts on EVERY permitted spall roll attempt — including a MISS!
            var policy = new VehicleBallisticsPolicy(VehicleBallisticsConfig.CreateDefault());
            const ulong crewPlayer = 76561198000066666UL;
            var missAt100 = policy.EvaluateCrewExplosionProtection(18995, true, false, 15f, 0, "SPLASH", bleedingRoll: 0.90, brokenBonesRoll: 0.90, playerId: crewPlayer, nowSeconds: 100.0);
            AssertEx.Require(!missAt100.InflictBleeding && !missAt100.InflictBrokenBones, "High roll misses injury");
            var burstInsideCd = policy.EvaluateCrewExplosionProtection(18995, true, false, 14.5f, 0, "SPLASH", bleedingRoll: 0.01, brokenBonesRoll: 0.01, playerId: crewPlayer, nowSeconds: 100.04);
            AssertEx.Require(!burstInsideCd.InflictBleeding && !burstInsideCd.InflictBrokenBones, "P1-B: Cooldown applies even after a miss (prevents 25 rolls/sec)");
            var hitAfterCd = policy.EvaluateCrewExplosionProtection(18995, true, false, 13f, 0, "SPLASH", bleedingRoll: 0.01, brokenBonesRoll: 0.01, playerId: crewPlayer, nowSeconds: 101.5);
            AssertEx.Require(hitAfterCd.InflictBleeding && hitAfterCd.InflictBrokenBones, "P1-B: After 1.25s cooldown expires, spall injury roll succeeds");

            // P1-H: Unknown seatIndex (< 0) MUST return Unprotected (never silently grant immunity)!
            AssertEx.Require(!policy.EvaluateCrewExplosionProtection(18995, true, false, 100f, seatIndex: -1, "SPLASH").IsProtected,
                "P1-H: Unconfirmed seatIndex=-1 returns Unprotected");

            // P0-B: Exact v1 JSON produced by commit 2446ba9f0 migrates cleanly to v2 without losing any of the 26 exterior seats or operator overrides!
            using (var v1Scope = new TempDirectoryScope("veh_ballistics_v1_mig"))
            {
                var store = new VehicleBallisticsConfigStore(v1Scope.DirectoryPath, "vehicle-ballistics");
                var dir = System.IO.Path.GetDirectoryName(store.ConfigFilePath)!;
                System.IO.Directory.CreateDirectory(dir);
                var legacyV1Json =
                    "{\n" +
                    "  \"schemaVersion\": 1,\n" +
                    "  \"heVehicleDamageMultiplier\": 0.72,\n" +
                    "  \"rpgKeywords\": [\"rpg\", \"гранатомёт\"],\n" +
                    "  \"overrideApItemIds\": [60001],\n" +
                    "  \"crewExplosionProtection\": {\n" +
                    "    \"enabled\": true,\n" +
                    "    \"excludedVehicleIds\": [],\n" +
                    "    \"excludedVehicleSeats\": {}\n" +
                    "  }\n" +
                    "}\n";
                System.IO.File.WriteAllText(store.ConfigFilePath, legacyV1Json);
                var migrated = store.LoadOrCreate(new RecordingHost(v1Scope.DirectoryPath));
                AssertEx.Equal(VehicleBallisticsConfig.CurrentSchemaVersion, migrated.SchemaVersion, "P0-B: Migrated v1 -> current schemaVersion (3)");
                AssertEx.Require(System.IO.File.Exists(store.ConfigFilePath + ".v1.bak"), "P0-B: v1 backup written");
                AssertEx.Equal(0.72f, migrated.HeVehicleDamageMultiplier, "P0-B: Custom operator HE multiplier preserved");
                AssertEx.Require(migrated.OverrideApItemIds.Contains(60001), "P0-B: Custom operator overrideApItemIds preserved");
                AssertEx.Require(!migrated.RpgKeywords.Contains("гранатомёт"), "P0-B/P1-E: Generic Russian 'гранатомёт' stripped on migration");

                var migPolicy = new VehicleBallisticsPolicy(migrated);
                AssertEx.Require(!migPolicy.EvaluateCrewExplosionProtection(18994, true, false, 100f, 10, "SPLASH").IsProtected, "P0-B: BMP-3 seat 10 excluded after v1 migration");
                AssertEx.Require(!migPolicy.EvaluateCrewExplosionProtection(403, true, false, 100f, 7, "SPLASH").IsProtected, "P0-B: BTR-90 seat 7 excluded after v1 migration");
                AssertEx.Require(!migPolicy.EvaluateCrewExplosionProtection(47715, true, false, 100f, 2, "SPLASH").IsProtected, "P0-B: T-55 seat 2 excluded after v1 migration");
                AssertEx.Require(!migPolicy.EvaluateCrewExplosionProtection(4400, true, false, 100f, 1, "SPLASH").IsProtected, "P0-B: BRDM-2 KShM seat 1 excluded after v1 migration");
                AssertEx.Require(!migPolicy.EvaluateCrewExplosionProtection(47719, true, false, 100f, 1, "SPLASH").IsProtected, "P0-B: MT-LB ZU-23 seat 1 excluded after v1 migration");
                AssertEx.Require(!migPolicy.EvaluateCrewExplosionProtection(4406, true, false, 100f, 4, "SPLASH").IsProtected, "P0-B: UH-1Y seat 4 excluded after v1 migration");
                AssertEx.Require(!migPolicy.EvaluateCrewExplosionProtection(47728, true, false, 100f, 2, "SPLASH", vehicleHatchOpen: true).IsProtected, "P0-B: Stryker MC open seat 2 excluded after v1 migration");
                AssertEx.Require(!migPolicy.EvaluateCrewExplosionProtection(21210, true, false, 100f, 0, "SPLASH", vehicleAssetName: "TigrM_PKM", vehicleDisplayName: "TigrM").IsProtected, "P0-B: TigrM excluded after v1 migration");
                AssertEx.Require(!migPolicy.EvaluateCrewExplosionProtection(6201, true, false, 100f, 0, "SPLASH", vehicleAssetName: "Partizan-M", vehicleDisplayName: "Partizan-M").IsProtected, "P0-B: Partizan-M excluded after v1 migration");
                AssertEx.Require(migrated.HeKeywords.Contains("m406"), "P2: m406 merged into HeKeywords on v1 migration");
            }

            // P2: Legacy JSON omitting schemaVersion entirely defaults to v1 and runs full v1 -> v2 migration!
            using (var noVerScope = new TempDirectoryScope("veh_ballistics_nover_mig"))
            {
                var store = new VehicleBallisticsConfigStore(noVerScope.DirectoryPath, "vehicle-ballistics");
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);
                File.WriteAllText(store.ConfigFilePath, "{\"heVehicleDamageMultiplier\": 0.77, \"crewExplosionProtection\": {\"enabled\": true, \"excludedVehicleIds\": [], \"excludedVehicleSeats\": {}}}");
                var migrated = store.LoadOrCreate(new RecordingHost(noVerScope.DirectoryPath));
                AssertEx.Equal(VehicleBallisticsConfig.CurrentSchemaVersion, migrated.SchemaVersion, "P2: Missing schemaVersion defaults to v1 and migrates to v3");
                AssertEx.Equal(0.77f, migrated.HeVehicleDamageMultiplier, "P2: Custom HE multiplier preserved on missing-version migration");
                AssertEx.Require(migrated.CrewExplosionProtection.ExcludedVehicleSeats.ContainsKey(18994), "P2: Exterior seats backfilled on missing-version migration");
                AssertEx.Require(migrated.CrewExplosionProtection.ExcludedVehicleSeats.ContainsKey(19002), "P1-2: Abrams 19002 Seat 3 backfilled on missing-version migration");
                AssertEx.Require(migrated.HeKeywords.Contains("m406"), "P2: m406 present on missing-version migration");
            }

            // P1-2: Existing v2 JSON migrates non-destructively to v3, adding M1A2 SEP Abrams 19002 Seat 3 while preserving custom seats!
            using (var v2Scope = new TempDirectoryScope("veh_ballistics_v2_to_v3"))
            {
                var store = new VehicleBallisticsConfigStore(v2Scope.DirectoryPath, "vehicle-ballistics");
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);
                var v2Json =
                    "{\n" +
                    "  \"schemaVersion\": 2,\n" +
                    "  \"heVehicleDamageMultiplier\": 0.75,\n" +
                    "  \"crewExplosionProtection\": {\n" +
                    "    \"enabled\": true,\n" +
                    "    \"excludedVehicleSeats\": {\n" +
                    "      \"55555\": [1, 2]\n" +
                    "    }\n" +
                    "  }\n" +
                    "}\n";
                File.WriteAllText(store.ConfigFilePath, v2Json);

                var migrated = store.LoadOrCreate(new RecordingHost(v2Scope.DirectoryPath));
                AssertEx.Equal(VehicleBallisticsConfig.CurrentSchemaVersion, migrated.SchemaVersion, "P1-2: VehicleBallistics migrated v2 -> v4");
                AssertEx.Require(migrated.CrewExplosionProtection.ExcludedVehicleSeats.ContainsKey(47737) &&
                                 migrated.CrewExplosionProtection.ExcludedVehicleSeats[47737].Contains(4) &&
                                 migrated.CrewExplosionProtection.ExcludedVehicleSeats[47737].Contains(7),
                    "v35: UH-1H Huey Gunship (47737) open cabin Seats 4..7 backfilled on migration");
                AssertEx.Require(File.Exists(store.ConfigFilePath + ".v2.bak"), "P1-2: .v2.bak written");
                AssertEx.Equal(0.75f, migrated.HeVehicleDamageMultiplier, "P1-2: Custom HE multiplier preserved");
                AssertEx.Require(migrated.CrewExplosionProtection.ExcludedVehicleSeats.ContainsKey(55555), "P1-2: Operator custom seat exclusion preserved");
                AssertEx.Require(migrated.CrewExplosionProtection.ExcludedVehicleSeats.ContainsKey(19002) &&
                                 migrated.CrewExplosionProtection.ExcludedVehicleSeats[19002].Contains(3),
                    "P1-2: M1A2 Abrams (19002) open-hatch Seat 3 backfilled on v2->v3 migration");
                AssertEx.Require(migrated.CrewExplosionProtection.ExcludedVehicleSeats.ContainsKey(5802) &&
                                 migrated.CrewExplosionProtection.ExcludedVehicleSeats[5802].Contains(2),
                    "P1-2: LAV-25 (5802) open-hatch Seat 2 backfilled on v2->v3 migration");
                AssertEx.Require(migrated.CrewExplosionProtection.ExcludedVehicleSeats.ContainsKey(4406) &&
                                 migrated.CrewExplosionProtection.ExcludedVehicleSeats[4406].Contains(1),
                    "P1-2: UH-1Y Venom (4406) exterior Seat 1 backfilled on v2->v3 migration");

                var migPolicy = new VehicleBallisticsPolicy(migrated);
                AssertEx.Require(!migPolicy.EvaluateCrewExplosionProtection(19002, true, false, 100f, seatIndex: 3, "SPLASH").IsProtected,
                    "P1-2: Abrams Seat 3 unprotected after v2->v3 migration");
                AssertEx.Require(migPolicy.EvaluateCrewExplosionProtection(19002, true, false, 100f, seatIndex: 0, "SPLASH").IsProtected,
                    "P1-2: Abrams Seat 0 remains shielded after v2->v3 migration");
            }

            // P1-2 backup failure safety for VehicleBallistics v2 -> v3
            using (var v2Fail = new TempDirectoryScope("veh_ballistics_v2_bakfail"))
            {
                var store = new VehicleBallisticsConfigStore(v2Fail.DirectoryPath, "vehicle-ballistics");
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);
                var origV2 = "{\"schemaVersion\":2,\"heVehicleDamageMultiplier\":0.75}";
                File.WriteAllText(store.ConfigFilePath, origV2);
                Directory.CreateDirectory(store.ConfigFilePath + ".v2.bak");

                var loaded = store.LoadOrCreate(new RecordingHost(v2Fail.DirectoryPath));
                AssertEx.Equal(2, loaded.SchemaVersion, "P1-2: Backup failure aborts VehicleBallistics v2->v3 migration");
                AssertEx.Equal(origV2, File.ReadAllText(store.ConfigFilePath), "P1-2: Original v2 file untouched on backup failure");
            }

            // P0-3 & User armor policy: Glass-window cars (Tigr, HMMWV, SUV, Vodnik, MRAP, M-ATV, BTR-40) -> NO crew shield!
            foreach (var (id, name) in new (ushort, string)[]
            {
                (47731, "GAZ-233014 Tigr"), (18998, "GAZ-2330 Tigr Kord"), (33013, "HMMWV CROWS"),
                (47733, "HMMWV M1025"), (47736, "HMMWV Avenger"), (47712, "Armored SUV"),
                (401, "Vodnik BPPU"), (47714, "Vodnik KPVT"), (33018, "MRAP Cougar"),
                (33017, "Oshkosh M-ATV"), (47739, "BTR-40 DShKM"), (60999, "Future Custom Humvee 2027")
            })
            {
                var d = policy.EvaluateCrewExplosionProtection(id, true, false, 100f, 0, "SPLASH", vehicleAssetName: name, vehicleDisplayName: name);
                AssertEx.Require(!d.IsProtected, $"Glass-window / light armored car '{name}' ({id}) must NOT have crew explosion shield");
            }

            // Real APCs / BRDM / M1117 / BTR / Stryker / Tanks -> PROTECTED inside hull!
            foreach (var (id, name) in new (ushort, string)[]
            {
                (33043, "M1117 ASV"), (4401, "BRDM-2"), (402, "BTR-60PB"), (403, "BTR-90"),
                (5621, "Stryker ICV"), (47728, "Stryker MC"), (18994, "BMP-3"), (18995, "T-90")
            })
            {
                var d = policy.EvaluateCrewExplosionProtection(id, true, false, 100f, 0, "SPLASH", vehicleAssetName: name, vehicleDisplayName: name);
                AssertEx.Require(d.IsProtected && d.ShouldBlock, $"Enclosed APC/IFV/Tank '{name}' ({id}) interior seat 0 MUST be shielded");
            }

            // Exterior / open seats on protected armor MUST NOT be shielded!
            AssertEx.Require(!policy.EvaluateCrewExplosionProtection(18994, true, false, 100f, 10, "SPLASH").IsProtected, "BMP-3 exterior roof seat 10 unprotected");
            AssertEx.Require(!policy.EvaluateCrewExplosionProtection(403, true, false, 100f, 7, "SPLASH").IsProtected, "BTR-90 exterior roof seat 7 unprotected");
            AssertEx.Require(!policy.EvaluateCrewExplosionProtection(47715, true, false, 100f, 2, "SPLASH").IsProtected, "T-55 open commander hatch seat 2 unprotected");
            AssertEx.Require(!policy.EvaluateCrewExplosionProtection(4400, true, false, 100f, 1, "SPLASH").IsProtected, "BRDM-2 KShM exterior gunner seat 1 unprotected");
            AssertEx.Require(!policy.EvaluateCrewExplosionProtection(47719, true, false, 100f, 1, "SPLASH").IsProtected, "MT-LB ZU-23 open AA seat 1 unprotected");
            AssertEx.Require(!policy.EvaluateCrewExplosionProtection(4406, true, false, 100f, 4, "SPLASH").IsProtected, "UH-1Y open door seat 4 unprotected");
            AssertEx.Require(policy.EvaluateCrewExplosionProtection(4406, true, false, 100f, 0, "SPLASH").IsProtected, "UH-1Y pilot seat 0 protected");

            // Stryker M1129 MC Seat 2: protected when roof doors CLOSED, unprotected when OPEN!
            AssertEx.Require(!policy.EvaluateCrewExplosionProtection(47728, true, false, 100f, 2, "SPLASH", vehicleHatchOpen: true).IsProtected,
                "Stryker M1129 mortar seat 2 unprotected when roof doors are OPEN");
            AssertEx.Require(policy.EvaluateCrewExplosionProtection(47728, true, false, 100f, 2, "SPLASH", vehicleHatchOpen: false).IsProtected,
                "Stryker M1129 mortar seat 2 protected when roof doors are CLOSED");
        }

        private static void Multipliers_HeMinus20_ApPlus20_SamMinus20ArmorPlus20Air_RpgAndAtgmNoPenalty()
        {
            var policy = new VehicleBallisticsPolicy(VehicleBallisticsConfig.CreateDefault());

            var heShot = new FiredShotDescriptor(15455, "turret_2a42", "30mm 2A42", 11938, "ammo_box_2a42_he", "30mm HE-I", true, true, false);
            var heEval = policy.EvaluateVehicleDamage(100, heShot, BallisticsDamageOriginKind.BulletExplosion, "CAR", true);
            AssertEx.Equal(OrdnanceShellCategory.He, heEval.Category, "HE category");
            AssertEx.Equal((ushort)80, heEval.AdjustedDamage, "HE deals -20% (100 -> 80) to vehicle");

            var apShot = new FiredShotDescriptor(15455, "turret_2a42", "30mm 2A42", 49510, "ammo_box_2a42_ap", "30mm AP-T", true, false, false);
            var apEval = policy.EvaluateVehicleDamage(100, apShot, BallisticsDamageOriginKind.UseableGun, "CAR", true);
            AssertEx.Equal(OrdnanceShellCategory.Ap, apEval.Category, "AP category");
            AssertEx.Equal((ushort)120, apEval.AdjustedDamage, "AP deals +20% (100 -> 120) to vehicle");

            var samShot = new FiredShotDescriptor(49443, "tunguska_9m311_sam", "9M311 SAM", 49556, "ammo_tube_9m311", "9M311 SAM", true, true, true);
            var samVsTank = policy.EvaluateVehicleDamage(1000, samShot, BallisticsDamageOriginKind.RocketExplosion, "CAR", true);
            AssertEx.Equal((ushort)800, samVsTank.AdjustedDamage, "SAM deals -20% (1000 -> 800) to ground armor");

            var samVsHeli = policy.EvaluateVehicleDamage(1000, samShot, BallisticsDamageOriginKind.RocketExplosion, "HELICOPTER", true);
            AssertEx.Equal((ushort)1200, samVsHeli.AdjustedDamage, "SAM deals +20% (1000 -> 1200) to helicopter");

            var samVsPlane = policy.EvaluateVehicleDamage(1000, samShot, BallisticsDamageOriginKind.RocketExplosion, "PLANE", true);
            AssertEx.Equal((ushort)1200, samVsPlane.AdjustedDamage, "SAM deals +20% (1000 -> 1200) to plane");

            var rpgShot = new FiredShotDescriptor(28020, "Rpg-7", "RPG-7v", 28021, "Rpg-7_Rocket", "PG-7V", false, false, true);
            var rpgVsTank = policy.EvaluateVehicleDamage(2200, rpgShot, BallisticsDamageOriginKind.RocketExplosion, "CAR", true);
            AssertEx.Equal((ushort)2200, rpgVsTank.AdjustedDamage, "RPG deals full 100% damage with zero penalty");

            var atgmShot = new FiredShotDescriptor(49705, "turret_agm114_hellfire", "Hellfire ATGM", 49568, "ammo_hellfire", "AGM-114K", true, true, true);
            var atgmVsTank = policy.EvaluateVehicleDamage(4500, atgmShot, BallisticsDamageOriginKind.RocketExplosion, "CAR", true);
            AssertEx.Equal((ushort)4500, atgmVsTank.AdjustedDamage, "ATGM deals full 100% damage with zero penalty");
        }

        private static void AmbientScopeContext_OverridesForGuidedSamAtgmAndMortarHe()
        {
            var policy = new VehicleBallisticsPolicy(VehicleBallisticsConfig.CreateDefault());

            OrdnanceBallisticsScopeContext.Execute(OrdnanceShellCategory.Sam, () =>
            {
                var vsHeli = policy.EvaluateVehicleDamage(1500, FiredShotDescriptor.Empty, BallisticsDamageOriginKind.Other, "HELICOPTER", true);
                var vsTank = policy.EvaluateVehicleDamage(1500, FiredShotDescriptor.Empty, BallisticsDamageOriginKind.Other, "CAR", true);
                AssertEx.Equal((ushort)1800, vsHeli.AdjustedDamage, "Guided SAM scope +20% vs helicopter");
                AssertEx.Equal((ushort)1200, vsTank.AdjustedDamage, "Guided SAM scope -20% vs ground armor");
            });

            OrdnanceBallisticsScopeContext.Execute(OrdnanceShellCategory.He, () =>
            {
                var mortarVsTank = policy.EvaluateVehicleDamage(1200, FiredShotDescriptor.Empty, BallisticsDamageOriginKind.Other, "CAR", true);
                AssertEx.Equal((ushort)960, mortarVsTank.AdjustedDamage, "Mortar HE scope -20% vs armor");
            });

            OrdnanceBallisticsScopeContext.Execute(OrdnanceShellCategory.Atgm, () =>
            {
                var atgmVsTank = policy.EvaluateVehicleDamage(4200, FiredShotDescriptor.Empty, BallisticsDamageOriginKind.Other, "CAR", true);
                AssertEx.Equal((ushort)4200, atgmVsTank.AdjustedDamage, "Guided ATGM scope 100% vs armor");
            });
        }

        private static void CrewExplosionProtection_ShieldsArmoredCrew_AllowsUnarmoredAndOwnExplosion()
        {
            var policy = new VehicleBallisticsPolicy(VehicleBallisticsConfig.CreateDefault());

            // Seated inside intact armored tank (19002 Abrams) hit by HE splash / missile / grenade / C4 / nearby car explosion
            foreach (var cause in new[] { "SPLASH", "MISSILE", "GRENADE", "CHARGE", "LANDMINE", "VEHICLE" })
            {
                var d = policy.EvaluateCrewExplosionProtection(19002, vehicleIsArmored: true, vehicleIsDestroyed: false, vehicleHealthPercent: 85f, seatIndex: 0, deathCauseName: cause);
                AssertEx.Require(d.IsProtected && d.ShouldBlock, $"Armored crew shielded from exterior {cause}");
            }

            // Direct bullet through open hatch/window (GUN) is NOT blocked by explosion protection
            var gunHit = policy.EvaluateCrewExplosionProtection(19002, true, false, 85f, 0, "GUN");
            AssertEx.Require(!gunHit.IsProtected, "Direct GUN hit is not blocked by explosion protection");

            // Own vehicle destroyed/exploded -> crew is NOT shielded (dies when tank blows up!)
            var ownExplode = policy.EvaluateCrewExplosionProtection(19002, true, vehicleIsDestroyed: true, vehicleHealthPercent: 0f, seatIndex: 0, deathCauseName: "VEHICLE");
            AssertEx.Require(!ownExplode.IsProtected, "Own exploding tank does not shield crew");

            // Unarmored civilian car (isArmored=false) -> crew is NOT shielded by default
            var civCar = policy.EvaluateCrewExplosionProtection(55, vehicleIsArmored: false, vehicleIsDestroyed: false, vehicleHealthPercent: 100f, seatIndex: 0, deathCauseName: "GRENADE");
            AssertEx.Require(!civCar.IsProtected, "Unarmored civilian car crew is not shielded");
        }

        private static void CrewExplosionProtection_SupportsConfigurableSpallMultiplierMinHealthAndSeatExclusions()
        {
            var cfg = VehicleBallisticsConfig.CreateDefault();
            cfg.CrewExplosionProtection.ExcludedVehicleSeats[47718] = new List<int> { 2 };
            var policy = new VehicleBallisticsPolicy(cfg);

            // Intact hull (>= 20% HP) on enclosed seat 0 -> 100% shielded (mult=0.0, blocked, no bleeding/bones)
            var intact = policy.EvaluateCrewExplosionProtection(47718, true, false, 20.0f, 0, "SPLASH", bleedingRoll: 0.01, brokenBonesRoll: 0.01);
            AssertEx.Require(intact.IsProtected && intact.ShouldBlock && !intact.IsLowHealthSpall, "At exactly 20% HP armor still fully shields");
            AssertEx.Require(!intact.InflictBleeding && !intact.InflictBrokenBones, "No bleeding or bones when blocked by intact armor");

            // Damaged hull (< 20% HP) -> 0.15 spall damage + configurable bleeding/broken-bones chance!
            var spallNoInjury = policy.EvaluateCrewExplosionProtection(47718, true, false, 19.5f, 0, "SPLASH", bleedingRoll: 0.80, brokenBonesRoll: 0.80);
            AssertEx.Require(spallNoInjury.IsProtected && !spallNoInjury.ShouldBlock && spallNoInjury.IsLowHealthSpall, "Below 20% HP enters spall mode");
            AssertEx.Equal(0.15f, spallNoInjury.DamageMultiplier, "Default low-HP spall damage multiplier = 0.15");
            AssertEx.Require(spallNoInjury.SuppressBleeding && !spallNoInjury.InflictBleeding, "High roll suppresses bleeding");
            AssertEx.Require(spallNoInjury.SuppressBrokenBones && !spallNoInjury.InflictBrokenBones, "High roll suppresses broken bones");

            var spallWithInjury = policy.EvaluateCrewExplosionProtection(47718, true, false, 12.0f, 0, "MISSILE", bleedingRoll: 0.10, brokenBonesRoll: 0.10);
            AssertEx.Require(spallWithInjury.IsProtected && spallWithInjury.IsLowHealthSpall, "Low-HP missile spall triggers");
            AssertEx.Equal(0.15f, spallWithInjury.DamageMultiplier, "Low-HP missile spall multiplier = 0.15");
            AssertEx.Require(spallWithInjury.InflictBleeding && !spallWithInjury.SuppressBleeding, "Roll < 0.25 inflicts bleeding");
            AssertEx.Require(spallWithInjury.InflictBrokenBones && !spallWithInjury.SuppressBrokenBones, "Roll < 0.15 inflicts broken bones");

            // Exposed seat 2 on vehicle 47718 -> excluded!
            var exposedSeat = policy.EvaluateCrewExplosionProtection(47718, true, false, 90f, 2, "SPLASH");
            AssertEx.Require(!exposedSeat.IsProtected, "Excluded open turret seat takes full splash");
        }

        private static void RootConfig_EnablesVehicleBallisticsByDefaultAndSupportsDisable()
        {
            var cfg = new GreenZoneModExtensionsConfiguration();
            cfg.LoadDefaults();
            AssertEx.Require(cfg.IsModuleEnabled("vehicle-ballistics"), "vehicle-ballistics enabled by default");

            cfg.EnableVehicleBallistics = false;
            AssertEx.Require(!cfg.IsModuleEnabled("vehicle-ballistics"), "vehicle-ballistics respects EnableVehicleBallistics=false");
        }
    }
}
