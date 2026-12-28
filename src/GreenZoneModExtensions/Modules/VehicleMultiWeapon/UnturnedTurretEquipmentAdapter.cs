using System;
using System.Collections.Generic;
using System.Diagnostics;
using GreenZone.ModExtensions.Core;
using SDG.Unturned;
using Steamworks;

namespace GreenZone.ModExtensions.Modules.VehicleMultiWeapon
{
    /// <summary>
    /// Unturned runtime implementation of <see cref="ITurretEquipmentAdapter"/> using strictly public U3-SDK APIs
    /// (zero Harmony, zero reflection).
    /// </summary>
    internal sealed class UnturnedTurretEquipmentAdapter : ITurretEquipmentAdapter
    {
        private static readonly double TimestampToMilliseconds = 1000.0 / Stopwatch.Frequency;

        public long NowMilliseconds => (long)(Stopwatch.GetTimestamp() * TimestampToMilliseconds);

        public bool IsWorldLoaded => Provider.isServer && Level.isLoaded;

        public TurretEquipmentSnapshot GetEquipmentSnapshot(
            ulong playerId,
            uint expectedVehicleInstanceId,
            byte expectedSeatIndex)
        {
            if (!SyntheticPlayerGuard.TryFindRealPlayer(playerId, out var player) ||
                player.life == null || player.movement == null || player.equipment == null)
            {
                return TurretEquipmentSnapshot.Invalid;
            }

            var isAlive = !player.life.isDead;
            var movementVehicle = player.movement.getVehicle();
            var movementVehicleConflict =
                movementVehicle != null &&
                (movementVehicle.isExploded ||
                 movementVehicle.IsPendingDestroy ||
                 movementVehicle.instanceID != expectedVehicleInstanceId);

            // Authoritative seat lookup via VehicleManager.findVehicleByNetInstanceID:
            // InteractableVehicle.addPlayer / swapPlayer updates vehicle.passengers[seat].player
            // synchronously BEFORE firing OnPassengerAdded_Global / OnPassengerChangedSeats_Global,
            // whereas player.movement.getVehicle()/getSeat() lags until ApplyPendingVehicleChange().
            var vehicle = expectedVehicleInstanceId != 0
                ? VehicleManager.findVehicleByNetInstanceID(expectedVehicleInstanceId)
                : null;

            var passenger =
                vehicle != null &&
                !vehicle.isExploded &&
                !vehicle.IsPendingDestroy &&
                vehicle.passengers != null &&
                expectedSeatIndex < vehicle.passengers.Length
                    ? vehicle.passengers[expectedSeatIndex]
                    : null;

            var inSameVehicleAndSeat =
                !movementVehicleConflict &&
                passenger != null &&
                passenger.turret != null &&
                passenger.player != null &&
                ReferenceEquals(passenger.player.player, player);

            var passengerState = inSameVehicleAndSeat ? passenger.state : null;

            return new TurretEquipmentSnapshot(
                isValid: true,
                isAlive: isAlive,
                isInSameVehicleAndSeat: inSameVehicleAndSeat,
                isTurret: player.equipment.isTurret,
                isBusy: player.equipment.isBusy,
                equippedItemId: player.equipment.itemID,
                equipmentState: player.equipment.state,
                passengerState: passengerState);
        }

        public ushort ResolveWeaponItemId(WeaponSlotConfig slot)
        {
            var asset = ResolveItemAsset(slot);
            return asset != null ? asset.id : (ushort)0;
        }

        public byte[] CreateDefaultWeaponState(WeaponSlotConfig slot)
        {
            var asset = ResolveItemAsset(slot);
            if (asset == null)
            {
                return null;
            }

            var state = asset.getState();
            return state != null && state.Length >= VehicleMultiWeaponCoordinator.MinimumWeaponStateLength
                ? state
                : null;
        }

        public byte[] GetPassengerState(uint vehicleInstanceId, byte seatIndex)
        {
            var passenger = FindLivePassengerSeat(vehicleInstanceId, seatIndex);
            return passenger?.state;
        }

        public ushort GetStockTurretItemId(uint vehicleInstanceId, byte seatIndex)
        {
            var passenger = FindLivePassengerSeat(vehicleInstanceId, seatIndex);
            return passenger?.turret != null ? passenger.turret.itemID : (ushort)0;
        }

        public void SetPassengerState(uint vehicleInstanceId, byte seatIndex, byte[] state)
        {
            if (state == null || state.Length < VehicleMultiWeaponCoordinator.MinimumWeaponStateLength)
            {
                return;
            }

            var passenger = FindLivePassengerSeat(vehicleInstanceId, seatIndex);
            if (passenger == null)
            {
                return;
            }

            if (passenger.state != null && passenger.state.Length == state.Length)
            {
                if (!ReferenceEquals(passenger.state, state))
                {
                    Buffer.BlockCopy(state, 0, passenger.state, 0, state.Length);
                }

                return;
            }

            passenger.state = VehicleWeaponStateRepository.CloneBytes(state);
        }

        public bool EquipTurretWeapon(ulong playerId, ushort itemId, byte[] state)
        {
            if (itemId == 0 || state == null || state.Length < VehicleMultiWeaponCoordinator.MinimumWeaponStateLength)
            {
                return false;
            }

            if (!SyntheticPlayerGuard.TryFindRealPlayer(playerId, out var player) ||
                player.equipment == null || !player.equipment.isTurret ||
                player.life == null || player.life.isDead)
            {
                return false;
            }

            player.equipment.turretEquipServer(itemId, state);
            return true;
        }

        public void SendUpdateState(ulong playerId)
        {
            if (SyntheticPlayerGuard.TryFindRealPlayer(playerId, out var player) &&
                player.equipment != null && player.equipment.isTurret)
            {
                player.equipment.sendUpdateState();
            }
        }

        public IReadOnlyCollection<uint> GetActiveVehicleInstanceIds()
        {
            var vehicles = VehicleManager.vehicles;
            if (vehicles == null || vehicles.Count == 0)
            {
                return Array.Empty<uint>();
            }

            var activeIds = new HashSet<uint>();
            for (var i = 0; i < vehicles.Count; i++)
            {
                var vehicle = vehicles[i];
                if (vehicle != null && !vehicle.isExploded && !vehicle.IsPendingDestroy && vehicle.instanceID != 0)
                {
                    activeIds.Add(vehicle.instanceID);
                }
            }

            return activeIds;
        }

        public IReadOnlyList<SeatedPassengerInfo> GetCurrentlySeatedTurretPassengers()
        {
            var vehicles = VehicleManager.vehicles;
            if (vehicles == null || vehicles.Count == 0)
            {
                return Array.Empty<SeatedPassengerInfo>();
            }

            var seated = new List<SeatedPassengerInfo>();
            for (var i = 0; i < vehicles.Count; i++)
            {
                var vehicle = vehicles[i];
                if (vehicle == null || vehicle.isExploded || vehicle.IsPendingDestroy ||
                    vehicle.asset == null || vehicle.passengers == null || vehicle.instanceID == 0)
                {
                    continue;
                }

                for (byte seat = 0; seat < vehicle.passengers.Length; seat++)
                {
                    var passenger = vehicle.passengers[seat];
                    if (passenger == null || passenger.turret == null || passenger.player == null)
                    {
                        continue;
                    }

                    if (!SyntheticPlayerGuard.TryResolveRealPlayer(passenger.player, out var steamId, out var player) ||
                        player.life == null || player.life.isDead)
                    {
                        continue;
                    }

                    seated.Add(new SeatedPassengerInfo(
                        steamId,
                        vehicle.instanceID,
                        vehicle.asset.id,
                        vehicle.asset.GUID,
                        seat));
                }
            }

            return seated;
        }

        private static ItemAsset ResolveItemAsset(WeaponSlotConfig slot)
        {
            if (slot == null)
            {
                return null;
            }

            if (slot.ParsedItemGuid != Guid.Empty)
            {
                var byGuid = Assets.find(slot.ParsedItemGuid) as ItemAsset;
                if (byGuid != null)
                {
                    return byGuid;
                }
            }

            if (slot.ItemId != 0)
            {
                return Assets.find(EAssetType.ITEM, slot.ItemId) as ItemAsset;
            }

            return null;
        }

        private static Passenger FindLivePassengerSeat(uint vehicleInstanceId, byte seatIndex)
        {
            if (vehicleInstanceId == 0)
            {
                return null;
            }

            var vehicle = VehicleManager.findVehicleByNetInstanceID(vehicleInstanceId);
            if (vehicle == null || vehicle.isExploded || vehicle.IsPendingDestroy ||
                vehicle.passengers == null || seatIndex >= vehicle.passengers.Length)
            {
                return null;
            }

            return vehicle.passengers[seatIndex];
        }
    }
}
