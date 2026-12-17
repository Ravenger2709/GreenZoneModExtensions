using System;
using System.Collections.Generic;

namespace GreenZone.ModExtensions.Modules.UnderbarrelLauncher
{
    /// <summary>
    /// Delegate for cancellable drop requests (<c>PlayerInventory.onDropItemRequested</c>).
    /// </summary>
    public delegate void DropWeaponRequestHandler(ulong steamId, ushort itemId, ref bool shouldAllow);

    /// <summary>
    /// Delegate for cancellable dequip requests (<c>PlayerEquipment.onDequipRequested</c>).
    /// </summary>
    public delegate void DequipWeaponRequestHandler(ulong steamId, ref bool shouldAllow);

    /// <summary>
    /// Narrow, Unity-free abstraction over Unturned player equipment, inventory, life, and connection APIs.
    /// Allows 100% deterministic unit testing of <see cref="UnderbarrelLauncherCoordinator"/> without Harmony or reflection.
    /// </summary>
    public interface IPlayerWeaponInventoryAdapter
    {
        event Action<ulong> PlayerConnected;
        event Action<ulong> PlayerDisconnected;
        event Action<ulong> PlayerPreDeath;
        event Action<ulong> PlayerDied;
        event Action<ulong> UseableChanged;
        event Action<ulong> InventoryStateUpdated;
        event DequipWeaponRequestHandler DequipRequested;
        event DropWeaponRequestHandler DropItemRequested;
        event Action<ulong, byte, ushort, WeaponSlotLocation> InventoryItemRemoved;
        event Action<ulong, byte, ushort, WeaponSlotLocation> InventoryItemAdded;

        /// <summary>Subscribes to underlying Unturned game events.</summary>
        void StartListening();

        /// <summary>Unsubscribes from all underlying Unturned game events.</summary>
        void StopListening();

        /// <summary>Returns all currently connected real player SteamIDs.</summary>
        IReadOnlyList<ulong> GetConnectedPlayerIds();

        /// <summary>Gets a snapshot of the player's currently equipped weapon, or <c>null</c> if nothing is equipped.</summary>
        EquippedWeaponSnapshot GetEquippedWeapon(ulong steamId);

        /// <summary>Reads the exact item at a given inventory slot, or <c>null</c> if absent.</summary>
        InventoryItemSnapshot GetItemAtSlot(ulong steamId, WeaponSlotLocation slot);

        /// <summary>Finds all items matching <paramref name="itemId"/> across the player's inventory (and open storage if requested).</summary>
        IReadOnlyList<InventoryItemSnapshot> FindItemsById(ulong steamId, ushort itemId, bool includeOpenStorage = false);

        /// <summary>
        /// Replaces an item at <paramref name="slot"/> (verifying it currently holds <paramref name="expectedCurrentItemId"/>)
        /// with <paramref name="replacementItemId"/>, <paramref name="replacementQuality"/>, and <paramref name="replacementState"/>.
        /// Optionally re-equips the slot after replacement.
        /// </summary>
        bool TryReplaceItemAtSlot(
            ulong steamId,
            WeaponSlotLocation slot,
            ushort expectedCurrentItemId,
            ushort replacementItemId,
            byte replacementQuality,
            byte[] replacementState,
            bool dequipFirst,
            bool equipAfter,
            out WeaponSlotLocation actualSlot);

        /// <summary>
        /// Returns a 40mm grenade magazine item to the player's inventory, optionally dropping it at the player's feet if inventory is full.
        /// </summary>
        bool TryGiveOrDropGrenade(ulong steamId, GrenadeChamberState chamber, bool allowDropIfFull);

        /// <summary>
        /// Persists the player's current inventory to disk (<c>PlayerInventory.save()</c>) so disconnect/shutdown
        /// reverts and grenade refunds overwrite any earlier <c>SaveManager</c> snapshot before the recovery journal is cleared.
        /// </summary>
        bool TrySavePlayerInventory(ulong steamId);
    }
}
