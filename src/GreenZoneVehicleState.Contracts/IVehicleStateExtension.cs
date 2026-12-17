using System;

namespace GreenZone.VehicleState.Contracts
{
    /// <summary>
    /// Neutral contract allowing plugin extensions to capture and restore vehicle-scoped custom state
    /// across storage and respawn lifecycles without direct plugin-to-plugin references.
    /// </summary>
    public interface IVehicleStateExtension
    {
        /// <summary>
        /// Stable, case-insensitive unique identifier for this vehicle state extension
        /// (for example <c>gzme.vehicle-multi-weapon</c>).
        /// </summary>
        string ExtensionId { get; }

        /// <summary>
        /// Captures an immutable serialized state payload for the live vehicle identified by <paramref name="vehicleInstanceId"/>.
        /// Implementations must be strictly read-only with respect to stored vehicle state so aborted parking
        /// or database rollbacks never erase state from a living vehicle.
        /// </summary>
        /// <param name="vehicleInstanceId">Live Unturned vehicle network instance ID.</param>
        /// <param name="vehicleId">Legacy Unturned vehicle asset ID.</param>
        /// <param name="vehicleGuid">Unturned vehicle asset GUID, or <see cref="Guid.Empty"/> if unavailable.</param>
        /// <returns>Opaque payload bytes, or <c>null</c> when this extension has no state to save for the vehicle.</returns>
        byte[]? CaptureVehicleState(uint vehicleInstanceId, ushort vehicleId, Guid vehicleGuid);

        /// <summary>
        /// Restores previously captured state onto a newly spawned vehicle instance identified by <paramref name="newVehicleInstanceId"/>.
        /// Implementations must validate the payload defensively and ignore malformed or incompatible data without throwing.
        /// </summary>
        /// <param name="newVehicleInstanceId">Newly spawned vehicle network instance ID.</param>
        /// <param name="vehicleId">Legacy vehicle asset ID of the spawned vehicle.</param>
        /// <param name="vehicleGuid">Vehicle asset GUID of the spawned vehicle.</param>
        /// <param name="payload">Opaque payload bytes previously returned by <see cref="CaptureVehicleState"/>.</param>
        void RestoreVehicleState(uint newVehicleInstanceId, ushort vehicleId, Guid vehicleGuid, byte[] payload);
    }
}
