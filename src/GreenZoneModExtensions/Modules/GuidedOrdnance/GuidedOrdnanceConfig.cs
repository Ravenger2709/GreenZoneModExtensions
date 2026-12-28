using System;
using System.Collections.Generic;

namespace GreenZone.ModExtensions.Modules.GuidedOrdnance
{
    /// <summary>
    /// Class-level targeting, lock-timer, and countermeasure policy applied to all weapons of a given
    /// <see cref="GuidedWeaponClass"/> (both existing modpack assets and newly added weapons with zero hardcoded IDs).
    /// </summary>
    public sealed class GuidedWeaponClassRule
    {
        public bool Enabled { get; set; } = true;
        public GuidedTargetFilter TargetFilter { get; set; } = GuidedTargetFilter.AircraftOnly;

        /// <summary>When <see langword="true"/>, inherits <see cref="GuidedOrdnanceConfig.HandheldLockDurationSeconds"/> (6s); else <see cref="GuidedOrdnanceConfig.VehicleLockDurationSeconds"/> (2s).</summary>
        public bool UseHandheldLockTimer { get; set; }

        /// <summary>Optional explicit class override in seconds (&lt;= 0 inherits Handheld/Vehicle global timer).</summary>
        public float LockDurationOverrideSeconds { get; set; }

        public bool AllowTargetLock { get; set; } = true;
        public bool FlaresCanDecoy { get; set; }
        public bool SmokeBreaksGuidance { get; set; } = true;
        public bool DefaultAutoAcquireOnAds { get; set; } = true;
        public bool DefaultIgnoreGuidanceKeyWhenAdsOnly { get; set; } = true;
        public GuidanceHudMode DefaultHudMode { get; set; } = GuidanceHudMode.AudioOnly;

        // Defaults used when auto-classifying brand-new weapons that have no bespoke entry in Weapons[].
        public float DefaultMinRangeMeters { get; set; } = 60f;
        public float DefaultMaxRangeMeters { get; set; } = 500f;
        public float DefaultSeekerConeHalfAngleDeg { get; set; } = 6.0f;
        public float DefaultTrackingGimbalHalfAngleDeg { get; set; } = 20f;
        public float DefaultArmingDistanceMeters { get; set; } = 14f;
        public float DefaultMissileSpeedMps { get; set; } = 115f;
        public float DefaultMaxTurnRateDegPerSec { get; set; } = 36f;
        public float DefaultProximityFuseMeters { get; set; } = 5.0f;
        public float DefaultBlastRadiusMeters { get; set; } = 8.5f;
        public float DefaultPlayerDamage { get; set; } = 160f;
        public float DefaultZombieDamage { get; set; } = 400f;
        public float DefaultVehicleDamage { get; set; } = 1600f;
        public float DefaultBarricadeDamage { get; set; } = 240f;
        public ushort DefaultUsaFlightTrailEffectId { get; set; } = 53101;
        public ushort DefaultRuFlightTrailEffectId { get; set; } = 53103;
        public ushort DefaultUsaExplosionEffectId { get; set; } = 53035;
        public ushort DefaultRuExplosionEffectId { get; set; } = 52995;
    }

    /// <summary>
    /// Declarative class matrix governing all guided weapon families (<c>AA_MANPADS</c>, <c>AA_VEHICLE</c>,
    /// <c>AT_HANDHELD</c>, <c>AT_GROUND_VEHICLE</c>, <c>AGM_AIR_TO_GROUND</c>, <c>AGM_AIR_ANTI_HELI</c>).
    /// </summary>
    public sealed class GuidedWeaponClassMatrix
    {
        public GuidedWeaponClassRule AaManpads { get; set; } = new GuidedWeaponClassRule
        {
            Enabled = true,
            TargetFilter = GuidedTargetFilter.AircraftOnly,
            UseHandheldLockTimer = true,
            AllowTargetLock = true,
            FlaresCanDecoy = true,
            SmokeBreaksGuidance = true,
            DefaultAutoAcquireOnAds = true,
            DefaultIgnoreGuidanceKeyWhenAdsOnly = true,
            DefaultHudMode = GuidanceHudMode.AudioOnly,
            DefaultMinRangeMeters = 60f,
            DefaultMaxRangeMeters = 500f,
            DefaultSeekerConeHalfAngleDeg = 6.0f,
            DefaultTrackingGimbalHalfAngleDeg = 40f,
            DefaultArmingDistanceMeters = 16f,
            DefaultMissileSpeedMps = 125f,
            DefaultMaxTurnRateDegPerSec = 41f,
            DefaultProximityFuseMeters = 5.0f,
            DefaultVehicleDamage = 900f,
            DefaultBarricadeDamage = 0f,
            DefaultUsaFlightTrailEffectId = 53101,
            DefaultRuFlightTrailEffectId = 53103,
            DefaultUsaExplosionEffectId = 53035,
            DefaultRuExplosionEffectId = 52995
        };

        public GuidedWeaponClassRule AaVehicle { get; set; } = new GuidedWeaponClassRule
        {
            Enabled = true,
            TargetFilter = GuidedTargetFilter.AircraftOnly,
            UseHandheldLockTimer = false,
            AllowTargetLock = true,
            FlaresCanDecoy = true,
            SmokeBreaksGuidance = true,
            DefaultHudMode = GuidanceHudMode.DigitalBrackets,
            DefaultMinRangeMeters = 80f,
            DefaultMaxRangeMeters = 500f,
            DefaultSeekerConeHalfAngleDeg = 6.0f,
            DefaultTrackingGimbalHalfAngleDeg = 40f,
            DefaultArmingDistanceMeters = 14f,
            DefaultMissileSpeedMps = 135f,
            DefaultMaxTurnRateDegPerSec = 44f,
            DefaultProximityFuseMeters = 5.5f,
            DefaultVehicleDamage = 1050f,
            DefaultBarricadeDamage = 80f,
            DefaultUsaFlightTrailEffectId = 53101,
            DefaultRuFlightTrailEffectId = 53100,
            DefaultUsaExplosionEffectId = 53035,
            DefaultRuExplosionEffectId = 52999
        };

        public GuidedWeaponClassRule AtHandheld { get; set; } = new GuidedWeaponClassRule
        {
            Enabled = true,
            TargetFilter = GuidedTargetFilter.GroundAndAircraft,
            UseHandheldLockTimer = true,
            AllowTargetLock = true,
            FlaresCanDecoy = false,
            SmokeBreaksGuidance = true,
            DefaultAutoAcquireOnAds = true,
            DefaultIgnoreGuidanceKeyWhenAdsOnly = true,
            DefaultHudMode = GuidanceHudMode.AudioOnly,
            DefaultMinRangeMeters = 45f,
            DefaultMaxRangeMeters = 420f,
            DefaultSeekerConeHalfAngleDeg = 4.5f,
            DefaultTrackingGimbalHalfAngleDeg = 20f,
            DefaultArmingDistanceMeters = GuidedOrdnanceConfig.DefaultAtgmArmingDistanceMeters,
            DefaultMissileSpeedMps = 80f,
            DefaultMaxTurnRateDegPerSec = 30f,
            DefaultProximityFuseMeters = 2.0f,
            DefaultVehicleDamage = 4250f,
            DefaultBarricadeDamage = 0f,
            DefaultUsaFlightTrailEffectId = 53104,
            DefaultRuFlightTrailEffectId = 53107,
            DefaultUsaExplosionEffectId = 53033,
            DefaultRuExplosionEffectId = 52971
        };

        public GuidedWeaponClassRule AtGroundVehicle { get; set; } = new GuidedWeaponClassRule
        {
            Enabled = true,
            TargetFilter = GuidedTargetFilter.GroundAndAircraft,
            UseHandheldLockTimer = false,
            AllowTargetLock = true,
            FlaresCanDecoy = false,
            SmokeBreaksGuidance = true,
            DefaultHudMode = GuidanceHudMode.AudioOnly,
            DefaultMinRangeMeters = 40f,
            DefaultMaxRangeMeters = 450f,
            DefaultSeekerConeHalfAngleDeg = 4.5f,
            DefaultTrackingGimbalHalfAngleDeg = 20f,
            DefaultArmingDistanceMeters = GuidedOrdnanceConfig.DefaultAtgmArmingDistanceMeters,
            DefaultMissileSpeedMps = 85f,
            DefaultMaxTurnRateDegPerSec = 30f,
            DefaultProximityFuseMeters = 2.0f,
            DefaultVehicleDamage = 4800f,
            DefaultBarricadeDamage = 320f,
            DefaultUsaFlightTrailEffectId = 53104,
            DefaultRuFlightTrailEffectId = 53107,
            DefaultUsaExplosionEffectId = 53033,
            DefaultRuExplosionEffectId = 52971
        };

        public GuidedWeaponClassRule AgmAirToGround { get; set; } = new GuidedWeaponClassRule
        {
            Enabled = true,
            TargetFilter = GuidedTargetFilter.GroundAndSeaOnly,
            UseHandheldLockTimer = false,
            AllowTargetLock = true,
            FlaresCanDecoy = false,
            SmokeBreaksGuidance = true,
            DefaultHudMode = GuidanceHudMode.DigitalBrackets,
            DefaultMinRangeMeters = 80f,
            DefaultMaxRangeMeters = 450f,
            DefaultSeekerConeHalfAngleDeg = 5.0f,
            DefaultTrackingGimbalHalfAngleDeg = 28f,
            DefaultArmingDistanceMeters = GuidedOrdnanceConfig.DefaultAtgmArmingDistanceMeters,
            DefaultMissileSpeedMps = 115f,
            DefaultMaxTurnRateDegPerSec = 34f,
            DefaultProximityFuseMeters = 2.5f,
            DefaultVehicleDamage = 5700f,
            DefaultBarricadeDamage = 360f,
            DefaultUsaFlightTrailEffectId = 53105,
            DefaultRuFlightTrailEffectId = 53106,
            DefaultUsaExplosionEffectId = 53034,
            DefaultRuExplosionEffectId = 52971
        };

        public GuidedWeaponClassRule AgmAirAntiHeli { get; set; } = new GuidedWeaponClassRule
        {
            Enabled = true,
            TargetFilter = GuidedTargetFilter.GroundAndHelicopters,
            UseHandheldLockTimer = false,
            AllowTargetLock = true,
            FlaresCanDecoy = false,
            SmokeBreaksGuidance = true,
            DefaultHudMode = GuidanceHudMode.AudioOnly,
            DefaultMinRangeMeters = 60f,
            DefaultMaxRangeMeters = 500f,
            DefaultSeekerConeHalfAngleDeg = 5.0f,
            DefaultTrackingGimbalHalfAngleDeg = 32f,
            DefaultArmingDistanceMeters = GuidedOrdnanceConfig.DefaultAtgmArmingDistanceMeters,
            DefaultMissileSpeedMps = 100f,
            DefaultMaxTurnRateDegPerSec = 30f,
            DefaultProximityFuseMeters = 2.0f,
            DefaultVehicleDamage = 5200f,
            DefaultBarricadeDamage = 320f,
            DefaultUsaFlightTrailEffectId = 53105,
            DefaultRuFlightTrailEffectId = 53106,
            DefaultUsaExplosionEffectId = 53034,
            DefaultRuExplosionEffectId = 52971
        };

        public GuidedWeaponClassRule GetRule(GuidedWeaponClass weaponClass) => weaponClass switch
        {
            GuidedWeaponClass.AaManpads => AaManpads,
            GuidedWeaponClass.AaVehicle => AaVehicle,
            GuidedWeaponClass.AtHandheld => AtHandheld,
            GuidedWeaponClass.AtGroundVehicle => AtGroundVehicle,
            GuidedWeaponClass.AgmAirToGround => AgmAirToGround,
            GuidedWeaponClass.AgmAirAntiHeli => AgmAirAntiHeli,
            _ => AaVehicle
        };
    }

    /// <summary>
    /// Declarative profile describing one SAM or ATGM weapon integrated with <c>guided-ordnance</c>.
    /// </summary>
    public sealed class GuidedWeaponProfile
    {
        private string weaponGuid = string.Empty;
        private string vehicleGuid = string.Empty;

        public string ProfileId { get; set; } = string.Empty;
        public bool Enabled { get; set; } = true;

        /// <summary>Unturned <c>Gun</c> item legacy ID (e.g. <c>31014</c> Stinger, <c>24304</c> TOW-2).</summary>
        public ushort WeaponItemId { get; set; }

        /// <summary>Optional <c>Gun</c> item GUID (takes priority over <see cref="WeaponItemId"/>).</summary>
        public string WeaponItemGuid
        {
            get => weaponGuid;
            set
            {
                weaponGuid = value?.Trim() ?? string.Empty;
                ParsedWeaponGuid = Guid.TryParse(weaponGuid, out var parsed) ? parsed : Guid.Empty;
            }
        }

        public Guid ParsedWeaponGuid { get; private set; }

        /// <summary>
        /// Optional vehicle legacy ID restriction when the same gun item is mounted on multiple vehicles
        /// with different HUD capabilities (e.g. Stinger on Avenger/LAV-AD uses DigitalBrackets, handheld Stinger uses AudioOnly).
        /// Use <c>0</c> for any vehicle / handheld.
        /// </summary>
        public ushort VehicleId { get; set; }

        /// <summary>Optional vehicle GUID restriction.</summary>
        public string VehicleGuid
        {
            get => vehicleGuid;
            set
            {
                vehicleGuid = value?.Trim() ?? string.Empty;
                ParsedVehicleGuid = Guid.TryParse(vehicleGuid, out var parsed) ? parsed : Guid.Empty;
            }
        }

        public Guid ParsedVehicleGuid { get; private set; }

        /// <summary>When <see langword="true"/>, matches only handheld infantry usage (not seated in a vehicle).</summary>
        public bool HandheldOnly { get; set; }

        public GuidedWeaponClass WeaponClass { get; set; } = GuidedWeaponClass.AaVehicle;
        public WeaponGuidanceKind GuidanceKind { get; set; } = WeaponGuidanceKind.SamAircraftOnly;

        /// <summary>When <see langword="true"/> (default), inherits <see cref="GuidedWeaponClassRule.TargetFilter"/> dynamically from <see cref="GuidedOrdnanceConfig.ClassMatrix"/>.</summary>
        public bool UseClassTargetFilter { get; set; } = true;

        public GuidedTargetFilter TargetFilter { get; set; } = GuidedTargetFilter.AircraftOnly;
        public SeekerFaction Faction { get; set; } = SeekerFaction.Usa;
        public GuidanceHudMode HudMode { get; set; } = GuidanceHudMode.DigitalBrackets;

        /// <summary>
        /// Optional per-weapon lock-on time override in seconds.
        /// When <c>&lt;= 0</c> (default), inherits <see cref="GuidedOrdnanceConfig.HandheldLockDurationSeconds"/> (6.0s)
        /// for handheld launchers (<see cref="HandheldOnly"/> = true) or <see cref="GuidedOrdnanceConfig.VehicleLockDurationSeconds"/> (2.0s)
        /// for vehicle-mounted fire-control systems.
        /// </summary>
        public float LockDurationSeconds { get; set; } = 0f;

        /// <summary>When <see langword="true"/>, allows target lock-on acquisition (for SAMs and lock-capable ATGMs).</summary>
        public bool AllowTargetLock { get; set; } = true;

        public float MinRangeMeters { get; set; } = 60f;
        public float MaxRangeMeters { get; set; } = 500f;

        /// <summary>Boresight acquisition half-angle (degrees from nose/reticle required to INITIATE lock).</summary>
        public float SeekerConeHalfAngleDeg { get; set; } = 6.0f;

        /// <summary>
        /// Uncaged seeker gimbal limit (degrees from nose/reticle within which an ALREADY-TRACKING/LOCKED
        /// seeker keeps holding the target; flying behind the aircraft beyond this limit drops lock immediately!).
        /// </summary>
        public float TrackingGimbalHalfAngleDeg { get; set; } = 22f;

        public float SightFovDegrees { get; set; } = 28f;
        public bool RequireLockToGuide { get; set; } = true;
        public bool RequireGuidanceKeyForAtgm { get; set; } = false;
        public bool AllowUnguidedShotWithoutLock { get; set; } = true;

        /// <summary>Minimum travel distance before collision/proximity detonation arms (prevents self-kill at muzzle).</summary>
        public float ArmingDistanceMeters { get; set; } = 14f;

        /// <summary>
        /// When <see langword="false"/> (default), holding SHIFT engages ATGM lock &amp; guidance consistently with SAMs.
        /// Set <see langword="true"/> in JSON to opt into toggle-on-press behavior.
        /// </summary>
        public bool AtgmToggleGuidanceOnPress { get; set; } = false;

        /// <summary>
        /// When <see langword="true"/> (default across all 6 guided classes), holding/toggling RMB to aim down sights
        /// (<c>UseableGun.isAiming</c>) simultaneously zooms the sight AND engages target lock-on / SACLOS guidance.
        /// </summary>
        public bool AutoAcquireOnAds { get; set; } = true;

        /// <summary>
        /// When <see langword="true"/> alongside <see cref="AutoAcquireOnAds"/> (default across all 6 guided classes),
        /// lock-on / guidance is controlled strictly by RMB ADS (<c>UseableGun.isAiming</c>) and ignores SHIFT/Sprint
        /// completely so custom Shift crouch/walk/sprint binds never conflict. Set <see langword="false"/> in JSON to allow <c>GuidanceKey</c>.
        /// </summary>
        public bool IgnoreGuidanceKeyWhenAdsOnly { get; set; } = true;

        public float MissileSpeedMps { get; set; } = 115f;
        public float MaxTurnRateDegPerSec { get; set; } = 38f;
        public float ProximityFuseMeters { get; set; } = 5.5f;
        public float TrailEffectIntervalSeconds { get; set; } = 0.08f;

        /// <summary>Effect ID spawning the 3D missile mesh + plume/smoke World-Space ParticleSystem.</summary>
        public ushort FlightTrailEffectId { get; set; }
        public ushort ExplosionEffectId { get; set; }

        public float BlastRadiusMeters { get; set; } = 8.5f;
        public float PlayerDamage { get; set; } = 160f;
        public float ZombieDamage { get; set; } = 400f;
        public float VehicleDamage { get; set; } = 1400f;
        public float BarricadeDamage { get; set; } = 360f;
        public float StructureDamage { get; set; } = 0f;
    }

    /// <summary>
    /// Declarative mapping for smoke-screen launcher turret items that spawn anti-guidance volumetric smoke clouds.
    /// </summary>
    public sealed class SmokeCountermeasureRule
    {
        public string RuleId { get; set; } = string.Empty;
        public bool Enabled { get; set; } = true;
        public ushort LauncherItemId { get; set; }
        public float CloudRadiusMeters { get; set; } = 15.0f;
        public float CloudDurationSeconds { get; set; } = 22.0f;
        public float CloudForwardOffsetMeters { get; set; } = 18.0f;
        /// <summary>Delay in seconds before smoke grenades bloom into anti-guidance volumetric smoke clouds.</summary>
        public float CloudBloomDelaySeconds { get; set; } = 1.2f;

        /// <summary>Per-vehicle deduplication window so 6-tube Tucha salvos register one crescent screen instead of 18 clouds.</summary>
        public float SalvoDedupeWindowSeconds { get; set; } = 1.5f;

        public bool BreaksSamLock { get; set; } = true;
        public bool BreaksAtgmGuidance { get; set; } = true;
    }

    /// <summary>
    /// Declarative configuration for helicopter IR flare countermeasures (ЛТЦ).
    /// </summary>
    public sealed class HelicopterFlareConfig
    {
        public bool Enabled { get; set; } = true;

        /// <summary>Automatically equips all current and future <c>EEngine.HELICOPTER</c> vehicles (modded &amp; vanilla) with flares.</summary>
        public bool ApplyToAllHelicopters { get; set; } = true;

        /// <summary>Automatically equips all current and future <c>EEngine.PLANE</c> aircraft (modded &amp; vanilla) with flares.</summary>
        public bool ApplyToAllPlanes { get; set; } = true;

        /// <summary>Additional explicit vehicle IDs if ever needed.</summary>
        public List<ushort> ExtraVehicleIds { get; set; } = new List<ushort>();

        /// <summary>Optional vehicle IDs explicitly excluded from flares (e.g. civilian vanilla aircraft if desired).</summary>
        public List<ushort> ExcludedVehicleIds { get; set; } = new List<ushort>();

        public int MaxCartridges { get; set; } = 24;
        public int FlaresPerSalvo { get; set; } = 4;
        public float SalvoCooldownSeconds { get; set; } = 20.0f;
        public float DecoyLifetimeSeconds { get; set; } = 4.5f;
        public float DecoyRadiusMeters { get; set; } = 60.0f;
        public float DecoySeekerConeDeg { get; set; } = 55.0f;
        public float SeekerDivertChance { get; set; } = 0.90f;
        public float FlareLockSuppressionSeconds { get; set; } = 4.5f;
        public byte MaxFlareOperatorSeatIndex { get; set; } = 0;
        public float AutoRearmIntervalSeconds { get; set; } = 45.0f;
        public bool BreaksActiveSamLock { get; set; } = true;
        public ushort FlareVisualEffectId { get; set; } = 53096;
        public ushort FlareAudioEffectId { get; set; } = 53097;
    }

    /// <summary>
    /// Declarative configuration for helicopter cockpit threat &amp; master-caution audio warning system
    /// (AN/APR-39 RWR for USA helicopters, СПО-15 «Берёза» for RU helicopters).
    /// </summary>
    public sealed class HelicopterWarningConfig
    {
        public bool Enabled { get; set; } = true;
        public bool ApplyToAllHelicopters { get; set; } = true;
        public bool ApplyToAllPlanes { get; set; } = true;
        public bool NotifyEntireCrew { get; set; } = true;
        public float RwrAcquisitionThreshold01 { get; set; } = 0.20f;
        public float RwrAcquisitionPulseSeconds { get; set; } = 1.15f;
        public float RwrLockPulseSeconds { get; set; } = 0.65f;
        public float LockChatCooldownSeconds { get; set; } = 3.0f;
        public float IncomingMissileAlarmIntervalSeconds { get; set; } = 0.55f;
        public float LowHealthThreshold01 { get; set; } = 0.30f;
        public float LowHealthAlarmIntervalSeconds { get; set; } = 2.5f;
        public int LowFlaresThreshold { get; set; } = 4;

        // Distinct USA (AN/APR-39) vs RU (СПО-15) cockpit warning effect IDs + Master Caution (53089).
        public ushort UsaRwrLockEffectId { get; set; } = 53084;
        public ushort UsaRwrLaunchEffectId { get; set; } = 53085;
        public ushort RuSpo15LockEffectId { get; set; } = 53087;
        public ushort RuSpo15LaunchEffectId { get; set; } = 53088;
        public ushort MasterCautionLowHealthEffectId { get; set; } = 53089;
        public ushort LowFlaresEffectId { get; set; } = 53089;

        /// <summary>Vehicle IDs using Soviet/Russian СПО-15 warning tones instead of USA AN/APR-39 (modded + vanilla Annushka).</summary>
        public List<ushort> RussianHelicopterIds { get; set; } = new List<ushort>
        {
            135,   // Annushka
            12003, // Mi-24P
            12004, // Mi-24V
            47744, // Ka-50
            47745, // Ka-52
            47746, // Ka-60
            12315, // Su-25
            47742, // Su-39
            47743  // Su-34
        };
    }

    /// <summary>
    /// Declarative configuration for ground-armor Laser/ATGM Warning Receiver (LWR / СПЗ «Штора» / AN/AVR-2)
    /// strictly on modern IRL-equipped ground armor &amp; SHORAD platforms.
    /// </summary>
    public sealed class GroundAtgmWarningConfig
    {
        public bool Enabled { get; set; } = true;
        public bool NotifyEntireCrew { get; set; } = true;

        /// <summary>Opt-in flag to automatically enable ATGM warnings on ANY ground vehicle mounting a smoke-launcher turret (default false: modern IRL LWR platforms only).</summary>
        public bool AutoDetectSmokeTurrets { get; set; } = false;

        public float MaxWarningDistanceMeters { get; set; } = 850f;
        public float BeamWarningConeHalfAngleDeg { get; set; } = 4.5f;
        public float IncomingMissileConeHalfAngleDeg { get; set; } = 18.0f;
        public float BeamWarningIntervalSeconds { get; set; } = 1.15f;
        public float BeamChatCooldownSeconds { get; set; } = 3.5f;
        public float IncomingMissileAlarmIntervalSeconds { get; set; } = 0.55f;

        public ushort UsaLwrBeamEffectId { get; set; } = 53084;
        public ushort UsaLwrIncomingEffectId { get; set; } = 53085;
        public ushort RuLwrBeamEffectId { get; set; } = 53087;
        public ushort RuLwrIncomingEffectId { get; set; } = 53088;

        /// <summary>IRL-verified modern ground armored vehicles &amp; SHORAD platforms equipped with LWR / Штора threat warning receivers.</summary>
        public List<ushort> CountermeasureVehicleIds { get; set; } = new List<ushort>
        {
            // Russian Modern (Ru СПО/Штора tones 53087/53088)
            403,   // BTR-90 (902V Tucha + LWR)
            18994, // BMP-3 (902V Tucha + LWR/Shtora)
            18995, // T-90 (ТШУ-1 «Штора-1» LWR)
            47727, // 2K22 Tunguska (radar SPAAGM threat warning receiver)

            // NATO / US Modern (Usa LWR tones 53084/53085)
            5621,  // M1126 Stryker ICV (M257 Smoke + LWR)
            5802,  // LAV-25A2 (M257 Smoke + LWR)
            19001, // M2A3 Bradley (IBAS + M257 Smoke + LWR)
            19002, // M1A2 SEP Abrams (M257 Smoke + LWR)
            33023, // M1128 Stryker MGS (M257 Smoke + LWR)
            47729, // LAV-AD (FLIR + M257 Smoke + threat warning)
            47730, // M6 Linebacker (M257 Smoke + threat warning)
            47736  // HMMWV M1097 Avenger (FLIR + FAAD threat warning)
        };
    }

    /// <summary>
    /// Declarative per-vehicle, per-seat authorization rule for the live Laser Rangefinder (<c>LRF XXXXM</c>).
    /// Restricts LRF strictly to genuine electronic FCS / FLIR / CROWS / laser-rangefinder optic stations so open
    /// mechanical/pintle mounts (e.g. <c>49708</c> open M240, <c>49712</c> open M2HB) never display LRF, while
    /// digital stations (<c>49713</c> IBAS coax M240C, <c>34703</c> CROWS II M2HB) retain LRF.
    /// </summary>
    public sealed class LaserRangefinderSeatRule
    {
        public ushort VehicleId { get; set; }
        public byte SeatIndex { get; set; }

        /// <summary>
        /// Optional weapon-ID whitelist for this electronic FCS seat.
        /// Empty = any non-excluded turret weapon operated from this seat.
        /// </summary>
        public List<ushort> AllowedWeaponIds { get; set; } = new List<ushort>();
    }

    /// <summary>
    /// Declarative configuration for the live Laser Rangefinder (<c>LRF XXXXM</c>) rendered in <c>53095</c>
    /// (<c>LrfRangePanel</c> / <c>LrfRangeText</c>) strictly on genuine electronic FCS / laser-rangefinder stations.
    /// </summary>
    public sealed class LaserRangefinderConfig
    {
        public bool Enabled { get; set; } = true;
        public float MaxRangeMeters { get; set; } = 1500f;
        public float UpdateIntervalSeconds { get; set; } = 0.20f;
        public int RoundingStepMeters { get; set; } = 1;

        /// <summary>
        /// Legacy fallback enabling live LRF on unlisted vehicle-mounted digital-HUD guided weapons ONLY when
        /// <see cref="RequireExplicitSeatRule"/> is explicitly set <see langword="false"/>. Defaults to <see langword="false"/>
        /// so LRF remains strictly fail-closed per <see cref="EnabledVehicleSeats"/>.
        /// </summary>
        public bool EnableForAllGuidedVehicleWeapons { get; set; } = false;

        /// <summary>
        /// When <see langword="true"/> (default), turret LRF is strictly fail-closed and ONLY activates when the player's
        /// exact <c>(VehicleId, SeatIndex, WeaponId)</c> matches <see cref="EnabledVehicleSeats"/>.
        /// Never falls through to <see cref="EnableForAllGuidedVehicleWeapons"/> or <see cref="EnabledTurretWeaponIds"/>.
        /// </summary>
        public bool RequireExplicitSeatRule { get; set; } = true;

        /// <summary>Explicit per-vehicle, per-seat electronic FCS / laser-rangefinder optic stations.</summary>
        public List<LaserRangefinderSeatRule> EnabledVehicleSeats { get; set; } = CreateDefaultVehicleSeatRules();

        /// <summary>Vehicles explicitly excluded from LRF (open door/pintle/mechanical mounts &amp; non-electronic optical turrets).</summary>
        public List<ushort> ExcludedVehicleIds { get; set; } = new List<ushort>
        {
            11990, // UH-1H Huey Utility (open door M240D 49708)
            33043, // M1117 ASV (non-electronic M2HB / Mk19 turret)
            33003, // HMMWV M1114 GMV (open ring M2HB / M249)
            47732, // HMMWV M1151 OGPK (open OGPK gun shield M2HB)
            47733, // HMMWV M1025 M2 (open roof M2HB)
            47725, // UAZ-452 Igla (open pintle Dzhigit iron sight)
            47713, // BRDM-2 Konkurs (optical 9Sh119 sight, no electronic LRF)
            12003, // Mi-24P Hind (optical Raduga-Sh / iron sight)
            12004  // Mi-24V Hind (optical KPS-53 / Raduga-Sh)
        };

        /// <summary>Legacy weapon-ID fallback list (only used when <see cref="RequireExplicitSeatRule"/> is explicitly set <see langword="false"/>).</summary>
        public List<ushort> EnabledTurretWeaponIds { get; set; } = new List<ushort>
        {
            19993, // M1A2 SEP Abrams 120mm M256
            31009, // Stryker M1128 MGS 105mm M68A2
            13940, // M2A3 Bradley / M6 Linebacker / LAV-25 25mm M242
            49701, // LAV-AD 25mm GAU-12/U
            49702, // AH-64D Apache 30mm M230 Chain Gun
            11940, // AH-1Z Viper 20mm M197
            31016, // T-90 125mm 2A46M-2
            49430, // T-90 Coax PKT
            49426, // T-72 125mm 2A46M
            49427, // T-72 Coax PKT
            20501, // BMP-3 100mm 2A70
            49412, // BMP-3 30mm 2A72
            49414, // BMP-3 Coax PKT
            15455, // BTR-90 / BMP-2 / BMD-3K / Vodnik BPPU 30mm 2A42
            49417, // BTR-90 / BMP-2 / BMD-3K Coax PKT
            49418, // BTR-90 AG-17 30mm
            49442, // 2K22 Tunguska 30mm 2A38M
            13131, // ZSU-23-4 Shilka 23mm AZP-23
            49713  // M2A3 Bradley / M6 Linebacker IBAS coax M240C (digital 3.5x)
        };

        /// <summary>Turret weapon IDs explicitly excluded from LRF (mortar, smoke dischargers, legacy periscope, open/mechanical M240/M2HB).</summary>
        public List<ushort> ExcludedWeaponIds { get; set; } = new List<ushort> { 49703, 24301, 31019, 49432, 49730, 49708, 49712 };

        public static List<LaserRangefinderSeatRule> CreateDefaultVehicleSeatRules() => new List<LaserRangefinderSeatRule>
        {
            // NATO / Western electronic FCS, FLIR, GPS, IBAS, ITAS, M-TADS, TSS & CROWS II RWS stations
            new LaserRangefinderSeatRule { VehicleId = 19002, SeatIndex = 1, AllowedWeaponIds = new List<ushort> { 19993 } },                      // M1A2 SEP Abrams Gunner (120mm M256 GPS)
            new LaserRangefinderSeatRule { VehicleId = 19002, SeatIndex = 2, AllowedWeaponIds = new List<ushort> { 34703 } },                      // M1A2 SEP Abrams Commander (CROWS II M2HB; NOT M257 smoke, NOT Seat 3 loader M240B)
            new LaserRangefinderSeatRule { VehicleId = 33023, SeatIndex = 1, AllowedWeaponIds = new List<ushort> { 31009 } },                      // Stryker M1128 MGS Gunner (105mm M68A2 GPS)
            new LaserRangefinderSeatRule { VehicleId = 33023, SeatIndex = 2, AllowedWeaponIds = new List<ushort> { 34703 } },                      // Stryker M1128 MGS Commander (CROWS II M2HB 34703; NOT M257 smoke)
            new LaserRangefinderSeatRule { VehicleId = 5621,  SeatIndex = 1, AllowedWeaponIds = new List<ushort> { 34703 } },                      // Stryker M1126 ICV (Protector CROWS II RWS)
            new LaserRangefinderSeatRule { VehicleId = 47728, SeatIndex = 1, AllowedWeaponIds = new List<ushort> { 34703 } },                      // Stryker M1129 MC (Protector CROWS II RWS; NOT Seat 2 mortar 49703)
            new LaserRangefinderSeatRule { VehicleId = 33013, SeatIndex = 2, AllowedWeaponIds = new List<ushort> { 34703 } },                      // HMMWV M1151A1 CROWS II
            new LaserRangefinderSeatRule { VehicleId = 33017, SeatIndex = 1, AllowedWeaponIds = new List<ushort> { 34703 } },                      // Oshkosh M-ATV CROWS II
            new LaserRangefinderSeatRule { VehicleId = 19001, SeatIndex = 1, AllowedWeaponIds = new List<ushort> { 13940, 49713, 24304 } },        // M2A3 Bradley IBAS (25mm M242 / digital coax M240C 49713 / TOW-2)
            new LaserRangefinderSeatRule { VehicleId = 47730, SeatIndex = 1, AllowedWeaponIds = new List<ushort> { 13940, 49713, 31014 } },        // M6 Linebacker IBAS (25mm M242 / digital coax M240C 49713 / FIM-92 Stinger)
            new LaserRangefinderSeatRule { VehicleId = 47730, SeatIndex = 2, AllowedWeaponIds = new List<ushort> { 31014 } },                      // M6 Linebacker CITV Commander (FIM-92 Stinger)
            new LaserRangefinderSeatRule { VehicleId = 5802,  SeatIndex = 1, AllowedWeaponIds = new List<ushort> { 13940, 49713 } },               // LAV-25 (M36E1 Day/Thermal + LRF: 25mm M242 / coax M240C; NOT M257 smoke)
            new LaserRangefinderSeatRule { VehicleId = 47729, SeatIndex = 1, AllowedWeaponIds = new List<ushort> { 49701, 31014 } },               // LAV-AD FLIR (25mm GAU-12/U / FIM-92 Stinger)
            new LaserRangefinderSeatRule { VehicleId = 47735, SeatIndex = 2, AllowedWeaponIds = new List<ushort> { 24304 } },                      // HMMWV M1045 TOW (M41 ITAS FLIR)
            new LaserRangefinderSeatRule { VehicleId = 47736, SeatIndex = 2, AllowedWeaponIds = new List<ushort> { 31014, 34703 } },               // HMMWV M1097 Avenger FLIR (FIM-92 Stinger / M3P .50cal)
            new LaserRangefinderSeatRule { VehicleId = 47740, SeatIndex = 1, AllowedWeaponIds = new List<ushort> { 49702, 49705 } },               // AH-64D Apache M-TADS (30mm M230 / AGM-114 Hellfire; NOT Seat 0 Hydra)
            new LaserRangefinderSeatRule { VehicleId = 12006, SeatIndex = 1, AllowedWeaponIds = new List<ushort> { 11940, 49705, 49706 } },        // AH-1Z Viper Gunner AN/AAQ-30 TSS (20mm M197 / Hellfire / AIM-9M; Seat 0 pilot OFF)
            new LaserRangefinderSeatRule { VehicleId = 4406,  SeatIndex = 3, AllowedWeaponIds = new List<ushort> { 49709 } },                      // UH-1Y Venom F4 Commander FLIR (49709 ONLY; Seats 0/1/2 & legacy 49730 OFF)

            // Soviet / Russian laser-rangefinder & radar FCS turret stations (Gunner Seat 1 only; legacy Konkurs 49419/49421 excluded!)
            new LaserRangefinderSeatRule { VehicleId = 18995, SeatIndex = 1, AllowedWeaponIds = new List<ushort> { 31016, 49429, 49430 } },        // T-90 1G46 LRF FCS (125mm 2A46M-2 / 9M119 Refleks / coax PKT)
            new LaserRangefinderSeatRule { VehicleId = 47716, SeatIndex = 1, AllowedWeaponIds = new List<ushort> { 49426, 49427 } },               // T-72 TPD-K1 LRF (125mm 2A46M / coax PKT)
            new LaserRangefinderSeatRule { VehicleId = 18994, SeatIndex = 1, AllowedWeaponIds = new List<ushort> { 20501, 49412, 49413, 49414 } }, // BMP-3 1K13-2/1D16 LRF (100mm / 30mm / Bastion / coax PKT)
            new LaserRangefinderSeatRule { VehicleId = 403,   SeatIndex = 1, AllowedWeaponIds = new List<ushort> { 15455, 49417, 49418 } },        // BTR-90 BPK-M LRF FCS (30mm 2A42 / PKT / AG-17; Konkurs 49419 OFF)
            new LaserRangefinderSeatRule { VehicleId = 24724, SeatIndex = 1, AllowedWeaponIds = new List<ushort> { 15455, 49417 } },               // BMD-3K BPK-2-42 (30mm 2A42 / PKT; Konkurs 49419 OFF)
            new LaserRangefinderSeatRule { VehicleId = 24725, SeatIndex = 1, AllowedWeaponIds = new List<ushort> { 15455, 49417 } },               // BMP-2 BPK-2-42 (30mm 2A42 / PKT; Konkurs 49419 OFF)
            new LaserRangefinderSeatRule { VehicleId = 24726, SeatIndex = 1, AllowedWeaponIds = new List<ushort> { 15455, 49417 } },               // BMP-2D BPK-2-42 (30mm 2A42 / PKT; Konkurs 49419 OFF)
            new LaserRangefinderSeatRule { VehicleId = 401,   SeatIndex = 1, AllowedWeaponIds = new List<ushort> { 15455, 49411 } },               // Vodnik BPPU BPK-2-42 (30mm 2A42 / coax PKT)
            new LaserRangefinderSeatRule { VehicleId = 47727, SeatIndex = 1, AllowedWeaponIds = new List<ushort> { 49442, 49443 } },               // 2K22 Tunguska Radar/FCS (30mm 2A38M / 9M311 SAM)
            new LaserRangefinderSeatRule { VehicleId = 23021, SeatIndex = 1, AllowedWeaponIds = new List<ushort> { 13131 } }                       // ZSU-23-4 Shilka RPK-2 Radar FCS (23mm AZP-23)
        };

        public bool MatchesSeatRule(ushort vehicleAssetId, byte seatIndex, ushort weaponItemId)
        {
            if (vehicleAssetId == 0 || weaponItemId == 0 || EnabledVehicleSeats == null || EnabledVehicleSeats.Count == 0)
            {
                return false;
            }

            for (var i = 0; i < EnabledVehicleSeats.Count; i++)
            {
                var rule = EnabledVehicleSeats[i];
                if (rule == null || rule.VehicleId != vehicleAssetId || rule.SeatIndex != seatIndex)
                {
                    continue;
                }

                if (rule.AllowedWeaponIds == null ||
                    rule.AllowedWeaponIds.Count == 0 ||
                    rule.AllowedWeaponIds.Contains(weaponItemId))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Root JSON configuration document for the <c>guided-ordnance</c> module.
    /// </summary>
    public sealed class GuidedOrdnanceConfig
    {
        public const int CurrentSchemaVersion = 16;
        public const float DefaultAtgmArmingDistanceMeters = 2.5f;
        public const float DefaultHandheldLockDurationSeconds = 6.0f;
        public const float DefaultVehicleLockDurationSeconds = 2.0f;
        public const float DefaultMaxGroundTargetLockRangeMeters = 450f;
        public const float DefaultMaxAircraftTargetLockRangeMeters = 500f;
        public const float DefaultSamLockDurationSeconds = DefaultHandheldLockDurationSeconds;
        public const float DefaultAudioPulseIntervalSeconds = 0.40f;
        public const float DefaultSeekerPulseIntervalSeconds = 0.40f;
        public const float DefaultLockAudioRefreshSeconds = 25.0f;
        public const float DefaultRwrWarningIntervalSeconds = 0.75f;
        public const short DefaultTargetingHudEffectKey = 24810;

        // Canonical smoke launcher turret IDs (902V Tucha, 902B Tank Tucha, M257 NATO Smoke).
        public const ushort Tucha902VLauncherItemId = 24301;
        public const ushort Tucha902BTankLauncherItemId = 49432;
        public const ushort M257SmokeLauncherItemId = 31019;

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;

        /// <summary>
        /// Default lock-on duration (seconds) for handheld / man-portable MANPADS &amp; ATGMs
        /// (Igla, Stinger, future Javelin/Kornet). Models IRL BCU seeker cooling + shoulder acquisition (~6s).
        /// </summary>
        public float HandheldLockDurationSeconds { get; set; } = DefaultHandheldLockDurationSeconds;

        /// <summary>
        /// Default lock-on duration (seconds) for vehicle-mounted SAM/AAM/ATGM fire-control systems
        /// (Tunguska, Avenger, LAV-AD, Linebacker, Viper AIM-9M/Hellfire, Bradley TOW-2, tanks/IFVs).
        /// Models IRL pre-cooled seekers + FLIR/radar/optical FCS auto-tracking (~2s).
        /// </summary>
        public float VehicleLockDurationSeconds { get; set; } = DefaultVehicleLockDurationSeconds;

        /// <summary>
        /// Maximum target lock-on distance (meters) for ground and naval vehicles, aligned with real Unturned
        /// client vehicle render/LOD visibility so gunners cannot lock unseen armor across the map.
        /// </summary>
        public float MaxGroundTargetLockRangeMeters { get; set; } = DefaultMaxGroundTargetLockRangeMeters;

        /// <summary>
        /// Maximum target lock-on distance (meters) for aircraft (helicopters and planes), aligned with real
        /// Unturned sky render/LOD visibility.
        /// </summary>
        public float MaxAircraftTargetLockRangeMeters { get; set; } = DefaultMaxAircraftTargetLockRangeMeters;

        /// <summary>Key engaging SAM acquisition AND ATGM guided mode (default: SHIFT / Sprint).</summary>
        public OrdnanceKeyBinding GuidanceKey { get; set; } = new OrdnanceKeyBinding
        {
            Source = OrdnanceKeySource.Sprint,
            ToggleMode = false
        };

        /// <summary>Key deploying helicopter/plane IR flares (default: SPACE / Jump — unused in aircraft, instant in both 1PP and 3PP; configurable per-server and via /gzkey).</summary>
        public OrdnanceKeyBinding FlareKey { get; set; } = new OrdnanceKeyBinding
        {
            Source = OrdnanceKeySource.Jump,
            ToggleMode = false
        };

        public short TargetingHudEffectKey { get; set; } = DefaultTargetingHudEffectKey;
        public ushort TargetingHudEffectId { get; set; } = 53095;

        // Distinct USA vs RU SAM audio cues + helicopter RWR cues (Effect IDs synchronized with H4 audio wave).
        public ushort UsaSamSeekerEffectId { get; set; } = 53080;
        public ushort UsaSamLockEffectId { get; set; } = 53081;
        public ushort RuSamSeekerEffectId { get; set; } = 53082;
        public ushort RuSamLockEffectId { get; set; } = 53083;
        public ushort RwrLockWarningEffectId { get; set; } = 53084;
        public ushort RwrMissileLaunchEffectId { get; set; } = 53085;

        public float AudioPulseIntervalSeconds { get; set; } = DefaultAudioPulseIntervalSeconds;

        /// <summary>Cadence (seconds) for one-shot acquiring seeker beeps ("пик-пик-пик"); strictly &gt; clip length (~0.13s) for zero overlap.</summary>
        public float SeekerPulseIntervalSeconds { get; set; } = DefaultSeekerPulseIntervalSeconds;

        /// <summary>Refresh interval (seconds) for sustained looping lock tone ("пииииииик", asset Lifetime 30s -> refresh at 25s via clear+start).</summary>
        public float LockAudioRefreshSeconds { get; set; } = DefaultLockAudioRefreshSeconds;

        public float RwrWarningIntervalSeconds { get; set; } = DefaultRwrWarningIntervalSeconds;

        /// <summary>
        /// When <see langword="true"/> (default), all <c>AtgmSaclos</c> weapons launch in SACLOS beam-riding mode
        /// whenever fired without a finished target lock (whether aiming RMB or not), following the shooter's live aim ray.
        /// Set <see langword="false"/> in JSON to require holding guidance/ADS for SACLOS steering.
        /// </summary>
        public bool AtgmDefaultBeamRiding { get; set; } = true;

        /// <summary>
        /// When <see langword="true"/> (default), brand-new modded SAM / MANPADS / ATGM / AGM weapons without an
        /// explicit entry in <see cref="Weapons"/> are automatically classified into <see cref="ClassMatrix"/>
        /// using semantic class tokens (<c>AA</c>, <c>MANPADS</c>, <c>ATGM</c>, <c>AGM</c>, <c>ПЗРК</c>, <c>ПТУР</c>, <c>ПТРК</c>).
        /// </summary>
        public bool AutoClassifyUnknownWeapons { get; set; } = true;

        /// <summary>
        /// Class-level targeting &amp; lock matrix (<c>AA_MANPADS</c>, <c>AA_VEHICLE</c>, <c>AT_HANDHELD</c>,
        /// <c>AT_GROUND_VEHICLE</c>, <c>AGM_AIR_TO_GROUND</c>, <c>AGM_AIR_ANTI_HELI</c>).
        /// </summary>
        public GuidedWeaponClassMatrix ClassMatrix { get; set; } = new GuidedWeaponClassMatrix();

        public HelicopterFlareConfig Flares { get; set; } = new HelicopterFlareConfig();
        public HelicopterWarningConfig HelicopterWarnings { get; set; } = new HelicopterWarningConfig();
        public GroundAtgmWarningConfig GroundWarnings { get; set; } = new GroundAtgmWarningConfig();
        public LaserRangefinderConfig LaserRangefinder { get; set; } = new LaserRangefinderConfig();
        public List<GuidedWeaponProfile> Weapons { get; set; } = new List<GuidedWeaponProfile>();
        public List<SmokeCountermeasureRule> SmokeLaunchers { get; set; } = new List<SmokeCountermeasureRule>();

        /// <summary>
        /// Creates the built-in GreenZone default guided-ordnance matrix covering all SAMs, ATGMs,
        /// smoke launchers, helicopter IR flares, and digital vs audio-only sights.
        /// </summary>
        public static GuidedOrdnanceConfig CreateDefault()
        {
            return new GuidedOrdnanceConfig
            {
                SchemaVersion = CurrentSchemaVersion,
                HandheldLockDurationSeconds = DefaultHandheldLockDurationSeconds,
                VehicleLockDurationSeconds = DefaultVehicleLockDurationSeconds,
                MaxGroundTargetLockRangeMeters = DefaultMaxGroundTargetLockRangeMeters,
                MaxAircraftTargetLockRangeMeters = DefaultMaxAircraftTargetLockRangeMeters,
                SeekerPulseIntervalSeconds = DefaultSeekerPulseIntervalSeconds,
                LockAudioRefreshSeconds = DefaultLockAudioRefreshSeconds,
                AudioPulseIntervalSeconds = DefaultAudioPulseIntervalSeconds,
                AtgmDefaultBeamRiding = true,
                AutoClassifyUnknownWeapons = true,
                ClassMatrix = new GuidedWeaponClassMatrix(),
                GuidanceKey = new OrdnanceKeyBinding { Source = OrdnanceKeySource.Sprint, ToggleMode = false },
                FlareKey = new OrdnanceKeyBinding { Source = OrdnanceKeySource.Jump, ToggleMode = false },
                Flares = new HelicopterFlareConfig(),
                LaserRangefinder = new LaserRangefinderConfig(),
                SmokeLaunchers = new List<SmokeCountermeasureRule>
                {
                    new SmokeCountermeasureRule
                    {
                        RuleId = "tucha_902v_smoke",
                        LauncherItemId = Tucha902VLauncherItemId,
                        CloudRadiusMeters = 16f,
                        CloudDurationSeconds = 22f,
                        CloudForwardOffsetMeters = 18f,
                        BreaksSamLock = true,
                        BreaksAtgmGuidance = true
                    },
                    new SmokeCountermeasureRule
                    {
                        RuleId = "tucha_902b_tank_smoke",
                        LauncherItemId = Tucha902BTankLauncherItemId,
                        CloudRadiusMeters = 16f,
                        CloudDurationSeconds = 22f,
                        CloudForwardOffsetMeters = 18f,
                        BreaksSamLock = true,
                        BreaksAtgmGuidance = true
                    },
                    new SmokeCountermeasureRule
                    {
                        RuleId = "m257_nato_smoke",
                        LauncherItemId = M257SmokeLauncherItemId,
                        CloudRadiusMeters = 16f,
                        CloudDurationSeconds = 22f,
                        CloudForwardOffsetMeters = 18f,
                        BreaksSamLock = true,
                        BreaksAtgmGuidance = true
                    }
                },
                Weapons = new List<GuidedWeaponProfile>
                {
                    // ===== BESPOKE ASSET OVERRIDES (3D TRAIL VFX / EXACT BALLISTICS) =====
                    // Targeting filters, lock timers (6s handheld/MANPADS vs 2s vehicle FCS), and countermeasure physics
                    // are driven dynamically by ClassMatrix[WeaponClass] — never hardcoded per ID!
                    new GuidedWeaponProfile
                    {
                        ProfileId = "tunguska_9m311_sam",
                        WeaponItemId = 49443,
                        VehicleId = 47727,
                        VehicleGuid = "a47727b2c6e14d9f8a3e51c047727001",
                        WeaponClass = GuidedWeaponClass.AaVehicle,
                        GuidanceKind = WeaponGuidanceKind.SamAircraftOnly,
                        TargetFilter = GuidedTargetFilter.AircraftOnly,
                        Faction = SeekerFaction.Ru,
                        HudMode = GuidanceHudMode.DigitalBrackets,
                        LockDurationSeconds = 0f,
                        MinRangeMeters = 20f,
                        MaxRangeMeters = 500f,
                        SeekerConeHalfAngleDeg = 6.0f,
                        TrackingGimbalHalfAngleDeg = 40f,
                        MissileSpeedMps = 140f,
                        MaxTurnRateDegPerSec = 42f,
                        ProximityFuseMeters = 6.0f,
                        FlightTrailEffectId = 53100,
                        ExplosionEffectId = 52999,
                        BarricadeDamage = 120f,
                        VehicleDamage = 1080f
                    },
                    new GuidedWeaponProfile
                    {
                        ProfileId = "avenger_stinger_sam",
                        WeaponItemId = 31014,
                        VehicleId = 47736,
                        VehicleGuid = "e011f79995734d69a407a20bd8a20a48",
                        WeaponClass = GuidedWeaponClass.AaVehicle,
                        GuidanceKind = WeaponGuidanceKind.SamAircraftOnly,
                        TargetFilter = GuidedTargetFilter.AircraftOnly,
                        Faction = SeekerFaction.Usa,
                        HudMode = GuidanceHudMode.DigitalBrackets,
                        LockDurationSeconds = 0f,
                        MinRangeMeters = 20f,
                        MaxRangeMeters = 500f,
                        SeekerConeHalfAngleDeg = 6.0f,
                        TrackingGimbalHalfAngleDeg = 40f,
                        MissileSpeedMps = 130f,
                        MaxTurnRateDegPerSec = 44f,
                        ProximityFuseMeters = 5.5f,
                        FlightTrailEffectId = 53101,
                        ExplosionEffectId = 53035,
                        BarricadeDamage = 80f,
                        VehicleDamage = 1000f
                    },
                    new GuidedWeaponProfile
                    {
                        ProfileId = "lav_ad_stinger_sam",
                        WeaponItemId = 31014,
                        VehicleId = 47729,
                        VehicleGuid = "93ba9c16f19a476da9edb7367677d2c7",
                        WeaponClass = GuidedWeaponClass.AaVehicle,
                        GuidanceKind = WeaponGuidanceKind.SamAircraftOnly,
                        TargetFilter = GuidedTargetFilter.AircraftOnly,
                        Faction = SeekerFaction.Usa,
                        HudMode = GuidanceHudMode.DigitalBrackets,
                        LockDurationSeconds = 0f,
                        MinRangeMeters = 20f,
                        MaxRangeMeters = 500f,
                        SeekerConeHalfAngleDeg = 6.0f,
                        TrackingGimbalHalfAngleDeg = 40f,
                        MissileSpeedMps = 130f,
                        MaxTurnRateDegPerSec = 44f,
                        ProximityFuseMeters = 5.5f,
                        FlightTrailEffectId = 53101,
                        ExplosionEffectId = 53035,
                        BarricadeDamage = 80f,
                        VehicleDamage = 1000f
                    },
                    new GuidedWeaponProfile
                    {
                        ProfileId = "linebacker_stinger_sam",
                        WeaponItemId = 31014,
                        VehicleId = 47730,
                        VehicleGuid = "c320f8f5e41c4f6d9addb1a4f8849066",
                        WeaponClass = GuidedWeaponClass.AaVehicle,
                        GuidanceKind = WeaponGuidanceKind.SamAircraftOnly,
                        TargetFilter = GuidedTargetFilter.AircraftOnly,
                        Faction = SeekerFaction.Usa,
                        HudMode = GuidanceHudMode.DigitalBrackets,
                        LockDurationSeconds = 0f,
                        MinRangeMeters = 20f,
                        MaxRangeMeters = 500f,
                        SeekerConeHalfAngleDeg = 6.0f,
                        TrackingGimbalHalfAngleDeg = 40f,
                        MissileSpeedMps = 130f,
                        MaxTurnRateDegPerSec = 44f,
                        ProximityFuseMeters = 5.5f,
                        FlightTrailEffectId = 53101,
                        ExplosionEffectId = 53035,
                        BarricadeDamage = 80f,
                        VehicleDamage = 1000f
                    },
                    new GuidedWeaponProfile
                    {
                        ProfileId = "viper_aim9_sidewinder_sam",
                        WeaponItemId = 49706,
                        WeaponItemGuid = "a8090006e4b24f109b10497060000006",
                        VehicleId = 12006,
                        VehicleGuid = "d339b41a1df8438bb173ed94dbe4072f",
                        WeaponClass = GuidedWeaponClass.AaVehicle,
                        GuidanceKind = WeaponGuidanceKind.SamAircraftOnly,
                        TargetFilter = GuidedTargetFilter.AircraftOnly,
                        Faction = SeekerFaction.Usa,
                        HudMode = GuidanceHudMode.DigitalBrackets,
                        LockDurationSeconds = 0f,
                        MinRangeMeters = 30f,
                        MaxRangeMeters = 500f,
                        SeekerConeHalfAngleDeg = 6.0f,
                        TrackingGimbalHalfAngleDeg = 40.0f,
                        SightFovDegrees = 60.0f,
                        MissileSpeedMps = 155f,
                        MaxTurnRateDegPerSec = 48f,
                        ProximityFuseMeters = 6.5f,
                        FlightTrailEffectId = 53102,
                        ExplosionEffectId = 53035,
                        BarricadeDamage = 80f,
                        VehicleDamage = 1120f
                    },
                    new GuidedWeaponProfile
                    {
                        ProfileId = "uaz452_igla_sam",
                        WeaponItemId = 49440,
                        VehicleId = 47725,
                        VehicleGuid = "a47725b2c6e14d9f8a3e51c047725001",
                        WeaponClass = GuidedWeaponClass.AaManpads, // Pintle-mounted MANPADS without radar/FLIR -> 6s MANPADS class!
                        GuidanceKind = WeaponGuidanceKind.SamAircraftOnly,
                        TargetFilter = GuidedTargetFilter.AircraftOnly,
                        Faction = SeekerFaction.Ru,
                        HudMode = GuidanceHudMode.AudioOnly,
                        AutoAcquireOnAds = true,
                        IgnoreGuidanceKeyWhenAdsOnly = true,
                        LockDurationSeconds = 0f,
                        MinRangeMeters = 20f,
                        MaxRangeMeters = 500f,
                        SeekerConeHalfAngleDeg = 6.0f,
                        TrackingGimbalHalfAngleDeg = 40f,
                        MissileSpeedMps = 120f,
                        MaxTurnRateDegPerSec = 40f,
                        ProximityFuseMeters = 5.0f,
                        FlightTrailEffectId = 53103,
                        ExplosionEffectId = 52995,
                        BarricadeDamage = 80f,
                        VehicleDamage = 950f
                    },
                    new GuidedWeaponProfile
                    {
                        ProfileId = "manpads_igla_9k38_sam",
                        WeaponItemId = 49680,
                        HandheldOnly = true,
                        WeaponClass = GuidedWeaponClass.AaManpads,
                        GuidanceKind = WeaponGuidanceKind.SamAircraftOnly,
                        TargetFilter = GuidedTargetFilter.AircraftOnly,
                        Faction = SeekerFaction.Ru,
                        HudMode = GuidanceHudMode.AudioOnly,
                        AutoAcquireOnAds = true,
                        IgnoreGuidanceKeyWhenAdsOnly = true,
                        LockDurationSeconds = 0f,
                        MinRangeMeters = 20f,
                        MaxRangeMeters = 500f,
                        SeekerConeHalfAngleDeg = 6.0f,
                        TrackingGimbalHalfAngleDeg = 40f,
                        ArmingDistanceMeters = 16f,
                        MissileSpeedMps = 120f,
                        MaxTurnRateDegPerSec = 40f,
                        ProximityFuseMeters = 5.0f,
                        FlightTrailEffectId = 53103,
                        ExplosionEffectId = 52995,
                        BarricadeDamage = 0f,
                        VehicleDamage = 850f
                    },
                    new GuidedWeaponProfile
                    {
                        ProfileId = "manpads_stinger_fim92_sam",
                        WeaponItemId = 49681,
                        HandheldOnly = true,
                        WeaponClass = GuidedWeaponClass.AaManpads,
                        GuidanceKind = WeaponGuidanceKind.SamAircraftOnly,
                        TargetFilter = GuidedTargetFilter.AircraftOnly,
                        Faction = SeekerFaction.Usa,
                        HudMode = GuidanceHudMode.AudioOnly,
                        AutoAcquireOnAds = true,
                        IgnoreGuidanceKeyWhenAdsOnly = true,
                        LockDurationSeconds = 0f,
                        MinRangeMeters = 20f,
                        MaxRangeMeters = 500f,
                        SeekerConeHalfAngleDeg = 6.0f,
                        TrackingGimbalHalfAngleDeg = 40f,
                        ArmingDistanceMeters = 16f,
                        MissileSpeedMps = 130f,
                        MaxTurnRateDegPerSec = 42f,
                        ProximityFuseMeters = 5.0f,
                        FlightTrailEffectId = 53101,
                        ExplosionEffectId = 53035,
                        BarricadeDamage = 0f,
                        VehicleDamage = 900f
                    },

                    // ===== ATGM / AGM BESPOKE OVERRIDES (DRIVEN BY ClassMatrix) =====
                    new GuidedWeaponProfile
                    {
                        ProfileId = "tow2_digital_atgm",
                        WeaponItemId = 24304,
                        WeaponClass = GuidedWeaponClass.AtGroundVehicle,
                        GuidanceKind = WeaponGuidanceKind.AtgmSaclos,
                        TargetFilter = GuidedTargetFilter.GroundAndAircraft,
                        Faction = SeekerFaction.Usa,
                        HudMode = GuidanceHudMode.DigitalBrackets,
                        LockDurationSeconds = 0f,
                        AllowTargetLock = true,
                        MinRangeMeters = 15f,
                        MaxRangeMeters = 450f,
                        SeekerConeHalfAngleDeg = 4.5f,
                        TrackingGimbalHalfAngleDeg = 20f,
                        RequireGuidanceKeyForAtgm = false,
                        ArmingDistanceMeters = DefaultAtgmArmingDistanceMeters,
                        MissileSpeedMps = 85f,
                        MaxTurnRateDegPerSec = 32f,
                        ProximityFuseMeters = 2.0f,
                        FlightTrailEffectId = 53104,
                        ExplosionEffectId = 53033,
                        VehicleDamage = 4850f
                    },
                    new GuidedWeaponProfile
                    {
                        ProfileId = "agm114_hellfire_atgm",
                        WeaponItemId = 49705,
                        WeaponItemGuid = "a8140005e4b24f109b10497050000005",
                        WeaponClass = GuidedWeaponClass.AgmAirToGround,
                        GuidanceKind = WeaponGuidanceKind.AtgmSaclos,
                        TargetFilter = GuidedTargetFilter.GroundAndSeaOnly,
                        Faction = SeekerFaction.Usa,
                        HudMode = GuidanceHudMode.DigitalBrackets,
                        LockDurationSeconds = 0f,
                        AllowTargetLock = true,
                        MinRangeMeters = 30f,
                        MaxRangeMeters = 450f,
                        SeekerConeHalfAngleDeg = 5.0f,
                        TrackingGimbalHalfAngleDeg = 28f,
                        SightFovDegrees = 45f,
                        RequireGuidanceKeyForAtgm = false,
                        ArmingDistanceMeters = DefaultAtgmArmingDistanceMeters,
                        MissileSpeedMps = 115f,
                        MaxTurnRateDegPerSec = 34f,
                        ProximityFuseMeters = 2.5f,
                        FlightTrailEffectId = 53105,
                        ExplosionEffectId = 53034,
                        VehicleDamage = 5700f
                    },
                    new GuidedWeaponProfile
                    {
                        ProfileId = "shturm_v_9m114_atgm",
                        WeaponItemId = 55834,
                        WeaponClass = GuidedWeaponClass.AgmAirAntiHeli, // IRL 9M114: ground/sea + hovering helicopters, no fast jets!
                        GuidanceKind = WeaponGuidanceKind.AtgmSaclos,
                        TargetFilter = GuidedTargetFilter.GroundAndHelicopters,
                        Faction = SeekerFaction.Ru,
                        HudMode = GuidanceHudMode.AudioOnly,
                        LockDurationSeconds = 0f,
                        AllowTargetLock = true,
                        MinRangeMeters = 20f,
                        MaxRangeMeters = 500f,
                        SeekerConeHalfAngleDeg = 5.0f,
                        TrackingGimbalHalfAngleDeg = 32f,
                        RequireGuidanceKeyForAtgm = false,
                        ArmingDistanceMeters = DefaultAtgmArmingDistanceMeters,
                        MissileSpeedMps = 100f,
                        MaxTurnRateDegPerSec = 30f,
                        ProximityFuseMeters = 2.0f,
                        FlightTrailEffectId = 53106,
                        ExplosionEffectId = 52971,
                        VehicleDamage = 5200f
                    },
                    new GuidedWeaponProfile
                    {
                        ProfileId = "konkurs_9m113_atgm",
                        WeaponItemId = 49419,
                        WeaponClass = GuidedWeaponClass.AtGroundVehicle,
                        GuidanceKind = WeaponGuidanceKind.AtgmSaclos,
                        TargetFilter = GuidedTargetFilter.GroundAndAircraft,
                        Faction = SeekerFaction.Ru,
                        HudMode = GuidanceHudMode.AudioOnly,
                        LockDurationSeconds = 0f,
                        AllowTargetLock = true,
                        MinRangeMeters = 15f,
                        MaxRangeMeters = 450f,
                        SeekerConeHalfAngleDeg = 4.5f,
                        TrackingGimbalHalfAngleDeg = 18f,
                        RequireGuidanceKeyForAtgm = false,
                        ArmingDistanceMeters = DefaultAtgmArmingDistanceMeters,
                        MissileSpeedMps = 80f,
                        MaxTurnRateDegPerSec = 30f,
                        ProximityFuseMeters = 2.0f,
                        FlightTrailEffectId = 53107,
                        ExplosionEffectId = 52971,
                        VehicleDamage = 4550f
                    },
                    new GuidedWeaponProfile
                    {
                        ProfileId = "brdm2_konkurs_9m113_atgm",
                        WeaponItemId = 49421,
                        VehicleId = 47713,
                        VehicleGuid = "9b148d72e4a14c5f83e0c29a47713001",
                        WeaponClass = GuidedWeaponClass.AtGroundVehicle,
                        GuidanceKind = WeaponGuidanceKind.AtgmSaclos,
                        TargetFilter = GuidedTargetFilter.GroundAndAircraft,
                        Faction = SeekerFaction.Ru,
                        HudMode = GuidanceHudMode.AudioOnly,
                        LockDurationSeconds = 0f,
                        AllowTargetLock = true,
                        MinRangeMeters = 15f,
                        MaxRangeMeters = 450f,
                        SeekerConeHalfAngleDeg = 4.5f,
                        TrackingGimbalHalfAngleDeg = 18f,
                        RequireGuidanceKeyForAtgm = false,
                        ArmingDistanceMeters = DefaultAtgmArmingDistanceMeters,
                        MissileSpeedMps = 80f,
                        MaxTurnRateDegPerSec = 30f,
                        ProximityFuseMeters = 2.0f,
                        FlightTrailEffectId = 53107,
                        ExplosionEffectId = 52971,
                        VehicleDamage = 4550f
                    },
                    new GuidedWeaponProfile
                    {
                        ProfileId = "bastion_9m117_atgm",
                        WeaponItemId = 49413,
                        WeaponClass = GuidedWeaponClass.AtGroundVehicle,
                        GuidanceKind = WeaponGuidanceKind.AtgmSaclos,
                        TargetFilter = GuidedTargetFilter.GroundAndAircraft,
                        Faction = SeekerFaction.Ru,
                        HudMode = GuidanceHudMode.AudioOnly,
                        LockDurationSeconds = 0f,
                        AllowTargetLock = true,
                        MinRangeMeters = 15f,
                        MaxRangeMeters = 450f,
                        SeekerConeHalfAngleDeg = 4.5f,
                        TrackingGimbalHalfAngleDeg = 18f,
                        RequireGuidanceKeyForAtgm = false,
                        ArmingDistanceMeters = DefaultAtgmArmingDistanceMeters,
                        MissileSpeedMps = 95f,
                        MaxTurnRateDegPerSec = 28f,
                        ProximityFuseMeters = 2.0f,
                        FlightTrailEffectId = 53108,
                        ExplosionEffectId = 52965,
                        VehicleDamage = 4680f
                    },
                    new GuidedWeaponProfile
                    {
                        ProfileId = "refleks_9m119_atgm",
                        WeaponItemId = 49429,
                        WeaponClass = GuidedWeaponClass.AtGroundVehicle,
                        GuidanceKind = WeaponGuidanceKind.AtgmSaclos,
                        TargetFilter = GuidedTargetFilter.GroundAndAircraft,
                        Faction = SeekerFaction.Ru,
                        HudMode = GuidanceHudMode.AudioOnly,
                        LockDurationSeconds = 0f,
                        AllowTargetLock = true,
                        MinRangeMeters = 15f,
                        MaxRangeMeters = 450f,
                        SeekerConeHalfAngleDeg = 4.5f,
                        TrackingGimbalHalfAngleDeg = 18f,
                        RequireGuidanceKeyForAtgm = false,
                        ArmingDistanceMeters = DefaultAtgmArmingDistanceMeters,
                        MissileSpeedMps = 105f,
                        MaxTurnRateDegPerSec = 28f,
                        ProximityFuseMeters = 2.0f,
                        FlightTrailEffectId = 53109,
                        ExplosionEffectId = 52965,
                        VehicleDamage = 5120f
                    }
                }
            };
        }

        public GuidedWeaponClassRule GetClassRule(GuidedWeaponClass weaponClass) =>
            (ClassMatrix ?? new GuidedWeaponClassMatrix()).GetRule(weaponClass);

        /// <summary>
        /// Resolves the effective lock-on duration (seconds) for <paramref name="profile"/>:
        /// 1) explicit positive <see cref="GuidedWeaponProfile.LockDurationSeconds"/> override,
        /// 2) explicit positive <see cref="GuidedWeaponClassRule.LockDurationOverrideSeconds"/>,
        /// 3) <see cref="HandheldLockDurationSeconds"/> (6.0s) when the class uses handheld/MANPADS timers
        ///    (or <see cref="GuidedWeaponProfile.HandheldOnly"/>), else <see cref="VehicleLockDurationSeconds"/> (2.0s).
        /// </summary>
        public float GetEffectiveLockDurationSeconds(GuidedWeaponProfile profile)
        {
            if (profile == null)
            {
                return DefaultVehicleLockDurationSeconds;
            }

            if (profile.LockDurationSeconds > 0f &&
                !float.IsNaN(profile.LockDurationSeconds) &&
                !float.IsInfinity(profile.LockDurationSeconds))
            {
                return Math.Max(0.1f, profile.LockDurationSeconds);
            }

            var classRule = GetClassRule(profile.WeaponClass);
            if (classRule != null &&
                classRule.LockDurationOverrideSeconds > 0f &&
                !float.IsNaN(classRule.LockDurationOverrideSeconds) &&
                !float.IsInfinity(classRule.LockDurationOverrideSeconds))
            {
                return Math.Max(0.1f, classRule.LockDurationOverrideSeconds);
            }

            var useHandheld = profile.HandheldOnly || (classRule != null && classRule.UseHandheldLockTimer);
            var configured = useHandheld ? HandheldLockDurationSeconds : VehicleLockDurationSeconds;
            var fallback = useHandheld ? DefaultHandheldLockDurationSeconds : DefaultVehicleLockDurationSeconds;
            var resolved = (configured > 0f && !float.IsNaN(configured) && !float.IsInfinity(configured))
                ? configured
                : fallback;
            return Math.Max(0.1f, resolved);
        }

        /// <summary>Resolves the effective target filter dynamically from <see cref="ClassMatrix"/> (unless explicitly overridden).</summary>
        public GuidedTargetFilter GetEffectiveTargetFilter(GuidedWeaponProfile profile)
        {
            if (profile == null)
            {
                return GuidedTargetFilter.AircraftOnly;
            }

            if (profile.UseClassTargetFilter)
            {
                var rule = GetClassRule(profile.WeaponClass);
                if (rule != null)
                {
                    return rule.TargetFilter;
                }
            }

            return profile.TargetFilter;
        }

        /// <summary>Returns <see langword="true"/> when target lock-on is enabled for <paramref name="profile"/>.</summary>
        public bool GetEffectiveAllowTargetLock(GuidedWeaponProfile profile)
        {
            if (profile == null)
            {
                return false;
            }

            var rule = GetClassRule(profile.WeaponClass);
            return profile.AllowTargetLock && (rule == null || rule.AllowTargetLock);
        }

        /// <summary>Returns <see langword="true"/> when IR flares decoy missiles of <paramref name="profile"/>'s class.</summary>
        public bool GetEffectiveFlaresCanDecoy(GuidedWeaponProfile profile)
        {
            if (profile == null)
            {
                return false;
            }

            var rule = GetClassRule(profile.WeaponClass);
            return rule != null ? rule.FlaresCanDecoy : (profile.GuidanceKind == WeaponGuidanceKind.SamAircraftOnly);
        }

        /// <summary>Returns <see langword="true"/> when smoke screens break guidance for <paramref name="profile"/>'s class.</summary>
        public bool GetEffectiveSmokeBreaksGuidance(GuidedWeaponProfile profile)
        {
            if (profile == null)
            {
                return true;
            }

            var rule = GetClassRule(profile.WeaponClass);
            return rule == null || rule.SmokeBreaksGuidance;
        }

        /// <summary>Returns <see langword="true"/> when <paramref name="engine"/> is allowed by <paramref name="filter"/>.</summary>
        public static bool MatchesTargetFilter(GuidedTargetFilter filter, VehicleEngineKind engine)
        {
            return filter switch
            {
                GuidedTargetFilter.AircraftOnly =>
                    engine == VehicleEngineKind.Helicopter || engine == VehicleEngineKind.Plane,
                GuidedTargetFilter.GroundAndSeaOnly =>
                    engine == VehicleEngineKind.Car || engine == VehicleEngineKind.Boat || engine == VehicleEngineKind.Train,
                GuidedTargetFilter.GroundAndHelicopters =>
                    engine == VehicleEngineKind.Car || engine == VehicleEngineKind.Boat || engine == VehicleEngineKind.Train ||
                    engine == VehicleEngineKind.Helicopter,
                GuidedTargetFilter.GroundAndAircraft =>
                    engine == VehicleEngineKind.Car || engine == VehicleEngineKind.Boat || engine == VehicleEngineKind.Train ||
                    engine == VehicleEngineKind.Helicopter || engine == VehicleEngineKind.Plane,
                _ => false
            };
        }

        /// <summary>
        /// Resolves the highest-priority weapon profile for a shooter snapshot, distinguishing between
        /// an enabled profile, an explicitly disabled profile (which MUST NOT fall back to auto-classification),
        /// and a genuinely unknown weapon.
        /// </summary>
        public bool TryFindWeaponProfile(
            ushort weaponItemId,
            Guid weaponGuid,
            ushort vehicleId,
            Guid vehicleGuid,
            bool isInVehicle,
            out GuidedWeaponProfile profile,
            out bool matchedExplicitlyDisabled)
        {
            profile = null;
            matchedExplicitlyDisabled = false;
            if (Weapons == null || Weapons.Count == 0 || (weaponItemId == 0 && weaponGuid == Guid.Empty))
            {
                return false;
            }

            GuidedWeaponProfile best = null;
            var bestScore = -1;

            for (var i = 0; i < Weapons.Count; i++)
            {
                var p = Weapons[i];
                if (p == null)
                {
                    continue;
                }

                if (p.HandheldOnly && isInVehicle)
                {
                    continue;
                }

                var weaponMatchesGuid = weaponGuid != Guid.Empty && p.ParsedWeaponGuid != Guid.Empty && p.ParsedWeaponGuid == weaponGuid;
                var weaponMatchesId = weaponItemId != 0 && p.WeaponItemId == weaponItemId;
                if (!weaponMatchesGuid && !weaponMatchesId)
                {
                    continue;
                }

                // Vehicle filter if specified on profile.
                var hasVehicleConstraint = p.VehicleId != 0 || p.ParsedVehicleGuid != Guid.Empty;
                if (hasVehicleConstraint)
                {
                    if (!isInVehicle)
                    {
                        continue;
                    }

                    var vehMatchesGuid = vehicleGuid != Guid.Empty && p.ParsedVehicleGuid != Guid.Empty && p.ParsedVehicleGuid == vehicleGuid;
                    var vehMatchesId = vehicleId != 0 && p.VehicleId == vehicleId;
                    if (!vehMatchesGuid && !vehMatchesId)
                    {
                        continue;
                    }
                }

                var score = 0;
                if (weaponMatchesGuid) score += 100;
                else if (weaponMatchesId) score += 50;

                if (hasVehicleConstraint) score += 30;
                if (p.HandheldOnly && !isInVehicle) score += 25;

                // Prefer enabled profile on exact score tie, otherwise highest-specificity rule wins.
                if (score > bestScore || (score == bestScore && best != null && !best.Enabled && p.Enabled))
                {
                    bestScore = score;
                    best = p;
                }
            }

            if (best == null)
            {
                return false;
            }

            if (!best.Enabled)
            {
                matchedExplicitlyDisabled = true;
                return false;
            }

            profile = best;
            return true;
        }

        /// <summary>
        /// Resolves the highest-priority enabled weapon profile for a shooter snapshot.
        /// Vehicle-specific and GUID-exact rules take priority over generic weapon-ID matches.
        /// </summary>
        public GuidedWeaponProfile FindWeaponProfile(
            ushort weaponItemId,
            Guid weaponGuid,
            ushort vehicleId,
            Guid vehicleGuid,
            bool isInVehicle)
        {
            TryFindWeaponProfile(weaponItemId, weaponGuid, vehicleId, vehicleGuid, isInVehicle, out var profile, out _);
            return profile;
        }

        /// <summary>Finds a smoke-countermeasure rule for <paramref name="launcherItemId"/>.</summary>
        public SmokeCountermeasureRule FindSmokeRule(ushort launcherItemId)
        {
            if (SmokeLaunchers == null || launcherItemId == 0)
            {
                return null;
            }

            for (var i = 0; i < SmokeLaunchers.Count; i++)
            {
                var r = SmokeLaunchers[i];
                if (r != null && r.Enabled && r.LauncherItemId == launcherItemId)
                {
                    return r;
                }
            }

            return null;
        }

        /// <summary>Returns <see langword="true"/> when a vehicle (modded or vanilla helicopter/plane) supports IR flares.</summary>
        public bool SupportsFlares(VehicleEngineKind engine, ushort vehicleId)
        {
            if (Flares == null || !Flares.Enabled)
            {
                return false;
            }

            if (vehicleId != 0 && Flares.ExcludedVehicleIds != null && Flares.ExcludedVehicleIds.Contains(vehicleId))
            {
                return false;
            }

            if (Flares.ApplyToAllHelicopters && engine == VehicleEngineKind.Helicopter)
            {
                return true;
            }

            if (Flares.ApplyToAllPlanes && engine == VehicleEngineKind.Plane)
            {
                return true;
            }

            return vehicleId != 0 && Flares.ExtraVehicleIds != null && Flares.ExtraVehicleIds.Contains(vehicleId);
        }

        /// <summary>Returns <see langword="true"/> when a vehicle (modded or vanilla helicopter/plane) receives cockpit RWR/СПО-15 &amp; Master Caution warnings.</summary>
        public bool SupportsCockpitWarnings(VehicleEngineKind engine, ushort vehicleId)
        {
            if (HelicopterWarnings == null || !HelicopterWarnings.Enabled)
            {
                return false;
            }

            if (HelicopterWarnings.ApplyToAllHelicopters && engine == VehicleEngineKind.Helicopter)
            {
                return true;
            }

            if (HelicopterWarnings.ApplyToAllPlanes && engine == VehicleEngineKind.Plane)
            {
                return true;
            }

            return false;
        }

        /// <summary>Returns <see langword="true"/> when a ground armored vehicle with countermeasures receives ATGM/LWR warnings.</summary>
        public bool SupportsGroundAtgmWarnings(VehicleEngineKind engine, ushort vehicleId, bool hasSmokeCountermeasures)
        {
            if (GroundWarnings == null || !GroundWarnings.Enabled)
            {
                return false;
            }

            if (engine == VehicleEngineKind.Helicopter || engine == VehicleEngineKind.Plane)
            {
                return false;
            }

            if (hasSmokeCountermeasures && GroundWarnings.AutoDetectSmokeTurrets)
            {
                return true;
            }

            return vehicleId != 0 &&
                   GroundWarnings.CountermeasureVehicleIds != null &&
                   GroundWarnings.CountermeasureVehicleIds.Contains(vehicleId);
        }

        /// <summary>
        /// Returns <see langword="true"/> when a seated turret weapon on <paramref name="vehicleAssetId"/>
        /// (<paramref name="seatIndex"/>) is equipped with a genuine electronic FCS / laser-rangefinder optic (<c>LRF XXXXM</c>).
        /// </summary>
        public bool SupportsLaserRangefinder(
            ushort vehicleAssetId,
            byte seatIndex,
            ushort weaponItemId,
            bool isVehicleMountedTurret,
            bool isDigitalGuidedWeapon)
        {
            var lrf = LaserRangefinder;
            if (lrf == null || !lrf.Enabled || !isVehicleMountedTurret || weaponItemId == 0 || vehicleAssetId == 0)
            {
                return false;
            }

            if (lrf.ExcludedWeaponIds != null && lrf.ExcludedWeaponIds.Contains(weaponItemId))
            {
                return false;
            }

            if (FindSmokeRule(weaponItemId) != null)
            {
                return false;
            }

            if (lrf.ExcludedVehicleIds != null && lrf.ExcludedVehicleIds.Contains(vehicleAssetId))
            {
                return false;
            }

            if (lrf.RequireExplicitSeatRule)
            {
                // SINGLE SOURCE OF TRUTH: strictly fail-closed per (VehicleId, SeatIndex, AllowedWeaponIds).
                // Never fall through to EnableForAllGuidedVehicleWeapons or EnabledTurretWeaponIds!
                return lrf.MatchesSeatRule(vehicleAssetId, seatIndex, weaponItemId);
            }

            if (lrf.MatchesSeatRule(vehicleAssetId, seatIndex, weaponItemId))
            {
                return true;
            }

            if (isDigitalGuidedWeapon && lrf.EnableForAllGuidedVehicleWeapons)
            {
                return true;
            }

            return lrf.EnabledTurretWeaponIds != null && lrf.EnabledTurretWeaponIds.Contains(weaponItemId);
        }

        /// <summary>
        /// Returns <see langword="true"/> for warning and lock audio cues that MUST be transmitted reliably
        /// (<c>TriggerEffectParameters.reliable = true</c>) so UDP packet loss never drops cockpit alerts.
        /// </summary>
        public static bool IsReliableAudioCue(OrdnanceAudioCue cue)
        {
            return cue switch
            {
                OrdnanceAudioCue.UsaSamLock => true,
                OrdnanceAudioCue.RuSamLock => true,
                OrdnanceAudioCue.AtgmGuidanceEngaged => true,
                OrdnanceAudioCue.RwrAcquisitionPulse => true,
                OrdnanceAudioCue.RwrLockWarning => true,
                OrdnanceAudioCue.RuSpo15LockWarning => true,
                OrdnanceAudioCue.RwrMissileLaunch => true,
                OrdnanceAudioCue.RuSpo15MissileLaunch => true,
                OrdnanceAudioCue.GroundLwrBeamWarning => true,
                OrdnanceAudioCue.RuGroundLwrBeamWarning => true,
                OrdnanceAudioCue.GroundLwrIncomingAtgm => true,
                OrdnanceAudioCue.RuGroundLwrIncomingAtgm => true,
                OrdnanceAudioCue.HeliMasterCautionLowHealth => true,
                OrdnanceAudioCue.HeliLowFlaresAlert => true,
                _ => false
            };
        }
    }
}
