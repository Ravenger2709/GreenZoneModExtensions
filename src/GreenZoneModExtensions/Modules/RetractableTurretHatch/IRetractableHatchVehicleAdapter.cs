using System;
using System.Collections.Generic;

namespace GreenZone.ModExtensions.Modules.RetractableTurretHatch
{
    /// <summary>
    /// Immutable, runtime-independent snapshot of a live vehicle's hatch (siren) state and seat occupancy.
    /// </summary>
    public sealed class VehicleHatchSnapshot
    {
        /// <summary>Creates a new <see cref="VehicleHatchSnapshot"/>.</summary>
        public VehicleHatchSnapshot(
            uint vehicleInstanceId,
            ushort vehicleId,
            Guid vehicleGuid,
            bool isRoofOpen,
            bool canReopenHatch,
            IReadOnlyList<ulong> seatOccupants)
        {
            VehicleInstanceId = vehicleInstanceId;
            VehicleId = vehicleId;
            VehicleGuid = vehicleGuid;
            IsRoofOpen = isRoofOpen;
            CanReopenHatch = canReopenHatch;
            SeatOccupants = seatOccupants ?? Array.Empty<ulong>();
        }

        /// <summary>Unique replicated Unturned <c>InteractableVehicle.instanceID</c>.</summary>
        public uint VehicleInstanceId { get; }

        /// <summary>Legacy Unturned <c>VehicleAsset.id</c>.</summary>
        public ushort VehicleId { get; }

        /// <summary>Unturned <c>VehicleAsset.GUID</c>.</summary>
        public Guid VehicleGuid { get; }

        /// <summary>Current roof hatch state (<c>InteractableVehicle.sirensOn</c>).</summary>
        public bool IsRoofOpen { get; }

        /// <summary>
        /// <c>true</c> when Unturned permits re-opening sirens/hatch on this vehicle
        /// (<c>canTurnOnLights &amp;&amp; !isDead &amp;&amp; !isExploded &amp;&amp; !IsPendingDestroy</c>).
        /// Prevents infinite siren reopen loops when battery is depleted or vehicle is underwater.
        /// </summary>
        public bool CanReopenHatch { get; }

        /// <summary>
        /// Ordered seat occupancy array indexed by zero-based seat index.
        /// A value of <c>0UL</c> indicates an unoccupied seat; non-zero is the seated player's Steam64 ID.
        /// </summary>
        public IReadOnlyList<ulong> SeatOccupants { get; }

        /// <summary>Returns <c>true</c> if at least one seat is occupied.</summary>
        public bool HasAnyOccupant
        {
            get
            {
                for (var i = 0; i < SeatOccupants.Count; i++)
                {
                    if (SeatOccupants[i] != 0UL)
                    {
                        return true;
                    }
                }

                return false;
            }
        }
    }

    /// <summary>
    /// Narrow runtime adapter isolating <see cref="RetractableTurretHatchCoordinator"/> from Unity/Unturned types
    /// so all hatch logic is unit-testable on portable <c>net8.0</c>.
    /// </summary>
    public interface IRetractableHatchVehicleAdapter
    {
        /// <summary><c>true</c> once the server world is loaded and live vehicle enumeration is authoritative.</summary>
        bool IsWorldLoaded { get; }

        /// <summary>Gets a live snapshot for <paramref name="vehicleInstanceId"/>, or <c>null</c> if unavailable.</summary>
        VehicleHatchSnapshot GetVehicleSnapshot(uint vehicleInstanceId);

        /// <summary>Enumerates snapshots for all currently live, non-exploded vehicles.</summary>
        IReadOnlyList<VehicleHatchSnapshot> GetLiveVehicles();

        /// <summary>
        /// Authoritatively moves a seated player from <paramref name="fromSeatIndex"/> to <paramref name="toSeatIndex"/>
        /// across server and clients.
        /// </summary>
        bool TrySwapPlayerSeat(uint vehicleInstanceId, byte fromSeatIndex, byte toSeatIndex);

        /// <summary>
        /// Authoritatively updates the vehicle's siren/hatch state across server and clients.
        /// </summary>
        bool TrySetVehicleSirens(uint vehicleInstanceId, bool sirensOn);

        /// <summary>
        /// Authoritatively ejects <paramref name="playerId"/> from <paramref name="vehicleInstanceId"/>.
        /// </summary>
        bool TryForceRemovePlayer(uint vehicleInstanceId, ulong playerId);

        /// <summary>Sends a private chat message strictly to <paramref name="playerId"/>.</summary>
        void NotifyPlayer(ulong playerId, string message);
    }
}
