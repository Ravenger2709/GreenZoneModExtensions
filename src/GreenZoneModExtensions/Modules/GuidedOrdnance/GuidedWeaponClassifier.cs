using System;
using System.Collections.Generic;
using System.Globalization;

namespace GreenZone.ModExtensions.Modules.GuidedOrdnance
{
    /// <summary>
    /// Zero-hardcoded-ID token-boundary classifier that maps any current or future modded weapon
    /// (handheld launcher, ground vehicle turret, or aircraft weapon) to its IRL
    /// <see cref="GuidedWeaponClass"/>, faction audio, HUD capability, and synthesized
    /// <see cref="GuidedWeaponProfile"/> driven strictly by <see cref="GuidedWeaponClassMatrix"/>.
    /// </summary>
    public static class GuidedWeaponClassifier
    {
        private static readonly string[] UnguidedExclusionTokens =
        {
            "rpg", "rpg7", "rpg-7", "rpg26", "rpg-26", "rpg29", "rpg-29", "pg-7", "pg7",
            "рпг", "рпг7", "рпг-7", "рпг-26", "пг-7",
            "at4", "at-4", "m72", "law", "smaw", "carl", "gustav", "panzerfaust", "bazooka",
            "hydra", "s-5", "s-5k", "s5k", "s-8", "s8", "s-13", "s13", "nar", "нар", "ub32", "ub-32", "b8v20",
            "mortar", "m121", "m252", "миномёт", "миномет", "мина",
            "vog", "vog-25", "vog25", "вог", "вог-25", "gp-25", "gp25", "гп-25", "m203", "m406", "mk19", "mk-19", "m430", "ags", "агс",
            "smoke", "tucha", "902v", "902b", "m257", "3d6", "3d17", "туча", "дым", "дымовой",
            "flare", "лтц", "ловушка",
            "shrapnel", "buckshot", "rifle", "pistol", "carbine", "shotgun", "sniper", "smg",
            "автомат", "винтовка", "пистолет", "дробовик", "пулемёт", "пулемет", "гранатомёт", "гранатомет",
            "shkval", "autocannon", "bushmaster", "kpvt", "pkt", "kord", "dshk", "m2hb", "m240", "m249", "m134", "minigun", "gau", "m197", "m230", "yakb", "2a42", "2a72", "2a46", "m256", "zu-23", "zsu", "gsh"
        };

        private static readonly string[] AaTokens =
        {
            "manpads", "sam", "aa", "aam", "stinger", "fim-92", "fim92", "igla", "9k38", "9m39", "verba", "9k333",
            "strela", "9k32", "mistral", "starstreak", "sidewinder", "aim-9", "aim9", "aim-120", "amraam",
            "r-73", "r73", "r-60", "r60", "r-27", "r27", "9m311", "57e6", "9m331", "9m330", "9m33",
            "tunguska", "pantsir", "tor", "buk", "roland", "crotale", "avenger", "linebacker",
            "пзрк", "зур", "пво", "игла", "стингер", "верба", "стрела", "тунгуска", "панцирь"
        };

        private static readonly string[] ManpadsWeaponTokens =
        {
            "manpads", "igla", "9k38", "9m39", "verba", "9k333", "strela", "9k32", "stinger", "fim-92", "fim92", "mistral", "starstreak",
            "пзрк", "игла", "стингер", "верба", "стрела"
        };

        private static readonly string[] DigitalSamPlatformTokens =
        {
            "tunguska", "9m311", "pantsir", "57e6", "tor", "9m331", "buk", "osa", "roland", "crotale",
            "avenger", "lav-ad", "lav_ad", "lavad", "linebacker", "m6",
            "sidewinder", "aim-9", "aim9", "r-73", "r73", "r-60", "r60", "amraam", "aim-120"
        };

        private static readonly string[] AirAntiHeliAtgmTokens =
        {
            "shturm", "9m114", "ataka", "9m120", "vikhr", "9k121", "9a4172", "lmur",
            "штурм", "атака", "вихрь"
        };

        private static readonly string[] AirToGroundAgmTokens =
        {
            "hellfire", "agm-114", "agm114", "agm-65", "agm65", "agm", "maverick", "brimstone", "pars", "mokopa",
            "kh-25", "kh25", "kh-29", "kh29", "kh-38", "kh38", "х-25", "х-29", "х-38",
            "atgm", "птур", "птрк"
        };

        private static readonly string[] GroundAtgmTokens =
        {
            "atgm", "at-gm", "tow", "tow-2", "tow2", "bgm-71", "bgm71",
            "konkurs", "9m113", "9k113", "bastion", "9m117", "refleks", "9m119", "svir", "kobra", "9m112",
            "kornet", "9m133", "9k135", "metis", "9m115", "fagot", "9m111", "malyutka", "malutka", "9m14",
            "krizantema", "khrizantema", "9m123", "shturm", "9m114", "ataka", "9m120",
            "javelin", "fgm-148", "fgm148", "nlaw", "spike", "milan", "eryx", "hot", "bill", "hellfire", "agm-114",
            "птур", "птрк", "конкурс", "бастион", "рефлекс", "корнет", "метис", "фагот", "малютка", "хризантема", "джавелин", "штурм", "атака"
        };

        private static readonly string[] DigitalAtgmPlatformTokens =
        {
            "tow", "tow-2", "tow2", "hellfire", "agm", "maverick", "brimstone", "javelin", "fgm-148", "spike",
            "bradley", "stryker", "lav", "apache", "viper", "cobra", "abrams", "kornet-em", "khrizantema", "digital", "ibas", "itas", "tads"
        };

        private static readonly string[] RussianOriginTokens =
        {
            "igla", "verba", "strela", "tunguska", "pantsir", "tor", "buk", "osa", "shilka",
            "9m", "9k", "9m311", "9m39", "9k38", "9m113", "9m114", "9m117", "9m119", "9m120", "9m123", "9m133", "9k121",
            "r-73", "r73", "r-60", "r60", "r-27", "kh-25", "kh-29", "kh-38",
            "shturm", "ataka", "vikhr", "konkurs", "bastion", "refleks", "kornet", "metis", "fagot", "malyutka", "krizantema", "khrizantema",
            "uaz", "btr", "bmp", "bmd", "brdm", "mtlb", "mt-lb", "t-55", "t-72", "t-80", "t-90", "mi-24", "mi-28", "ka-52", "su-25", "mig",
            "игла", "верба", "стрела", "тунгуска", "панцирь", "штурм", "атака", "вихрь", "конкурс", "бастион", "рефлекс", "корнет", "пзрк", "зур", "птур", "птрк"
        };

        /// <summary>
        /// Attempts to classify an unlisted weapon strictly by its semantic class (<c>AA</c> / <c>MANPADS</c> /
        /// <c>AT</c> / <c>ATGM</c> / <c>AGM</c>) and platform (<c>handheld</c> / <c>ground</c> / <c>aircraft</c>),
        /// synthesizing a ready-to-use <see cref="GuidedWeaponProfile"/> from <paramref name="config"/>'s
        /// <see cref="GuidedWeaponClassMatrix"/> without requiring any hardcoded weapon ID.
        /// </summary>
        public static bool TryClassifyAuto(
            OrdnanceShooterSnapshot shooter,
            GuidedOrdnanceConfig config,
            out GuidedWeaponProfile profile)
        {
            profile = null;
            if (shooter == null || config == null || !config.AutoClassifyUnknownWeapons)
            {
                return false;
            }

            if (shooter.EquippedWeaponId == 0 && shooter.EquippedWeaponGuid == Guid.Empty)
            {
                return false;
            }

            // Never classify configured smoke launchers as guided missiles.
            if (shooter.EquippedWeaponId != 0 && config.FindSmokeRule(shooter.EquippedWeaponId) != null)
            {
                return false;
            }

            var isVehicleMountedWeapon = shooter.VehicleInstanceId != 0 && shooter.EquippedWeaponIsTurret;
            // GuidedOrdnance intercepts UseableGun.onProjectileSpawned, which ONLY fires for projectile launchers.
            // Requiring EquippedWeaponIsProjectile on BOTH handheld and vehicle weapons guarantees bullet-firing
            // AA autocannons (e.g. 2A38 30mm, Gepard 35mm, ZSU-23) and rifles can NEVER falsely trigger missile lock!
            if (!shooter.EquippedWeaponIsProjectile)
            {
                return false;
            }

            var weaponText = CombineText(
                shooter.EquippedWeaponAssetName,
                shooter.EquippedWeaponDisplayName,
                shooter.EquippedMagazineAssetName,
                shooter.EquippedMagazineDisplayName);
            if (string.IsNullOrEmpty(weaponText))
            {
                return false;
            }

            // Reject explicitly unguided rockets, grenade launchers, mortars, smoke, rifles, cannons.
            // Note: guard against compound names like "ATGM" vs "AT" or "Штурм-В" vs "Штурмовая винтовка" via strict token boundaries!
            if (MatchesAnyToken(weaponText, UnguidedExclusionTokens))
            {
                // Allow a weapon whose display name says e.g. "ПТРК ... гранатомёт" ONLY if it explicitly carries an ATGM/SAM token,
                // EXCEPT never override explicit unguided rocket/UBGL/smoke/rifle markers (rpg, hydra, s-5, vog, m406, mk19, smoke, rifle, etc.).
                if (!HasStrongGuidedOverride(weaponText))
                {
                    return false;
                }
            }

            var vehicleText = isVehicleMountedWeapon ? CombineText(shooter.VehicleAssetName, shooter.VehicleDisplayName) : string.Empty;
            var combinedAll = CombineText(weaponText, vehicleText);
            var isAircraftPlatform = isVehicleMountedWeapon && shooter.VehicleEngine.HasValue &&
                (shooter.VehicleEngine.Value == VehicleEngineKind.Helicopter || shooter.VehicleEngine.Value == VehicleEngineKind.Plane);

            GuidedWeaponClass detectedClass;
            if (!TryDetectWeaponClass(weaponText, vehicleText, combinedAll, isVehicleMountedWeapon, isAircraftPlatform, out detectedClass))
            {
                return false;
            }

            var classRule = config.GetClassRule(detectedClass);
            if (classRule == null || !classRule.Enabled)
            {
                return false;
            }

            var faction = DetectFaction(combinedAll);
            var hudMode = DetermineHudMode(detectedClass, classRule, combinedAll);
            var isSam = detectedClass == GuidedWeaponClass.AaManpads || detectedClass == GuidedWeaponClass.AaVehicle;

            var vehicleDmg = shooter.EquippedWeaponVehicleDamage > 0f
                ? shooter.EquippedWeaponVehicleDamage
                : classRule.DefaultVehicleDamage;
            var playerDmg = shooter.EquippedWeaponPlayerDamage > 0f
                ? shooter.EquippedWeaponPlayerDamage
                : classRule.DefaultPlayerDamage;
            var zombieDmg = shooter.EquippedWeaponZombieDamage > 0f
                ? shooter.EquippedWeaponZombieDamage
                : classRule.DefaultZombieDamage;
            var barricadeDmg = isVehicleMountedWeapon
                ? (shooter.EquippedWeaponBarricadeDamage > 0f ? shooter.EquippedWeaponBarricadeDamage : classRule.DefaultBarricadeDamage)
                : 0f; // Handheld MANPADS / ATGMs (on foot OR fired by a vehicle passenger) never raid base barricades by default.
            var maxRange = classRule.DefaultMaxRangeMeters;
            var explosionFx = shooter.EquippedWeaponExplosionEffectId != 0
                ? shooter.EquippedWeaponExplosionEffectId
                : (faction == SeekerFaction.Ru ? classRule.DefaultRuExplosionEffectId : classRule.DefaultUsaExplosionEffectId);
            var trailFx = faction == SeekerFaction.Ru
                ? classRule.DefaultRuFlightTrailEffectId
                : classRule.DefaultUsaFlightTrailEffectId;

            profile = new GuidedWeaponProfile
            {
                ProfileId = $"auto_{detectedClass.ToString().ToLowerInvariant()}_{shooter.EquippedWeaponId}",
                Enabled = true,
                WeaponItemId = shooter.EquippedWeaponId,
                WeaponItemGuid = shooter.EquippedWeaponGuid != Guid.Empty ? shooter.EquippedWeaponGuid.ToString("N") : string.Empty,
                HandheldOnly = !isVehicleMountedWeapon,
                WeaponClass = detectedClass,
                GuidanceKind = isSam ? WeaponGuidanceKind.SamAircraftOnly : WeaponGuidanceKind.AtgmSaclos,
                TargetFilter = classRule.TargetFilter,
                UseClassTargetFilter = true,
                Faction = faction,
                HudMode = hudMode,
                LockDurationSeconds = 0f, // Inherits handheldLockDurationSeconds / vehicleLockDurationSeconds via ClassMatrix!
                AllowTargetLock = classRule.AllowTargetLock,
                MinRangeMeters = classRule.DefaultMinRangeMeters,
                MaxRangeMeters = maxRange,
                SeekerConeHalfAngleDeg = classRule.DefaultSeekerConeHalfAngleDeg,
                TrackingGimbalHalfAngleDeg = classRule.DefaultTrackingGimbalHalfAngleDeg,
                SightFovDegrees = isAircraftPlatform ? 50f : 28f,
                RequireLockToGuide = isSam,
                RequireGuidanceKeyForAtgm = false,
                AllowUnguidedShotWithoutLock = true,
                ArmingDistanceMeters = classRule.DefaultArmingDistanceMeters,
                AtgmToggleGuidanceOnPress = false,
                AutoAcquireOnAds = classRule.DefaultAutoAcquireOnAds,
                IgnoreGuidanceKeyWhenAdsOnly = classRule.DefaultIgnoreGuidanceKeyWhenAdsOnly,
                MissileSpeedMps = classRule.DefaultMissileSpeedMps,
                MaxTurnRateDegPerSec = classRule.DefaultMaxTurnRateDegPerSec,
                ProximityFuseMeters = classRule.DefaultProximityFuseMeters,
                TrailEffectIntervalSeconds = 0.08f,
                FlightTrailEffectId = trailFx,
                ExplosionEffectId = explosionFx,
                BlastRadiusMeters = classRule.DefaultBlastRadiusMeters,
                PlayerDamage = playerDmg,
                ZombieDamage = zombieDmg,
                VehicleDamage = vehicleDmg,
                BarricadeDamage = barricadeDmg,
                StructureDamage = 0f
            };
            return true;
        }

        private static bool TryDetectWeaponClass(
            string weaponText,
            string vehicleText,
            string combinedAll,
            bool isInVehicle,
            bool isAircraftPlatform,
            out GuidedWeaponClass detectedClass)
        {
            detectedClass = GuidedWeaponClass.AaManpads;

            // 1. AA / SAM / MANPADS / Air-to-Air missiles
            if (MatchesAnyToken(weaponText, AaTokens))
            {
                if (!isInVehicle)
                {
                    detectedClass = GuidedWeaponClass.AaManpads;
                    return true;
                }

                // Pintle-mounted MANPADS on a light vehicle with NO radar/FLIR FCS (e.g. UAZ-452 Igla) -> AA_MANPADS (6s)!
                if (!isAircraftPlatform &&
                    MatchesAnyToken(weaponText, ManpadsWeaponTokens) &&
                    !MatchesAnyToken(combinedAll, DigitalSamPlatformTokens))
                {
                    detectedClass = GuidedWeaponClass.AaManpads;
                    return true;
                }

                detectedClass = GuidedWeaponClass.AaVehicle;
                return true;
            }

            // 2. Aircraft Air-to-Ground / Dual-Role Anti-Heli ATGMs
            if (isAircraftPlatform)
            {
                if (MatchesAnyToken(weaponText, AirAntiHeliAtgmTokens))
                {
                    detectedClass = GuidedWeaponClass.AgmAirAntiHeli;
                    return true;
                }

                if (MatchesAnyToken(weaponText, AirToGroundAgmTokens) || MatchesAnyToken(weaponText, GroundAtgmTokens))
                {
                    detectedClass = GuidedWeaponClass.AgmAirToGround;
                    return true;
                }

                return false;
            }

            // 3. Handheld infantry ATGMs (Javelin / Kornet / NLAW / Spike)
            if (!isInVehicle)
            {
                if (MatchesAnyToken(weaponText, GroundAtgmTokens))
                {
                    detectedClass = GuidedWeaponClass.AtHandheld;
                    return true;
                }

                return false;
            }

            // 4. Ground / Sea vehicle ATGMs (TOW / Konkurs / Bastion / Refleks / Kornet-EM / Khrizantema)
            if (MatchesAnyToken(weaponText, GroundAtgmTokens) || MatchesAnyToken(weaponText, AirToGroundAgmTokens))
            {
                detectedClass = GuidedWeaponClass.AtGroundVehicle;
                return true;
            }

            return false;
        }

        private static bool HasStrongGuidedOverride(string weaponText)
        {
            // Never override if weapon explicitly carries hard unguided ordnance markers!
            if (MatchesAnyToken(weaponText, new[]
                {
                    "rpg", "rpg7", "rpg-7", "rpg26", "rpg-26", "pg-7", "pg7", "рпг", "рпг7", "рпг-7", "пг-7",
                    "at4", "at-4", "m72", "law", "smaw", "hydra", "s-5", "s-5k", "s5k", "s-8", "s8", "s-13", "nar", "нар",
                    "mortar", "m121", "миномёт", "миномет", "vog", "вог", "m203", "m406", "gp-25", "гп-25", "mk19", "mk-19", "ags", "агс",
                    "smoke", "tucha", "туча", "дым", "m257", "flare", "лтц",
                    "rifle", "pistol", "carbine", "shotgun", "автомат", "винтовка", "пистолет", "пулемёт", "пулемет"
                }))
            {
                return false;
            }

            return MatchesAnyToken(weaponText, AaTokens) ||
                   MatchesAnyToken(weaponText, GroundAtgmTokens) ||
                   MatchesAnyToken(weaponText, AirToGroundAgmTokens) ||
                   MatchesAnyToken(weaponText, AirAntiHeliAtgmTokens);
        }

        private static SeekerFaction DetectFaction(string combinedText)
        {
            return MatchesAnyToken(combinedText, RussianOriginTokens) ? SeekerFaction.Ru : SeekerFaction.Usa;
        }

        private static GuidanceHudMode DetermineHudMode(
            GuidedWeaponClass weaponClass,
            GuidedWeaponClassRule rule,
            string combinedText)
        {
            if (weaponClass == GuidedWeaponClass.AaManpads)
            {
                return GuidanceHudMode.AudioOnly;
            }

            if (weaponClass == GuidedWeaponClass.AaVehicle || weaponClass == GuidedWeaponClass.AgmAirToGround)
            {
                return rule.DefaultHudMode;
            }

            if (MatchesAnyToken(combinedText, DigitalAtgmPlatformTokens))
            {
                return GuidanceHudMode.DigitalBrackets;
            }

            return rule.DefaultHudMode;
        }

        private static string CombineText(params string[] parts)
        {
            var nonEmpty = new List<string>(parts.Length);
            for (var i = 0; i < parts.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(parts[i]))
                {
                    nonEmpty.Add(parts[i].Trim().ToLowerInvariant());
                }
            }

            return nonEmpty.Count > 0 ? string.Join(" ", nonEmpty) : string.Empty;
        }

        /// <summary>
        /// Token-boundary substring matcher preventing false positives like "Apache" -> "aa",
        /// "Штурмовая" -> "штурм", or "ZiS-S-53" -> "s-5".
        /// </summary>
        public static bool MatchesAnyToken(string lowerText, IReadOnlyList<string> tokens)
        {
            if (string.IsNullOrEmpty(lowerText) || tokens == null || tokens.Count == 0)
            {
                return false;
            }

            for (var i = 0; i < tokens.Count; i++)
            {
                var token = tokens[i];
                if (string.IsNullOrEmpty(token))
                {
                    continue;
                }

                if (ContainsToken(lowerText, token))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool ContainsToken(string lowerText, string lowerToken)
        {
            if (string.IsNullOrEmpty(lowerText) || string.IsNullOrEmpty(lowerToken))
            {
                return false;
            }

            var start = 0;
            while (start <= lowerText.Length - lowerToken.Length)
            {
                var idx = lowerText.IndexOf(lowerToken, start, StringComparison.Ordinal);
                if (idx < 0)
                {
                    return false;
                }

                var leftOk = idx == 0 || !IsTokenChar(lowerText[idx - 1]);
                var rightPos = idx + lowerToken.Length;
                var rightOk = rightPos >= lowerText.Length || !IsTokenChar(lowerText[rightPos]);

                // Guard hyphenated codes like "zis-s-53" where "s-5" is followed by digit '3' or preceded by hyphenated letter.
                if (leftOk && rightOk && lowerToken.IndexOf('-') >= 0)
                {
                    if (idx > 0 && lowerText[idx - 1] == '-' && idx >= 2 && IsTokenChar(lowerText[idx - 2]))
                    {
                        leftOk = false;
                    }
                }

                if (leftOk && rightOk)
                {
                    return true;
                }

                start = idx + 1;
            }

            return false;
        }

        private static bool IsTokenChar(char c) =>
            char.IsLetterOrDigit(c) || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark;
    }
}
