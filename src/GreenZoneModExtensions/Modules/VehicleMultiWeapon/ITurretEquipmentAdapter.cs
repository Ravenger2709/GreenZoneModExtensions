using System;
using System.Collections.Generic;

namespace GreenZone.ModExtensions.Modules.VehicleMultiWeapon
{
    /// <summary>
    /// Snapshot of a tracked turret gunner's live Unturned equipment and vehicle seat state.
    /// </summary>
    public readonly struct TurretEquipmentSnapshot
    {
        /// <summary>Invalid snapshot returned when the player is offline or unavailable.</summary>
        public static readonly TurretEquipmentSnapshot Invalid = default;

        /// <summary>Creates a new equipment snapshot.</summary>
        public TurretEquipmentSnapshot(
            bool isValid,
            bool isAlive,
            bool isInSameVehicleAndSeat,
            bool isTurret,
            bool isBusy,
            ushort equippedItemId,
            byte[] equipmentState,
            byte[] passengerState)
        {
            IsValid = isValid;
            IsAlive = isAlive;
            IsInSameVehicleAndSeat = isInSameVehicleAndSeat;
            IsTurret = isTurret;
            IsBusy = isBusy;
            EquippedItemId = equippedItemId;
            EquipmentState = equipmentState;
            PassengerState = passengerState;
        }

        /// <summary>True when the player object was found and readable.</summary>
        public bool IsValid { get; }

        /// <summary>True when <c>!player.life.isDead</c>.</summary>
        public bool IsAlive { get; }

        /// <summary>True when the player is still seated in the expected live vehicle and seat index.</summary>
        public bool IsInSameVehicleAndSeat { get; }

        /// <summary>True when <c>player.equipment.isTurret</c> is set.</summary>
        public bool IsTurret { get; }

        /// <summary>True when <c>player.equipment.isBusy</c> is set.</summary>
        public bool IsBusy { get; }

        /// <summary>Currently equipped <c>player.equipment.itemID</c>.</summary>
        public ushort EquippedItemId { get; }

        /// <summary>Live <c>player.equipment.state</c> byte array.</summary>
        public byte[] EquipmentState { get; }

        /// <summary>Live vanilla <c>passenger.state</c> byte array (slot 0 backing store).</summary>
        public byte[] PassengerState { get; }
    }

    /// <summary>
    /// Metadata for a passenger currently seated in a vehicle turret seat (used on load/reload reconciliation).
    /// </summary>
    public readonly struct SeatedPassengerInfo
    {
        /// <summary>Creates a new seated passenger record.</summary>
        public SeatedPassengerInfo(
            ulong playerId,
            uint vehicleInstanceId,
            ushort vehicleId,
            Guid vehicleGuid,
            byte seatIndex)
        {
            PlayerId = playerId;
            VehicleInstanceId = vehicleInstanceId;
            VehicleId = vehicleId;
            VehicleGuid = vehicleGuid;
            SeatIndex = seatIndex;
        }

        /// <summary>Player's 64-bit SteamID.</summary>
        public ulong PlayerId { get; }

        /// <summary>Live vehicle's <c>instanceID</c>.</summary>
        public uint VehicleInstanceId { get; }

        /// <summary>Legacy <c>VehicleAsset.id</c>.</summary>
        public ushort VehicleId { get; }

        /// <summary>Canonical <c>VehicleAsset.GUID</c>.</summary>
        public Guid VehicleGuid { get; }

        /// <summary>Zero-based seat index.</summary>
        public byte SeatIndex { get; }
    }

    /// <summary>
    /// Platform abstraction between <see cref="VehicleMultiWeaponCoordinator"/> and Unturned's public APIs.
    /// Allows 100% deterministic unit testing without launching an Unturned server.
    /// </summary>
    public interface ITurretEquipmentAdapter
    {
        /// <summary>Current monotonic clock value in milliseconds.</summary>
        long NowMilliseconds { get; }

        /// <summary>True once the server world and saved vehicles have finished loading.</summary>
        bool IsWorldLoaded { get; }

        /// <summary>Reads the current equipment and seat snapshot for a player.</summary>
        TurretEquipmentSnapshot GetEquipmentSnapshot(
            ulong playerId,
            uint expectedVehicleInstanceId,
            byte expectedSeatIndex);

        /// <summary>
        /// Resolves a configured weapon slot to a loaded Unturned legacy <c>ItemAsset.id</c>
        /// (preferring <c>itemGuid</c>, falling back to <c>itemId</c>). Returns <c>0</c> if unavailable.
        /// </summary>
        ushort ResolveWeaponItemId(WeaponSlotConfig slot);

        /// <summary>
        /// Creates a fresh default weapon state (<c>ItemAsset.getState()</c>) for <paramref name="slot"/>.
        /// Returns <c>null</c> if the asset is unavailable or returns fewer than 18 bytes.
        /// </summary>
        byte[] CreateDefaultWeaponState(WeaponSlotConfig slot);

        /// <summary>Reads vanilla <c>Passenger.state</c> (slot 0 backing store) for the specified vehicle seat.</summary>
        byte[] GetPassengerState(uint vehicleInstanceId, byte seatIndex);

        /// <summary>
        /// Returns the vehicle asset's stock turret <c>ItemAsset.id</c> for <paramref name="seatIndex"/>
        /// (<c>passenger.turret.itemID</c>), or <c>0</c> if the seat has no turret or cannot be read.
        /// </summary>
        ushort GetStockTurretItemId(uint vehicleInstanceId, byte seatIndex);

        /// <summary>
        /// Synchronizes slot 0 state back into vanilla <c>Passenger.state</c>.
        /// Must never be invoked with secondary slot (<c>1..N</c>) state.
        /// </summary>
        void SetPassengerState(uint vehicleInstanceId, byte seatIndex, byte[] state);

        /// <summary>Equips a turret weapon on the player via <c>PlayerEquipment.turretEquipServer</c>.</summary>
        bool EquipTurretWeapon(ulong playerId, ushort itemId, byte[] state);

        /// <summary>Synchronizes in-place turret state mutations via <c>PlayerEquipment.sendUpdateState</c>.</summary>
        void SendUpdateState(ulong playerId);

        /// <summary>Returns all currently active, non-exploded vehicle instance IDs for orphan state cleanup.</summary>
        IReadOnlyCollection<uint> GetActiveVehicleInstanceIds();

        /// <summary>Enumerates all currently seated live turret passengers for load/reload reconciliation.</summary>
        IReadOnlyList<SeatedPassengerInfo> GetCurrentlySeatedTurretPassengers();
    }
}
