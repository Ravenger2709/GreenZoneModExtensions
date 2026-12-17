using System;

namespace GreenZone.ModExtensions.Modules.UnderbarrelLauncher
{
    /// <summary>
    /// Immutable decoded representation of Unturned's 18-byte gun item state array
    /// (verified against <c>SDG.Unturned.Attachments</c> and <c>SDG.Unturned.UseableGun</c>).
    /// </summary>
    public readonly struct GunAttachmentState
    {
        public const int StateLength = 18;

        public const byte FiremodeSafety = 0;
        public const byte FiremodeSemi = 1;
        public const byte FiremodeAuto = 2;
        public const byte FiremodeBurst = 3;

        public ushort SightId { get; }
        public byte SightQuality { get; }

        public ushort TacticalId { get; }
        public byte TacticalQuality { get; }

        public ushort GripId { get; }
        public byte GripQuality { get; }

        public ushort BarrelId { get; }
        public byte BarrelQuality { get; }

        public ushort MagazineId { get; }
        public byte Ammo { get; }
        public byte MagazineQuality { get; }

        public byte Firemode { get; }
        public byte TacticalActive { get; }

        public GunAttachmentState(
            ushort sightId,
            byte sightQuality,
            ushort tacticalId,
            byte tacticalQuality,
            ushort gripId,
            byte gripQuality,
            ushort barrelId,
            byte barrelQuality,
            ushort magazineId,
            byte ammo,
            byte magazineQuality,
            byte firemode,
            byte tacticalActive)
        {
            SightId = sightId;
            SightQuality = sightQuality;
            TacticalId = tacticalId;
            TacticalQuality = tacticalQuality;
            GripId = gripId;
            GripQuality = gripQuality;
            BarrelId = barrelId;
            BarrelQuality = barrelQuality;
            MagazineId = magazineId;
            Ammo = ammo;
            MagazineQuality = magazineQuality;
            Firemode = firemode;
            TacticalActive = tacticalActive;
        }

        /// <summary>Normalizes any raw item state byte array into a defensive 18-byte copy.</summary>
        public static byte[] NormalizeBytes(byte[] rawState)
        {
            var normalized = new byte[StateLength];
            if (rawState != null && rawState.Length > 0)
            {
                int copyLen = Math.Min(StateLength, rawState.Length);
                Buffer.BlockCopy(rawState, 0, normalized, 0, copyLen);
            }

            return normalized;
        }

        /// <summary>Decodes Unturned's 18-byte gun state layout.</summary>
        public static GunAttachmentState FromBytes(byte[] rawState)
        {
            byte[] s = NormalizeBytes(rawState);
            return new GunAttachmentState(
                sightId: ReadUInt16(s, 0),
                sightQuality: s[13],
                tacticalId: ReadUInt16(s, 2),
                tacticalQuality: s[14],
                gripId: ReadUInt16(s, 4),
                gripQuality: s[15],
                barrelId: ReadUInt16(s, 6),
                barrelQuality: s[16],
                magazineId: ReadUInt16(s, 8),
                ammo: s[10],
                magazineQuality: s[17],
                firemode: s[11],
                tacticalActive: s[12]);
        }

        /// <summary>Encodes this attachment state into a new 18-byte Unturned gun state array.</summary>
        public byte[] ToBytes()
        {
            var s = new byte[StateLength];
            WriteUInt16(s, 0, SightId);
            WriteUInt16(s, 2, TacticalId);
            WriteUInt16(s, 4, GripId);
            WriteUInt16(s, 6, BarrelId);
            WriteUInt16(s, 8, MagazineId);
            s[10] = Ammo;
            s[11] = Firemode;
            s[12] = TacticalActive;
            s[13] = SightQuality;
            s[14] = TacticalQuality;
            s[15] = GripQuality;
            s[16] = BarrelQuality;
            s[17] = MagazineQuality;
            return s;
        }

        /// <summary>
        /// Builds the 18-byte state for the integral underbarrel launcher item (<c>*_gl</c>):
        /// forces <c>Sight = 0</c> (aim through raised GL quadrant/ladder sight), <c>Grip = 0</c>,
        /// preserves rifle <c>Tactical</c> and <c>Barrel</c>, injects the saved 40mm grenade state,
        /// and sets <c>Firemode = SEMI (1)</c>.
        /// </summary>
        public static byte[] BuildLauncherState(GunAttachmentState rifleState, GrenadeChamberState chamber)
        {
            ushort magId = chamber.IsLoaded ? chamber.MagazineId : (ushort)0;
            byte ammo = chamber.IsLoaded ? chamber.Ammo : (byte)0;
            byte magQuality = chamber.IsLoaded ? chamber.Quality : (byte)0;

            var launcherState = new GunAttachmentState(
                sightId: 0,
                sightQuality: 0,
                tacticalId: rifleState.TacticalId,
                tacticalQuality: rifleState.TacticalQuality,
                gripId: 0,
                gripQuality: 0,
                barrelId: rifleState.BarrelId,
                barrelQuality: rifleState.BarrelQuality,
                magazineId: magId,
                ammo: ammo,
                magazineQuality: magQuality,
                firemode: FiremodeSemi,
                tacticalActive: rifleState.TacticalActive);

            return launcherState.ToBytes();
        }

        /// <summary>
        /// Rebuilds the 18-byte state for the restored base rifle item (<c>*_rifle</c>):
        /// restores saved <c>Sight</c> and rifle <c>Magazine</c>/<c>Ammo</c>, adopts live <c>Tactical</c>
        /// (including active toggle) and <c>Barrel</c> from the launcher state, forces <c>Grip = 0</c>,
        /// and sets <c>Firemode = SEMI (1)</c>.
        /// </summary>
        public static byte[] BuildRestoredRifleState(
            GunAttachmentState savedRifleState,
            GunAttachmentState liveLauncherState,
            byte restoredFiremode = FiremodeSemi)
        {
            var restored = new GunAttachmentState(
                sightId: savedRifleState.SightId,
                sightQuality: savedRifleState.SightQuality,
                tacticalId: liveLauncherState.TacticalId,
                tacticalQuality: liveLauncherState.TacticalQuality,
                gripId: 0,
                gripQuality: 0,
                barrelId: liveLauncherState.BarrelId,
                barrelQuality: liveLauncherState.BarrelQuality,
                magazineId: savedRifleState.MagazineId,
                ammo: savedRifleState.Ammo,
                magazineQuality: savedRifleState.MagazineQuality,
                firemode: restoredFiremode,
                tacticalActive: liveLauncherState.TacticalActive);

            return restored.ToBytes();
        }

        /// <summary>
        /// Builds a safe clean rifle state when an orphan launcher item (no recovery journal record) is converted back.
        /// Preserves live <c>Tactical</c> and <c>Barrel</c>, clears invalid 40mm mag, sets <c>SEMI</c>.
        /// </summary>
        public static byte[] BuildOrphanRestoredRifleState(GunAttachmentState liveLauncherState)
        {
            var restored = new GunAttachmentState(
                sightId: 0,
                sightQuality: 0,
                tacticalId: liveLauncherState.TacticalId,
                tacticalQuality: liveLauncherState.TacticalQuality,
                gripId: 0,
                gripQuality: 0,
                barrelId: liveLauncherState.BarrelId,
                barrelQuality: liveLauncherState.BarrelQuality,
                magazineId: 0,
                ammo: 0,
                magazineQuality: 0,
                firemode: FiremodeSemi,
                tacticalActive: liveLauncherState.TacticalActive);

            return restored.ToBytes();
        }

        /// <summary>Extracts the currently loaded 40mm grenade state from a launcher item's 18-byte state.</summary>
        public GrenadeChamberState ExtractChamberState()
        {
            if (MagazineId == 0 || Ammo == 0)
            {
                return GrenadeChamberState.Empty;
            }

            return new GrenadeChamberState(MagazineId, Ammo, MagazineQuality);
        }

        private static ushort ReadUInt16(byte[] buffer, int offset)
        {
            return (ushort)(buffer[offset] | (buffer[offset + 1] << 8));
        }

        private static void WriteUInt16(byte[] buffer, int offset, ushort value)
        {
            buffer[offset] = (byte)(value & 0xFF);
            buffer[offset + 1] = (byte)((value >> 8) & 0xFF);
        }
    }
}
