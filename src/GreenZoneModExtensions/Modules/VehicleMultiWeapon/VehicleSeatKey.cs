using System;
using System.Globalization;

namespace GreenZone.ModExtensions.Modules.VehicleMultiWeapon
{
    /// <summary>
    /// Strongly typed identity of a specific turret seat inside a live vehicle instance.
    /// </summary>
    public readonly struct VehicleSeatKey : IEquatable<VehicleSeatKey>
    {
        /// <summary>Creates a new seat key.</summary>
        public VehicleSeatKey(uint vehicleInstanceId, byte seatIndex)
        {
            VehicleInstanceId = vehicleInstanceId;
            SeatIndex = seatIndex;
        }

        /// <summary>Unique runtime/persisted Unturned <c>InteractableVehicle.instanceID</c>.</summary>
        public uint VehicleInstanceId { get; }

        /// <summary>Zero-based passenger seat index inside the vehicle.</summary>
        public byte SeatIndex { get; }

        /// <inheritdoc />
        public bool Equals(VehicleSeatKey other) =>
            VehicleInstanceId == other.VehicleInstanceId && SeatIndex == other.SeatIndex;

        /// <inheritdoc />
        public override bool Equals(object obj) =>
            obj is VehicleSeatKey other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode()
        {
            unchecked
            {
                return ((int)VehicleInstanceId * 397) ^ SeatIndex;
            }
        }

        /// <inheritdoc />
        public override string ToString() =>
            string.Concat(
                VehicleInstanceId.ToString(CultureInfo.InvariantCulture),
                ":",
                SeatIndex.ToString(CultureInfo.InvariantCulture));

        public static bool operator ==(VehicleSeatKey left, VehicleSeatKey right) => left.Equals(right);

        public static bool operator !=(VehicleSeatKey left, VehicleSeatKey right) => !left.Equals(right);
    }
}
