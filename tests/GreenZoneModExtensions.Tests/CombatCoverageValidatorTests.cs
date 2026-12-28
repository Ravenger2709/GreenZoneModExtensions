using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using GreenZone.ModExtensions.Modules.GuidedOrdnance;
using GreenZone.ModExtensions.Modules.MortarArtillery;
using GreenZone.ModExtensions.Modules.RetractableTurretHatch;
using GreenZone.ModExtensions.Modules.VehicleBallistics;
using GreenZone.ModExtensions.Modules.VehicleMultiWeapon;

namespace GreenZone.ModExtensions.Tests
{
    /// <summary>
    /// Cross-repository combat-mechanics coverage validator (Requirement #5):
    /// automatically scans every vehicle blueprint in <c>blueprints/vehicles/*.json</c> and asserts that:
    /// <list type="number">
    ///   <item><description>Every helicopter (<c>engine == "Helicopter"</c>) has IR flares AND cockpit warning audio wired.</description></item>
    ///   <item><description>Every ATGM weapon mounted on vehicles or V-switch slots has <see cref="WeaponGuidanceKind.AtgmSaclos"/> wired.</description></item>
    ///   <item><description>Every SAM weapon (vehicle turret, V-switch slot, or handheld MANPADS) has <see cref="WeaponGuidanceKind.SamAircraftOnly"/> wired with 8s IRL lock and exact HUD/audio-only + USA/RU faction.</description></item>
    ///   <item><description>Every vehicle mounting a smoke-launcher turret (902V Tucha, 902B Tank Tucha, M257 NATO smoke) has smoke countermeasure obscuration wired.</description></item>
    ///   <item><description>Every vehicle with <c>retractable_turret_hatch: true</c> has a closed-hatch rule in <see cref="RetractableTurretHatchConfig"/>.</description></item>
    /// </list>
    /// </summary>
    internal static class CombatCoverageValidatorTests
    {
        private static readonly HashSet<ushort> KnownSmokeLauncherIds = new() { 24301, 49432, 31019 };
        private static readonly HashSet<ushort> KnownAtgmGunIds = new() { 24304, 49705, 55834, 49419, 49421, 49413, 49429 };
        private static readonly HashSet<ushort> KnownSamGunIds = new() { 49443, 31014, 49706, 49440, 49680, 49681 };

        public static void RunAll()
        {
            ValidateAllBlueprintsAgainstPluginConfigs();
        }

        private static void ValidateAllBlueprintsAgainstPluginConfigs()
        {
            var repoRoot = Path.GetFullPath(Path.Combine(
                AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..", ".."));
            var vehiclesDir = Path.Combine(
                repoRoot, "tools", "runtime", "colab-env", "scripts", "blender_kit", "blueprints", "vehicles");

            var hasBlueprints = Directory.Exists(vehiclesDir);

            var guidedCfg = GuidedOrdnanceConfig.CreateDefault();
            var hatchCfg = RetractableTurretHatchConfig.CreateDefault();
            var mortarCfg = MortarArtilleryConfig.CreateDefault();
            var multiCfg = VehicleMultiWeaponConfig.CreateDefault();
            var ballisticsPolicy = new VehicleBallisticsPolicy(VehicleBallisticsConfig.CreateDefault());

            if (hasBlueprints)
            {
            var lightGlassCarPrefixes = new[]
            {
                "armored_suv", "btr40_", "gaz_tigr_", "hmmwv_", "matv_", "mrap_", "vodnik_"
            };
            var enclosedArmorPrefixes = new[]
            {
                "brdm2", "btr60", "btr90", "m1117_", "stryker_", "lav25", "lav_ad",
                "mtlb", "bmd3k", "bmp2", "bmp3", "m2a3_bradley", "m6_linebacker",
                "tunguska_", "zsu23_4_", "t34_85", "t55", "t72", "t90", "m1a2_abrams"
            };
            var glassCarCheckedCount = 0;
            var enclosedArmorCheckedCount = 0;
            var exteriorSeatCheckedCount = 0;

            var heliCount = 0;
            var hatchVehCount = 0;
            var smokeVehCount = 0;

            foreach (var file in Directory.GetFiles(vehiclesDir, "*.json").OrderBy(f => f, StringComparer.Ordinal))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var root = doc.RootElement;
                var assetId = root.TryGetProperty("asset_id", out var aid) ? aid.GetString() : Path.GetFileNameWithoutExtension(file);
                var legacyId = root.TryGetProperty("legacy_id", out var lid) && lid.ValueKind == JsonValueKind.Number
                    ? (ushort)lid.GetInt32()
                    : (ushort)0;
                var guidStr = root.TryGetProperty("guid", out var gEl) ? gEl.GetString() : string.Empty;
                var parsedGuid = Guid.TryParse(guidStr, out var gVal) ? gVal : Guid.Empty;
                var engineStr = root.TryGetProperty("engine", out var engEl) ? engEl.GetString() ?? string.Empty : string.Empty;

                // 1. Aircraft (Helicopter & Plane) IR Flares & Cockpit Warning System coverage!
                if (string.Equals(engineStr, "Helicopter", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(engineStr, "Plane", StringComparison.OrdinalIgnoreCase))
                {
                    var kind = string.Equals(engineStr, "Plane", StringComparison.OrdinalIgnoreCase)
                        ? VehicleEngineKind.Plane
                        : VehicleEngineKind.Helicopter;
                    heliCount++;
                    AssertEx.Require(
                        guidedCfg.SupportsFlares(kind, legacyId),
                        $"Aircraft '{assetId}' ({engineStr}, ID {legacyId}) MUST have IR flares wired in GuidedOrdnanceConfig");
                    AssertEx.Require(
                        guidedCfg.SupportsCockpitWarnings(kind, legacyId),
                        $"Aircraft '{assetId}' ({engineStr}, ID {legacyId}) MUST have cockpit RWR/warning audio enabled");
                }

                // 2. Retractable Turret / Mortar Hatch coverage (Armored SUV + Stryker M1129 MC)!
                if (root.TryGetProperty("retractable_turret_hatch", out var hatchEl) &&
                    hatchEl.ValueKind == JsonValueKind.True)
                {
                    hatchVehCount++;
                    var hatchRule = hatchCfg.FindMatchingRule(parsedGuid, legacyId);
                    AssertEx.Require(
                        hatchRule != null && hatchRule.RequireRoofOpenForGunner,
                        $"Vehicle '{assetId}' (ID {legacyId}) has retractable_turret_hatch=true and MUST be protected by RetractableTurretHatchConfig");
                }

                // 3. Collect ALL turret gun IDs on this vehicle (both stock dat_overrides AND V-switch multi-weapon slots!).
                var isInvulnerable = root.TryGetProperty("dat_overrides", out var invCheckOv) &&
                    invCheckOv.ValueKind == JsonValueKind.Object &&
                    invCheckOv.TryGetProperty("Invulnerable", out _);
                var displayName = root.TryGetProperty("display_name", out var dnEl) ? dnEl.GetString() ?? assetId : assetId;

                // 3a. Crew explosion protection coverage across ALL blueprints (P0-3 + glass-window car policy):
                if (isInvulnerable && legacyId != 0)
                {
                    if (lightGlassCarPrefixes.Any(pref => assetId.StartsWith(pref, StringComparison.OrdinalIgnoreCase)))
                    {
                        glassCarCheckedCount++;
                        var d = ballisticsPolicy.EvaluateCrewExplosionProtection(
                            legacyId, vehicleIsArmored: true, vehicleIsDestroyed: false, vehicleHealthPercent: 100f,
                            seatIndex: 0, deathCauseName: "SPLASH", vehicleAssetName: assetId, vehicleDisplayName: displayName);
                        AssertEx.Require(!d.IsProtected,
                            $"Light glass-window / open-top car '{assetId}' (ID {legacyId}) MUST NOT shield crew from explosions");
                    }
                    else if (enclosedArmorPrefixes.Any(pref => assetId.StartsWith(pref, StringComparison.OrdinalIgnoreCase)))
                    {
                        enclosedArmorCheckedCount++;
                        var d = ballisticsPolicy.EvaluateCrewExplosionProtection(
                            legacyId, vehicleIsArmored: true, vehicleIsDestroyed: false, vehicleHealthPercent: 100f,
                            seatIndex: 0, deathCauseName: "SPLASH", vehicleAssetName: assetId, vehicleDisplayName: displayName);
                        AssertEx.Require(d.IsProtected && d.ShouldBlock,
                            $"Enclosed armor '{assetId}' (ID {legacyId}) interior Seat_0 MUST be shielded from exterior explosions");
                    }

                    // Every exterior / open_hatch seat on ANY Invulnerable blueprint MUST be unprotected (either always or while hatch open)!
                    if (root.TryGetProperty("seats", out var seatsEl) && seatsEl.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var sp in seatsEl.EnumerateObject())
                        {
                            if (!sp.Name.StartsWith("Seat_", StringComparison.Ordinal) ||
                                !int.TryParse(sp.Name.Substring(5), out var seatIdx) ||
                                sp.Value.ValueKind != JsonValueKind.Object ||
                                !sp.Value.TryGetProperty("enclosure", out var encEl))
                            {
                                continue;
                            }

                            var enc = encEl.GetString() ?? string.Empty;
                            if (string.Equals(enc, "exterior", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(enc, "open_hatch", StringComparison.OrdinalIgnoreCase))
                            {
                                exteriorSeatCheckedCount++;
                                var openDecision = ballisticsPolicy.EvaluateCrewExplosionProtection(
                                    legacyId, vehicleIsArmored: true, vehicleIsDestroyed: false, vehicleHealthPercent: 100f,
                                    seatIndex: seatIdx, deathCauseName: "SPLASH", vehicleHatchOpen: true,
                                    vehicleAssetName: assetId, vehicleDisplayName: displayName);
                                AssertEx.Require(!openDecision.IsProtected,
                                    $"Exposed seat '{assetId}' (ID {legacyId}) Seat_{seatIdx} ({enc}) MUST NOT receive explosion immunity");
                            }
                        }
                    }
                }

                var vehicleGuns = new HashSet<ushort>();
                if (root.TryGetProperty("dat_overrides", out var ovEl) && ovEl.ValueKind == JsonValueKind.Object)
                {
                    foreach (var prop in ovEl.EnumerateObject())
                    {
                        if (prop.Name.StartsWith("Turret_", StringComparison.Ordinal) &&
                            prop.Name.EndsWith("_Item_ID", StringComparison.Ordinal) &&
                            prop.Value.ValueKind == JsonValueKind.Number)
                        {
                            vehicleGuns.Add((ushort)prop.Value.GetInt32());
                        }
                    }
                }

                foreach (var mp in multiCfg.Profiles)
                {
                    if ((parsedGuid != Guid.Empty && mp.ParsedVehicleGuid == parsedGuid) ||
                        (legacyId != 0 && mp.VehicleId == legacyId))
                    {
                        foreach (var w in mp.Weapons)
                        {
                            vehicleGuns.Add(w.ItemId);
                        }
                    }
                }

                // 4. Smoke launcher obscuration & IRL-accurate Modern LWR coverage!
                var modernLwrIds = new HashSet<ushort>
                {
                    403, 18994, 18995, 47727, // Russian Modern (BTR-90, BMP-3, T-90, Tunguska)
                    5621, 5802, 19001, 19002, 33023, 47729, 47730, 47736 // NATO Modern (Strykers, LAV-25/AD, Bradley, Abrams, Linebacker, Avenger)
                };
                foreach (var gunId in vehicleGuns)
                {
                    if (KnownSmokeLauncherIds.Contains(gunId))
                    {
                        smokeVehCount++;
                        var smokeRule = guidedCfg.FindSmokeRule(gunId);
                        AssertEx.Require(
                            smokeRule != null && smokeRule.BreaksSamLock && smokeRule.BreaksAtgmGuidance,
                            $"Vehicle '{assetId}' mounts smoke turret {gunId} which MUST break both SAM & ATGM guidance");
                        var expectedLwr = modernLwrIds.Contains(legacyId);
                        AssertEx.Equal(
                            expectedLwr,
                            guidedCfg.SupportsGroundAtgmWarnings(VehicleEngineKind.Car, legacyId, hasSmokeCountermeasures: true),
                            $"Ground vehicle '{assetId}' (ID {legacyId}) LWR coverage must match IRL modern LWR matrix (expected={expectedLwr})");
                    }

                    // 5. ATGM dual-mode (lock-on + SACLOS) coverage & class matrix check!
                    if (KnownAtgmGunIds.Contains(gunId))
                    {
                        var profile = guidedCfg.FindWeaponProfile(gunId, Guid.Empty, legacyId, parsedGuid, isInVehicle: true);
                        AssertEx.Require(
                            profile != null &&
                            profile.GuidanceKind == WeaponGuidanceKind.AtgmSaclos &&
                            profile.MaxTurnRateDegPerSec > 0f &&
                            profile.MissileSpeedMps > 0f &&
                            profile.FlightTrailEffectId != 0 &&
                            guidedCfg.GetEffectiveLockDurationSeconds(profile) == 2.0f,
                            $"Vehicle '{assetId}' ATGM gun {gunId} MUST have AtgmSaclos + 2s vehicle lock + 3D trail wired");
                        if (gunId == 49705)
                        {
                            AssertEx.Equal(GuidedTargetFilter.GroundAndSeaOnly, guidedCfg.GetEffectiveTargetFilter(profile),
                                $"Air-to-Ground Hellfire on '{assetId}' MUST lock GroundAndSeaOnly (never aircraft)");
                        }
                        else if (gunId == 55834)
                        {
                            AssertEx.Equal(GuidedTargetFilter.GroundAndHelicopters, guidedCfg.GetEffectiveTargetFilter(profile),
                                $"Mi-24 9M114 Shturm-V on '{assetId}' MUST lock GroundAndHelicopters (IRL anti-heli, no jets)");
                        }
                        else
                        {
                            AssertEx.Equal(GuidedTargetFilter.GroundAndAircraft, guidedCfg.GetEffectiveTargetFilter(profile),
                                $"Ground ATGM {gunId} on '{assetId}' MUST lock GroundAndAircraft");
                        }
                    }

                    // 6. SAM aircraft-only guidance coverage + split lock timers (6s MANPADS/UAZ-Igla vs 2s vehicle FCS)!
                    if (KnownSamGunIds.Contains(gunId))
                    {
                        var profile = guidedCfg.FindWeaponProfile(gunId, Guid.Empty, legacyId, parsedGuid, isInVehicle: true);
                        var expectedLock = gunId == 49440 ? 6.0f : 2.0f; // UAZ-452 pintle Igla = AA_MANPADS (6s); radar/FLIR vehicles = AA_VEHICLE (2s)
                        AssertEx.Require(
                            profile != null &&
                            profile.GuidanceKind == WeaponGuidanceKind.SamAircraftOnly &&
                            guidedCfg.GetEffectiveTargetFilter(profile) == GuidedTargetFilter.AircraftOnly &&
                            guidedCfg.GetEffectiveLockDurationSeconds(profile) == expectedLock,
                            $"Vehicle '{assetId}' SAM gun {gunId} MUST have SamAircraftOnly + AircraftOnly + {expectedLock}s lock wired");
                    }
                }
            }

            // Sanity minimums so validator never silently passes on an empty directory!
            AssertEx.Require(heliCount >= 6, $"Expected >= 6 helicopters validated (actual={heliCount})");
            AssertEx.Require(hatchVehCount >= 2, $"Expected >= 2 retractable-hatch vehicles validated (actual={hatchVehCount})");
            AssertEx.Require(smokeVehCount >= 5, $"Expected >= 5 smoke-launcher turret vehicles validated (actual={smokeVehCount})");
            AssertEx.Require(glassCarCheckedCount >= 15, $"Expected >= 15 light glass-window cars verified unprotected (actual={glassCarCheckedCount})");
            AssertEx.Require(enclosedArmorCheckedCount >= 22, $"Expected >= 22 enclosed APC/IFV/MBT vehicles verified shielded (actual={enclosedArmorCheckedCount})");
            AssertEx.Require(exteriorSeatCheckedCount >= 30, $"Expected >= 30 exterior/open_hatch seats verified unprotected (actual={exteriorSeatCheckedCount})");
            } // end if (hasBlueprints)

            // 1b. Verify ALL vanilla Unturned helicopters & planes are covered automatically (20s flare CD + RWR)!
            AssertEx.Equal(20.0f, guidedCfg.Flares.SalvoCooldownSeconds, "Default aircraft flare cooldown must be 20s");
            foreach (var vanillaHeliId in new ushort[] { 93, 94, 106, 107, 134 })
            {
                AssertEx.Require(guidedCfg.SupportsFlares(VehicleEngineKind.Helicopter, vanillaHeliId), $"Vanilla helicopter {vanillaHeliId} supports flares");
                AssertEx.Require(guidedCfg.SupportsCockpitWarnings(VehicleEngineKind.Helicopter, vanillaHeliId), $"Vanilla helicopter {vanillaHeliId} supports RWR");
            }
            foreach (var vanillaPlaneId in new ushort[] { 92, 96, 133, 135, 140 })
            {
                AssertEx.Require(guidedCfg.SupportsFlares(VehicleEngineKind.Plane, vanillaPlaneId), $"Vanilla plane {vanillaPlaneId} supports flares");
                AssertEx.Require(guidedCfg.SupportsCockpitWarnings(VehicleEngineKind.Plane, vanillaPlaneId), $"Vanilla plane {vanillaPlaneId} supports RWR");
            }

            // 1c. Standalone cross-config checks (always run even without monorepo blueprint files):
            AssertEx.Require(multiCfg.Profiles.Count >= 20, $"Expected >= 20 built-in VehicleMultiWeapon profiles (actual={multiCfg.Profiles.Count})");
            AssertEx.Require(hatchCfg.Rules.Count >= 2, $"Expected >= 2 built-in RetractableTurretHatch rules (actual={hatchCfg.Rules.Count})");
            foreach (var smokeGunId in KnownSmokeLauncherIds)
            {
                var smokeRule = guidedCfg.FindSmokeRule(smokeGunId);
                AssertEx.Require(smokeRule != null && smokeRule.BreaksSamLock && smokeRule.BreaksAtgmGuidance,
                    $"Smoke turret {smokeGunId} MUST break both SAM & ATGM guidance");
            }
            foreach (var atgmGunId in KnownAtgmGunIds)
            {
                var p = guidedCfg.Weapons.FirstOrDefault(w => w.WeaponItemId == atgmGunId);
                AssertEx.Require(p != null && p.GuidanceKind == WeaponGuidanceKind.AtgmSaclos && p.FlightTrailEffectId != 0,
                    $"ATGM gun {atgmGunId} MUST have AtgmSaclos and 3D flight trail wired");
            }

            // 7. Validate handheld MANPADS (Igla + Stinger) audio-only + distinct RU/USA faction + 6s AA_MANPADS lock!
            var iglaHandheld = guidedCfg.FindWeaponProfile(49680, Guid.Empty, 0, Guid.Empty, isInVehicle: false);
            var stingerHandheld = guidedCfg.FindWeaponProfile(49681, Guid.Empty, 0, Guid.Empty, isInVehicle: false);
            AssertEx.Require(
                iglaHandheld != null && iglaHandheld.HudMode == GuidanceHudMode.AudioOnly && iglaHandheld.Faction == SeekerFaction.Ru &&
                iglaHandheld.WeaponClass == GuidedWeaponClass.AaManpads && guidedCfg.GetEffectiveLockDurationSeconds(iglaHandheld) == 6.0f,
                "Handheld 9K38 Igla must be AA_MANPADS (6s), AudioOnly, Ru faction");
            AssertEx.Require(
                stingerHandheld != null && stingerHandheld.HudMode == GuidanceHudMode.AudioOnly && stingerHandheld.Faction == SeekerFaction.Usa &&
                stingerHandheld.WeaponClass == GuidedWeaponClass.AaManpads && guidedCfg.GetEffectiveLockDurationSeconds(stingerHandheld) == 6.0f,
                "Handheld FIM-92 Stinger must be AA_MANPADS (6s), AudioOnly, Usa faction");

            // 8. Validate digital-HUD SAM platforms (Tunguska, Avenger, LAV-AD, Linebacker, Viper Sidewinder) have DigitalBrackets + 2s AA_VEHICLE lock!
            var digitalSamExpectations = new (string Name, ushort GunId, ushort VehId, SeekerFaction Faction)[]
            {
                ("Tunguska 9M311", 49443, 47727, SeekerFaction.Ru),
                ("Avenger Stinger", 31014, 47736, SeekerFaction.Usa),
                ("LAV-AD Stinger", 31014, 47729, SeekerFaction.Usa),
                ("Linebacker Stinger", 31014, 47730, SeekerFaction.Usa),
                ("Viper AIM-9M Sidewinder", 49706, 12006, SeekerFaction.Usa),
            };
            foreach (var exp in digitalSamExpectations)
            {
                var p = guidedCfg.FindWeaponProfile(exp.GunId, Guid.Empty, exp.VehId, Guid.Empty, isInVehicle: true);
                AssertEx.Require(
                    p != null && p.HudMode == GuidanceHudMode.DigitalBrackets && p.Faction == exp.Faction &&
                    p.WeaponClass == GuidedWeaponClass.AaVehicle && guidedCfg.GetEffectiveLockDurationSeconds(p) == 2.0f,
                    $"{exp.Name} MUST have DigitalBrackets HUD, {exp.Faction} audio, and 2s AA_VEHICLE lock");
            }

            // 9. Validate Stryker M1129 MC mortar artillery computer profile exists and enforces open hatch + exact turret/magazine IDs!
            var strykerMortar = mortarCfg.FindMatchingProfile(Guid.Parse("915eb3e4ecbe42769b95a49816b647c5"), 47728, seatIndex: 2);
            AssertEx.Require(
                strykerMortar != null && strykerMortar.RequireHatchOpen && strykerMortar.MaxRangeMeters >= 1000f &&
                strykerMortar.TurretWeaponItemId == 49703 && strykerMortar.TurretMagazineItemId == 49567,
                "Stryker M1129 MC must be wired in MortarArtilleryConfig with RequireHatchOpen=true, TurretWeaponItemId=49703, TurretMagazineItemId=49567, and >500m range");

            // 10. Validate ALL referenced VFX / audio Effect IDs exist in blueprints/vfx/*.json (when running inside monorepo)
            var vfxDir = Path.Combine(
                repoRoot, "tools", "runtime", "colab-env", "scripts", "blender_kit", "blueprints", "vfx");
            if (!Directory.Exists(vfxDir))
            {
                return;
            }

            var vfxIdToAsset = new Dictionary<ushort, string>();
            var vfxIdToInflightMeta = new Dictionary<ushort, (double MissileSpeed, double ParticleSpeed, int Preload)>();
            foreach (var vf in Directory.GetFiles(vfxDir, "*.json"))
            {
                using var vdoc = JsonDocument.Parse(File.ReadAllText(vf));
                var vr = vdoc.RootElement;
                if (vr.TryGetProperty("legacy_id", out var vlid) && vlid.ValueKind == JsonValueKind.Number)
                {
                    var vid = (ushort)vlid.GetInt32();
                    var vname = vr.TryGetProperty("asset_id", out var vaid) ? vaid.GetString() ?? Path.GetFileNameWithoutExtension(vf) : Path.GetFileNameWithoutExtension(vf);
                    vfxIdToAsset[vid] = vname;
                    if (vname.Contains("inflight", StringComparison.OrdinalIgnoreCase))
                    {
                        var mSpd = vr.TryGetProperty("missile_speed_mps", out var msEl) && msEl.ValueKind == JsonValueKind.Number ? msEl.GetDouble() : 0.0;
                        var pSpd = vr.TryGetProperty("particle_start_speed", out var psEl) && psEl.ValueKind == JsonValueKind.Number ? psEl.GetDouble() : 0.0;
                        var preload = vr.TryGetProperty("dat_overrides", out var ov) && ov.ValueKind == JsonValueKind.Object &&
                            ov.TryGetProperty("Preload", out var prEl) && prEl.ValueKind == JsonValueKind.Number
                            ? prEl.GetInt32()
                            : 0;
                        vfxIdToInflightMeta[vid] = (mSpd, pSpd, preload);
                    }
                }
            }

            foreach (var wp in guidedCfg.Weapons)
            {
                AssertEx.Require(
                    wp.FlightTrailEffectId != 0 && vfxIdToAsset.ContainsKey(wp.FlightTrailEffectId),
                    $"Guided weapon '{wp.ProfileId}' FlightTrailEffectId={wp.FlightTrailEffectId} MUST exist in blueprints/vfx/*.json");
                AssertEx.Require(
                    wp.ExplosionEffectId != 0 && vfxIdToAsset.ContainsKey(wp.ExplosionEffectId),
                    $"Guided weapon '{wp.ProfileId}' ExplosionEffectId={wp.ExplosionEffectId} MUST exist in blueprints/vfx/*.json");
                AssertEx.Require(
                    vfxIdToAsset[wp.FlightTrailEffectId].Contains("inflight", StringComparison.OrdinalIgnoreCase),
                    $"Guided weapon '{wp.ProfileId}' trail '{vfxIdToAsset[wp.FlightTrailEffectId]}' MUST be a dedicated lightweight inflight trail");
                AssertEx.Require(
                    vfxIdToInflightMeta.TryGetValue(wp.FlightTrailEffectId, out var inflightMeta) &&
                    Math.Abs(inflightMeta.MissileSpeed - wp.MissileSpeedMps) < 0.01 &&
                    Math.Abs(inflightMeta.ParticleSpeed - wp.MissileSpeedMps) < 0.01,
                    $"Guided weapon '{wp.ProfileId}' speed ({wp.MissileSpeedMps} m/s) MUST stay in sync with VFX blueprint '{vfxIdToAsset[wp.FlightTrailEffectId]}' (missile_speed_mps={inflightMeta.MissileSpeed}, particle_start_speed={inflightMeta.ParticleSpeed})");
                var minPreload = wp.GuidanceKind == WeaponGuidanceKind.SamAircraftOnly ? 128 : 32;
                AssertEx.Require(
                    inflightMeta.Preload >= minPreload,
                    $"Guided weapon '{wp.ProfileId}' VFX '{vfxIdToAsset[wp.FlightTrailEffectId]}' Preload ({inflightMeta.Preload}) MUST be >= {minPreload}");
            }

            AssertEx.Require(vfxIdToAsset.ContainsKey(guidedCfg.TargetingHudEffectId), $"TargetingHudEffectId {guidedCfg.TargetingHudEffectId} must exist");
            AssertEx.Require(vfxIdToAsset.ContainsKey(mortarCfg.UiEffectId), $"Mortar UiEffectId {mortarCfg.UiEffectId} must exist");
            AssertEx.Require(vfxIdToAsset.ContainsKey(guidedCfg.Flares.FlareVisualEffectId), $"FlareVisualEffectId {guidedCfg.Flares.FlareVisualEffectId} must exist");
            AssertEx.Require(vfxIdToAsset.ContainsKey(guidedCfg.Flares.FlareAudioEffectId), $"FlareAudioEffectId {guidedCfg.Flares.FlareAudioEffectId} must exist");
            AssertEx.Require(vfxIdToAsset.ContainsKey(guidedCfg.HelicopterWarnings.RuSpo15LockEffectId), $"RuSpo15LockEffectId {guidedCfg.HelicopterWarnings.RuSpo15LockEffectId} must exist");
            AssertEx.Require(vfxIdToAsset.ContainsKey(guidedCfg.HelicopterWarnings.RuSpo15LaunchEffectId), $"RuSpo15LaunchEffectId {guidedCfg.HelicopterWarnings.RuSpo15LaunchEffectId} must exist");
            AssertEx.Require(vfxIdToAsset.ContainsKey(guidedCfg.HelicopterWarnings.MasterCautionLowHealthEffectId), $"MasterCautionLowHealthEffectId {guidedCfg.HelicopterWarnings.MasterCautionLowHealthEffectId} must exist");

            foreach (var mp in mortarCfg.Vehicles)
            {
                AssertEx.Require(vfxIdToAsset.ContainsKey(mp.LaunchMuzzleEffectId), $"Mortar '{mp.ProfileId}' LaunchMuzzleEffectId {mp.LaunchMuzzleEffectId} must exist");
                AssertEx.Require(vfxIdToAsset.ContainsKey(mp.ExplosionEffectId), $"Mortar '{mp.ProfileId}' ExplosionEffectId {mp.ExplosionEffectId} must exist");
            }

            // Once H4 audio blueprints (53080-53086) are merged, enforce every single SAM/RWR/Whistle audio VFX ID too!
            if (vfxIdToAsset.ContainsKey(53080))
            {
                var requiredCombatAudioIds = new[]
                {
                    guidedCfg.UsaSamSeekerEffectId,
                    guidedCfg.UsaSamLockEffectId,
                    guidedCfg.RuSamSeekerEffectId,
                    guidedCfg.RuSamLockEffectId,
                    guidedCfg.RwrLockWarningEffectId,
                    guidedCfg.RwrMissileLaunchEffectId,
                    guidedCfg.HelicopterWarnings.UsaRwrLockEffectId,
                    guidedCfg.HelicopterWarnings.UsaRwrLaunchEffectId,
                    strykerMortar.WhistleEffectId
                };
                foreach (var aid in requiredCombatAudioIds)
                {
                    AssertEx.Require(
                        aid != 0 && vfxIdToAsset.ContainsKey(aid),
                        $"Combat audio VFX ID {aid} MUST exist in blueprints/vfx/*.json");
                }
            }
        }
    }
}
