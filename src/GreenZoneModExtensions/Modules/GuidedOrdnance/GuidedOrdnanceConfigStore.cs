using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GreenZone.ModExtensions.Contracts;
using GreenZone.ModExtensions.Core;

namespace GreenZone.ModExtensions.Modules.GuidedOrdnance
{
    /// <summary>
    /// Reflection-free JSON serializer/deserializer and disk store for <see cref="GuidedOrdnanceConfig"/>
    /// built on top of <see cref="MinimalJson"/>. Supports schema-version migration and full roundtrip persistence.
    /// </summary>
    public sealed class GuidedOrdnanceConfigStore
    {
        public string ConfigFilePath { get; }

        public GuidedOrdnanceConfigStore(string pluginDirectory, string moduleId = "guided-ordnance")
        {
            var baseDir = string.IsNullOrWhiteSpace(pluginDirectory) ? "." : pluginDirectory;
            var safeId = string.IsNullOrWhiteSpace(moduleId) ? "guided-ordnance" : moduleId.Trim();
            ConfigFilePath = Path.Combine(baseDir, "Modules", $"{safeId}.config.json");
        }

        public GuidedOrdnanceConfig LoadOrCreate(IModExtensionsHost host = null)
        {
            if (!File.Exists(ConfigFilePath))
            {
                var created = GuidedOrdnanceConfig.CreateDefault();
                Save(created, host);
                return created;
            }

            try
            {
                var raw = File.ReadAllText(ConfigFilePath, Encoding.UTF8);
                var parsed = Parse(raw);
                if (parsed.SchemaVersion < GuidedOrdnanceConfig.CurrentSchemaVersion)
                {
                    var migrated = MigrateToCurrentSchema(parsed, raw, host, out var shouldSave);
                    if (shouldSave)
                    {
                        Save(migrated, host);
                    }

                    return migrated;
                }

                return parsed;
            }
            catch (Exception ex)
            {
                host?.LogError(
                    "guided-ordnance",
                    $"Failed to parse '{ConfigFilePath}'; falling back to fail-closed disabled configuration (AutoClassifyUnknownWeapons=false).",
                    ex);
                return new GuidedOrdnanceConfig
                {
                    AutoClassifyUnknownWeapons = false,
                    Flares = new HelicopterFlareConfig { Enabled = false },
                    HelicopterWarnings = new HelicopterWarningConfig { Enabled = false },
                    GroundWarnings = new GroundAtgmWarningConfig { Enabled = false },
                    LaserRangefinder = new LaserRangefinderConfig { Enabled = false },
                    Weapons = new List<GuidedWeaponProfile>(),
                    SmokeLaunchers = new List<SmokeCountermeasureRule>()
                };
            }
        }

        public void Save(GuidedOrdnanceConfig config, IModExtensionsHost host = null)
        {
            try
            {
                var dir = Path.GetDirectoryName(ConfigFilePath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var json = Serialize(config ?? GuidedOrdnanceConfig.CreateDefault());
                MinimalJson.AtomicWriteUtf8(ConfigFilePath, json);
            }
            catch (Exception ex)
            {
                host?.LogError("guided-ordnance", $"Failed to write '{ConfigFilePath}'.", ex);
            }
        }

        private GuidedOrdnanceConfig MigrateToCurrentSchema(
            GuidedOrdnanceConfig oldCfg,
            string oldRawJson,
            IModExtensionsHost host,
            out bool shouldSave)
        {
            shouldSave = false;
            var backupPath = $"{ConfigFilePath}.v{oldCfg.SchemaVersion}.bak";
            try
            {
                MinimalJson.AtomicWriteUtf8(backupPath, oldRawJson);
            }
            catch (Exception ex)
            {
                // P1-3: Never overwrite the operator's live config file if we failed to write a rollback backup!
                host?.LogError(
                    "guided-ordnance",
                    $"Refusing to overwrite '{ConfigFilePath}' during v{oldCfg.SchemaVersion} -> v{GuidedOrdnanceConfig.CurrentSchemaVersion} migration because backup '{backupPath}' could not be written.",
                    ex);
                return oldCfg;
            }

            var defaults = GuidedOrdnanceConfig.CreateDefault();
            var defaultById = new Dictionary<string, GuidedWeaponProfile>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < defaults.Weapons.Count; i++)
            {
                var dw = defaults.Weapons[i];
                if (dw != null && !string.IsNullOrWhiteSpace(dw.ProfileId))
                {
                    defaultById[dw.ProfileId] = dw;
                }
            }

            // In-place v3/v4 -> v5 migration preserves ALL operator custom weapon profiles, custom damage/range/speed,
            // custom smoke rules, custom non-default keybindings, flare/warning settings, and disabled flags!
            if (oldCfg.SchemaVersion >= 3)
            {
                var prevSchema = oldCfg.SchemaVersion;
                if (prevSchema < 4)
                {
                    oldCfg.HandheldLockDurationSeconds = GuidedOrdnanceConfig.DefaultHandheldLockDurationSeconds;
                    oldCfg.VehicleLockDurationSeconds = GuidedOrdnanceConfig.DefaultVehicleLockDurationSeconds;
                    oldCfg.AutoClassifyUnknownWeapons = true;
                    oldCfg.ClassMatrix = new GuidedWeaponClassMatrix();
                }

                oldCfg.Weapons ??= new List<GuidedWeaponProfile>();
                var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < oldCfg.Weapons.Count; i++)
                {
                    var w = oldCfg.Weapons[i];
                    if (w == null)
                    {
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(w.ProfileId))
                    {
                        seenIds.Add(w.ProfileId);
                    }

                    if (prevSchema < 4)
                    {
                        if (!string.IsNullOrWhiteSpace(w.ProfileId) && defaultById.TryGetValue(w.ProfileId, out var def))
                        {
                            w.WeaponClass = def.WeaponClass;
                            w.UseClassTargetFilter = true;
                            w.TargetFilter = def.TargetFilter;
                            w.AllowTargetLock = true;
                            // Reset the legacy v3 default 8.0s timer to 0 (inherit 6s/2s); preserve any custom operator timer!
                            if (Math.Abs(w.LockDurationSeconds - 8.0f) < 0.01f)
                            {
                                w.LockDurationSeconds = 0f;
                            }
                        }
                        else
                        {
                            // Custom operator profile: infer sensible WeaponClass without altering custom damage/speed/timer!
                            w.WeaponClass = w.GuidanceKind == WeaponGuidanceKind.SamAircraftOnly
                                ? (w.HandheldOnly ? GuidedWeaponClass.AaManpads : GuidedWeaponClass.AaVehicle)
                                : (w.HandheldOnly ? GuidedWeaponClass.AtHandheld : GuidedWeaponClass.AtGroundVehicle);
                            w.UseClassTargetFilter = true;
                            w.TargetFilter = oldCfg.GetClassRule(w.WeaponClass).TargetFilter;
                        }
                    }

                    // A5: Guard each schema migration step by prevSchema so v6 -> v7 never clobbers operator overrides
                    // introduced after v5 (AtgmToggleGuidanceOnPress, AutoAcquireOnAds, IgnoreGuidanceKeyWhenAdsOnly, etc.)!
                    if (prevSchema < 5)
                    {
                        // v4 -> v5 Playtest #4 upgrade: unified RMB ADS guidance + hold-consistency (no silent Shift toggle-off).
                        w.AtgmToggleGuidanceOnPress = false;
                        w.AutoAcquireOnAds = true;
                        w.IgnoreGuidanceKeyWhenAdsOnly = true;
                    }

                    // v6 -> v7: All AtgmSaclos profiles launch guided via plain LMB SACLOS by default (RequireGuidanceKeyForAtgm = false).
                    if (prevSchema < 7 && w.GuidanceKind == WeaponGuidanceKind.AtgmSaclos)
                    {
                        w.RequireGuidanceKeyForAtgm = false;
                    }

                    // v7 -> v8 / v8 -> v9: Align profile max range & seeker acquisition cones with real Unturned Layer 26 (512m) LOD visibility.
                    if (prevSchema < 9)
                    {
                        var defRule = defaults.GetClassRule(w.WeaponClass);
                        GuidedWeaponProfile defCurrent = null;
                        var hasBuiltInCurrent = !string.IsNullOrWhiteSpace(w.ProfileId) && defaultById.TryGetValue(w.ProfileId, out defCurrent);
                        var maxAllowedRange = hasBuiltInCurrent ? defCurrent.MaxRangeMeters : defRule.DefaultMaxRangeMeters;
                        var maxAllowedCone = hasBuiltInCurrent ? defCurrent.SeekerConeHalfAngleDeg : defRule.DefaultSeekerConeHalfAngleDeg;

                        if (w.MaxRangeMeters <= 0f || w.MaxRangeMeters > maxAllowedRange)
                        {
                            w.MaxRangeMeters = maxAllowedRange;
                        }

                        if (w.SeekerConeHalfAngleDeg <= 0f || w.SeekerConeHalfAngleDeg > maxAllowedCone)
                        {
                            w.SeekerConeHalfAngleDeg = maxAllowedCone;
                        }
                    }

                    // v9 -> v10 ONLY: Proportional ATGM damage alignment (+23..+25% matching Hydra-70 +25% rebalance)
                    // strictly for unmodified built-in legacy v9 default values; operator-customized damages are preserved!
                    if (prevSchema < 10 &&
                        !string.IsNullOrWhiteSpace(w.ProfileId) &&
                        defaultById.TryGetValue(w.ProfileId, out var defV10) &&
                        MatchesLegacyPreV10AtgmDamage(w.ProfileId, w.VehicleDamage))
                    {
                        w.VehicleDamage = defV10.VehicleDamage;
                    }

                    // v10 -> v11 ONLY: Lower untouched legacy ATGM arming distance (14m / 16m) to 2.5m so point-blank
                    // ATGM shots detonate cleanly instead of becoming silent duds; preserve custom operator overrides!
                    if (prevSchema < 11 &&
                        w.GuidanceKind == WeaponGuidanceKind.AtgmSaclos &&
                        MatchesLegacyPreV11AtgmArmingDistance(w.ArmingDistanceMeters))
                    {
                        w.ArmingDistanceMeters = GuidedOrdnanceConfig.DefaultAtgmArmingDistanceMeters;
                    }

                    // v12 -> v13 ONLY: Rebalance untouched built-in SAM vehicle/barricade damage so x1.20 aircraft
                    // multiplier stops 1-shotting light/medium helicopters and SAMs stop dealing 360 barricade damage.
                    if (prevSchema < 13 &&
                        !string.IsNullOrWhiteSpace(w.ProfileId) &&
                        defaultById.TryGetValue(w.ProfileId, out var defV13) &&
                        w.GuidanceKind == WeaponGuidanceKind.SamAircraftOnly)
                    {
                        if (MatchesLegacyPreV13SamDamage(w.ProfileId, w.VehicleDamage))
                        {
                            w.VehicleDamage = defV13.VehicleDamage;
                        }

                        if (Math.Abs(w.BarricadeDamage - 360f) < 0.01f)
                        {
                            w.BarricadeDamage = defV13.BarricadeDamage;
                        }
                    }
                }

                // Append any newly introduced built-in profiles without touching operator profiles.
                for (var i = 0; i < defaults.Weapons.Count; i++)
                {
                    var dw = defaults.Weapons[i];
                    if (dw != null && !string.IsNullOrWhiteSpace(dw.ProfileId) && !seenIds.Contains(dw.ProfileId))
                    {
                        oldCfg.Weapons.Add(dw);
                    }
                }

                if (oldCfg.SmokeLaunchers == null || oldCfg.SmokeLaunchers.Count == 0)
                {
                    oldCfg.SmokeLaunchers = defaults.SmokeLaunchers;
                }

                // v4 -> v5 ONLY: Upgrade legacy default flare keys (Crouch X / LeanRight E) to Space (Jump),
                // audio pulse intervals, and missing countermeasure vehicle IDs (e.g. 19002 Abrams).
                if (prevSchema < 5)
                {
                    if (oldCfg.FlareKey == null ||
                        oldCfg.FlareKey.Source == OrdnanceKeySource.Crouch ||
                        oldCfg.FlareKey.Source == OrdnanceKeySource.LeanRight)
                    {
                        oldCfg.FlareKey = new OrdnanceKeyBinding { Source = OrdnanceKeySource.Jump, ToggleMode = false };
                    }

                    oldCfg.AtgmDefaultBeamRiding = true;
                    if (Math.Abs(oldCfg.AudioPulseIntervalSeconds - 0.85f) < 0.01f || oldCfg.AudioPulseIntervalSeconds <= 0f)
                    {
                        oldCfg.AudioPulseIntervalSeconds = GuidedOrdnanceConfig.DefaultAudioPulseIntervalSeconds;
                    }

                    oldCfg.SeekerPulseIntervalSeconds = GuidedOrdnanceConfig.DefaultSeekerPulseIntervalSeconds;
                    oldCfg.LockAudioRefreshSeconds = GuidedOrdnanceConfig.DefaultLockAudioRefreshSeconds;

                    oldCfg.GroundWarnings ??= new GroundAtgmWarningConfig();
                    oldCfg.GroundWarnings.CountermeasureVehicleIds ??= new List<ushort>();
                    if (defaults.GroundWarnings?.CountermeasureVehicleIds != null)
                    {
                        for (var i = 0; i < defaults.GroundWarnings.CountermeasureVehicleIds.Count; i++)
                        {
                            var vid = defaults.GroundWarnings.CountermeasureVehicleIds[i];
                            if (vid != 0 && !oldCfg.GroundWarnings.CountermeasureVehicleIds.Contains(vid))
                            {
                                oldCfg.GroundWarnings.CountermeasureVehicleIds.Add(vid);
                            }
                        }
                    }
                }

                // v5 -> v6 ONLY: Enforce pilot-only flares (MaxFlareOperatorSeatIndex = 0) when upgrading legacy default 1,
                // and backfill default LaserRangefinderConfig if absent.
                if (prevSchema < 6)
                {
                    if (oldCfg.Flares != null && oldCfg.Flares.MaxFlareOperatorSeatIndex == 1)
                    {
                        oldCfg.Flares.MaxFlareOperatorSeatIndex = 0;
                    }

                    oldCfg.LaserRangefinder ??= new LaserRangefinderConfig();
                }

                // v6 -> v7 ONLY: Ensure always-on ATGM SACLOS beam-riding default and backfill M240C (49708) into
                // unmodified/standard Stage4 LRF gun lists without clobbering custom narrow whitelists.
                if (prevSchema < 7)
                {
                    oldCfg.AtgmDefaultBeamRiding = true;
                    oldCfg.LaserRangefinder ??= new LaserRangefinderConfig();
                    var lrfIds = oldCfg.LaserRangefinder.EnabledTurretWeaponIds;
                    if (lrfIds != null &&
                        !lrfIds.Contains(49708) &&
                        lrfIds.Contains(19993) &&
                        lrfIds.Contains(13940) &&
                        lrfIds.Contains(49701) &&
                        lrfIds.Contains(49702) &&
                        lrfIds.Contains(49704) &&
                        lrfIds.Contains(34703))
                    {
                        lrfIds.Add(49708);
                    }
                }

                // v7 -> v8 ONLY: Cap GroundWarnings/LRF ceilings cleanly.
                if (prevSchema < 8)
                {
                    oldCfg.GroundWarnings ??= new GroundAtgmWarningConfig();
                    if (oldCfg.GroundWarnings.MaxWarningDistanceMeters <= 0f || oldCfg.GroundWarnings.MaxWarningDistanceMeters > 850f)
                    {
                        oldCfg.GroundWarnings.MaxWarningDistanceMeters = 850f;
                    }

                    oldCfg.LaserRangefinder ??= new LaserRangefinderConfig();
                    if (oldCfg.LaserRangefinder.MaxRangeMeters <= 0f || oldCfg.LaserRangefinder.MaxRangeMeters > 1500f)
                    {
                        oldCfg.LaserRangefinder.MaxRangeMeters = 1500f;
                    }
                }

                // v8 -> v9 ONLY: Enforce engine-accurate Unturned Layer 26 (512m) LOD caps (450m ground / 500m air),
                // cap oversized legacy ClassMatrix range/cone defaults, and sync strict fail-closed electronic-only
                // LRF seat rules (removing Viper Seat 0 & all Konkurs 49419, adding Venom F4 FLIR 49709, excluding smoke/periscope/open mounts).
                if (prevSchema < 9)
                {
                    oldCfg.MaxGroundTargetLockRangeMeters = GuidedOrdnanceConfig.DefaultMaxGroundTargetLockRangeMeters;
                    oldCfg.MaxAircraftTargetLockRangeMeters = GuidedOrdnanceConfig.DefaultMaxAircraftTargetLockRangeMeters;

                    oldCfg.ClassMatrix ??= new GuidedWeaponClassMatrix();
                    CapClassRuleToVisibilityDefaults(oldCfg.ClassMatrix.AaManpads, defaults.ClassMatrix.AaManpads);
                    CapClassRuleToVisibilityDefaults(oldCfg.ClassMatrix.AaVehicle, defaults.ClassMatrix.AaVehicle);
                    CapClassRuleToVisibilityDefaults(oldCfg.ClassMatrix.AtHandheld, defaults.ClassMatrix.AtHandheld);
                    CapClassRuleToVisibilityDefaults(oldCfg.ClassMatrix.AtGroundVehicle, defaults.ClassMatrix.AtGroundVehicle);
                    CapClassRuleToVisibilityDefaults(oldCfg.ClassMatrix.AgmAirToGround, defaults.ClassMatrix.AgmAirToGround);
                    CapClassRuleToVisibilityDefaults(oldCfg.ClassMatrix.AgmAirAntiHeli, defaults.ClassMatrix.AgmAirAntiHeli);

                    oldCfg.LaserRangefinder ??= new LaserRangefinderConfig();
                    oldCfg.LaserRangefinder.RequireExplicitSeatRule = true;
                    oldCfg.LaserRangefinder.EnableForAllGuidedVehicleWeapons = false;
                    oldCfg.LaserRangefinder.EnabledVehicleSeats = LaserRangefinderConfig.CreateDefaultVehicleSeatRules();

                    oldCfg.LaserRangefinder.ExcludedWeaponIds ??= new List<ushort>();
                    if (defaults.LaserRangefinder?.ExcludedWeaponIds != null)
                    {
                        for (var i = 0; i < defaults.LaserRangefinder.ExcludedWeaponIds.Count; i++)
                        {
                            var exWid = defaults.LaserRangefinder.ExcludedWeaponIds[i];
                            if (exWid != 0 && !oldCfg.LaserRangefinder.ExcludedWeaponIds.Contains(exWid))
                            {
                                oldCfg.LaserRangefinder.ExcludedWeaponIds.Add(exWid);
                            }
                        }
                    }

                    oldCfg.LaserRangefinder.ExcludedVehicleIds ??= new List<ushort>();
                    if (defaults.LaserRangefinder?.ExcludedVehicleIds != null)
                    {
                        for (var i = 0; i < defaults.LaserRangefinder.ExcludedVehicleIds.Count; i++)
                        {
                            var exVid = defaults.LaserRangefinder.ExcludedVehicleIds[i];
                            if (exVid != 0 && !oldCfg.LaserRangefinder.ExcludedVehicleIds.Contains(exVid))
                            {
                                oldCfg.LaserRangefinder.ExcludedVehicleIds.Add(exVid);
                            }
                        }
                    }
                }

                // v9 -> v10 ONLY: Backfill M1126 Stryker ICV (5621) & M1128 Stryker MGS (33023) M257 smoke LWR coverage.
                if (prevSchema < 10)
                {
                    oldCfg.GroundWarnings ??= new GroundAtgmWarningConfig();
                    oldCfg.GroundWarnings.CountermeasureVehicleIds ??= new List<ushort>();
                    foreach (var strykerVid in new ushort[] { 5621, 33023 })
                    {
                        if (!oldCfg.GroundWarnings.CountermeasureVehicleIds.Contains(strykerVid))
                        {
                            oldCfg.GroundWarnings.CountermeasureVehicleIds.Add(strykerVid);
                        }
                    }
                }

                // v10 -> v11 ONLY: Lower untouched legacy ATGM ClassMatrix default arming distances (14m / 16m -> 2.5m).
                if (prevSchema < 11)
                {
                    oldCfg.ClassMatrix ??= new GuidedWeaponClassMatrix();
                    MigrateLegacyAtgmClassArmingDistance(oldCfg.ClassMatrix.AtHandheld);
                    MigrateLegacyAtgmClassArmingDistance(oldCfg.ClassMatrix.AtGroundVehicle);
                    MigrateLegacyAtgmClassArmingDistance(oldCfg.ClassMatrix.AgmAirToGround);
                    MigrateLegacyAtgmClassArmingDistance(oldCfg.ClassMatrix.AgmAirAntiHeli);
                }

                // v11 -> v12 ONLY: Split M240 (49708 open 1x vs 49713 IBAS coax 3.5x) and M2HB (34703 CROWS 3.5x vs 49712 M1117 2.5x) in LRF rules.
                if (prevSchema < 12)
                {
                    oldCfg.LaserRangefinder ??= new LaserRangefinderConfig();
                    if (oldCfg.LaserRangefinder.EnabledVehicleSeats != null)
                    {
                        for (var i = 0; i < oldCfg.LaserRangefinder.EnabledVehicleSeats.Count; i++)
                        {
                            var rule = oldCfg.LaserRangefinder.EnabledVehicleSeats[i];
                            if (rule?.AllowedWeaponIds == null)
                            {
                                continue;
                            }

                            if ((rule.VehicleId == 19001 && rule.SeatIndex == 1) ||
                                (rule.VehicleId == 47730 && rule.SeatIndex == 1))
                            {
                                var idx = rule.AllowedWeaponIds.IndexOf(49708);
                                if (idx >= 0)
                                {
                                    if (!rule.AllowedWeaponIds.Contains(49713))
                                    {
                                        rule.AllowedWeaponIds[idx] = 49713;
                                    }
                                    else
                                    {
                                        rule.AllowedWeaponIds.RemoveAt(idx);
                                    }
                                }
                            }
                        }
                    }

                    if (oldCfg.LaserRangefinder.EnabledTurretWeaponIds != null)
                    {
                        var legacyIdx = oldCfg.LaserRangefinder.EnabledTurretWeaponIds.IndexOf(49708);
                        if (legacyIdx >= 0)
                        {
                            if (!oldCfg.LaserRangefinder.EnabledTurretWeaponIds.Contains(49713))
                            {
                                oldCfg.LaserRangefinder.EnabledTurretWeaponIds[legacyIdx] = 49713;
                            }
                            else
                            {
                                oldCfg.LaserRangefinder.EnabledTurretWeaponIds.RemoveAt(legacyIdx);
                            }
                        }
                    }

                    oldCfg.LaserRangefinder.ExcludedWeaponIds ??= new List<ushort>();
                    foreach (var openId in new ushort[] { 49708, 49712 })
                    {
                        if (!oldCfg.LaserRangefinder.ExcludedWeaponIds.Contains(openId))
                        {
                            oldCfg.LaserRangefinder.ExcludedWeaponIds.Add(openId);
                        }
                    }
                }

                // v12 -> v13 ONLY: Update untouched SAM ClassMatrix default vehicle/barricade damage.
                if (prevSchema < 13)
                {
                    oldCfg.ClassMatrix ??= new GuidedWeaponClassMatrix();
                    if (oldCfg.ClassMatrix.AaManpads != null &&
                        Math.Abs(oldCfg.ClassMatrix.AaManpads.DefaultVehicleDamage - 1450f) < 0.01f)
                    {
                        oldCfg.ClassMatrix.AaManpads.DefaultVehicleDamage = defaults.ClassMatrix.AaManpads.DefaultVehicleDamage;
                    }

                    if (oldCfg.ClassMatrix.AaVehicle != null)
                    {
                        if (Math.Abs(oldCfg.ClassMatrix.AaVehicle.DefaultVehicleDamage - 1750f) < 0.01f)
                        {
                            oldCfg.ClassMatrix.AaVehicle.DefaultVehicleDamage = defaults.ClassMatrix.AaVehicle.DefaultVehicleDamage;
                        }

                        if (Math.Abs(oldCfg.ClassMatrix.AaVehicle.DefaultBarricadeDamage - 240f) < 0.01f)
                        {
                            oldCfg.ClassMatrix.AaVehicle.DefaultBarricadeDamage = defaults.ClassMatrix.AaVehicle.DefaultBarricadeDamage;
                        }
                    }
                }

                // v13 -> v14 ONLY: Backfill LAV-25 (5802) M257 smoke LWR + coax M240C (49713) LRF,
                // and restore Stryker M1128 MGS (33023) Seat 2 digital CROWS II M2HB (34703) LRF.
                if (prevSchema < 14)
                {
                    oldCfg.GroundWarnings ??= new GroundAtgmWarningConfig();
                    oldCfg.GroundWarnings.CountermeasureVehicleIds ??= new List<ushort>();
                    if (!oldCfg.GroundWarnings.CountermeasureVehicleIds.Contains(5802))
                    {
                        oldCfg.GroundWarnings.CountermeasureVehicleIds.Add(5802);
                    }

                    oldCfg.LaserRangefinder ??= new LaserRangefinderConfig();
                    oldCfg.LaserRangefinder.EnabledVehicleSeats ??= new List<LaserRangefinderSeatRule>();
                    var hasStrykerMgsSeat2Rule = false;
                    for (var i = 0; i < oldCfg.LaserRangefinder.EnabledVehicleSeats.Count; i++)
                    {
                        var rule = oldCfg.LaserRangefinder.EnabledVehicleSeats[i];
                        if (rule == null)
                        {
                            continue;
                        }

                        if (rule.VehicleId == 5802 && rule.SeatIndex == 1 &&
                            rule.AllowedWeaponIds != null &&
                            rule.AllowedWeaponIds.Contains(13940) &&
                            !rule.AllowedWeaponIds.Contains(49713))
                        {
                            rule.AllowedWeaponIds.Add(49713);
                        }
                        else if (rule.VehicleId == 33023 && rule.SeatIndex == 2)
                        {
                            hasStrykerMgsSeat2Rule = true;
                        }
                    }

                    if (!hasStrykerMgsSeat2Rule)
                    {
                        oldCfg.LaserRangefinder.EnabledVehicleSeats.Add(new LaserRangefinderSeatRule
                        {
                            VehicleId = 33023,
                            SeatIndex = 2,
                            AllowedWeaponIds = new List<ushort> { 34703 }
                        });
                    }
                }

                // v14 -> v15 ONLY: Reliable immediate aircraft RWR/СПО-15 warnings, 4.5s flare lock-suppression window,
                // upgraded flare decoy defaults (60m / 0.90), expanded RU aircraft IDs, and IRL-accurate modern-only ground LWR rollout!
                if (prevSchema < 15)
                {
                    oldCfg.Flares ??= new HelicopterFlareConfig();
                    if (oldCfg.Flares.FlareLockSuppressionSeconds <= 0f ||
                        float.IsNaN(oldCfg.Flares.FlareLockSuppressionSeconds) ||
                        float.IsInfinity(oldCfg.Flares.FlareLockSuppressionSeconds))
                    {
                        oldCfg.Flares.FlareLockSuppressionSeconds = 4.5f;
                    }

                    if (Math.Abs(oldCfg.Flares.DecoyRadiusMeters - 45.0f) < 0.01f)
                    {
                        oldCfg.Flares.DecoyRadiusMeters = 60.0f;
                    }

                    if (Math.Abs(oldCfg.Flares.SeekerDivertChance - 0.75f) < 0.01f)
                    {
                        oldCfg.Flares.SeekerDivertChance = 0.90f;
                    }

                    oldCfg.HelicopterWarnings ??= new HelicopterWarningConfig();
                    if (Math.Abs(oldCfg.HelicopterWarnings.RwrAcquisitionThreshold01 - 0.35f) < 0.01f)
                    {
                        oldCfg.HelicopterWarnings.RwrAcquisitionThreshold01 = 0.20f;
                    }

                    if (oldCfg.HelicopterWarnings.LockChatCooldownSeconds <= 0f ||
                        float.IsNaN(oldCfg.HelicopterWarnings.LockChatCooldownSeconds) ||
                        float.IsInfinity(oldCfg.HelicopterWarnings.LockChatCooldownSeconds))
                    {
                        oldCfg.HelicopterWarnings.LockChatCooldownSeconds = 3.0f;
                    }

                    oldCfg.HelicopterWarnings.RussianHelicopterIds ??= new List<ushort> { 135, 12003, 12004 };
                    foreach (var ruAirId in new ushort[] { 47744, 47745, 47746, 12315, 47742, 47743 })
                    {
                        if (!oldCfg.HelicopterWarnings.RussianHelicopterIds.Contains(ruAirId))
                        {
                            oldCfg.HelicopterWarnings.RussianHelicopterIds.Add(ruAirId);
                        }
                    }

                    oldCfg.GroundWarnings ??= new GroundAtgmWarningConfig();
                    oldCfg.GroundWarnings.AutoDetectSmokeTurrets = false;
                    if (oldCfg.GroundWarnings.BeamChatCooldownSeconds <= 0f ||
                        float.IsNaN(oldCfg.GroundWarnings.BeamChatCooldownSeconds) ||
                        float.IsInfinity(oldCfg.GroundWarnings.BeamChatCooldownSeconds))
                    {
                        oldCfg.GroundWarnings.BeamChatCooldownSeconds = 3.5f;
                    }

                    oldCfg.GroundWarnings.CountermeasureVehicleIds ??= new List<ushort>();
                    foreach (var coldWarId in new ushort[] { 47716, 24724, 24725, 24726 })
                    {
                        oldCfg.GroundWarnings.CountermeasureVehicleIds.Remove(coldWarId);
                    }

                    foreach (var modernLwrId in new ushort[] { 47727, 47736 })
                    {
                        if (!oldCfg.GroundWarnings.CountermeasureVehicleIds.Contains(modernLwrId))
                        {
                            oldCfg.GroundWarnings.CountermeasureVehicleIds.Add(modernLwrId);
                        }
                    }
                }

                // v15 -> v16 ONLY: Rebalance SAM (120-155 m/s) & ATGM (80-115 m/s) cruise speeds for Unturned 450-500m scale
                // AND widen uncaged seeker tracking gimbal limits (40 deg SAM/MANPADS, 32 deg Shturm-V anti-heli) so crossing
                // aircraft lead pursuit never self-drops guidance, while preserving any custom operator overrides!
                if (prevSchema < 16)
                {
                    oldCfg.ClassMatrix ??= new GuidedWeaponClassMatrix();
                    static void MigrateIfLegacy(ref float cur, float legacyVal, float nextVal)
                    {
                        if (Math.Abs(cur - legacyVal) < 0.01f) cur = nextVal;
                    }

                    void MigrateClassSpeed(GuidedWeaponClassRule rule, float legacyVal, float nextVal)
                    {
                        if (rule != null && Math.Abs(rule.DefaultMissileSpeedMps - legacyVal) < 0.01f)
                        {
                            rule.DefaultMissileSpeedMps = nextVal;
                        }
                    }

                    void MigrateClassGimbal(GuidedWeaponClassRule rule, float legacyVal, float nextVal)
                    {
                        if (rule != null && Math.Abs(rule.DefaultTrackingGimbalHalfAngleDeg - legacyVal) < 0.01f)
                        {
                            rule.DefaultTrackingGimbalHalfAngleDeg = nextVal;
                        }
                    }

                    MigrateClassSpeed(oldCfg.ClassMatrix.AaManpads, 265f, 125f);
                    MigrateClassSpeed(oldCfg.ClassMatrix.AaVehicle, 285f, 135f);
                    MigrateClassSpeed(oldCfg.ClassMatrix.AtHandheld, 185f, 80f);
                    MigrateClassSpeed(oldCfg.ClassMatrix.AtGroundVehicle, 205f, 85f);
                    MigrateClassSpeed(oldCfg.ClassMatrix.AgmAirToGround, 240f, 115f);
                    MigrateClassSpeed(oldCfg.ClassMatrix.AgmAirAntiHeli, 220f, 100f);

                    MigrateClassGimbal(oldCfg.ClassMatrix.AaManpads, 18f, 40f);
                    MigrateClassGimbal(oldCfg.ClassMatrix.AaVehicle, 24f, 40f);
                    MigrateClassGimbal(oldCfg.ClassMatrix.AgmAirAntiHeli, 22f, 32f);

                    var legacyProfileSpeeds = new Dictionary<string, (float Legacy, float Next)>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["tunguska_9m311_sam"] = (300f, 140f),
                        ["avenger_stinger_sam"] = (270f, 130f),
                        ["lav_ad_stinger_sam"] = (270f, 130f),
                        ["linebacker_stinger_sam"] = (270f, 130f),
                        ["viper_aim9_sidewinder_sam"] = (340f, 155f),
                        ["uaz452_igla_sam"] = (260f, 120f),
                        ["manpads_igla_9k38_sam"] = (260f, 120f),
                        ["manpads_stinger_fim92_sam"] = (270f, 130f),
                        ["tow2_digital_atgm"] = (195f, 85f),
                        ["agm114_hellfire_atgm"] = (240f, 115f),
                        ["shturm_v_9m114_atgm"] = (220f, 100f),
                        ["konkurs_9m113_atgm"] = (185f, 80f),
                        ["brdm2_konkurs_9m113_atgm"] = (185f, 80f),
                        ["bastion_9m117_atgm"] = (210f, 95f),
                        ["refleks_9m119_atgm"] = (235f, 105f)
                    };

                    var legacyProfileGimbals = new Dictionary<string, (float Legacy, float Next)>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["tunguska_9m311_sam"] = (22f, 40f),
                        ["avenger_stinger_sam"] = (22f, 40f),
                        ["lav_ad_stinger_sam"] = (22f, 40f),
                        ["linebacker_stinger_sam"] = (22f, 40f),
                        ["viper_aim9_sidewinder_sam"] = (38f, 40f),
                        ["uaz452_igla_sam"] = (18f, 40f),
                        ["manpads_igla_9k38_sam"] = (18f, 40f),
                        ["manpads_stinger_fim92_sam"] = (18f, 40f),
                        ["shturm_v_9m114_atgm"] = (22f, 32f)
                    };

                    if (oldCfg.Weapons != null)
                    {
                        for (var i = 0; i < oldCfg.Weapons.Count; i++)
                        {
                            var w = oldCfg.Weapons[i];
                            if (w != null && !string.IsNullOrEmpty(w.ProfileId))
                            {
                                if (legacyProfileSpeeds.TryGetValue(w.ProfileId, out var pair))
                                {
                                    var spd = w.MissileSpeedMps;
                                    MigrateIfLegacy(ref spd, pair.Legacy, pair.Next);
                                    w.MissileSpeedMps = spd;
                                }

                                if (legacyProfileGimbals.TryGetValue(w.ProfileId, out var gimbalPair))
                                {
                                    var gimbal = w.TrackingGimbalHalfAngleDeg;
                                    MigrateIfLegacy(ref gimbal, gimbalPair.Legacy, gimbalPair.Next);
                                    w.TrackingGimbalHalfAngleDeg = gimbal;
                                }
                            }
                        }
                    }
                }

                oldCfg.LaserRangefinder ??= new LaserRangefinderConfig();

                oldCfg.SchemaVersion = GuidedOrdnanceConfig.CurrentSchemaVersion;
                shouldSave = true;
                host?.LogInfo(
                    "guided-ordnance",
                    $"Migrated guided-ordnance config schema v{prevSchema} -> v{oldCfg.SchemaVersion} in-place (backup saved to .v{prevSchema}.bak; preserved custom profiles and operator overrides).");
                return oldCfg;
            }

            // Legacy v1/v2 -> v5 refresh: rebuild broken v1/v2 VFX defaults while still preserving custom keys, exclusions,
            // disabled flags, AND any custom non-built-in operator weapon profiles!
            var fresh = defaults;
            if (oldCfg.GuidanceKey != null)
            {
                fresh.GuidanceKey = oldCfg.GuidanceKey.Clone();
            }

            if (oldCfg.FlareKey != null &&
                oldCfg.FlareKey.Source != OrdnanceKeySource.Crouch &&
                oldCfg.FlareKey.Source != OrdnanceKeySource.LeanRight)
            {
                fresh.FlareKey = oldCfg.FlareKey.Clone();
            }

            if (oldCfg.Flares != null && fresh.Flares != null)
            {
                fresh.Flares.Enabled = oldCfg.Flares.Enabled;
                if (oldCfg.Flares.ExtraVehicleIds != null && oldCfg.Flares.ExtraVehicleIds.Count > 0)
                {
                    foreach (var vid in oldCfg.Flares.ExtraVehicleIds)
                    {
                        if (!fresh.Flares.ExtraVehicleIds.Contains(vid))
                        {
                            fresh.Flares.ExtraVehicleIds.Add(vid);
                        }
                    }
                }

                if (oldCfg.Flares.ExcludedVehicleIds != null && oldCfg.Flares.ExcludedVehicleIds.Count > 0)
                {
                    fresh.Flares.ExcludedVehicleIds = new List<ushort>(oldCfg.Flares.ExcludedVehicleIds);
                }
            }

            if (oldCfg.HelicopterWarnings != null && fresh.HelicopterWarnings != null)
            {
                fresh.HelicopterWarnings.Enabled = oldCfg.HelicopterWarnings.Enabled;
            }

            if (oldCfg.GroundWarnings != null && fresh.GroundWarnings != null)
            {
                fresh.GroundWarnings.Enabled = oldCfg.GroundWarnings.Enabled;
            }

            if (oldCfg.Weapons != null && fresh.Weapons != null)
            {
                var disabledIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < oldCfg.Weapons.Count; i++)
                {
                    var oldW = oldCfg.Weapons[i];
                    if (oldW == null)
                    {
                        continue;
                    }

                    if (!oldW.Enabled && !string.IsNullOrWhiteSpace(oldW.ProfileId))
                    {
                        disabledIds.Add(oldW.ProfileId);
                    }

                    // Retain custom non-built-in operator weapon profiles (capping oversized legacy ranges/cones to v8 LOD defaults).
                    if (string.IsNullOrWhiteSpace(oldW.ProfileId) || !defaultById.ContainsKey(oldW.ProfileId))
                    {
                        var defRule = defaults.GetClassRule(oldW.WeaponClass);
                        if (oldW.MaxRangeMeters <= 0f || oldW.MaxRangeMeters > defRule.DefaultMaxRangeMeters)
                        {
                            oldW.MaxRangeMeters = defRule.DefaultMaxRangeMeters;
                        }

                        if (oldW.SeekerConeHalfAngleDeg <= 0f || oldW.SeekerConeHalfAngleDeg > defRule.DefaultSeekerConeHalfAngleDeg)
                        {
                            oldW.SeekerConeHalfAngleDeg = defRule.DefaultSeekerConeHalfAngleDeg;
                        }

                        if (oldW.GuidanceKind == WeaponGuidanceKind.AtgmSaclos &&
                            MatchesLegacyPreV11AtgmArmingDistance(oldW.ArmingDistanceMeters))
                        {
                            oldW.ArmingDistanceMeters = GuidedOrdnanceConfig.DefaultAtgmArmingDistanceMeters;
                        }

                        fresh.Weapons.Add(oldW);
                    }
                }

                for (var i = 0; i < fresh.Weapons.Count; i++)
                {
                    if (disabledIds.Contains(fresh.Weapons[i].ProfileId))
                    {
                        fresh.Weapons[i].Enabled = false;
                    }
                }
            }

            fresh.SchemaVersion = GuidedOrdnanceConfig.CurrentSchemaVersion;
            shouldSave = true;
            host?.LogInfo(
                "guided-ordnance",
                $"Migrated guided-ordnance config schema v{oldCfg.SchemaVersion} -> v{fresh.SchemaVersion} (backup saved to .v{oldCfg.SchemaVersion}.bak; preserved keybindings, exclusions, custom profiles, and enabled overrides; applied 6s handheld / 2s vehicle lock timers and ClassMatrix).");
            return fresh;
        }

        public static string Serialize(GuidedOrdnanceConfig cfg)
        {
            var root = new JsonObject();
            root.Set("schemaVersion", JsonValue.FromInteger(cfg.SchemaVersion));
            root.Set("handheldLockDurationSeconds", SafeDouble(cfg.HandheldLockDurationSeconds));
            root.Set("vehicleLockDurationSeconds", SafeDouble(cfg.VehicleLockDurationSeconds));
            root.Set("maxGroundTargetLockRangeMeters", SafeDouble(cfg.MaxGroundTargetLockRangeMeters));
            root.Set("maxAircraftTargetLockRangeMeters", SafeDouble(cfg.MaxAircraftTargetLockRangeMeters));
            root.Set("atgmDefaultBeamRiding", JsonValue.FromBoolean(cfg.AtgmDefaultBeamRiding));
            root.Set("autoClassifyUnknownWeapons", JsonValue.FromBoolean(cfg.AutoClassifyUnknownWeapons));
            root.Set("classMatrix", ClassMatrixToJson(cfg.ClassMatrix));
            root.Set("guidanceKey", KeyToJson(cfg.GuidanceKey));
            root.Set("flareKey", KeyToJson(cfg.FlareKey));
            root.Set("targetingHudEffectKey", JsonValue.FromInteger(cfg.TargetingHudEffectKey));
            root.Set("targetingHudEffectId", JsonValue.FromInteger(cfg.TargetingHudEffectId));
            root.Set("usaSamSeekerEffectId", JsonValue.FromInteger(cfg.UsaSamSeekerEffectId));
            root.Set("usaSamLockEffectId", JsonValue.FromInteger(cfg.UsaSamLockEffectId));
            root.Set("ruSamSeekerEffectId", JsonValue.FromInteger(cfg.RuSamSeekerEffectId));
            root.Set("ruSamLockEffectId", JsonValue.FromInteger(cfg.RuSamLockEffectId));
            root.Set("rwrLockWarningEffectId", JsonValue.FromInteger(cfg.RwrLockWarningEffectId));
            root.Set("rwrMissileLaunchEffectId", JsonValue.FromInteger(cfg.RwrMissileLaunchEffectId));
            root.Set("audioPulseIntervalSeconds", SafeDouble(cfg.AudioPulseIntervalSeconds));
            root.Set("seekerPulseIntervalSeconds", SafeDouble(cfg.SeekerPulseIntervalSeconds));
            root.Set("lockAudioRefreshSeconds", SafeDouble(cfg.LockAudioRefreshSeconds));
            root.Set("rwrWarningIntervalSeconds", SafeDouble(cfg.RwrWarningIntervalSeconds));

            var flares = cfg.Flares ?? new HelicopterFlareConfig();
            var flaresObj = new JsonObject();
            flaresObj.Set("enabled", JsonValue.FromBoolean(flares.Enabled));
            flaresObj.Set("applyToAllHelicopters", JsonValue.FromBoolean(flares.ApplyToAllHelicopters));
            flaresObj.Set("applyToAllPlanes", JsonValue.FromBoolean(flares.ApplyToAllPlanes));
            flaresObj.Set("extraVehicleIds", UShortListToJson(flares.ExtraVehicleIds));
            flaresObj.Set("excludedVehicleIds", UShortListToJson(flares.ExcludedVehicleIds));
            flaresObj.Set("maxCartridges", JsonValue.FromInteger(flares.MaxCartridges));
            flaresObj.Set("flaresPerSalvo", JsonValue.FromInteger(flares.FlaresPerSalvo));
            flaresObj.Set("salvoCooldownSeconds", SafeDouble(flares.SalvoCooldownSeconds));
            flaresObj.Set("decoyLifetimeSeconds", SafeDouble(flares.DecoyLifetimeSeconds));
            flaresObj.Set("decoyRadiusMeters", SafeDouble(flares.DecoyRadiusMeters));
            flaresObj.Set("decoySeekerConeDeg", SafeDouble(flares.DecoySeekerConeDeg));
            flaresObj.Set("seekerDivertChance", SafeDouble(flares.SeekerDivertChance));
            flaresObj.Set("flareLockSuppressionSeconds", SafeDouble(flares.FlareLockSuppressionSeconds));
            flaresObj.Set("maxFlareOperatorSeatIndex", JsonValue.FromInteger(flares.MaxFlareOperatorSeatIndex));
            flaresObj.Set("autoRearmIntervalSeconds", SafeDouble(flares.AutoRearmIntervalSeconds));
            flaresObj.Set("breaksActiveSamLock", JsonValue.FromBoolean(flares.BreaksActiveSamLock));
            flaresObj.Set("flareVisualEffectId", JsonValue.FromInteger(flares.FlareVisualEffectId));
            flaresObj.Set("flareAudioEffectId", JsonValue.FromInteger(flares.FlareAudioEffectId));
            root.Set("flares", JsonValue.FromObject(flaresObj));

            var warnings = cfg.HelicopterWarnings ?? new HelicopterWarningConfig();
            var hwObj = new JsonObject();
            hwObj.Set("enabled", JsonValue.FromBoolean(warnings.Enabled));
            hwObj.Set("applyToAllHelicopters", JsonValue.FromBoolean(warnings.ApplyToAllHelicopters));
            hwObj.Set("applyToAllPlanes", JsonValue.FromBoolean(warnings.ApplyToAllPlanes));
            hwObj.Set("notifyEntireCrew", JsonValue.FromBoolean(warnings.NotifyEntireCrew));
            hwObj.Set("rwrAcquisitionThreshold01", SafeDouble(warnings.RwrAcquisitionThreshold01));
            hwObj.Set("rwrAcquisitionPulseSeconds", SafeDouble(warnings.RwrAcquisitionPulseSeconds));
            hwObj.Set("rwrLockPulseSeconds", SafeDouble(warnings.RwrLockPulseSeconds));
            hwObj.Set("lockChatCooldownSeconds", SafeDouble(warnings.LockChatCooldownSeconds));
            hwObj.Set("incomingMissileAlarmIntervalSeconds", SafeDouble(warnings.IncomingMissileAlarmIntervalSeconds));
            hwObj.Set("lowHealthThreshold01", SafeDouble(warnings.LowHealthThreshold01));
            hwObj.Set("lowHealthAlarmIntervalSeconds", SafeDouble(warnings.LowHealthAlarmIntervalSeconds));
            hwObj.Set("lowFlaresThreshold", JsonValue.FromInteger(warnings.LowFlaresThreshold));
            hwObj.Set("usaRwrLockEffectId", JsonValue.FromInteger(warnings.UsaRwrLockEffectId));
            hwObj.Set("usaRwrLaunchEffectId", JsonValue.FromInteger(warnings.UsaRwrLaunchEffectId));
            hwObj.Set("ruSpo15LockEffectId", JsonValue.FromInteger(warnings.RuSpo15LockEffectId));
            hwObj.Set("ruSpo15LaunchEffectId", JsonValue.FromInteger(warnings.RuSpo15LaunchEffectId));
            hwObj.Set("masterCautionLowHealthEffectId", JsonValue.FromInteger(warnings.MasterCautionLowHealthEffectId));
            hwObj.Set("lowFlaresEffectId", JsonValue.FromInteger(warnings.LowFlaresEffectId));
            hwObj.Set("russianHelicopterIds", UShortListToJson(warnings.RussianHelicopterIds));
            root.Set("helicopterWarnings", JsonValue.FromObject(hwObj));

            var gw = cfg.GroundWarnings ?? new GroundAtgmWarningConfig();
            var gwObj = new JsonObject();
            gwObj.Set("enabled", JsonValue.FromBoolean(gw.Enabled));
            gwObj.Set("notifyEntireCrew", JsonValue.FromBoolean(gw.NotifyEntireCrew));
            gwObj.Set("autoDetectSmokeTurrets", JsonValue.FromBoolean(gw.AutoDetectSmokeTurrets));
            gwObj.Set("maxWarningDistanceMeters", SafeDouble(gw.MaxWarningDistanceMeters));
            gwObj.Set("beamWarningConeHalfAngleDeg", SafeDouble(gw.BeamWarningConeHalfAngleDeg));
            gwObj.Set("incomingMissileConeHalfAngleDeg", SafeDouble(gw.IncomingMissileConeHalfAngleDeg));
            gwObj.Set("beamWarningIntervalSeconds", SafeDouble(gw.BeamWarningIntervalSeconds));
            gwObj.Set("beamChatCooldownSeconds", SafeDouble(gw.BeamChatCooldownSeconds));
            gwObj.Set("incomingMissileAlarmIntervalSeconds", SafeDouble(gw.IncomingMissileAlarmIntervalSeconds));
            gwObj.Set("usaLwrBeamEffectId", JsonValue.FromInteger(gw.UsaLwrBeamEffectId));
            gwObj.Set("usaLwrIncomingEffectId", JsonValue.FromInteger(gw.UsaLwrIncomingEffectId));
            gwObj.Set("ruLwrBeamEffectId", JsonValue.FromInteger(gw.RuLwrBeamEffectId));
            gwObj.Set("ruLwrIncomingEffectId", JsonValue.FromInteger(gw.RuLwrIncomingEffectId));
            gwObj.Set("countermeasureVehicleIds", UShortListToJson(gw.CountermeasureVehicleIds));
            root.Set("groundWarnings", JsonValue.FromObject(gwObj));

            var lrf = cfg.LaserRangefinder ?? new LaserRangefinderConfig();
            var lrfObj = new JsonObject();
            lrfObj.Set("enabled", JsonValue.FromBoolean(lrf.Enabled));
            lrfObj.Set("maxRangeMeters", SafeDouble(lrf.MaxRangeMeters));
            lrfObj.Set("updateIntervalSeconds", SafeDouble(lrf.UpdateIntervalSeconds));
            lrfObj.Set("roundingStepMeters", JsonValue.FromInteger(lrf.RoundingStepMeters));
            lrfObj.Set("enableForAllGuidedVehicleWeapons", JsonValue.FromBoolean(lrf.EnableForAllGuidedVehicleWeapons));
            lrfObj.Set("requireExplicitSeatRule", JsonValue.FromBoolean(lrf.RequireExplicitSeatRule));
            lrfObj.Set("enabledVehicleSeats", SeatRulesToJson(lrf.EnabledVehicleSeats));
            lrfObj.Set("excludedVehicleIds", UShortListToJson(lrf.ExcludedVehicleIds));
            lrfObj.Set("enabledTurretWeaponIds", UShortListToJson(lrf.EnabledTurretWeaponIds));
            lrfObj.Set("excludedWeaponIds", UShortListToJson(lrf.ExcludedWeaponIds));
            root.Set("laserRangefinder", JsonValue.FromObject(lrfObj));

            var smokeArr = new JsonArray();
            if (cfg.SmokeLaunchers != null)
            {
                for (var i = 0; i < cfg.SmokeLaunchers.Count; i++)
                {
                    var s = cfg.SmokeLaunchers[i];
                    var sm = new JsonObject();
                    sm.Set("ruleId", JsonValue.FromString(s.RuleId ?? string.Empty));
                    sm.Set("enabled", JsonValue.FromBoolean(s.Enabled));
                    sm.Set("launcherItemId", JsonValue.FromInteger(s.LauncherItemId));
                    sm.Set("cloudRadiusMeters", SafeDouble(s.CloudRadiusMeters));
                    sm.Set("cloudDurationSeconds", SafeDouble(s.CloudDurationSeconds));
                    sm.Set("cloudForwardOffsetMeters", SafeDouble(s.CloudForwardOffsetMeters));
                    sm.Set("cloudBloomDelaySeconds", SafeDouble(s.CloudBloomDelaySeconds));
                    sm.Set("salvoDedupeWindowSeconds", SafeDouble(s.SalvoDedupeWindowSeconds));
                    sm.Set("breaksSamLock", JsonValue.FromBoolean(s.BreaksSamLock));
                    sm.Set("breaksAtgmGuidance", JsonValue.FromBoolean(s.BreaksAtgmGuidance));
                    smokeArr.Add(JsonValue.FromObject(sm));
                }
            }
            root.Set("smokeLaunchers", JsonValue.FromArray(smokeArr));

            var weaponsArr = new JsonArray();
            if (cfg.Weapons != null)
            {
                for (var i = 0; i < cfg.Weapons.Count; i++)
                {
                    var w = cfg.Weapons[i];
                    var wm = new JsonObject();
                    wm.Set("profileId", JsonValue.FromString(w.ProfileId ?? string.Empty));
                    wm.Set("enabled", JsonValue.FromBoolean(w.Enabled));
                    wm.Set("weaponItemId", JsonValue.FromInteger(w.WeaponItemId));
                    wm.Set("weaponItemGuid", JsonValue.FromString(w.WeaponItemGuid ?? string.Empty));
                    wm.Set("vehicleId", JsonValue.FromInteger(w.VehicleId));
                    wm.Set("vehicleGuid", JsonValue.FromString(w.VehicleGuid ?? string.Empty));
                    wm.Set("handheldOnly", JsonValue.FromBoolean(w.HandheldOnly));
                    wm.Set("weaponClass", JsonValue.FromString(w.WeaponClass.ToString()));
                    wm.Set("guidanceKind", JsonValue.FromString(w.GuidanceKind.ToString()));
                    wm.Set("useClassTargetFilter", JsonValue.FromBoolean(w.UseClassTargetFilter));
                    wm.Set("targetFilter", JsonValue.FromString(w.TargetFilter.ToString()));
                    wm.Set("faction", JsonValue.FromString(w.Faction.ToString()));
                    wm.Set("hudMode", JsonValue.FromString(w.HudMode.ToString()));
                    wm.Set("lockDurationSeconds", SafeDouble(w.LockDurationSeconds));
                    wm.Set("allowTargetLock", JsonValue.FromBoolean(w.AllowTargetLock));
                    wm.Set("minRangeMeters", SafeDouble(w.MinRangeMeters));
                    wm.Set("maxRangeMeters", SafeDouble(w.MaxRangeMeters));
                    wm.Set("seekerConeHalfAngleDeg", SafeDouble(w.SeekerConeHalfAngleDeg));
                    wm.Set("trackingGimbalHalfAngleDeg", SafeDouble(w.TrackingGimbalHalfAngleDeg));
                    wm.Set("sightFovDegrees", SafeDouble(w.SightFovDegrees));
                    wm.Set("requireLockToGuide", JsonValue.FromBoolean(w.RequireLockToGuide));
                    wm.Set("requireGuidanceKeyForAtgm", JsonValue.FromBoolean(w.RequireGuidanceKeyForAtgm));
                    wm.Set("allowUnguidedShotWithoutLock", JsonValue.FromBoolean(w.AllowUnguidedShotWithoutLock));
                    wm.Set("armingDistanceMeters", SafeDouble(w.ArmingDistanceMeters));
                    wm.Set("atgmToggleGuidanceOnPress", JsonValue.FromBoolean(w.AtgmToggleGuidanceOnPress));
                    wm.Set("autoAcquireOnAds", JsonValue.FromBoolean(w.AutoAcquireOnAds));
                    wm.Set("ignoreGuidanceKeyWhenAdsOnly", JsonValue.FromBoolean(w.IgnoreGuidanceKeyWhenAdsOnly));
                    wm.Set("missileSpeedMps", SafeDouble(w.MissileSpeedMps));
                    wm.Set("maxTurnRateDegPerSec", SafeDouble(w.MaxTurnRateDegPerSec));
                    wm.Set("proximityFuseMeters", SafeDouble(w.ProximityFuseMeters));
                    wm.Set("trailEffectIntervalSeconds", SafeDouble(w.TrailEffectIntervalSeconds));
                    wm.Set("flightTrailEffectId", JsonValue.FromInteger(w.FlightTrailEffectId));
                    wm.Set("explosionEffectId", JsonValue.FromInteger(w.ExplosionEffectId));
                    wm.Set("blastRadiusMeters", SafeDouble(w.BlastRadiusMeters));
                    wm.Set("playerDamage", SafeDouble(w.PlayerDamage));
                    wm.Set("zombieDamage", SafeDouble(w.ZombieDamage));
                    wm.Set("vehicleDamage", SafeDouble(w.VehicleDamage));
                    wm.Set("barricadeDamage", SafeDouble(w.BarricadeDamage));
                    wm.Set("structureDamage", SafeDouble(w.StructureDamage));
                    weaponsArr.Add(JsonValue.FromObject(wm));
                }
            }
            root.Set("weapons", JsonValue.FromArray(weaponsArr));

            return MinimalJson.Serialize(JsonValue.FromObject(root), indented: true);
        }

        public static GuidedOrdnanceConfig Parse(string rawJson)
        {
            var root = MinimalJson.Parse(rawJson).AsObject()
                ?? throw new FormatException("Root JSON must be an object.");

            var cfg = new GuidedOrdnanceConfig
            {
                SchemaVersion = GetInt(root, "schemaVersion", 1),
                HandheldLockDurationSeconds = GetFloat(root, "handheldLockDurationSeconds", GuidedOrdnanceConfig.DefaultHandheldLockDurationSeconds),
                VehicleLockDurationSeconds = GetFloat(root, "vehicleLockDurationSeconds", GuidedOrdnanceConfig.DefaultVehicleLockDurationSeconds),
                MaxGroundTargetLockRangeMeters = GetFloat(root, "maxGroundTargetLockRangeMeters", GuidedOrdnanceConfig.DefaultMaxGroundTargetLockRangeMeters),
                MaxAircraftTargetLockRangeMeters = GetFloat(root, "maxAircraftTargetLockRangeMeters", GuidedOrdnanceConfig.DefaultMaxAircraftTargetLockRangeMeters),
                AtgmDefaultBeamRiding = GetBool(root, "atgmDefaultBeamRiding", true),
                AutoClassifyUnknownWeapons = GetBool(root, "autoClassifyUnknownWeapons", true),
                ClassMatrix = ParseClassMatrix(root),
                GuidanceKey = ParseKey(root, "guidanceKey", new OrdnanceKeyBinding { Source = OrdnanceKeySource.Sprint }),
                FlareKey = ParseKey(root, "flareKey", new OrdnanceKeyBinding { Source = OrdnanceKeySource.Jump }),
                TargetingHudEffectKey = GetInt16(root, "targetingHudEffectKey", GuidedOrdnanceConfig.DefaultTargetingHudEffectKey),
                TargetingHudEffectId = GetUInt16(root, "targetingHudEffectId", 53095),
                UsaSamSeekerEffectId = GetUInt16(root, "usaSamSeekerEffectId", 53080),
                UsaSamLockEffectId = GetUInt16(root, "usaSamLockEffectId", 53081),
                RuSamSeekerEffectId = GetUInt16(root, "ruSamSeekerEffectId", 53082),
                RuSamLockEffectId = GetUInt16(root, "ruSamLockEffectId", 53083),
                RwrLockWarningEffectId = GetUInt16(root, "rwrLockWarningEffectId", 53084),
                RwrMissileLaunchEffectId = GetUInt16(root, "rwrMissileLaunchEffectId", 53085),
                AudioPulseIntervalSeconds = GetFloat(root, "audioPulseIntervalSeconds", GuidedOrdnanceConfig.DefaultAudioPulseIntervalSeconds),
                SeekerPulseIntervalSeconds = GetFloat(root, "seekerPulseIntervalSeconds", GuidedOrdnanceConfig.DefaultSeekerPulseIntervalSeconds),
                LockAudioRefreshSeconds = GetFloat(root, "lockAudioRefreshSeconds", GuidedOrdnanceConfig.DefaultLockAudioRefreshSeconds),
                RwrWarningIntervalSeconds = GetFloat(root, "rwrWarningIntervalSeconds", GuidedOrdnanceConfig.DefaultRwrWarningIntervalSeconds)
            };

            if (root.TryGetValue("flares", out var flaresVal) && flaresVal.AsObject() is JsonObject fm)
            {
                cfg.Flares = new HelicopterFlareConfig
                {
                    Enabled = GetBool(fm, "enabled", true),
                    ApplyToAllHelicopters = GetBool(fm, "applyToAllHelicopters", true),
                    ApplyToAllPlanes = GetBool(fm, "applyToAllPlanes", true),
                    ExtraVehicleIds = ParseUShortList(fm, "extraVehicleIds", new List<ushort>()),
                    ExcludedVehicleIds = ParseUShortList(fm, "excludedVehicleIds", new List<ushort>()),
                    MaxCartridges = Math.Max(0, GetInt(fm, "maxCartridges", 24)),
                    FlaresPerSalvo = Math.Max(1, GetInt(fm, "flaresPerSalvo", 4)),
                    SalvoCooldownSeconds = GetFloat(fm, "salvoCooldownSeconds", 20.0f),
                    DecoyLifetimeSeconds = GetFloat(fm, "decoyLifetimeSeconds", 4.5f),
                    DecoyRadiusMeters = GetFloat(fm, "decoyRadiusMeters", 60.0f),
                    DecoySeekerConeDeg = GetFloat(fm, "decoySeekerConeDeg", 55.0f),
                    SeekerDivertChance = GetFloat(fm, "seekerDivertChance", 0.90f),
                    FlareLockSuppressionSeconds = GetFloat(fm, "flareLockSuppressionSeconds", 4.5f),
                    MaxFlareOperatorSeatIndex = GetByte(fm, "maxFlareOperatorSeatIndex", 0),
                    AutoRearmIntervalSeconds = GetFloat(fm, "autoRearmIntervalSeconds", 45.0f),
                    BreaksActiveSamLock = GetBool(fm, "breaksActiveSamLock", true),
                    FlareVisualEffectId = GetUInt16(fm, "flareVisualEffectId", 53096),
                    FlareAudioEffectId = GetUInt16(fm, "flareAudioEffectId", 53097)
                };
            }

            if (root.TryGetValue("helicopterWarnings", out var hwVal) && hwVal.AsObject() is JsonObject hw)
            {
                cfg.HelicopterWarnings = new HelicopterWarningConfig
                {
                    Enabled = GetBool(hw, "enabled", true),
                    ApplyToAllHelicopters = GetBool(hw, "applyToAllHelicopters", true),
                    ApplyToAllPlanes = GetBool(hw, "applyToAllPlanes", true),
                    NotifyEntireCrew = GetBool(hw, "notifyEntireCrew", true),
                    RwrAcquisitionThreshold01 = GetFloat(hw, "rwrAcquisitionThreshold01", 0.20f),
                    RwrAcquisitionPulseSeconds = GetFloat(hw, "rwrAcquisitionPulseSeconds", 1.15f),
                    RwrLockPulseSeconds = GetFloat(hw, "rwrLockPulseSeconds", 0.65f),
                    LockChatCooldownSeconds = GetFloat(hw, "lockChatCooldownSeconds", 3.0f),
                    IncomingMissileAlarmIntervalSeconds = GetFloat(hw, "incomingMissileAlarmIntervalSeconds", 0.55f),
                    LowHealthThreshold01 = GetFloat(hw, "lowHealthThreshold01", 0.30f),
                    LowHealthAlarmIntervalSeconds = GetFloat(hw, "lowHealthAlarmIntervalSeconds", 2.5f),
                    LowFlaresThreshold = Math.Max(0, GetInt(hw, "lowFlaresThreshold", 4)),
                    UsaRwrLockEffectId = GetUInt16(hw, "usaRwrLockEffectId", 53084),
                    UsaRwrLaunchEffectId = GetUInt16(hw, "usaRwrLaunchEffectId", 53085),
                    RuSpo15LockEffectId = GetUInt16(hw, "ruSpo15LockEffectId", 53087),
                    RuSpo15LaunchEffectId = GetUInt16(hw, "ruSpo15LaunchEffectId", 53088),
                    MasterCautionLowHealthEffectId = GetUInt16(hw, "masterCautionLowHealthEffectId", 53089),
                    LowFlaresEffectId = GetUInt16(hw, "lowFlaresEffectId", 53089),
                    RussianHelicopterIds = ParseUShortList(hw, "russianHelicopterIds", new HelicopterWarningConfig().RussianHelicopterIds)
                };
            }

            if (root.TryGetValue("groundWarnings", out var gwVal) && gwVal.AsObject() is JsonObject gwo)
            {
                cfg.GroundWarnings = new GroundAtgmWarningConfig
                {
                    Enabled = GetBool(gwo, "enabled", true),
                    NotifyEntireCrew = GetBool(gwo, "notifyEntireCrew", true),
                    AutoDetectSmokeTurrets = GetBool(gwo, "autoDetectSmokeTurrets", false),
                    MaxWarningDistanceMeters = GetFloat(gwo, "maxWarningDistanceMeters", 850f),
                    BeamWarningConeHalfAngleDeg = GetFloat(gwo, "beamWarningConeHalfAngleDeg", 4.5f),
                    IncomingMissileConeHalfAngleDeg = GetFloat(gwo, "incomingMissileConeHalfAngleDeg", 18.0f),
                    BeamWarningIntervalSeconds = GetFloat(gwo, "beamWarningIntervalSeconds", 1.15f),
                    BeamChatCooldownSeconds = GetFloat(gwo, "beamChatCooldownSeconds", 3.5f),
                    IncomingMissileAlarmIntervalSeconds = GetFloat(gwo, "incomingMissileAlarmIntervalSeconds", 0.55f),
                    UsaLwrBeamEffectId = GetUInt16(gwo, "usaLwrBeamEffectId", 53084),
                    UsaLwrIncomingEffectId = GetUInt16(gwo, "usaLwrIncomingEffectId", 53085),
                    RuLwrBeamEffectId = GetUInt16(gwo, "ruLwrBeamEffectId", 53087),
                    RuLwrIncomingEffectId = GetUInt16(gwo, "ruLwrIncomingEffectId", 53088),
                    CountermeasureVehicleIds = ParseUShortList(gwo, "countermeasureVehicleIds", new GroundAtgmWarningConfig().CountermeasureVehicleIds)
                };
            }

            if (root.TryGetValue("laserRangefinder", out var lrfVal) && lrfVal.AsObject() is JsonObject lrfObj)
            {
                var lrfDefaults = new LaserRangefinderConfig();
                cfg.LaserRangefinder = new LaserRangefinderConfig
                {
                    Enabled = GetBool(lrfObj, "enabled", true),
                    MaxRangeMeters = GetFloat(lrfObj, "maxRangeMeters", 1500f),
                    UpdateIntervalSeconds = GetFloat(lrfObj, "updateIntervalSeconds", 0.20f),
                    RoundingStepMeters = Math.Max(1, GetInt(lrfObj, "roundingStepMeters", 1)),
                    EnableForAllGuidedVehicleWeapons = GetBool(lrfObj, "enableForAllGuidedVehicleWeapons", false),
                    RequireExplicitSeatRule = GetBool(lrfObj, "requireExplicitSeatRule", true),
                    EnabledVehicleSeats = ParseSeatRules(lrfObj, "enabledVehicleSeats", lrfDefaults.EnabledVehicleSeats),
                    ExcludedVehicleIds = ParseUShortList(lrfObj, "excludedVehicleIds", lrfDefaults.ExcludedVehicleIds),
                    EnabledTurretWeaponIds = ParseUShortList(lrfObj, "enabledTurretWeaponIds", lrfDefaults.EnabledTurretWeaponIds),
                    ExcludedWeaponIds = ParseUShortList(lrfObj, "excludedWeaponIds", lrfDefaults.ExcludedWeaponIds)
                };
            }

            if (root.TryGetValue("smokeLaunchers", out var smokeVal) && smokeVal.AsArray() is JsonArray sl)
            {
                for (var i = 0; i < sl.Count; i++)
                {
                    if (sl[i].AsObject() is JsonObject sm)
                    {
                        cfg.SmokeLaunchers.Add(new SmokeCountermeasureRule
                        {
                            RuleId = GetString(sm, "ruleId", $"smoke_{i}"),
                            Enabled = GetBool(sm, "enabled", true),
                            LauncherItemId = GetUInt16(sm, "launcherItemId", 0),
                            CloudRadiusMeters = GetFloat(sm, "cloudRadiusMeters", 15f),
                            CloudDurationSeconds = GetFloat(sm, "cloudDurationSeconds", 22f),
                            CloudForwardOffsetMeters = GetFloat(sm, "cloudForwardOffsetMeters", 18f),
                            CloudBloomDelaySeconds = GetFloat(sm, "cloudBloomDelaySeconds", 1.2f),
                            SalvoDedupeWindowSeconds = GetFloat(sm, "salvoDedupeWindowSeconds", 1.5f),
                            BreaksSamLock = GetBool(sm, "breaksSamLock", true),
                            BreaksAtgmGuidance = GetBool(sm, "breaksAtgmGuidance", true)
                        });
                    }
                }
            }

            if (root.TryGetValue("weapons", out var weaponsVal) && weaponsVal.AsArray() is JsonArray wl)
            {
                for (var i = 0; i < wl.Count; i++)
                {
                    if (wl[i].AsObject() is JsonObject wm)
                    {
                        var guidanceKind = ParseEnum(GetString(wm, "guidanceKind", "SamAircraftOnly"), WeaponGuidanceKind.SamAircraftOnly);
                        var handheldOnly = GetBool(wm, "handheldOnly", false);
                        var defaultClass = guidanceKind == WeaponGuidanceKind.SamAircraftOnly
                            ? (handheldOnly ? GuidedWeaponClass.AaManpads : GuidedWeaponClass.AaVehicle)
                            : (handheldOnly ? GuidedWeaponClass.AtHandheld : GuidedWeaponClass.AtGroundVehicle);
                        var weaponClass = ParseEnum(GetString(wm, "weaponClass", defaultClass.ToString()), defaultClass);
                        var defaultTargetFilter = cfg.GetClassRule(weaponClass)?.TargetFilter ?? GuidedTargetFilter.AircraftOnly;
                        var profile = new GuidedWeaponProfile
                        {
                            ProfileId = GetString(wm, "profileId", $"weapon_{i}"),
                            Enabled = GetBool(wm, "enabled", true),
                            WeaponItemId = GetUInt16(wm, "weaponItemId", 0),
                            WeaponItemGuid = GetString(wm, "weaponItemGuid", string.Empty),
                            VehicleId = GetUInt16(wm, "vehicleId", 0),
                            VehicleGuid = GetString(wm, "vehicleGuid", string.Empty),
                            HandheldOnly = handheldOnly,
                            WeaponClass = weaponClass,
                            GuidanceKind = guidanceKind,
                            UseClassTargetFilter = GetBool(wm, "useClassTargetFilter", true),
                            TargetFilter = ParseEnum(GetString(wm, "targetFilter", defaultTargetFilter.ToString()), defaultTargetFilter),
                            Faction = ParseEnum(GetString(wm, "faction", "Usa"), SeekerFaction.Usa),
                            HudMode = ParseEnum(GetString(wm, "hudMode", "DigitalBrackets"), GuidanceHudMode.DigitalBrackets),
                            LockDurationSeconds = GetFloat(wm, "lockDurationSeconds", 0f),
                            AllowTargetLock = GetBool(wm, "allowTargetLock", true),
                            MinRangeMeters = GetFloat(wm, "minRangeMeters", 60f),
                            MaxRangeMeters = GetFloat(wm, "maxRangeMeters", 500f),
                            SeekerConeHalfAngleDeg = GetFloat(wm, "seekerConeHalfAngleDeg", 6.0f),
                            TrackingGimbalHalfAngleDeg = GetFloat(
                                wm,
                                "trackingGimbalHalfAngleDeg",
                                cfg.GetClassRule(weaponClass)?.DefaultTrackingGimbalHalfAngleDeg ?? 22f),
                            SightFovDegrees = GetFloat(wm, "sightFovDegrees", 28f),
                            RequireLockToGuide = GetBool(wm, "requireLockToGuide", true),
                            RequireGuidanceKeyForAtgm = GetBool(wm, "requireGuidanceKeyForAtgm", false),
                            AllowUnguidedShotWithoutLock = GetBool(wm, "allowUnguidedShotWithoutLock", true),
                            ArmingDistanceMeters = GetFloat(
                                wm,
                                "armingDistanceMeters",
                                guidanceKind == WeaponGuidanceKind.AtgmSaclos
                                    ? GuidedOrdnanceConfig.DefaultAtgmArmingDistanceMeters
                                    : (cfg.GetClassRule(weaponClass)?.DefaultArmingDistanceMeters ?? 14f)),
                            AtgmToggleGuidanceOnPress = GetBool(wm, "atgmToggleGuidanceOnPress", false),
                            AutoAcquireOnAds = GetBool(wm, "autoAcquireOnAds", true),
                            IgnoreGuidanceKeyWhenAdsOnly = GetBool(wm, "ignoreGuidanceKeyWhenAdsOnly", true),
                            MissileSpeedMps = GetFloat(wm, "missileSpeedMps", 115f),
                            MaxTurnRateDegPerSec = GetFloat(wm, "maxTurnRateDegPerSec", 36f),
                            ProximityFuseMeters = GetFloat(wm, "proximityFuseMeters", 5.0f),
                            TrailEffectIntervalSeconds = GetFloat(wm, "trailEffectIntervalSeconds", 0.08f),
                            FlightTrailEffectId = GetUInt16(wm, "flightTrailEffectId", 0),
                            ExplosionEffectId = GetUInt16(wm, "explosionEffectId", 0),
                            BlastRadiusMeters = GetFloat(wm, "blastRadiusMeters", 8.5f),
                            PlayerDamage = GetFloat(wm, "playerDamage", 160f),
                            ZombieDamage = GetFloat(wm, "zombieDamage", 400f),
                            VehicleDamage = GetFloat(wm, "vehicleDamage", 1500f),
                            BarricadeDamage = GetFloat(wm, "barricadeDamage", 360f),
                            StructureDamage = GetFloat(wm, "structureDamage", 0f)
                        };
                        if (profile.WeaponItemId != 0 || profile.ParsedWeaponGuid != Guid.Empty)
                        {
                            cfg.Weapons.Add(profile);
                        }
                    }
                }
            }

            return cfg;
        }

        private static JsonValue ClassMatrixToJson(GuidedWeaponClassMatrix matrix)
        {
            var m = matrix ?? new GuidedWeaponClassMatrix();
            var obj = new JsonObject();
            obj.Set("AA_MANPADS", ClassRuleToJson(m.AaManpads));
            obj.Set("AA_VEHICLE", ClassRuleToJson(m.AaVehicle));
            obj.Set("AT_HANDHELD", ClassRuleToJson(m.AtHandheld));
            obj.Set("AT_GROUND_VEHICLE", ClassRuleToJson(m.AtGroundVehicle));
            obj.Set("AGM_AIR_TO_GROUND", ClassRuleToJson(m.AgmAirToGround));
            obj.Set("AGM_AIR_ANTI_HELI", ClassRuleToJson(m.AgmAirAntiHeli));
            return JsonValue.FromObject(obj);
        }

        private static JsonValue ClassRuleToJson(GuidedWeaponClassRule r)
        {
            var rule = r ?? new GuidedWeaponClassRule();
            var o = new JsonObject();
            o.Set("enabled", JsonValue.FromBoolean(rule.Enabled));
            o.Set("targetFilter", JsonValue.FromString(rule.TargetFilter.ToString()));
            o.Set("useHandheldLockTimer", JsonValue.FromBoolean(rule.UseHandheldLockTimer));
            o.Set("lockDurationOverrideSeconds", SafeDouble(rule.LockDurationOverrideSeconds));
            o.Set("allowTargetLock", JsonValue.FromBoolean(rule.AllowTargetLock));
            o.Set("flaresCanDecoy", JsonValue.FromBoolean(rule.FlaresCanDecoy));
            o.Set("smokeBreaksGuidance", JsonValue.FromBoolean(rule.SmokeBreaksGuidance));
            o.Set("defaultHudMode", JsonValue.FromString(rule.DefaultHudMode.ToString()));
            o.Set("defaultArmingDistanceMeters", SafeDouble(rule.DefaultArmingDistanceMeters));
            o.Set("defaultMaxRangeMeters", SafeDouble(rule.DefaultMaxRangeMeters));
            o.Set("defaultSeekerConeHalfAngleDeg", SafeDouble(rule.DefaultSeekerConeHalfAngleDeg));
            o.Set("defaultTrackingGimbalHalfAngleDeg", SafeDouble(rule.DefaultTrackingGimbalHalfAngleDeg));
            o.Set("defaultMissileSpeedMps", SafeDouble(rule.DefaultMissileSpeedMps));
            return JsonValue.FromObject(o);
        }

        private static GuidedWeaponClassMatrix ParseClassMatrix(JsonObject root)
        {
            var matrix = new GuidedWeaponClassMatrix();
            if (!root.TryGetValue("classMatrix", out var val) || !(val.AsObject() is JsonObject obj))
            {
                return matrix;
            }

            ApplyClassRule(obj, "AA_MANPADS", matrix.AaManpads);
            ApplyClassRule(obj, "AA_VEHICLE", matrix.AaVehicle);
            ApplyClassRule(obj, "AT_HANDHELD", matrix.AtHandheld);
            ApplyClassRule(obj, "AT_GROUND_VEHICLE", matrix.AtGroundVehicle);
            ApplyClassRule(obj, "AGM_AIR_TO_GROUND", matrix.AgmAirToGround);
            ApplyClassRule(obj, "AGM_AIR_ANTI_HELI", matrix.AgmAirAntiHeli);
            return matrix;
        }

        private static void ApplyClassRule(JsonObject parent, string key, GuidedWeaponClassRule target)
        {
            if (!parent.TryGetValue(key, out var val) || !(val.AsObject() is JsonObject o))
            {
                return;
            }

            target.Enabled = GetBool(o, "enabled", target.Enabled);
            target.TargetFilter = ParseEnum(GetString(o, "targetFilter", target.TargetFilter.ToString()), target.TargetFilter);
            target.UseHandheldLockTimer = GetBool(o, "useHandheldLockTimer", target.UseHandheldLockTimer);
            target.LockDurationOverrideSeconds = GetFloat(o, "lockDurationOverrideSeconds", target.LockDurationOverrideSeconds);
            target.AllowTargetLock = GetBool(o, "allowTargetLock", target.AllowTargetLock);
            target.FlaresCanDecoy = GetBool(o, "flaresCanDecoy", target.FlaresCanDecoy);
            target.SmokeBreaksGuidance = GetBool(o, "smokeBreaksGuidance", target.SmokeBreaksGuidance);
            target.DefaultHudMode = ParseEnum(GetString(o, "defaultHudMode", target.DefaultHudMode.ToString()), target.DefaultHudMode);
            target.DefaultArmingDistanceMeters = GetFloat(o, "defaultArmingDistanceMeters", target.DefaultArmingDistanceMeters);
            target.DefaultMaxRangeMeters = GetFloat(o, "defaultMaxRangeMeters", target.DefaultMaxRangeMeters);
            target.DefaultSeekerConeHalfAngleDeg = GetFloat(o, "defaultSeekerConeHalfAngleDeg", target.DefaultSeekerConeHalfAngleDeg);
            target.DefaultTrackingGimbalHalfAngleDeg = GetFloat(o, "defaultTrackingGimbalHalfAngleDeg", target.DefaultTrackingGimbalHalfAngleDeg);
            target.DefaultMissileSpeedMps = GetFloat(o, "defaultMissileSpeedMps", target.DefaultMissileSpeedMps);
        }

        private static bool MatchesLegacyPreV11AtgmArmingDistance(float armingDistanceMeters) =>
            Math.Abs(armingDistanceMeters - 14f) < 0.01f ||
            Math.Abs(armingDistanceMeters - 16f) < 0.01f;

        private static void MigrateLegacyAtgmClassArmingDistance(GuidedWeaponClassRule rule)
        {
            if (rule != null && MatchesLegacyPreV11AtgmArmingDistance(rule.DefaultArmingDistanceMeters))
            {
                rule.DefaultArmingDistanceMeters = GuidedOrdnanceConfig.DefaultAtgmArmingDistanceMeters;
            }
        }

        private static void CapClassRuleToVisibilityDefaults(GuidedWeaponClassRule target, GuidedWeaponClassRule defaults)
        {
            if (target == null || defaults == null)
            {
                return;
            }

            if (target.DefaultMaxRangeMeters <= 0f || target.DefaultMaxRangeMeters > defaults.DefaultMaxRangeMeters)
            {
                target.DefaultMaxRangeMeters = defaults.DefaultMaxRangeMeters;
            }

            if (target.DefaultSeekerConeHalfAngleDeg <= 0f || target.DefaultSeekerConeHalfAngleDeg > defaults.DefaultSeekerConeHalfAngleDeg)
            {
                target.DefaultSeekerConeHalfAngleDeg = defaults.DefaultSeekerConeHalfAngleDeg;
            }
        }

        private static bool MatchesLegacyPreV10AtgmDamage(string profileId, float vehicleDamage)
        {
            if (vehicleDamage <= 0f)
            {
                return true;
            }

            if (string.Equals(profileId, "tow2_digital_atgm", StringComparison.OrdinalIgnoreCase))
            {
                return Math.Abs(vehicleDamage - 3950f) < 0.01f || Math.Abs(vehicleDamage - 3800f) < 0.01f;
            }

            if (string.Equals(profileId, "agm114_hellfire_atgm", StringComparison.OrdinalIgnoreCase))
            {
                return Math.Abs(vehicleDamage - 4600f) < 0.01f || Math.Abs(vehicleDamage - 4500f) < 0.01f;
            }

            if (string.Equals(profileId, "shturm_v_9m114_atgm", StringComparison.OrdinalIgnoreCase))
            {
                return Math.Abs(vehicleDamage - 4150f) < 0.01f || Math.Abs(vehicleDamage - 4200f) < 0.01f;
            }

            if (string.Equals(profileId, "konkurs_9m113_atgm", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(profileId, "brdm2_konkurs_9m113_atgm", StringComparison.OrdinalIgnoreCase))
            {
                return Math.Abs(vehicleDamage - 3650f) < 0.01f;
            }

            if (string.Equals(profileId, "bastion_9m117_atgm", StringComparison.OrdinalIgnoreCase))
            {
                return Math.Abs(vehicleDamage - 3750f) < 0.01f || Math.Abs(vehicleDamage - 3800f) < 0.01f;
            }

            if (string.Equals(profileId, "refleks_9m119_atgm", StringComparison.OrdinalIgnoreCase))
            {
                return Math.Abs(vehicleDamage - 4100f) < 0.01f || Math.Abs(vehicleDamage - 4600f) < 0.01f;
            }

            return false;
        }

        private static bool MatchesLegacyPreV13SamDamage(string profileId, float vehicleDamage)
        {
            if (vehicleDamage <= 0f)
            {
                return true;
            }

            if (string.Equals(profileId, "manpads_igla_9k38_sam", StringComparison.OrdinalIgnoreCase))
            {
                return Math.Abs(vehicleDamage - 1350f) < 0.01f;
            }

            if (string.Equals(profileId, "manpads_stinger_fim92_sam", StringComparison.OrdinalIgnoreCase))
            {
                return Math.Abs(vehicleDamage - 1450f) < 0.01f;
            }

            if (string.Equals(profileId, "uaz452_igla_sam", StringComparison.OrdinalIgnoreCase))
            {
                return Math.Abs(vehicleDamage - 1650f) < 0.01f;
            }

            if (string.Equals(profileId, "avenger_stinger_sam", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(profileId, "lav_ad_stinger_sam", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(profileId, "linebacker_stinger_sam", StringComparison.OrdinalIgnoreCase))
            {
                return Math.Abs(vehicleDamage - 1700f) < 0.01f;
            }

            if (string.Equals(profileId, "tunguska_9m311_sam", StringComparison.OrdinalIgnoreCase))
            {
                return Math.Abs(vehicleDamage - 1850f) < 0.01f;
            }

            if (string.Equals(profileId, "viper_aim9_sidewinder_sam", StringComparison.OrdinalIgnoreCase))
            {
                return Math.Abs(vehicleDamage - 1950f) < 0.01f;
            }

            return false;
        }

        private static JsonValue SafeDouble(float v) =>
            JsonValue.FromDouble(float.IsNaN(v) || float.IsInfinity(v) ? 0.0 : (double)v);

        private static JsonValue SeatRulesToJson(List<LaserRangefinderSeatRule> rules)
        {
            var arr = new JsonArray();
            if (rules != null)
            {
                for (var i = 0; i < rules.Count; i++)
                {
                    var r = rules[i];
                    if (r == null || r.VehicleId == 0)
                    {
                        continue;
                    }

                    var obj = new JsonObject();
                    obj.Set("vehicleId", JsonValue.FromInteger(r.VehicleId));
                    obj.Set("seatIndex", JsonValue.FromInteger(r.SeatIndex));
                    obj.Set("allowedWeaponIds", UShortListToJson(r.AllowedWeaponIds));
                    arr.Add(JsonValue.FromObject(obj));
                }
            }

            return JsonValue.FromArray(arr);
        }

        private static List<LaserRangefinderSeatRule> ParseSeatRules(
            JsonObject parent,
            string key,
            List<LaserRangefinderSeatRule> fallback)
        {
            if (!parent.TryGetValue(key, out var val) || !(val.AsArray() is JsonArray arr))
            {
                return fallback;
            }

            var list = new List<LaserRangefinderSeatRule>(arr.Count);
            for (var i = 0; i < arr.Count; i++)
            {
                if (arr[i].AsObject() is JsonObject o)
                {
                    var vid = GetUInt16(o, "vehicleId", 0);
                    if (vid == 0)
                    {
                        continue;
                    }

                    list.Add(new LaserRangefinderSeatRule
                    {
                        VehicleId = vid,
                        SeatIndex = GetByte(o, "seatIndex", 0),
                        AllowedWeaponIds = ParseUShortList(o, "allowedWeaponIds", new List<ushort>())
                    });
                }
            }

            return list;
        }

        private static JsonValue UShortListToJson(List<ushort> items)
        {
            var arr = new JsonArray();
            if (items != null)
            {
                for (var i = 0; i < items.Count; i++)
                {
                    arr.Add(JsonValue.FromInteger(items[i]));
                }
            }

            return JsonValue.FromArray(arr);
        }

        private static List<ushort> ParseUShortList(JsonObject parent, string key, List<ushort> fallback)
        {
            if (!parent.TryGetValue(key, out var val) || !(val.AsArray() is JsonArray arr))
            {
                return fallback;
            }

            var list = new List<ushort>(arr.Count);
            for (var i = 0; i < arr.Count; i++)
            {
                if (arr[i].TryGetUInt16(out var id) && id != 0 && !list.Contains(id))
                {
                    list.Add(id);
                }
            }

            return list;
        }

        private static JsonValue KeyToJson(OrdnanceKeyBinding b)
        {
            var effective = b ?? new OrdnanceKeyBinding();
            var obj = new JsonObject();
            obj.Set("source", JsonValue.FromString(effective.Source.ToString()));
            obj.Set("pluginKeyIndex", JsonValue.FromInteger(effective.PluginKeyIndex));
            obj.Set("toggleMode", JsonValue.FromBoolean(effective.ToggleMode));
            return JsonValue.FromObject(obj);
        }

        private static OrdnanceKeyBinding ParseKey(JsonObject parent, string key, OrdnanceKeyBinding fallback)
        {
            if (parent.TryGetValue(key, out var val) && val.AsObject() is JsonObject m)
            {
                return new OrdnanceKeyBinding
                {
                    Source = ParseEnum(GetString(m, "source", fallback.Source.ToString()), fallback.Source),
                    PluginKeyIndex = (byte)Math.Max(0, Math.Min(4, GetInt(m, "pluginKeyIndex", fallback.PluginKeyIndex))),
                    ToggleMode = GetBool(m, "toggleMode", fallback.ToggleMode)
                };
            }

            return fallback.Clone();
        }

        private static TEnum ParseEnum<TEnum>(string value, TEnum fallback) where TEnum : struct =>
            Enum.TryParse<TEnum>(value, ignoreCase: true, out var parsed) ? parsed : fallback;

        private static string GetString(JsonObject obj, string key, string fallback) =>
            obj.TryGetValue(key, out var v) && v.AsString() is string s ? s : fallback;

        private static bool GetBool(JsonObject obj, string key, bool fallback) =>
            obj.TryGetValue(key, out var v) && v.TryGetBoolean(out var b) ? b : fallback;

        private static int GetInt(JsonObject obj, string key, int fallback) =>
            obj.TryGetValue(key, out var v) && v.TryGetInt32(out var i) ? i : fallback;

        private static short GetInt16(JsonObject obj, string key, short fallback) =>
            obj.TryGetValue(key, out var v) && v.TryGetInt32(out var i) && i >= short.MinValue && i <= short.MaxValue
                ? (short)i
                : fallback;

        private static ushort GetUInt16(JsonObject obj, string key, ushort fallback) =>
            obj.TryGetValue(key, out var v) && v.TryGetUInt16(out var u) ? u : fallback;

        private static byte GetByte(JsonObject obj, string key, byte fallback) =>
            obj.TryGetValue(key, out var v) && v.TryGetByte(out var b) ? b : fallback;

        private static float GetFloat(JsonObject obj, string key, float fallback) =>
            obj.TryGetValue(key, out var v) && v.TryGetDouble(out var d) && !double.IsNaN(d) && !double.IsInfinity(d)
                ? (float)d
                : fallback;
    }
}
