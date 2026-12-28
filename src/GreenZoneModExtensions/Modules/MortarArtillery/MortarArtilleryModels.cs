using System;
using System.Collections.Generic;
using GreenZone.ModExtensions.Modules.GuidedOrdnance;

namespace GreenZone.ModExtensions.Modules.MortarArtillery
{
    /// <summary>2D map-plane coordinate (Unturned world X and Z in meters).</summary>
    public readonly struct Vec2 : IEquatable<Vec2>
    {
        public Vec2(float x, float z)
        {
            X = x;
            Z = z;
        }

        public float X { get; }
        public float Z { get; }

        public static Vec2 operator +(Vec2 a, Vec2 b) => new Vec2(a.X + b.X, a.Z + b.Z);
        public static Vec2 operator -(Vec2 a, Vec2 b) => new Vec2(a.X - b.X, a.Z - b.Z);
        public static Vec2 operator *(Vec2 v, float s) => new Vec2(v.X * s, v.Z * s);

        public float Magnitude => (float)Math.Sqrt((X * X) + (Z * Z));
        public static float Distance(Vec2 a, Vec2 b) => (a - b).Magnitude;

        public bool Equals(Vec2 other) => X.Equals(other.X) && Z.Equals(other.Z);
        public override bool Equals(object obj) => obj is Vec2 other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(X, Z);
        public override string ToString() => $"({X:F1}, {Z:F1})";
    }

    /// <summary>Zoomed square map viewport centered on the mortar vehicle.</summary>
    public sealed class MortarMapViewport
    {
        public Vec2 CenterWorld { get; set; }
        public float HalfExtentMeters { get; set; }
        public float MapSizeMeters { get; set; }
        public float EffectiveMinRangeMeters { get; set; }
        public float EffectiveMaxRangeMeters { get; set; }
    }

    /// <summary>Validated firing solution computed after clicking a cell inside the firing ring.</summary>
    public sealed class MortarFiringSolution
    {
        public bool IsValid { get; set; }
        public string ValidationError { get; set; } = string.Empty;
        public Vec2 OriginWorld { get; set; }
        public Vec2 TargetWorld { get; set; }
        public float DistanceMeters { get; set; }
        public float AzimuthDegrees { get; set; }
        public float FlightTimeSeconds { get; set; }
        public List<Vec2> DottedTrajectoryWorldPoints { get; set; } = new List<Vec2>();
    }

    /// <summary>In-flight server-authoritative high-angle mortar shell bypassing Unturned's 500m bullet render cap.</summary>
    public sealed class ActiveMortarShell
    {
        public ulong ShellId { get; set; }
        public int ShellNumber { get; set; }
        public ulong ShooterPlayerId { get; set; }
        public uint VehicleInstanceId { get; set; }
        public ushort SourceVehicleAssetId { get; set; }
        public string SourceVehicleEngine { get; set; } = string.Empty;
        public string ProfileId { get; set; } = string.Empty;
        public Vec2 OriginWorld { get; set; }
        public Vec2 AimedTargetWorld { get; set; }
        public Vec2 ActualImpactWorld { get; set; }
        public float DistanceMeters { get; set; }
        public float AzimuthDegrees { get; set; }
        public float TotalFlightSeconds { get; set; }
        public float ElapsedSeconds { get; set; }
        public float WhistleLeadSeconds { get; set; }
        public bool WhistlePlayed { get; set; }
        public ushort WhistleEffectId { get; set; }
        public ushort ExplosionEffectId { get; set; }
        public float BlastRadiusMeters { get; set; }
        public float PlayerDamage { get; set; }
        public float ZombieDamage { get; set; }
        public float VehicleDamage { get; set; }
        public float BarricadeDamage { get; set; }
        public float StructureDamage { get; set; }

        public float RemainingSeconds => Math.Max(0f, TotalFlightSeconds - ElapsedSeconds);

        public float Progress01 => TotalFlightSeconds > 1e-4f
            ? Math.Max(0f, Math.Min(1f, ElapsedSeconds / TotalFlightSeconds))
            : 1f;
    }

    /// <summary>Structured result of handling a vanilla mortar turret projectile fired via LMB.</summary>
    public enum MortarProjectileHandleOutcome
    {
        /// <summary>Not intercepted (no active map marker or non-mortar seat); vanilla projectile proceeds untouched.</summary>
        Ignored = 0,

        /// <summary>Intercepted and launched as an authoritative high-angle mortar shell.</summary>
        Accepted = 1,

        /// <summary>Intercepted, rejected (hatch closed / out of range / reload / incompatible mag), and pre-fire shell refunded.</summary>
        RejectedRefunded = 2,

        /// <summary>Intercepted, rejected, and pre-fire shell refund failed (logged as warning).</summary>
        RejectedRefundFailed = 3
    }

    /// <summary>Resolved UI language for mortar telemetry, native map markers, and crew chat notifications.</summary>
    public enum MortarUiLanguage
    {
        English = 0,
        Russian = 1
    }

    /// <summary>Snapshot of a player seated inside a mortar-capable vehicle.</summary>
    public sealed class MortarOperatorSnapshot
    {
        public ulong PlayerId { get; set; }
        public bool IsAlive { get; set; }
        public uint VehicleInstanceId { get; set; }
        public ushort VehicleAssetId { get; set; }
        public Guid VehicleAssetGuid { get; set; }
        public string VehicleEngine { get; set; } = "CAR";
        public string VehicleDisplayName { get; set; } = string.Empty;
        public string WeaponDisplayName { get; set; } = string.Empty;
        public byte SeatIndex { get; set; }
        public bool IsHatchOpen { get; set; }
        public Vec3 VehiclePosition { get; set; }
        public Vec3 MuzzlePosition { get; set; }
        public bool OpenComputerKeyDown { get; set; }
        public string EffectiveMortarKeyLabel { get; set; } = string.Empty;
        public MortarUiLanguage Language { get; set; } = MortarUiLanguage.Russian;
        public bool HasMapMarker { get; set; }
        public Vec2 MapMarkerWorld { get; set; }
        public float MapMarkerWorldY { get; set; }
        public string MapMarkerText { get; set; } = string.Empty;
        public int AvailableShells { get; set; }
        public int MaxShells { get; set; }
        public ushort LoadedMagazineItemId { get; set; }
        public bool IsLoadedMagazineCompatible { get; set; } = true;
    }

    /// <summary>Result of attempting to grant a temporary guarded GPS item on mortar seat entry.</summary>
    public enum TempGpsGrantStatus
    {
        AlreadyOwned = 0,
        Granted = 1,
        InventoryFull = 2,
        Unavailable = 3
    }

    /// <summary>Compact non-modal right-side telemetry HUD state rendered cleanly alongside Unturned's open <c>M</c> map.</summary>
    public sealed class MortarHudRenderState
    {
        public ulong PlayerId { get; set; }
        public MortarUiLanguage Language { get; set; } = MortarUiLanguage.Russian;
        public string HeaderText { get; set; } = string.Empty;
        public string AmmoText { get; set; } = string.Empty;
        public string StatusText { get; set; } = string.Empty;
        public string SolutionText { get; set; } = string.Empty;
        public string SalvoText { get; set; } = string.Empty;
        public string ControlsText { get; set; } = string.Empty;
        public string TopText { get; set; } = string.Empty;
        public string BottomText { get; set; } = string.Empty;
    }

    /// <summary>Visual display mode of one slot in the 5-row Salvo Tracker panel.</summary>
    public enum MortarSalvoSlotMode
    {
        Empty = 0,
        InFlight = 1,
        Impact = 2
    }

    /// <summary>State of a single per-shell salvo tracker row (<c>SalvoSlot_0..4</c>).</summary>
    public sealed class MortarSalvoSlotState
    {
        public MortarSalvoSlotMode Mode { get; set; } = MortarSalvoSlotMode.Empty;
        public int ShellNumber { get; set; }
        public float DistanceMeters { get; set; }
        public float AzimuthDegrees { get; set; }
        public float Progress01 { get; set; }
        public float RemainingSeconds { get; set; }
        public string DisplayText { get; set; } = string.Empty;
    }

    /// <summary>
    /// Native zero-port uGUI state snapshot pushed to the Artillery Computer panel (<c>53098</c>)
    /// strictly via <c>EffectManager.sendUIEffectVisibility</c> and <c>sendUIEffectText</c>.
    /// </summary>
    public sealed class MortarUiRenderState
    {
        public const int SalvoSlotCount = 5;

        public ulong PlayerId { get; set; }
        public bool CanFire { get; set; }
        public string HeaderText { get; set; } = string.Empty;
        public string SolutionText { get; set; } = string.Empty;
        public string EtaText { get; set; } = string.Empty;
        public string AmmoText { get; set; } = string.Empty;
        public string MaxRangeLabelText { get; set; } = string.Empty;
        public string SalvoHeaderText { get; set; } = string.Empty;

        /// <summary>
        /// Exact uGUI marker child names active on the 24×24 radar viewport
        /// (<c>Dot_r_c</c>, <c>Target_r_c</c>, <c>Shell_r_c</c>, <c>Impact_r_c</c>).
        /// </summary>
        public List<string> ActiveMarkers { get; set; } = new List<string>(32);

        /// <summary>Fixed 5-slot per-shell salvo tracker rows (<c>SalvoSlot_0..4</c>).</summary>
        public MortarSalvoSlotState[] SalvoSlots { get; set; } = new MortarSalvoSlotState[SalvoSlotCount];
    }
}
