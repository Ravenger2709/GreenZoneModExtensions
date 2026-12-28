using System;

namespace GreenZone.ModExtensions.Modules.GuidedOrdnance
{
    /// <summary>
    /// Lightweight, engine-independent 3D vector used by pure guided-ordnance math and unit tests.
    /// </summary>
    public readonly struct Vec3 : IEquatable<Vec3>
    {
        public static readonly Vec3 Zero = new Vec3(0f, 0f, 0f);
        public static readonly Vec3 Up = new Vec3(0f, 1f, 0f);
        public static readonly Vec3 Forward = new Vec3(0f, 0f, 1f);

        public Vec3(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public float X { get; }
        public float Y { get; }
        public float Z { get; }

        public float SqrMagnitude => (X * X) + (Y * Y) + (Z * Z);

        public float Magnitude => (float)Math.Sqrt(SqrMagnitude);

        public Vec3 Normalized
        {
            get
            {
                var mag = Magnitude;
                return mag > 1e-6f ? new Vec3(X / mag, Y / mag, Z / mag) : Zero;
            }
        }

        public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vec3 operator -(Vec3 v) => new Vec3(-v.X, -v.Y, -v.Z);
        public static Vec3 operator *(Vec3 v, float s) => new Vec3(v.X * s, v.Y * s, v.Z * s);
        public static Vec3 operator *(float s, Vec3 v) => new Vec3(v.X * s, v.Y * s, v.Z * s);

        public static float Dot(Vec3 a, Vec3 b) => (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z);

        public static Vec3 Cross(Vec3 a, Vec3 b) => new Vec3(
            (a.Y * b.Z) - (a.Z * b.Y),
            (a.Z * b.X) - (a.X * b.Z),
            (a.X * b.Y) - (a.Y * b.X));

        public static float Distance(Vec3 a, Vec3 b) => (a - b).Magnitude;

        public static float AngleDegrees(Vec3 a, Vec3 b)
        {
            var na = a.Normalized;
            var nb = b.Normalized;
            if (na.SqrMagnitude < 1e-6f || nb.SqrMagnitude < 1e-6f)
            {
                return 180f;
            }

            var dot = Math.Max(-1f, Math.Min(1f, Dot(na, nb)));
            return (float)(Math.Acos(dot) * (180.0 / Math.PI));
        }

        /// <summary>
        /// Rotates unit direction <paramref name="current"/> toward <paramref name="target"/>
        /// by at most <paramref name="maxRadiansDelta"/> radians.
        /// </summary>
        public static Vec3 RotateTowardsDirection(Vec3 current, Vec3 target, float maxRadiansDelta)
        {
            var cur = current.Normalized;
            var dst = target.Normalized;
            if (cur.SqrMagnitude < 1e-6f)
            {
                return dst;
            }

            if (dst.SqrMagnitude < 1e-6f || maxRadiansDelta <= 0f)
            {
                return cur;
            }

            var dot = Math.Max(-1f, Math.Min(1f, Dot(cur, dst)));
            var angle = (float)Math.Acos(dot);
            if (angle <= maxRadiansDelta || angle < 1e-5f)
            {
                return dst;
            }

            var t = maxRadiansDelta / angle;
            var sinAngle = (float)Math.Sin(angle);
            if (sinAngle < 1e-5f)
            {
                // Nearly opposite: pick deterministic orthogonal axis.
                var ortho = Math.Abs(cur.Y) < 0.9f ? Cross(cur, Up).Normalized : Cross(cur, Forward).Normalized;
                return (cur * (float)Math.Cos(maxRadiansDelta) + ortho * (float)Math.Sin(maxRadiansDelta)).Normalized;
            }

            var w0 = (float)Math.Sin((1f - t) * angle) / sinAngle;
            var w1 = (float)Math.Sin(t * angle) / sinAngle;
            return (cur * w0 + dst * w1).Normalized;
        }

        /// <summary>
        /// Exact segment-sphere intersection test used for smoke-cloud LOS obscuration and proximity fuses.
        /// </summary>
        /// <summary>
        /// Computes the exact distance along segment <c>[segStart, segEnd]</c> where it first enters the sphere,
        /// or returns <see langword="false"/> if the segment does not intersect the sphere.
        /// </summary>
        public static bool TrySegmentSphereEntryDistance(
            Vec3 segStart,
            Vec3 segEnd,
            Vec3 sphereCenter,
            float radius,
            out float entryDistance)
        {
            entryDistance = 0f;
            if (radius <= 0f)
            {
                return false;
            }

            var oc = segStart - sphereCenter;
            var r2 = radius * radius;
            if (oc.SqrMagnitude <= r2)
            {
                entryDistance = 0f;
                return true;
            }

            var ab = segEnd - segStart;
            var len = ab.Magnitude;
            if (len < 1e-6f)
            {
                return false;
            }

            var dir = ab * (1f / len);
            var b = Dot(oc, dir);
            var c = oc.SqrMagnitude - r2;
            var disc = (b * b) - c;
            if (disc < 0f)
            {
                return false;
            }

            var d = -b - (float)Math.Sqrt(disc);
            if (d < 0f || d > len)
            {
                return false;
            }

            entryDistance = d;
            return true;
        }

        public static bool SegmentIntersectsSphere(Vec3 segStart, Vec3 segEnd, Vec3 sphereCenter, float radius)
        {
            if (radius <= 0f)
            {
                return false;
            }

            var ab = segEnd - segStart;
            var abSqr = ab.SqrMagnitude;
            if (abSqr < 1e-8f)
            {
                return (segStart - sphereCenter).SqrMagnitude <= radius * radius;
            }

            var t = Dot(sphereCenter - segStart, ab) / abSqr;
            if (t < 0f) t = 0f;
            else if (t > 1f) t = 1f;

            var closest = segStart + (ab * t);
            return (closest - sphereCenter).SqrMagnitude <= radius * radius;
        }

        public bool Equals(Vec3 other) => X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);
        public override bool Equals(object obj) => obj is Vec3 other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(X, Y, Z);
        public override string ToString() => $"({X:F2}, {Y:F2}, {Z:F2})";
    }

    /// <summary>Unturned <c>EEngine</c> mirror for engine-independent target filtering.</summary>
    public enum VehicleEngineKind
    {
        Car = 0,
        Plane = 1,
        Helicopter = 2,
        Blimp = 3,
        Boat = 4,
        Train = 5
    }

    /// <summary>Guided ordnance category.</summary>
    public enum WeaponGuidanceKind
    {
        SamAircraftOnly = 0,
        AtgmSaclos = 1
    }

    /// <summary>
    /// Semantic IRL guided weapon class driving lock-on timers, target filters, and countermeasure physics
    /// across all current and future modded weapons without hardcoding per-ID rules.
    /// </summary>
    public enum GuidedWeaponClass
    {
        /// <summary>Portable / pintle MANPADS without radar/FLIR FCS (Igla, Stinger, UAZ-452 Igla, Verba): 6s, AircraftOnly, IR flares decoy.</summary>
        AaManpads = 0,

        /// <summary>Vehicle/aircraft SAM &amp; AAM systems with radar/FLIR/cooled seekers (Tunguska, Avenger, LAV-AD, Linebacker, AIM-9M): 2s, AircraftOnly, IR flares decoy.</summary>
        AaVehicle = 1,

        /// <summary>Handheld infantry ATGM / ПТРК (future Javelin, Kornet-D, NLAW, Spike): 6s, GroundAndAircraft, smoke/LOS breaks (no flare decoy).</summary>
        AtHandheld = 2,

        /// <summary>Ground/sea vehicle ATGMs (TOW-2, Konkurs, Bastion, Refleks, Kornet-EM): 2s, GroundAndAircraft, smoke/LOS breaks (no flare decoy).</summary>
        AtGroundVehicle = 3,

        /// <summary>Aircraft Air-to-Ground ATGMs (AGM-114 Hellfire, Maverick, Kh-29): 2s, GroundAndSeaOnly (never aircraft!), smoke/LOS breaks.</summary>
        AgmAirToGround = 4,

        /// <summary>Dual-role helicopter ATGMs with IRL anti-helicopter capability (9M114 Shturm-V, 9M120 Ataka, 9K121 Vikhr): 2s, GroundAndHelicopters, smoke/LOS breaks.</summary>
        AgmAirAntiHeli = 5
    }

    /// <summary>
    /// Allowed vehicle target classes for automated seeker / fire-control lock-on.
    /// Models IRL sensor and doctrine roles:
    /// - SAM / MANPADS / AIM-9M: <see cref="AircraftOnly"/> (helicopters and planes only).
    /// - Air-to-Ground Hellfire (AGM-114): <see cref="GroundAndSeaOnly"/> (armor/vehicles/boats only, never aircraft).
    /// - Ground ATGMs (TOW-2, Konkurs, Bastion, Refleks) &amp; handheld ATGMs: <see cref="GroundAndAircraft"/> (ground + air targets).
    /// - Helicopter Shturm-V (9M114): <see cref="GroundAndHelicopters"/> (armor + low-flying helicopters, no fast jets).
    /// </summary>
    public enum GuidedTargetFilter
    {
        AircraftOnly = 0,
        GroundAndSeaOnly = 1,
        GroundAndAircraft = 2,
        GroundAndHelicopters = 3
    }

    /// <summary>Audio tone family distinguishing USA vs RU seeker and lock tones.</summary>
    public enum SeekerFaction
    {
        Usa = 0,
        Ru = 1
    }

    /// <summary>Targeting presentation mode: audio-only (Igla/Stinger iron sights) vs digital HUD brackets.</summary>
    public enum GuidanceHudMode
    {
        AudioOnly = 0,
        DigitalBrackets = 1
    }

    /// <summary>Configurable input key source replicated natively by Unturned <c>PlayerInput</c>.</summary>
    public enum OrdnanceKeySource
    {
        Sprint = 0,     // LeftShift (PlayerInput.keys[5] / keys[9])
        Crouch = 1,     // X (PlayerInput.keys[3])
        Prone = 2,      // Z (PlayerInput.keys[4])
        LeanLeft = 3,   // Q (PlayerInput.keys[6])
        LeanRight = 4,  // E (PlayerInput.keys[7])
        PluginKey = 5,  // ControlsSettings PLUGIN_0..PLUGIN_4 (PlayerInput.IsPluginKeyHeld)
        Jump = 6        // Space (PlayerInput.keys[0])
    }

    /// <summary>Configurable key binding descriptor for guidance activation, flares, or mortar UI.</summary>
    public sealed class OrdnanceKeyBinding
    {
        public OrdnanceKeySource Source { get; set; } = OrdnanceKeySource.Sprint;

        /// <summary>Zero-based plugin hotkey index (0..4) when <see cref="Source"/> is <see cref="OrdnanceKeySource.PluginKey"/>.</summary>
        public byte PluginKeyIndex { get; set; }

        /// <summary>When <see langword="true"/>, key toggles mode on press; when <see langword="false"/>, active while held.</summary>
        public bool ToggleMode { get; set; }

        public OrdnanceKeyBinding Clone() => new OrdnanceKeyBinding
        {
            Source = Source,
            PluginKeyIndex = PluginKeyIndex,
            ToggleMode = ToggleMode
        };

        public string ToDisplayName()
        {
            return Source switch
            {
                OrdnanceKeySource.Sprint => "SHIFT",
                OrdnanceKeySource.Crouch => "X",
                OrdnanceKeySource.Prone => "Z",
                OrdnanceKeySource.LeanLeft => "Q",
                OrdnanceKeySource.LeanRight => "E",
                OrdnanceKeySource.PluginKey => $"PLUGIN_{PluginKeyIndex}",
                OrdnanceKeySource.Jump => "SPACE",
                _ => "SHIFT"
            };
        }

        public static bool TryParse(string token, out OrdnanceKeyBinding binding)
        {
            binding = null;
            if (string.IsNullOrWhiteSpace(token))
            {
                return false;
            }

            var norm = token.Trim().ToLowerInvariant();
            switch (norm)
            {
                case "shift":
                case "leftshift":
                case "sprint":
                    binding = new OrdnanceKeyBinding { Source = OrdnanceKeySource.Sprint };
                    return true;
                case "x":
                case "crouch":
                    binding = new OrdnanceKeyBinding { Source = OrdnanceKeySource.Crouch };
                    return true;
                case "z":
                case "prone":
                    binding = new OrdnanceKeyBinding { Source = OrdnanceKeySource.Prone };
                    return true;
                case "q":
                case "leanleft":
                    binding = new OrdnanceKeyBinding { Source = OrdnanceKeySource.LeanLeft };
                    return true;
                case "e":
                case "leanright":
                    binding = new OrdnanceKeyBinding { Source = OrdnanceKeySource.LeanRight };
                    return true;
                case "space":
                case "jump":
                case "пробел":
                    binding = new OrdnanceKeyBinding { Source = OrdnanceKeySource.Jump };
                    return true;
                case "plugin0":
                case "plugin_0":
                case "code1":
                    binding = new OrdnanceKeyBinding { Source = OrdnanceKeySource.PluginKey, PluginKeyIndex = 0 };
                    return true;
                case "plugin1":
                case "plugin_1":
                case "code2":
                    binding = new OrdnanceKeyBinding { Source = OrdnanceKeySource.PluginKey, PluginKeyIndex = 1 };
                    return true;
                case "plugin2":
                case "plugin_2":
                case "code3":
                    binding = new OrdnanceKeyBinding { Source = OrdnanceKeySource.PluginKey, PluginKeyIndex = 2 };
                    return true;
                case "plugin3":
                case "plugin_3":
                case "code4":
                    binding = new OrdnanceKeyBinding { Source = OrdnanceKeySource.PluginKey, PluginKeyIndex = 3 };
                    return true;
                case "plugin4":
                case "plugin_4":
                case "code5":
                    binding = new OrdnanceKeyBinding { Source = OrdnanceKeySource.PluginKey, PluginKeyIndex = 4 };
                    return true;
                default:
                    return false;
            }
        }
    }

    /// <summary>Live snapshot of a potential aircraft/vehicle target in the world.</summary>
    public sealed class TrackedVehicleSnapshot
    {
        public uint InstanceId { get; set; }
        public ushort AssetId { get; set; }
        public Guid AssetGuid { get; set; }
        public string DisplayName { get; set; } = string.Empty;
        public VehicleEngineKind Engine { get; set; }
        public SeekerFaction Faction { get; set; } = SeekerFaction.Usa;
        public bool IsDead { get; set; }
        public bool HasSmokeCountermeasures { get; set; }
        public float HealthFraction01 { get; set; } = 1.0f;
        public Vec3 Position { get; set; }
        public Vec3 Velocity { get; set; }
        public Vec3 Forward { get; set; } = Vec3.Forward;
        public Vec3 Right { get; set; } = new Vec3(1f, 0f, 0f);
        public Vec3 Up { get; set; } = Vec3.Up;
        public ulong PilotSteamId { get; set; }

        /// <summary>All real human crew SteamIDs seated in this vehicle (pilot + co-pilot/gunner) for cockpit RWR/warning audio.</summary>
        public ulong[] CrewSteamIds { get; set; } = Array.Empty<ulong>();
    }

    /// <summary>Live snapshot of an armed player (either inside a vehicle turret or holding a handheld MANPADS).</summary>
    public sealed class OrdnanceShooterSnapshot
    {
        public ulong PlayerId { get; set; }
        public bool IsAlive { get; set; }

        /// <summary>
        /// True for server-simulated players (e.g. <c>UnturnedPvEBots</c>) participating in guided-ordnance
        /// gameplay that must receive zero client-targeted UI/HUD/LRF/audio/chat RPCs.
        /// </summary>
        public bool IsSyntheticPlayer { get; set; }

        public ushort EquippedWeaponId { get; set; }
        public Guid EquippedWeaponGuid { get; set; }
        public string EquippedWeaponAssetName { get; set; } = string.Empty;
        public string EquippedWeaponDisplayName { get; set; } = string.Empty;
        public ushort EquippedMagazineId { get; set; }
        public string EquippedMagazineAssetName { get; set; } = string.Empty;
        public string EquippedMagazineDisplayName { get; set; } = string.Empty;
        public bool EquippedWeaponIsProjectile { get; set; }
        public bool EquippedWeaponIsTurret { get; set; }
        public float EquippedWeaponVehicleDamage { get; set; }
        public float EquippedWeaponPlayerDamage { get; set; }
        public float EquippedWeaponZombieDamage { get; set; }
        public float EquippedWeaponBarricadeDamage { get; set; }
        public float EquippedWeaponRange { get; set; }
        public ushort EquippedWeaponExplosionEffectId { get; set; }
        public uint VehicleInstanceId { get; set; }
        public ushort VehicleAssetId { get; set; }
        public Guid VehicleAssetGuid { get; set; }
        public string VehicleAssetName { get; set; } = string.Empty;
        public string VehicleDisplayName { get; set; } = string.Empty;
        public VehicleEngineKind? VehicleEngine { get; set; }
        public byte SeatIndex { get; set; }
        public bool HasResolvedSeat { get; set; } = true;
        public bool IsDriver { get; set; }
        public Vec3 AimOrigin { get; set; }
        public Vec3 AimForward { get; set; }
        public Vec3 AimUp { get; set; }
        public Vec3 AimRight { get; set; }
        public Vec3 VehiclePosition { get; set; }
        public Vec3 VehicleForward { get; set; }
        public Vec3 VehicleRight { get; set; }
        public Vec3 VehicleUp { get; set; } = Vec3.Up;
        public Vec3 VehicleVelocity { get; set; }
        public bool GuidanceKeyDown { get; set; }
        public bool FlareKeyDown { get; set; }
        public string EffectiveFlareKeyLabel { get; set; } = string.Empty;
        public bool IsAimingDownSights { get; set; }
    }

    /// <summary>Server-tracked volumetric smoke cloud created by 3D6 Tucha or M257 smoke grenades.</summary>
    public sealed class ActiveSmokeCloud
    {
        public ulong CloudId { get; set; }
        public uint SourceVehicleInstanceId { get; set; }
        public Vec3 Center { get; set; }
        public float RadiusMeters { get; set; }
        public float RemainingSeconds { get; set; }
        public bool BreaksSamLock { get; set; } = true;
        public bool BreaksAtgmGuidance { get; set; } = true;
    }

    /// <summary>Server-tracked IR flare decoy ejected by a helicopter.</summary>
    public sealed class ActiveFlareDecoy
    {
        public ulong FlareId { get; set; }
        public ulong SalvoId { get; set; }
        public uint SourceVehicleInstanceId { get; set; }
        public Vec3 Position { get; set; }
        public Vec3 Velocity { get; set; }
        public float RemainingSeconds { get; set; }
        public float DecoyRadiusMeters { get; set; }
    }

    /// <summary>Server-authoritative guided missile state simulated in <c>FixedUpdate</c>.</summary>
    public sealed class ActiveGuidedMissile
    {
        public ulong MissileId { get; set; }
        public ulong ShooterPlayerId { get; set; }
        public uint SourceVehicleInstanceId { get; set; }
        public byte SourceSeatIndex { get; set; }
        public ushort SourceWeaponItemId { get; set; }
        public ushort SourceVehicleAssetId { get; set; }
        public string SourceVehicleEngine { get; set; } = string.Empty;
        public string ProfileId { get; set; } = string.Empty;
        public WeaponGuidanceKind GuidanceKind { get; set; }
        public bool FlaresCanDecoy { get; set; }
        public bool SmokeBreaksGuidance { get; set; } = true;
        public bool IsGuidanceActive { get; set; }
        public bool GuidanceLostToSmoke { get; set; }
        public bool DivertedByFlare { get; set; }
        public uint TargetVehicleInstanceId { get; set; }
        public ulong DivertedFlareId { get; set; }
        public Vec3 Position { get; set; }
        public Vec3 InitialProbeOrigin { get; set; }
        public bool HasInitialProbeOrigin { get; set; }
        public Vec3 Direction { get; set; }
        public float SpeedMps { get; set; }
        public float MaxTurnRateDegPerSec { get; set; }
        public float TrackingGimbalHalfAngleDeg { get; set; } = 42f;
        public float DistanceTraveledMeters { get; set; }
        public float ArmingDistanceMeters { get; set; } = 12f;
        public float MaxRangeMeters { get; set; }
        public float ProximityFuseMeters { get; set; }
        public float TrailEffectAccumulator { get; set; }
        public float TrailEffectIntervalSeconds { get; set; } = 0.08f;
        public ushort FlightTrailEffectId { get; set; }
        public ushort ExplosionEffectId { get; set; }
        public float BlastRadiusMeters { get; set; }
        public float PlayerDamage { get; set; }
        public float ZombieDamage { get; set; }
        public float VehicleDamage { get; set; }
        public float BarricadeDamage { get; set; }
        public float StructureDamage { get; set; }
    }

    /// <summary>
    /// Electronic targeting HUD projection rendered on digital sights (Tunguska, Avenger, LAV-AD,
    /// Linebacker, Viper Sidewinder, Bradley IBAS, Apache M-TADS, TOW ITAS).
    /// </summary>
    public sealed class HudBracketState
    {
        public const int BracketStageCount = 8; // 0 = widest [      ], 7 = tightest locked [ ]
        public const int GridColumns = 7;
        public const int GridRows = 5;

        public bool IsVisible { get; set; }
        public WeaponGuidanceKind Mode { get; set; }
        public bool IsLocked { get; set; }
        public bool IsAcquiring { get; set; }
        public bool IsGuidedModeActive { get; set; }
        public bool HasActiveMissileInFlight { get; set; }
        public bool ObscuredBySmoke { get; set; }
        public float LockProgress01 { get; set; }
        public float LockElapsedSeconds { get; set; }
        public float LockDurationSeconds { get; set; }
        public int BracketStageIndex { get; set; } // 0..7
        public int SectorCol { get; set; } = GridColumns / 2;
        public int SectorRow { get; set; } = GridRows / 2;
        public string TargetName { get; set; } = string.Empty;
        public float TargetDistanceMeters { get; set; }
        public string StatusText { get; set; } = string.Empty;
    }

    /// <summary>Result of a missile step collision probe in the world.</summary>
    public readonly struct MissileHitResult
    {
        public MissileHitResult(bool hit, Vec3 hitPoint, uint hitVehicleInstanceId, float hitDistanceMeters = -1f)
        {
            Hit = hit;
            HitPoint = hitPoint;
            HitVehicleInstanceId = hitVehicleInstanceId;
            HitDistanceMeters = hitDistanceMeters;
        }

        public bool Hit { get; }
        public Vec3 HitPoint { get; }
        public uint HitVehicleInstanceId { get; }

        /// <summary>Distance along the probed step segment where impact occurred (&lt; 0 if unspecified -> computed from origin).</summary>
        public float HitDistanceMeters { get; }
    }

    /// <summary>Audio cue kinds emitted by the guided ordnance coordinator.</summary>
    public enum OrdnanceAudioCue
    {
        None = 0,
        UsaSamSeeker = 1,
        UsaSamLock = 2,
        RuSamSeeker = 3,
        RuSamLock = 4,
        RwrLockWarning = 5,
        RwrMissileLaunch = 6,
        AtgmGuidanceEngaged = 7,
        AtgmGuidanceLost = 8,
        RwrAcquisitionPulse = 9,
        RuSpo15LockWarning = 10,
        RuSpo15MissileLaunch = 11,
        HeliMasterCautionLowHealth = 12,
        HeliLowFlaresAlert = 13,
        GroundLwrBeamWarning = 14,
        GroundLwrIncomingAtgm = 15,
        RuGroundLwrBeamWarning = 16,
        RuGroundLwrIncomingAtgm = 17
    }
}
