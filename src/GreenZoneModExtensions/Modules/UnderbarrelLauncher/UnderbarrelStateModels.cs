using System;

namespace GreenZone.ModExtensions.Modules.UnderbarrelLauncher
{
    /// <summary>Exact slot coordinates of an item inside Unturned's <c>PlayerInventory</c>.</summary>
    public readonly struct WeaponSlotLocation : IEquatable<WeaponSlotLocation>
    {
        public byte Page { get; }
        public byte X { get; }
        public byte Y { get; }
        public byte Rotation { get; }

        public WeaponSlotLocation(byte page, byte x, byte y, byte rotation)
        {
            Page = page;
            X = x;
            Y = y;
            Rotation = rotation;
        }

        public bool SameSlotPosition(WeaponSlotLocation other)
        {
            return Page == other.Page && X == other.X && Y == other.Y;
        }

        public bool Equals(WeaponSlotLocation other)
        {
            return Page == other.Page && X == other.X && Y == other.Y && Rotation == other.Rotation;
        }

        public override bool Equals(object obj) => obj is WeaponSlotLocation other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = Page;
                hash = (hash * 397) ^ X;
                hash = (hash * 397) ^ Y;
                hash = (hash * 397) ^ Rotation;
                return hash;
            }
        }

        public override string ToString() => $"(page={Page}, x={X}, y={Y}, rot={Rotation})";
    }

    /// <summary>Saved 40mm grenade chamber state for a player's underbarrel launcher.</summary>
    public readonly struct GrenadeChamberState : IEquatable<GrenadeChamberState>
    {
        public static readonly GrenadeChamberState Empty = new GrenadeChamberState(0, 0, 0);

        public ushort MagazineId { get; }
        public byte Ammo { get; }
        public byte Quality { get; }

        public bool IsLoaded => MagazineId != 0 && Ammo > 0;

        public GrenadeChamberState(ushort magazineId, byte ammo, byte quality)
        {
            MagazineId = magazineId;
            Ammo = ammo;
            Quality = quality;
        }

        public bool Equals(GrenadeChamberState other)
        {
            return MagazineId == other.MagazineId && Ammo == other.Ammo && Quality == other.Quality;
        }

        public override bool Equals(object obj) => obj is GrenadeChamberState other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = MagazineId;
                hash = (hash * 397) ^ Ammo;
                hash = (hash * 397) ^ Quality;
                return hash;
            }
        }
    }

    /// <summary>Snapshot of the item currently held in a player's hands.</summary>
    public sealed class EquippedWeaponSnapshot
    {
        public ulong SteamId { get; }
        public ushort ItemId { get; }
        public byte Quality { get; }
        public byte[] State { get; }
        public WeaponSlotLocation Slot { get; }
        public bool IsBusy { get; }
        public bool CanEquip { get; }
        public bool IsDead { get; }

        public EquippedWeaponSnapshot(
            ulong steamId,
            ushort itemId,
            byte quality,
            byte[] state,
            WeaponSlotLocation slot,
            bool isBusy,
            bool canEquip,
            bool isDead)
        {
            SteamId = steamId;
            ItemId = itemId;
            Quality = quality;
            State = GunAttachmentState.NormalizeBytes(state);
            Slot = slot;
            IsBusy = isBusy;
            CanEquip = canEquip;
            IsDead = isDead;
        }
    }

    /// <summary>Snapshot of a weapon item residing at a specific inventory slot.</summary>
    public sealed class InventoryItemSnapshot
    {
        public ushort ItemId { get; }
        public byte Quality { get; }
        public byte[] State { get; }
        public WeaponSlotLocation Slot { get; }

        public InventoryItemSnapshot(ushort itemId, byte quality, byte[] state, WeaponSlotLocation slot)
        {
            ItemId = itemId;
            Quality = quality;
            State = GunAttachmentState.NormalizeBytes(state);
            Slot = slot;
        }
    }

    /// <summary>In-memory state of an active player currently holding a launcher mode (<c>*_gl</c>) weapon.</summary>
    public sealed class ActiveLauncherSession
    {
        public ulong SteamId { get; }
        public ushort RifleItemId { get; }
        public ushort LauncherItemId { get; }
        public WeaponSlotLocation Slot { get; set; }
        public GunAttachmentState SavedRifleState { get; }
        public byte SavedRifleQuality { get; }
        public byte PreviousFiremode { get; }
        public DateTime SwitchedAtUtc { get; }

        public ActiveLauncherSession(
            ulong steamId,
            ushort rifleItemId,
            ushort launcherItemId,
            WeaponSlotLocation slot,
            GunAttachmentState savedRifleState,
            byte savedRifleQuality,
            byte previousFiremode,
            DateTime switchedAtUtc)
        {
            SteamId = steamId;
            RifleItemId = rifleItemId;
            LauncherItemId = launcherItemId;
            Slot = slot;
            SavedRifleState = savedRifleState;
            SavedRifleQuality = savedRifleQuality;
            PreviousFiremode = previousFiremode;
            SwitchedAtUtc = switchedAtUtc;
        }
    }

    /// <summary>Crash-recovery record written to disk BEFORE mutating inventory into <c>*_gl</c>.</summary>
    public sealed class RecoveryJournalEntry
    {
        public ulong SteamId { get; set; }
        public ushort RifleItemId { get; set; }
        public ushort LauncherItemId { get; set; }
        public byte Page { get; set; }
        public byte X { get; set; }
        public byte Y { get; set; }
        public byte Rotation { get; set; }
        public byte RifleQuality { get; set; }
        public byte PreviousFiremode { get; set; }
        public byte[] SavedRifleState { get; set; } = new byte[GunAttachmentState.StateLength];
        public ushort LoadedGrenadeMagId { get; set; }
        public byte LoadedGrenadeAmmo { get; set; }
        public byte LoadedGrenadeQuality { get; set; }
        public string CreatedAtUtc { get; set; } = string.Empty;

        public WeaponSlotLocation GetSlot() => new WeaponSlotLocation(Page, X, Y, Rotation);
    }

    /// <summary>Reason why an active underbarrel session was reverted back to the base rifle.</summary>
    public enum RevertTrigger
    {
        ToggleFiremode,
        DequipRequested,
        UseableChanged,
        DropRequested,
        InventoryRemovedOrMoved,
        PlayerPreDeath,
        PlayerDied,
        PlayerDisconnected,
        ModuleShutdown,
        ConnectRecovery,
        OrphanCleanup
    }
}
