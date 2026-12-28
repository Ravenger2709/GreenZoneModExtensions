using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using GreenZone.ModExtensions.Contracts;
using GreenZone.ModExtensions.Core;

namespace GreenZone.ModExtensions.Modules.VehicleBallistics
{
    /// <summary>
    /// Declarative JSON configuration for the <c>vehicle-ballistics</c> module
    /// (<c>Modules/vehicle-ballistics.json</c>).
    /// Controls generalized (non-hardcoded) shell-type damage multipliers against vehicles
    /// (HE -20%, AP +20%, SAM -20% vs armor / +20% vs aircraft, RPG &amp; ATGM no penalty)
    /// and configurable crew explosion protection inside armored vehicles.
    /// </summary>
    public sealed class VehicleBallisticsConfig
    {
        public const int CurrentSchemaVersion = 4;

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;

        /// <summary>Enables shell-type vehicle damage multipliers (HE / AP / SAM / ATGM / RPG).</summary>
        public bool EnableOrdnanceMultipliers { get; set; } = true;

        /// <summary>Multiplier applied to HE / ОФС vehicle ordnance against vehicles (default 0.80 = -20%).</summary>
        public float HeVehicleDamageMultiplier { get; set; } = 0.80f;

        /// <summary>Multiplier applied to AP / ББ vehicle ordnance against vehicles (default 1.20 = +20%).</summary>
        public float ApVehicleDamageMultiplier { get; set; } = 1.20f;

        /// <summary>Multiplier applied to shaped-charge anti-tank HEAT / КУМ / БКС ordnance against vehicles (default 1.00 = no HE penalty).</summary>
        public float HeatVehicleDamageMultiplier { get; set; } = 1.00f;

        /// <summary>Multiplier applied to SAM / ЗУР / ПЗРК against non-aircraft (armored/ground/sea) vehicles (default 0.80 = -20%).</summary>
        public float SamArmorDamageMultiplier { get; set; } = 0.80f;

        /// <summary>Multiplier applied to SAM / ЗУР / ПЗРК against aircraft (<c>HELICOPTER</c>, <c>PLANE</c>) (default 1.20 = +20%).</summary>
        public float SamAircraftDamageMultiplier { get; set; } = 1.20f;

        /// <summary>Multiplier applied to ATGM / ПТУР against vehicles (default 1.00 = no penalty).</summary>
        public float AtgmVehicleDamageMultiplier { get; set; } = 1.00f;

        /// <summary>Multiplier applied to unguided anti-tank RPG / РПГ against vehicles (default 1.00 = no penalty).</summary>
        public float RpgVehicleDamageMultiplier { get; set; } = 1.00f;

        /// <summary>When true, HE penalty applies only to armored (<c>!isVulnerable</c>) vehicles; false applies to all vehicles.</summary>
        public bool ApplyHePenaltyOnlyToArmoredVehicles { get; set; } = false;

        /// <summary>When true, AP bonus applies only to armored (<c>!isVulnerable</c>) vehicles; false applies to all vehicles.</summary>
        public bool ApplyApBonusOnlyToArmoredVehicles { get; set; } = false;

        /// <summary>
        /// When true (default), ANY vehicle turret firing an explosive magazine (<c>isExplosive</c>) or
        /// <c>Bullet_Explosion</c>/<c>Rocket_Explosion</c> not matched as SAM/RPG/ATGM/AP is automatically
        /// classified as HE (ОФС) — working automatically for all newly added modded vehicles and ammo.
        /// </summary>
        public bool AutoClassifyExplosiveTurretAmmoAsHe { get; set; } = true;

        /// <summary>Seconds to retain a shooter's last fired turret/launcher shell metadata for delayed projectile/explosion impacts.</summary>
        public float RecentShotWindowSeconds { get; set; } = 20f;

        /// <summary>Aircraft engine names receiving <see cref="SamAircraftDamageMultiplier"/> from SAM/MANPADS.</summary>
        public List<string> AircraftVehicleEngines { get; set; } = new List<string> { "HELICOPTER", "PLANE" };

        /// <summary>Generalized case-insensitive name/display-name keywords identifying SAM / AA missiles (no ID hardcoding).</summary>
        public List<string> SamKeywords { get; set; } = new List<string>();

        /// <summary>Generalized case-insensitive keywords identifying unguided manual-aim AT rockets (RPG).</summary>
        public List<string> RpgKeywords { get; set; } = new List<string>();

        /// <summary>Generalized case-insensitive keywords identifying guided anti-tank missiles (ATGM / ПТУР).</summary>
        public List<string> AtgmKeywords { get; set; } = new List<string>();

        /// <summary>Generalized case-insensitive keywords identifying armor-piercing rounds (ББ / AP / APDS / APFSDS / APHE).</summary>
        public List<string> ApKeywords { get; set; } = new List<string>();

        /// <summary>Generalized case-insensitive keywords identifying anti-tank shaped-charge rounds (HEAT / HEAT-FS / КУМ / 3BK / M830).</summary>
        public List<string> HeatKeywords { get; set; } = new List<string>();

        /// <summary>Generalized case-insensitive keywords identifying high-explosive / fragmentation rounds (ОФС / HE / HEI / HEDP / HEP).</summary>
        public List<string> HeKeywords { get; set; } = new List<string>();

        /// <summary>Generalized case-insensitive keywords identifying machine-gun calibers excluded from automatic explosive-turret-as-HE fallback (e.g. YakB-12.7 with dust VFX).</summary>
        public List<string> ExcludedAutoHeKeywords { get; set; } = new List<string>();

        /// <summary>Optional admin explicit item ID overrides (empty by default — classification is automatic).</summary>
        public List<ushort> OverrideSamItemIds { get; set; } = new List<ushort>();
        public List<ushort> OverrideRpgItemIds { get; set; } = new List<ushort>();
        public List<ushort> OverrideAtgmItemIds { get; set; } = new List<ushort>();
        public List<ushort> OverrideApItemIds { get; set; } = new List<ushort>();
        public List<ushort> OverrideHeatItemIds { get; set; } = new List<ushort>();
        public List<ushort> OverrideHeItemIds { get; set; } = new List<ushort>();
        public List<ushort> OverrideNeutralItemIds { get; set; } = new List<ushort>();

        /// <summary>Configurable protection for crew/passengers seated inside armored vehicles against exterior explosions.</summary>
        public CrewExplosionProtectionConfig CrewExplosionProtection { get; set; } = CrewExplosionProtectionConfig.CreateDefault();

        /// <summary>Enables diagnostic logging of applied damage adjustments and blocked crew explosion hits.</summary>
        public bool LogAdjustments { get; set; } = false;

        public static VehicleBallisticsConfig CreateDefault()
        {
            return new VehicleBallisticsConfig
            {
                SchemaVersion = CurrentSchemaVersion,
                EnableOrdnanceMultipliers = true,
                HeVehicleDamageMultiplier = 0.80f,
                ApVehicleDamageMultiplier = 1.20f,
                HeatVehicleDamageMultiplier = 1.00f,
                SamArmorDamageMultiplier = 0.80f,
                SamAircraftDamageMultiplier = 1.20f,
                AtgmVehicleDamageMultiplier = 1.00f,
                RpgVehicleDamageMultiplier = 1.00f,
                ApplyHePenaltyOnlyToArmoredVehicles = false,
                ApplyApBonusOnlyToArmoredVehicles = false,
                AutoClassifyExplosiveTurretAmmoAsHe = true,
                RecentShotWindowSeconds = 20f,
                AircraftVehicleEngines = new List<string> { "HELICOPTER", "PLANE" },
                SamKeywords = new List<string>
                {
                    "sam", "aam", "зур", "пзрк", "manpads", "stinger", "стингер", "igla", "игла",
                    "9m311", "9m39", "aim-9", "aim9", "aim-120", "aim120", "sidewinder", "amraam",
                    "воздух-воздух", "зенитн"
                },
                RpgKeywords = new List<string>
                {
                    "rpg", "rpg7", "rpg-7", "рпг", "рпг7", "рпг-7", "pg-7", "пг-7",
                    "panzerfaust", "carlgustaf", "at4", "m72"
                },
                AtgmKeywords = new List<string>
                {
                    "atgm", "glatgm", "птур", "птрк", "hellfire", "tow-2", "tow2", "bgm-71",
                    "konkurs", "конкурс", "shturm", "штурм", "bastion", "бастион",
                    "refleks", "рефлекс", "kornet", "корнет", "javelin", "джавелин"
                },
                ApKeywords = new List<string>
                {
                    "apfsds", "apds", "aphe", "ap-t", "apcr", "apbc", "sabot", "ap",
                    "бронебой", "подкалиб", "бб", "бпс", "3bm", "m829", "m900", "m791", "br-365"
                },
                HeatKeywords = new List<string>
                {
                    "heat-fs", "heatfs", "heat", "3bk", "3бк", "бкс", "кумулятив", "m830", "m456"
                },
                HeKeywords = new List<string>
                {
                    "he-frag", "he-i", "hei-t", "hei", "hedp", "hep-t", "hep", "he", "frag",
                    "офс", "осколоч", "фугас", "mortar", "миномет", "миномёт", "vog", "вог", "m406",
                    "ags", "агс", "mk19", "m430", "m789", "m792", "m393", "m934",
                    "3of", "3uof", "of-365", "hydra", "s-5", "s-8", "нар"
                },
                ExcludedAutoHeKeywords = new List<string>
                {
                    "7.62", "762", "12.7", "127", "14.5", "145",
                    "yakb", "якб", "kord", "корд", "pkt", "пкт", "dshk", "дшк",
                    "nsvt", "нсвт", "kpvt", "кпвт", "m2hb", "m240", "m249", "m134", "gau-17", "minigun"
                },
                OverrideSamItemIds = new List<ushort>(),
                OverrideRpgItemIds = new List<ushort>(),
                OverrideAtgmItemIds = new List<ushort>(),
                OverrideApItemIds = new List<ushort>(),
                OverrideHeatItemIds = new List<ushort>(),
                OverrideHeItemIds = new List<ushort>(),
                OverrideNeutralItemIds = new List<ushort>(),
                CrewExplosionProtection = CrewExplosionProtectionConfig.CreateDefault(),
                LogAdjustments = false
            };
        }

        public void Normalize()
        {
            HeVehicleDamageMultiplier = ClampMultiplier(HeVehicleDamageMultiplier, 0.80f);
            ApVehicleDamageMultiplier = ClampMultiplier(ApVehicleDamageMultiplier, 1.20f);
            HeatVehicleDamageMultiplier = ClampMultiplier(HeatVehicleDamageMultiplier, 1.00f);
            SamArmorDamageMultiplier = ClampMultiplier(SamArmorDamageMultiplier, 0.80f);
            SamAircraftDamageMultiplier = ClampMultiplier(SamAircraftDamageMultiplier, 1.20f);
            AtgmVehicleDamageMultiplier = ClampMultiplier(AtgmVehicleDamageMultiplier, 1.00f);
            RpgVehicleDamageMultiplier = ClampMultiplier(RpgVehicleDamageMultiplier, 1.00f);

            if (float.IsNaN(RecentShotWindowSeconds) || float.IsInfinity(RecentShotWindowSeconds))
            {
                RecentShotWindowSeconds = 20f;
            }
            else if (RecentShotWindowSeconds < 0f)
            {
                RecentShotWindowSeconds = 0f;
            }
            else if (RecentShotWindowSeconds > 120f)
            {
                RecentShotWindowSeconds = 120f;
            }

            AircraftVehicleEngines = NormalizeStringList(AircraftVehicleEngines, toUpper: true);
            SamKeywords = NormalizeStringList(SamKeywords, toUpper: false);
            RpgKeywords = NormalizeStringList(RpgKeywords, toUpper: false);
            AtgmKeywords = NormalizeStringList(AtgmKeywords, toUpper: false);
            ApKeywords = NormalizeStringList(ApKeywords, toUpper: false);
            HeatKeywords = NormalizeStringList(HeatKeywords, toUpper: false);
            HeKeywords = NormalizeStringList(HeKeywords, toUpper: false);
            ExcludedAutoHeKeywords = NormalizeStringList(ExcludedAutoHeKeywords, toUpper: false);

            OverrideSamItemIds = NormalizeIdList(OverrideSamItemIds);
            OverrideRpgItemIds = NormalizeIdList(OverrideRpgItemIds);
            OverrideAtgmItemIds = NormalizeIdList(OverrideAtgmItemIds);
            OverrideApItemIds = NormalizeIdList(OverrideApItemIds);
            OverrideHeatItemIds = NormalizeIdList(OverrideHeatItemIds);
            OverrideHeItemIds = NormalizeIdList(OverrideHeItemIds);
            OverrideNeutralItemIds = NormalizeIdList(OverrideNeutralItemIds);

            CrewExplosionProtection ??= CrewExplosionProtectionConfig.CreateDefault();
            CrewExplosionProtection.Normalize();
        }

        public bool IsAircraftEngine(string engineName)
        {
            if (string.IsNullOrWhiteSpace(engineName) || AircraftVehicleEngines == null)
            {
                return false;
            }

            var norm = engineName.Trim().ToUpperInvariant();
            for (var i = 0; i < AircraftVehicleEngines.Count; i++)
            {
                if (string.Equals(AircraftVehicleEngines[i], norm, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        internal static float ClampMultiplier(float value, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return fallback;
            }

            if (value < 0f)
            {
                return 0f;
            }

            if (value > 5f)
            {
                return 5f;
            }

            return value;
        }

        internal static List<string> NormalizeStringList(List<string> source, bool toUpper)
        {
            if (source == null)
            {
                return new List<string>();
            }

            var cleaned = new List<string>(source.Count);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < source.Count; i++)
            {
                var s = source[i]?.Trim();
                if (string.IsNullOrEmpty(s))
                {
                    continue;
                }

                s = toUpper ? s.ToUpperInvariant() : s.ToLowerInvariant();
                if (seen.Add(s))
                {
                    cleaned.Add(s);
                }
            }

            return cleaned;
        }

        internal static List<ushort> NormalizeIdList(List<ushort> source)
        {
            if (source == null)
            {
                return new List<ushort>();
            }

            var cleaned = new List<ushort>(source.Count);
            var seen = new HashSet<ushort>();
            for (var i = 0; i < source.Count; i++)
            {
                var id = source[i];
                if (id != 0 && seen.Add(id))
                {
                    cleaned.Add(id);
                }
            }

            return cleaned;
        }
    }

    /// <summary>
    /// Configurable explosion splash protection for players seated inside armored vehicles,
    /// preventing crew from dying to exterior HE/missile/grenade splash before the vehicle armor fails.
    /// </summary>
    public sealed class CrewExplosionProtectionConfig
    {
        /// <summary>Enables crew explosion protection inside qualifying vehicles.</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>
        /// When true (default), only armored (<c>!vehicle.asset.isVulnerable</c>) vehicles shield seated crew
        /// unless a vehicle ID is explicitly listed in <see cref="AlwaysProtectedVehicleIds"/>.
        /// </summary>
        public bool ProtectOnlyArmoredVehicles { get; set; } = true;

        /// <summary>
        /// Damage multiplier applied to exterior explosion splash hitting protected seated crew
        /// while vehicle health is at or above <see cref="LowHealthSpallThresholdPercent"/>.
        /// <c>0.0</c> (default) = complete armor shielding while hull is intact.
        /// </summary>
        public float CrewExplosionDamageMultiplier { get; set; } = 0.0f;

        /// <summary>
        /// Vehicle health percentage threshold (<c>0..100</c>, default <c>20.0</c>).
        /// Once a protected vehicle drops below this HP percentage (while still alive), armor spall/breach
        /// leaks <see cref="LowHealthCrewExplosionDamageMultiplier"/> explosion damage to seated crew.
        /// Set to <c>0.0</c> to disable low-HP spall leakage.
        /// </summary>
        public float LowHealthSpallThresholdPercent { get; set; } = 20.0f;

        /// <summary>
        /// Damage multiplier applied to exterior explosion splash hitting seated crew once vehicle HP
        /// drops below <see cref="LowHealthSpallThresholdPercent"/> (default <c>0.15</c> = 15% spall damage).
        /// </summary>
        public float LowHealthCrewExplosionDamageMultiplier { get; set; } = 0.15f;

        /// <summary>
        /// Probability (<c>0.0..1.0</c>, default <c>0.25</c> = 25%) that a low-HP spall explosion hit
        /// inflicts bleeding on seated crew (remaining hits suppress bleeding).
        /// </summary>
        public float SpallBleedingChance { get; set; } = 0.25f;

        /// <summary>
        /// Probability (<c>0.0..1.0</c>, default <c>0.15</c> = 15%) that a low-HP spall explosion hit
        /// inflicts broken bones on seated crew (remaining hits suppress broken bones).
        /// </summary>
        public float SpallBrokenBonesChance { get; set; } = 0.15f;

        /// <summary>
        /// Minimum cooldown in seconds between spall bleeding/broken-bones rolls per player (default <c>1.25s</c>)
        /// so rapid 30mm autocannon bursts do not roll injuries 25 times per second.
        /// </summary>
        public float SpallInjuryCooldownSeconds { get; set; } = 1.25f;

        /// <summary>
        /// Probability (<c>0.0..1.0</c>, default <c>0.0</c>) of bleeding when intact armor (HP &gt;= threshold)
        /// takes exterior splash (only takes effect if <see cref="CrewExplosionDamageMultiplier"/> &gt; 0).
        /// </summary>
        public float IntactArmorBleedingChance { get; set; } = 0.0f;

        /// <summary>
        /// Probability (<c>0.0..1.0</c>, default <c>0.0</c>) of broken bones when intact armor (HP &gt;= threshold)
        /// takes exterior splash (only takes effect if <see cref="CrewExplosionDamageMultiplier"/> &gt; 0).
        /// </summary>
        public float IntactArmorBrokenBonesChance { get; set; } = 0.0f;

        /// <summary>Prevents protected explosions from inflicting bleeding or broken bones except per configured chances.</summary>
        public bool BlockBleedingAndBonesWhenProtected { get; set; } = true;

        /// <summary>Unturned <c>EDeathCause</c> names shielded by vehicle armor (never shields direct <c>GUN</c> hits or own-vehicle explosion).</summary>
        public List<string> ProtectedDamageCauses { get; set; } = new List<string>
        {
            "SPLASH",
            "MISSILE",
            "GRENADE",
            "CHARGE",
            "LANDMINE",
            "VEHICLE"
        };

        /// <summary>Optional vehicle asset IDs that always shield seated crew even if marked <c>Vulnerable</c>.</summary>
        public List<ushort> AlwaysProtectedVehicleIds { get; set; } = new List<ushort>();

        /// <summary>Optional vehicle asset IDs excluded from crew explosion protection (e.g. glass-window armored cars &amp; open-top vehicles).</summary>
        public List<ushort> ExcludedVehicleIds { get; set; } = new List<ushort>();

        /// <summary>
        /// Generalized case-insensitive vehicle asset/display-name keywords automatically excluded from
        /// crew explosion protection (light glass-window cars/SUVs/Humvees/Tigrs/Vodniks/MRAPs/open-top vehicles),
        /// so newly added light armored cars are excluded automatically without hardcoding IDs.
        /// </summary>
        public List<string> ExcludedVehicleNameKeywords { get; set; } = new List<string>();

        /// <summary>Optional per-vehicle exposed seat indices excluded from crew explosion protection (e.g. open roof/bed gunner or exterior roof riders).</summary>
        public Dictionary<ushort, List<int>> ExcludedVehicleSeats { get; set; } = new Dictionary<ushort, List<int>>();

        /// <summary>
        /// Per-vehicle retractable-hatch seat indices excluded from explosion protection ONLY while the roof/mortar hatch
        /// is open (<c>vehicle.sirensOn == true</c>), e.g. Stryker M1129 MC mortar seat 2.
        /// </summary>
        public Dictionary<ushort, List<int>> OpenHatchExcludedVehicleSeats { get; set; } = new Dictionary<ushort, List<int>>();

        public static CrewExplosionProtectionConfig CreateDefault()
        {
            return new CrewExplosionProtectionConfig
            {
                Enabled = true,
                ProtectOnlyArmoredVehicles = true,
                CrewExplosionDamageMultiplier = 0.0f,
                LowHealthSpallThresholdPercent = 20.0f,
                LowHealthCrewExplosionDamageMultiplier = 0.15f,
                SpallBleedingChance = 0.25f,
                SpallBrokenBonesChance = 0.15f,
                SpallInjuryCooldownSeconds = 1.25f,
                IntactArmorBleedingChance = 0.0f,
                IntactArmorBrokenBonesChance = 0.0f,
                BlockBleedingAndBonesWhenProtected = true,
                ProtectedDamageCauses = new List<string>
                {
                    "SPLASH",
                    "MISSILE",
                    "GRENADE",
                    "CHARGE",
                    "LANDMINE",
                    "VEHICLE"
                },
                AlwaysProtectedVehicleIds = new List<ushort>(),
                ExcludedVehicleIds = new List<ushort>
                {
                    // Light armored cars with glass windows / open-top vehicles (no full crew blast shield; M1117 ASV 33043 stays PROTECTED as APC):
                    47712, // Armored SUV (M134)
                    47739, // BTR-40 (DShKM) open-top
                    47731, // GAZ-233014 Tigr (AGS-30)
                    18998, // GAZ-2330 Tigr (Kord)
                    21210, // GAZ-2330 TigrM (PKM)
                    33003, // HMMWV M1114 GMV
                    33006, // HMMWV (M134)
                    33013, // HMMWV M1151A1 (CROWS II)
                    47732, // HMMWV M1151A1 (OGPK)
                    47733, // HMMWV M1025 (M2HB)
                    47734, // HMMWV M1025 (Unarmed)
                    47735, // HMMWV M1045 TOW
                    47736, // HMMWV M1097 Avenger
                    33017, // Oshkosh M-ATV
                    33018, // MRAP Cougar 6x6
                    6201,  // Armored Car "Partizan-M" (Purmisan)
                    401,   // GAZ-39371 Vodnik (BPPU)
                    47710, // GAZ-39371 Vodnik (Transport)
                    47711, // GAZ-39371 Vodnik (Medevac)
                    47714, // GAZ-39371 Vodnik (KPVT)
                    12286  // MH-6 Little Bird (open-door light helicopter)
                },
                ExcludedVehicleNameKeywords = new List<string>
                {
                    "tigr", "tigrm", "тигр",
                    "hmmwv", "humvee", "хамви",
                    "suv",
                    "vodnik", "водник",
                    "mrap", "cougar",
                    "matv", "m-atv",
                    "btr40", "btr-40", "бтр-40",
                    "purmisan", "partizan", "партизан",
                    "littlebird", "little bird", "mh-6"
                },
                ExcludedVehicleSeats = new Dictionary<ushort, List<int>>
                {
                    [18994] = new List<int> { 10, 11, 12, 13 },     // BMP-3 exterior rear-deck riders
                    [403] = new List<int> { 7, 8, 9, 10 },          // BTR-90 exterior hull riders
                    [4400] = new List<int> { 1 },                   // BRDM-2 KShM exterior roof gunner
                    [47719] = new List<int> { 1, 3 },               // MT-LB ZU-23-2 open rear AA mount
                    [47715] = new List<int> { 2 },                  // T-55 commander in open roof AA hatch
                    [5802] = new List<int> { 2 },                   // LAV-25 commander in open roof pintle hatch
                    [19002] = new List<int> { 3 },                  // M1A2 SEP Abrams loader in open roof MG hatch
                    [47737] = new List<int> { 2, 3, 4, 5, 6, 7 },   // UH-1H Huey Gunship open cabin doors & troop seats
                    [11990] = new List<int> { 2, 3, 4, 5, 6, 7 },   // UH-1H Huey Utility open cabin doors
                    [4406] = new List<int> { 1, 2, 4, 5, 6, 7 },    // UH-1Y Venom open cabin doors (Seat_0 & Seat_3 are enclosed cockpit)
                    [47746] = new List<int> { 1, 3, 4, 5 }          // Ka-60 Kasatka open port sliding doorway gunner & troop seats (Seat_0 & Seat_2 are enclosed cockpit)
                },
                OpenHatchExcludedVehicleSeats = new Dictionary<ushort, List<int>>
                {
                    [47728] = new List<int> { 2 }                   // Stryker M1129 MC 120mm mortar (open roof doors)
                }
            };
        }

        public void Normalize()
        {
            CrewExplosionDamageMultiplier = ClampUnit(CrewExplosionDamageMultiplier, 0.0f);
            LowHealthCrewExplosionDamageMultiplier = ClampUnit(LowHealthCrewExplosionDamageMultiplier, 0.15f);
            SpallBleedingChance = ClampUnit(SpallBleedingChance, 0.25f);
            SpallBrokenBonesChance = ClampUnit(SpallBrokenBonesChance, 0.15f);
            if (float.IsNaN(SpallInjuryCooldownSeconds) || float.IsInfinity(SpallInjuryCooldownSeconds))
            {
                SpallInjuryCooldownSeconds = 1.25f;
            }
            else if (SpallInjuryCooldownSeconds < 0f)
            {
                SpallInjuryCooldownSeconds = 0f;
            }
            else if (SpallInjuryCooldownSeconds > 30f)
            {
                SpallInjuryCooldownSeconds = 30f;
            }
            IntactArmorBleedingChance = ClampUnit(IntactArmorBleedingChance, 0.0f);
            IntactArmorBrokenBonesChance = ClampUnit(IntactArmorBrokenBonesChance, 0.0f);

            if (float.IsNaN(LowHealthSpallThresholdPercent) || float.IsInfinity(LowHealthSpallThresholdPercent))
            {
                LowHealthSpallThresholdPercent = 20.0f;
            }
            else if (LowHealthSpallThresholdPercent < 0f)
            {
                LowHealthSpallThresholdPercent = 0f;
            }
            else if (LowHealthSpallThresholdPercent > 100f)
            {
                LowHealthSpallThresholdPercent = 100f;
            }

            ProtectedDamageCauses = VehicleBallisticsConfig.NormalizeStringList(ProtectedDamageCauses, toUpper: true);
            AlwaysProtectedVehicleIds = VehicleBallisticsConfig.NormalizeIdList(AlwaysProtectedVehicleIds);
            ExcludedVehicleIds = VehicleBallisticsConfig.NormalizeIdList(ExcludedVehicleIds);
            ExcludedVehicleNameKeywords = VehicleBallisticsConfig.NormalizeStringList(ExcludedVehicleNameKeywords, toUpper: false);

            ExcludedVehicleSeats = NormalizeSeatMap(ExcludedVehicleSeats);
            OpenHatchExcludedVehicleSeats = NormalizeSeatMap(OpenHatchExcludedVehicleSeats);
        }

        private static Dictionary<ushort, List<int>> NormalizeSeatMap(Dictionary<ushort, List<int>> source)
        {
            if (source == null)
            {
                return new Dictionary<ushort, List<int>>();
            }

            var cleanedSeats = new Dictionary<ushort, List<int>>(source.Count);
            foreach (var kv in source)
            {
                if (kv.Key == 0 || kv.Value == null)
                {
                    continue;
                }

                var seatList = new List<int>();
                var seen = new HashSet<int>();
                for (var i = 0; i < kv.Value.Count; i++)
                {
                    var seat = kv.Value[i];
                    if (seat >= 0 && seen.Add(seat))
                    {
                        seatList.Add(seat);
                    }
                }

                if (seatList.Count > 0)
                {
                    cleanedSeats[kv.Key] = seatList;
                }
            }

            return cleanedSeats;
        }

        private static float ClampUnit(float v, float fallback)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return fallback;
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }
    }

    /// <summary>Loads, migrates, and persists <c>Modules/vehicle-ballistics.json</c>.</summary>
    public sealed class VehicleBallisticsConfigStore
    {
        public string ConfigFilePath { get; }

        public VehicleBallisticsConfigStore(string pluginDirectory, string moduleId)
        {
            var baseDir = string.IsNullOrWhiteSpace(pluginDirectory) ? "." : pluginDirectory;
            var fileName = string.IsNullOrWhiteSpace(moduleId) ? "vehicle-ballistics.json" : $"{moduleId}.json";
            ConfigFilePath = Path.Combine(baseDir, "Modules", fileName);
        }

        public VehicleBallisticsConfig LoadOrCreate(IModExtensionsHost host)
        {
            if (!File.Exists(ConfigFilePath))
            {
                var def = VehicleBallisticsConfig.CreateDefault();
                def.Normalize();
                Save(def, host);
                return def;
            }

            try
            {
                var raw = File.ReadAllText(ConfigFilePath, Encoding.UTF8);
                var cfg = Parse(raw);
                cfg.Normalize();
                if (cfg.SchemaVersion < VehicleBallisticsConfig.CurrentSchemaVersion)
                {
                    if (MigrateToCurrentSchema(cfg, raw, host))
                    {
                        cfg.Normalize();
                        Save(cfg, host);
                    }
                }

                return cfg;
            }
            catch (Exception ex)
            {
                host?.LogError("vehicle-ballistics", $"Failed parsing '{ConfigFilePath}'; falling back to safe defaults.", ex);
                var fallback = VehicleBallisticsConfig.CreateDefault();
                fallback.Normalize();
                return fallback;
            }
        }

        public void Save(VehicleBallisticsConfig cfg, IModExtensionsHost host)
        {
            try
            {
                MinimalJson.AtomicWriteUtf8(ConfigFilePath, Serialize(cfg ?? VehicleBallisticsConfig.CreateDefault()));
            }
            catch (Exception ex)
            {
                host?.LogError("vehicle-ballistics", $"Failed writing '{ConfigFilePath}'.", ex);
            }
        }

        private bool MigrateToCurrentSchema(VehicleBallisticsConfig cfg, string rawJson, IModExtensionsHost host)
        {
            var oldVersion = cfg.SchemaVersion;
            var backupPath = $"{ConfigFilePath}.v{oldVersion}.bak";
            try
            {
                MinimalJson.AtomicWriteUtf8(backupPath, rawJson);
            }
            catch (Exception ex)
            {
                host?.LogError(
                    "vehicle-ballistics",
                    $"Refusing to overwrite '{ConfigFilePath}' during v{oldVersion} -> v{VehicleBallisticsConfig.CurrentSchemaVersion} migration because backup '{backupPath}' could not be written.",
                    ex);
                return false;
            }

            var defaults = VehicleBallisticsConfig.CreateDefault();
            var crew = cfg.CrewExplosionProtection ?? CrewExplosionProtectionConfig.CreateDefault();
            var defCrew = defaults.CrewExplosionProtection;

            if (oldVersion < 2)
            {
                // P0-B: v1 auto-generated configs wrote empty excludedVehicleIds=[] and excludedVehicleSeats={}.
                // Merge v2 defaults for light glass-window cars and 26 exterior/open seats while preserving custom operator entries!
                crew.ExcludedVehicleIds = MergeUShorts(crew.ExcludedVehicleIds, defCrew.ExcludedVehicleIds);
                crew.ExcludedVehicleNameKeywords = MergeStrings(crew.ExcludedVehicleNameKeywords, defCrew.ExcludedVehicleNameKeywords);
                crew.ExcludedVehicleSeats = MergeSeatMaps(crew.ExcludedVehicleSeats, defCrew.ExcludedVehicleSeats);
                crew.OpenHatchExcludedVehicleSeats = MergeSeatMaps(crew.OpenHatchExcludedVehicleSeats, defCrew.OpenHatchExcludedVehicleSeats);

                // P1-E: Remove generic Russian "гранатомет"/"гранатомёт" from v1 RpgKeywords (misclassified Mk 19 & UBGLs)
                // and merge new HEAT / HE / machine-gun exclusion / RPG-7 tokens.
                cfg.RpgKeywords.RemoveAll(k =>
                    string.Equals(k, "гранатомет", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(k, "гранатомёт", StringComparison.OrdinalIgnoreCase));
                cfg.RpgKeywords = MergeStrings(cfg.RpgKeywords, defaults.RpgKeywords);
                cfg.HeatKeywords = MergeStrings(cfg.HeatKeywords, defaults.HeatKeywords);
                cfg.HeKeywords = MergeStrings(cfg.HeKeywords, defaults.HeKeywords);
                cfg.ExcludedAutoHeKeywords = MergeStrings(cfg.ExcludedAutoHeKeywords, defaults.ExcludedAutoHeKeywords);
            }

            if (oldVersion < 4)
            {
                // P1-2 & v35: Backfill newly added open-hatch/exposed seat exclusions (Abrams 19002 Seat 3, UH-1H Gunship 47737 Seats 4..7)
                // non-destructively via MergeSeatMaps while preserving all operator custom exclusions!
                crew.ExcludedVehicleSeats = MergeSeatMaps(crew.ExcludedVehicleSeats, defCrew.ExcludedVehicleSeats);
                crew.OpenHatchExcludedVehicleSeats = MergeSeatMaps(crew.OpenHatchExcludedVehicleSeats, defCrew.OpenHatchExcludedVehicleSeats);
            }

            cfg.CrewExplosionProtection = crew;
            cfg.SchemaVersion = VehicleBallisticsConfig.CurrentSchemaVersion;
            host?.LogInfo("vehicle-ballistics", $"Migrated vehicle-ballistics config v{oldVersion} -> v{cfg.SchemaVersion} (backup saved to .v{oldVersion}.bak).");
            return true;
        }

        private static List<ushort> MergeUShorts(List<ushort> existing, List<ushort> defaults)
        {
            var merged = new List<ushort>(existing ?? new List<ushort>());
            var seen = new HashSet<ushort>(merged);
            if (defaults != null)
            {
                for (var i = 0; i < defaults.Count; i++)
                {
                    if (defaults[i] != 0 && seen.Add(defaults[i]))
                    {
                        merged.Add(defaults[i]);
                    }
                }
            }
            return merged;
        }

        private static List<string> MergeStrings(List<string> existing, List<string> defaults)
        {
            var merged = new List<string>(existing ?? new List<string>());
            var seen = new HashSet<string>(merged, StringComparer.OrdinalIgnoreCase);
            if (defaults != null)
            {
                for (var i = 0; i < defaults.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(defaults[i]) && seen.Add(defaults[i]))
                    {
                        merged.Add(defaults[i]);
                    }
                }
            }
            return merged;
        }

        private static Dictionary<ushort, List<int>> MergeSeatMaps(
            Dictionary<ushort, List<int>> existing,
            Dictionary<ushort, List<int>> defaults)
        {
            var merged = new Dictionary<ushort, List<int>>();
            if (existing != null)
            {
                foreach (var kv in existing)
                {
                    merged[kv.Key] = new List<int>(kv.Value);
                }
            }

            if (defaults != null)
            {
                foreach (var kv in defaults)
                {
                    if (!merged.TryGetValue(kv.Key, out var list))
                    {
                        merged[kv.Key] = new List<int>(kv.Value);
                    }
                    else
                    {
                        var seen = new HashSet<int>(list);
                        for (var i = 0; i < kv.Value.Count; i++)
                        {
                            if (seen.Add(kv.Value[i]))
                            {
                                list.Add(kv.Value[i]);
                            }
                        }
                    }
                }
            }

            return merged;
        }

        public static string Serialize(VehicleBallisticsConfig cfg)
        {
            cfg.Normalize();
            var root = new JsonObject();
            root.Set("schemaVersion", JsonValue.FromInteger(cfg.SchemaVersion));
            root.Set("enableOrdnanceMultipliers", JsonValue.FromBoolean(cfg.EnableOrdnanceMultipliers));
            root.Set("heVehicleDamageMultiplier", SafeDouble(cfg.HeVehicleDamageMultiplier));
            root.Set("apVehicleDamageMultiplier", SafeDouble(cfg.ApVehicleDamageMultiplier));
            root.Set("heatVehicleDamageMultiplier", SafeDouble(cfg.HeatVehicleDamageMultiplier));
            root.Set("samArmorDamageMultiplier", SafeDouble(cfg.SamArmorDamageMultiplier));
            root.Set("samAircraftDamageMultiplier", SafeDouble(cfg.SamAircraftDamageMultiplier));
            root.Set("atgmVehicleDamageMultiplier", SafeDouble(cfg.AtgmVehicleDamageMultiplier));
            root.Set("rpgVehicleDamageMultiplier", SafeDouble(cfg.RpgVehicleDamageMultiplier));
            root.Set("applyHePenaltyOnlyToArmoredVehicles", JsonValue.FromBoolean(cfg.ApplyHePenaltyOnlyToArmoredVehicles));
            root.Set("applyApBonusOnlyToArmoredVehicles", JsonValue.FromBoolean(cfg.ApplyApBonusOnlyToArmoredVehicles));
            root.Set("autoClassifyExplosiveTurretAmmoAsHe", JsonValue.FromBoolean(cfg.AutoClassifyExplosiveTurretAmmoAsHe));
            root.Set("recentShotWindowSeconds", SafeDouble(cfg.RecentShotWindowSeconds));

            root.Set("aircraftVehicleEngines", ToStringArray(cfg.AircraftVehicleEngines));
            root.Set("samKeywords", ToStringArray(cfg.SamKeywords));
            root.Set("rpgKeywords", ToStringArray(cfg.RpgKeywords));
            root.Set("atgmKeywords", ToStringArray(cfg.AtgmKeywords));
            root.Set("apKeywords", ToStringArray(cfg.ApKeywords));
            root.Set("heatKeywords", ToStringArray(cfg.HeatKeywords));
            root.Set("heKeywords", ToStringArray(cfg.HeKeywords));
            root.Set("excludedAutoHeKeywords", ToStringArray(cfg.ExcludedAutoHeKeywords));

            root.Set("overrideSamItemIds", ToUShortArray(cfg.OverrideSamItemIds));
            root.Set("overrideRpgItemIds", ToUShortArray(cfg.OverrideRpgItemIds));
            root.Set("overrideAtgmItemIds", ToUShortArray(cfg.OverrideAtgmItemIds));
            root.Set("overrideApItemIds", ToUShortArray(cfg.OverrideApItemIds));
            root.Set("overrideHeatItemIds", ToUShortArray(cfg.OverrideHeatItemIds));
            root.Set("overrideHeItemIds", ToUShortArray(cfg.OverrideHeItemIds));
            root.Set("overrideNeutralItemIds", ToUShortArray(cfg.OverrideNeutralItemIds));

            var crew = cfg.CrewExplosionProtection ?? CrewExplosionProtectionConfig.CreateDefault();
            var crewObj = new JsonObject();
            crewObj.Set("enabled", JsonValue.FromBoolean(crew.Enabled));
            crewObj.Set("protectOnlyArmoredVehicles", JsonValue.FromBoolean(crew.ProtectOnlyArmoredVehicles));
            crewObj.Set("crewExplosionDamageMultiplier", SafeDouble(crew.CrewExplosionDamageMultiplier));
            crewObj.Set("lowHealthSpallThresholdPercent", SafeDouble(crew.LowHealthSpallThresholdPercent));
            crewObj.Set("lowHealthCrewExplosionDamageMultiplier", SafeDouble(crew.LowHealthCrewExplosionDamageMultiplier));
            crewObj.Set("spallBleedingChance", SafeDouble(crew.SpallBleedingChance));
            crewObj.Set("spallBrokenBonesChance", SafeDouble(crew.SpallBrokenBonesChance));
            crewObj.Set("spallInjuryCooldownSeconds", SafeDouble(crew.SpallInjuryCooldownSeconds));
            crewObj.Set("intactArmorBleedingChance", SafeDouble(crew.IntactArmorBleedingChance));
            crewObj.Set("intactArmorBrokenBonesChance", SafeDouble(crew.IntactArmorBrokenBonesChance));
            crewObj.Set("blockBleedingAndBonesWhenProtected", JsonValue.FromBoolean(crew.BlockBleedingAndBonesWhenProtected));
            crewObj.Set("protectedDamageCauses", ToStringArray(crew.ProtectedDamageCauses));
            crewObj.Set("alwaysProtectedVehicleIds", ToUShortArray(crew.AlwaysProtectedVehicleIds));
            crewObj.Set("excludedVehicleIds", ToUShortArray(crew.ExcludedVehicleIds));
            crewObj.Set("excludedVehicleNameKeywords", ToStringArray(crew.ExcludedVehicleNameKeywords));

            crewObj.Set("excludedVehicleSeats", ToSeatMapJson(crew.ExcludedVehicleSeats));
            crewObj.Set("openHatchExcludedVehicleSeats", ToSeatMapJson(crew.OpenHatchExcludedVehicleSeats));
            root.Set("crewExplosionProtection", JsonValue.FromObject(crewObj));

            root.Set("logAdjustments", JsonValue.FromBoolean(cfg.LogAdjustments));
            return MinimalJson.Serialize(JsonValue.FromObject(root), indented: true);
        }

        public static VehicleBallisticsConfig Parse(string rawJson)
        {
            var root = MinimalJson.Parse(rawJson).AsObject()
                ?? throw new FormatException("Root JSON must be an object.");

            var cfg = VehicleBallisticsConfig.CreateDefault();
            // Default missing schemaVersion to 1 so legacy/manually-created files without schemaVersion still run v1->v2 migration.
            cfg.SchemaVersion = GetInt(root, "schemaVersion", 1);
            cfg.EnableOrdnanceMultipliers = GetBool(root, "enableOrdnanceMultipliers", true);
            cfg.HeVehicleDamageMultiplier = GetFloat(root, "heVehicleDamageMultiplier", 0.80f);
            cfg.ApVehicleDamageMultiplier = GetFloat(root, "apVehicleDamageMultiplier", 1.20f);
            cfg.HeatVehicleDamageMultiplier = GetFloat(root, "heatVehicleDamageMultiplier", 1.00f);
            cfg.SamArmorDamageMultiplier = GetFloat(root, "samArmorDamageMultiplier", 0.80f);
            cfg.SamAircraftDamageMultiplier = GetFloat(root, "samAircraftDamageMultiplier", 1.20f);
            cfg.AtgmVehicleDamageMultiplier = GetFloat(root, "atgmVehicleDamageMultiplier", 1.00f);
            cfg.RpgVehicleDamageMultiplier = GetFloat(root, "rpgVehicleDamageMultiplier", 1.00f);
            cfg.ApplyHePenaltyOnlyToArmoredVehicles = GetBool(root, "applyHePenaltyOnlyToArmoredVehicles", false);
            cfg.ApplyApBonusOnlyToArmoredVehicles = GetBool(root, "applyApBonusOnlyToArmoredVehicles", false);
            cfg.AutoClassifyExplosiveTurretAmmoAsHe = GetBool(root, "autoClassifyExplosiveTurretAmmoAsHe", true);
            cfg.RecentShotWindowSeconds = GetFloat(root, "recentShotWindowSeconds", 20f);

            if (TryGetStringList(root, "aircraftVehicleEngines", out var engines)) cfg.AircraftVehicleEngines = engines;
            if (TryGetStringList(root, "samKeywords", out var samKw)) cfg.SamKeywords = samKw;
            if (TryGetStringList(root, "rpgKeywords", out var rpgKw)) cfg.RpgKeywords = rpgKw;
            if (TryGetStringList(root, "atgmKeywords", out var atgmKw)) cfg.AtgmKeywords = atgmKw;
            if (TryGetStringList(root, "apKeywords", out var apKw)) cfg.ApKeywords = apKw;
            if (TryGetStringList(root, "heatKeywords", out var heatKw)) cfg.HeatKeywords = heatKw;
            if (TryGetStringList(root, "heKeywords", out var heKw)) cfg.HeKeywords = heKw;
            if (TryGetStringList(root, "excludedAutoHeKeywords", out var exclAutoHeKw)) cfg.ExcludedAutoHeKeywords = exclAutoHeKw;

            if (TryGetUShortList(root, "overrideSamItemIds", out var ovSam)) cfg.OverrideSamItemIds = ovSam;
            if (TryGetUShortList(root, "overrideRpgItemIds", out var ovRpg)) cfg.OverrideRpgItemIds = ovRpg;
            if (TryGetUShortList(root, "overrideAtgmItemIds", out var ovAtgm)) cfg.OverrideAtgmItemIds = ovAtgm;
            if (TryGetUShortList(root, "overrideApItemIds", out var ovAp)) cfg.OverrideApItemIds = ovAp;
            if (TryGetUShortList(root, "overrideHeatItemIds", out var ovHeat)) cfg.OverrideHeatItemIds = ovHeat;
            if (TryGetUShortList(root, "overrideHeItemIds", out var ovHe)) cfg.OverrideHeItemIds = ovHe;
            if (TryGetUShortList(root, "overrideNeutralItemIds", out var ovNeu)) cfg.OverrideNeutralItemIds = ovNeu;

            if (root.TryGetValue("crewExplosionProtection", out var crewVal) && crewVal.Kind == JsonValueKind.Object)
            {
                var crewObj = crewVal.AsObject();
                var crew = CrewExplosionProtectionConfig.CreateDefault();
                crew.Enabled = GetBool(crewObj, "enabled", true);
                crew.ProtectOnlyArmoredVehicles = GetBool(crewObj, "protectOnlyArmoredVehicles", true);
                crew.CrewExplosionDamageMultiplier = GetFloat(crewObj, "crewExplosionDamageMultiplier", 0.0f);
                // Backward-compatible fallback if an older config used minVehicleHealthPercentForProtection
                crew.LowHealthSpallThresholdPercent = crewObj.TryGetValue("lowHealthSpallThresholdPercent", out _)
                    ? GetFloat(crewObj, "lowHealthSpallThresholdPercent", 20.0f)
                    : GetFloat(crewObj, "minVehicleHealthPercentForProtection", 20.0f);
                crew.LowHealthCrewExplosionDamageMultiplier = GetFloat(crewObj, "lowHealthCrewExplosionDamageMultiplier", 0.15f);
                crew.SpallBleedingChance = GetFloat(crewObj, "spallBleedingChance", 0.25f);
                crew.SpallBrokenBonesChance = GetFloat(crewObj, "spallBrokenBonesChance", 0.15f);
                crew.SpallInjuryCooldownSeconds = GetFloat(crewObj, "spallInjuryCooldownSeconds", 1.25f);
                crew.IntactArmorBleedingChance = GetFloat(crewObj, "intactArmorBleedingChance", 0.0f);
                crew.IntactArmorBrokenBonesChance = GetFloat(crewObj, "intactArmorBrokenBonesChance", 0.0f);
                crew.BlockBleedingAndBonesWhenProtected = GetBool(crewObj, "blockBleedingAndBonesWhenProtected", true);
                if (TryGetStringList(crewObj, "protectedDamageCauses", out var causes)) crew.ProtectedDamageCauses = causes;
                if (TryGetUShortList(crewObj, "alwaysProtectedVehicleIds", out var alwaysIds)) crew.AlwaysProtectedVehicleIds = alwaysIds;
                if (TryGetUShortList(crewObj, "excludedVehicleIds", out var exclIds)) crew.ExcludedVehicleIds = exclIds;
                if (TryGetStringList(crewObj, "excludedVehicleNameKeywords", out var exclKw)) crew.ExcludedVehicleNameKeywords = exclKw;

                if (TryGetSeatMap(crewObj, "excludedVehicleSeats", out var seatsMap))
                {
                    crew.ExcludedVehicleSeats = seatsMap;
                }

                if (TryGetSeatMap(crewObj, "openHatchExcludedVehicleSeats", out var openHatchSeatsMap))
                {
                    crew.OpenHatchExcludedVehicleSeats = openHatchSeatsMap;
                }

                cfg.CrewExplosionProtection = crew;
            }

            cfg.LogAdjustments = GetBool(root, "logAdjustments", false);
            cfg.Normalize();
            return cfg;
        }

        private static JsonValue SafeDouble(float v) =>
            JsonValue.FromDouble(float.IsNaN(v) || float.IsInfinity(v) ? 0.0 : Math.Round((double)v, 4));

        private static JsonValue ToStringArray(List<string> list)
        {
            var arr = new JsonArray();
            if (list != null)
            {
                for (var i = 0; i < list.Count; i++)
                {
                    arr.Add(JsonValue.FromString(list[i]));
                }
            }
            return JsonValue.FromArray(arr);
        }

        private static JsonValue ToUShortArray(List<ushort> list)
        {
            var arr = new JsonArray();
            if (list != null)
            {
                for (var i = 0; i < list.Count; i++)
                {
                    arr.Add(JsonValue.FromInteger(list[i]));
                }
            }
            return JsonValue.FromArray(arr);
        }

        private static bool TryGetStringList(JsonObject o, string key, out List<string> list)
        {
            if (o.TryGetValue(key, out var val) && val.Kind == JsonValueKind.Array)
            {
                var arr = val.AsArray();
                list = new List<string>(arr.Count);
                for (var i = 0; i < arr.Count; i++)
                {
                    if (arr[i].Kind == JsonValueKind.String)
                    {
                        list.Add(arr[i].AsString());
                    }
                }
                return true;
            }

            list = null;
            return false;
        }

        private static bool TryGetUShortList(JsonObject o, string key, out List<ushort> list)
        {
            if (o.TryGetValue(key, out var val) && val.Kind == JsonValueKind.Array)
            {
                var arr = val.AsArray();
                list = new List<ushort>(arr.Count);
                for (var i = 0; i < arr.Count; i++)
                {
                    if (arr[i].TryGetUInt16(out var id) && id != 0)
                    {
                        list.Add(id);
                    }
                }
                return true;
            }

            list = null;
            return false;
        }

        private static JsonValue ToSeatMapJson(Dictionary<ushort, List<int>> map)
        {
            var seatsObj = new JsonObject();
            if (map != null)
            {
                foreach (var kv in map)
                {
                    var arr = new JsonArray();
                    for (var i = 0; i < kv.Value.Count; i++)
                    {
                        arr.Add(JsonValue.FromInteger(kv.Value[i]));
                    }
                    seatsObj.Set(kv.Key.ToString(CultureInfo.InvariantCulture), JsonValue.FromArray(arr));
                }
            }
            return JsonValue.FromObject(seatsObj);
        }

        private static bool TryGetSeatMap(JsonObject o, string key, out Dictionary<ushort, List<int>> map)
        {
            if (o.TryGetValue(key, out var seatsVal) && seatsVal.Kind == JsonValueKind.Object)
            {
                map = new Dictionary<ushort, List<int>>();
                var seatsObj = seatsVal.AsObject();
                foreach (var kv in seatsObj.Entries)
                {
                    if (!ushort.TryParse(kv.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var vehId) || vehId == 0)
                    {
                        continue;
                    }

                    if (kv.Value.Kind != JsonValueKind.Array)
                    {
                        continue;
                    }

                    var seatList = new List<int>();
                    var arr = kv.Value.AsArray();
                    for (var i = 0; i < arr.Count; i++)
                    {
                        if (arr[i].TryGetInt32(out var seat) && seat >= 0)
                        {
                            seatList.Add(seat);
                        }
                    }

                    if (seatList.Count > 0)
                    {
                        map[vehId] = seatList;
                    }
                }

                return true;
            }

            map = null;
            return false;
        }

        private static int GetInt(JsonObject o, string k, int fallback) =>
            o.TryGetValue(k, out var v) && v.TryGetInt32(out var i) ? i : fallback;

        private static float GetFloat(JsonObject o, string k, float fallback) =>
            o.TryGetValue(k, out var v) && v.TryGetDouble(out var d) && !double.IsNaN(d) && !double.IsInfinity(d)
                ? (float)d
                : fallback;

        private static bool GetBool(JsonObject o, string k, bool fallback) =>
            o.TryGetValue(k, out var v) && v.TryGetBoolean(out var b) ? b : fallback;
    }
}
