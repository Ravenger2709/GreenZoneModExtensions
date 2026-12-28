using System;
using System.Collections.Generic;
using GreenZone.ModExtensions.Modules.VehicleMultiWeapon;

namespace GreenZone.ModExtensions.Tests
{
    internal sealed class FakeVehicleSeat
    {
        public FakeVehicleSeat(byte seatIndex, ushort stockTurretItemId, byte[] passengerState)
        {
            SeatIndex = seatIndex;
            StockTurretItemId = stockTurretItemId;
            PassengerState = passengerState;
        }

        public byte SeatIndex { get; }

        public ushort StockTurretItemId { get; }

        public byte[] PassengerState { get; set; }

        public ulong OccupantPlayerId { get; set; }
    }

    internal sealed class FakeVehicle
    {
        public FakeVehicle(uint instanceId, ushort vehicleId, Guid vehicleGuid)
        {
            InstanceId = instanceId;
            VehicleId = vehicleId;
            VehicleGuid = vehicleGuid;
        }

        public uint InstanceId { get; }

        public ushort VehicleId { get; }

        public Guid VehicleGuid { get; }

        public bool IsExploded { get; set; }

        public Dictionary<byte, FakeVehicleSeat> Seats { get; } = new();
    }

    internal sealed class FakePlayerState
    {
        public FakePlayerState(ulong playerId)
        {
            PlayerId = playerId;
        }

        public ulong PlayerId { get; }

        public bool IsAlive { get; set; } = true;

        public uint VehicleInstanceId { get; set; }

        public byte SeatIndex { get; set; }

        public bool IsInVehicle { get; set; }

        public bool IsTurret { get; set; }

        public bool IsBusy { get; set; }

        public ushort EquippedItemId { get; set; }

        public byte[] EquipmentState { get; set; }
    }

    internal sealed class FakeWeaponAsset
    {
        public FakeWeaponAsset(ushort itemId, Guid itemGuid, ushort defaultMagazineId, byte defaultAmmo, byte defaultFiremode = 2)
        {
            ItemId = itemId;
            ItemGuid = itemGuid;
            DefaultMagazineId = defaultMagazineId;
            DefaultAmmo = defaultAmmo;
            DefaultFiremode = defaultFiremode;
        }

        public ushort ItemId { get; }

        public Guid ItemGuid { get; }

        public ushort DefaultMagazineId { get; }

        public byte DefaultAmmo { get; }

        public byte DefaultFiremode { get; }

        public byte[] CreateState() => CreateWeaponState(DefaultMagazineId, DefaultAmmo, DefaultFiremode);

        public static byte[] CreateWeaponState(ushort magazineId, byte ammo, byte firemode = 2, byte magQuality = 100)
        {
            var state = new byte[18];
            var magBytes = BitConverter.GetBytes(magazineId);
            state[8] = magBytes[0];
            state[9] = magBytes[1];
            state[10] = ammo;
            state[11] = firemode;
            state[12] = 1; // tactical
            state[13] = 100;
            state[14] = 100;
            state[15] = 100;
            state[16] = 100;
            state[17] = magQuality;
            return state;
        }
    }

    internal sealed class FakeTurretEquipmentAdapter : ITurretEquipmentAdapter
    {
        private readonly Dictionary<uint, FakeVehicle> vehicles = new();
        private readonly Dictionary<ulong, FakePlayerState> players = new();
        private readonly Dictionary<ushort, FakeWeaponAsset> assetsById = new();
        private readonly Dictionary<Guid, FakeWeaponAsset> assetsByGuid = new();

        public long NowMilliseconds { get; set; } = 10_000;

        public bool IsWorldLoaded { get; set; } = true;

        /// <summary>
        /// When true, <see cref="GetEquipmentSnapshot"/> simulates Unturned's deferred <c>pendingVehicle</c>
        /// state where <c>IsInSameVehicleAndSeat</c> temporarily reports <c>false</c> until cleared.
        /// </summary>
        public bool SimulatePendingVehicleMismatch { get; set; }

        public List<(ulong PlayerId, ushort ItemId, byte[] StateSnapshot)> EquipCalls { get; } = new();

        public List<ulong> SendUpdateStateCalls { get; } = new();

        public List<(uint VehicleInstanceId, byte SeatIndex, byte[] StateSnapshot)> SetPassengerStateCalls { get; } = new();

        public void RegisterAsset(FakeWeaponAsset asset)
        {
            assetsById[asset.ItemId] = asset;
            if (asset.ItemGuid != Guid.Empty)
            {
                assetsByGuid[asset.ItemGuid] = asset;
            }
        }

        public void UnregisterAsset(ushort itemId)
        {
            if (assetsById.TryGetValue(itemId, out var asset))
            {
                assetsById.Remove(itemId);
                if (asset.ItemGuid != Guid.Empty)
                {
                    assetsByGuid.Remove(asset.ItemGuid);
                }
            }
        }

        public FakeVehicle AddVehicle(FakeVehicle vehicle)
        {
            vehicles[vehicle.InstanceId] = vehicle;
            return vehicle;
        }

        public void RemoveVehicle(uint instanceId)
        {
            vehicles.Remove(instanceId);
        }

        public FakePlayerState AddPlayer(ulong playerId)
        {
            var p = new FakePlayerState(playerId);
            players[playerId] = p;
            return p;
        }

        public void RemovePlayer(ulong playerId)
        {
            players.Remove(playerId);
        }

        /// <summary>
        /// Simulates vanilla Unturned InteractableVehicle.addPlayer (equips stock turret with passenger.state reference).
        /// </summary>
        public void SimulateVanillaEnterSeat(ulong playerId, uint vehicleInstanceId, byte seatIndex)
        {
            var player = players[playerId];
            var vehicle = vehicles[vehicleInstanceId];
            var seat = vehicle.Seats[seatIndex];
            seat.OccupantPlayerId = playerId;

            player.IsInVehicle = true;
            player.VehicleInstanceId = vehicleInstanceId;
            player.SeatIndex = seatIndex;

            if (seat.StockTurretItemId != 0)
            {
                player.IsTurret = true;
                player.EquippedItemId = seat.StockTurretItemId;
                // Vanilla Unturned aliases equipment.state directly to passenger.state!
                player.EquipmentState = seat.PassengerState;
            }
            else
            {
                player.IsTurret = false;
                player.EquippedItemId = 0;
                player.EquipmentState = null;
            }
        }

        /// <summary>
        /// Simulates vanilla InteractableVehicle.removePlayer (dequips turret BEFORE OnPassengerRemoved_Global fires).
        /// </summary>
        public void SimulateVanillaExitSeat(ulong playerId, uint vehicleInstanceId, byte seatIndex)
        {
            if (vehicles.TryGetValue(vehicleInstanceId, out var vehicle) &&
                vehicle.Seats.TryGetValue(seatIndex, out var seat) &&
                seat.OccupantPlayerId == playerId)
            {
                seat.OccupantPlayerId = 0;
            }

            if (players.TryGetValue(playerId, out var player))
            {
                player.IsTurret = false;
                player.EquippedItemId = 0;
                player.IsInVehicle = false;
                player.VehicleInstanceId = 0;
                player.SeatIndex = 0;
            }
        }

        /// <summary>
        /// Simulates vanilla InteractableVehicle.swapPlayer (dequips old turret AND equips new turret BEFORE OnPassengerChangedSeats_Global fires).
        /// </summary>
        public void SimulateVanillaSwapSeat(ulong playerId, uint vehicleInstanceId, byte fromSeatIndex, byte toSeatIndex)
        {
            var vehicle = vehicles[vehicleInstanceId];
            var player = players[playerId];

            if (vehicle.Seats.TryGetValue(fromSeatIndex, out var fromSeat) && fromSeat.OccupantPlayerId == playerId)
            {
                fromSeat.OccupantPlayerId = 0;
            }

            player.IsTurret = false;
            player.EquippedItemId = 0;

            player.IsInVehicle = true;
            player.VehicleInstanceId = vehicleInstanceId;
            player.SeatIndex = toSeatIndex;

            if (vehicle.Seats.TryGetValue(toSeatIndex, out var toSeat))
            {
                toSeat.OccupantPlayerId = playerId;
                if (toSeat.StockTurretItemId != 0)
                {
                    player.IsTurret = true;
                    player.EquippedItemId = toSeat.StockTurretItemId;
                    player.EquipmentState = toSeat.PassengerState;
                }
                else
                {
                    player.EquipmentState = null;
                }
            }
            else
            {
                player.EquipmentState = null;
            }
        }

        /// <summary>Simulates the player pressing V (client sends SendChangeFiremode -> server updates state[11]).</summary>
        public void SimulatePressV(ulong playerId, byte newFiremode = 1)
        {
            var player = players[playerId];
            player.EquipmentState[VehicleMultiWeaponCoordinator.FiremodeStateIndex] = newFiremode;
        }

        public TurretEquipmentSnapshot GetEquipmentSnapshot(
            ulong playerId,
            uint expectedVehicleInstanceId,
            byte expectedSeatIndex)
        {
            if (!players.TryGetValue(playerId, out var player))
            {
                return TurretEquipmentSnapshot.Invalid;
            }

            FakeVehicleSeat seat = null;
            var inSame = !SimulatePendingVehicleMismatch &&
                player.IsInVehicle &&
                player.VehicleInstanceId == expectedVehicleInstanceId &&
                player.SeatIndex == expectedSeatIndex &&
                vehicles.TryGetValue(expectedVehicleInstanceId, out var vehicle) &&
                !vehicle.IsExploded &&
                vehicle.Seats.TryGetValue(expectedSeatIndex, out seat) &&
                seat.StockTurretItemId != 0;

            return new TurretEquipmentSnapshot(
                isValid: true,
                isAlive: player.IsAlive,
                isInSameVehicleAndSeat: inSame,
                isTurret: player.IsTurret,
                isBusy: player.IsBusy,
                equippedItemId: player.EquippedItemId,
                equipmentState: player.EquipmentState,
                passengerState: inSame ? seat.PassengerState : null);
        }

        public ushort ResolveWeaponItemId(WeaponSlotConfig slot)
        {
            var asset = ResolveAsset(slot);
            return asset != null ? asset.ItemId : (ushort)0;
        }

        public byte[] CreateDefaultWeaponState(WeaponSlotConfig slot)
        {
            var asset = ResolveAsset(slot);
            return asset?.CreateState();
        }

        public byte[] GetPassengerState(uint vehicleInstanceId, byte seatIndex)
        {
            if (vehicles.TryGetValue(vehicleInstanceId, out var vehicle) &&
                !vehicle.IsExploded &&
                vehicle.Seats.TryGetValue(seatIndex, out var seat))
            {
                return seat.PassengerState;
            }

            return null;
        }

        public ushort GetStockTurretItemId(uint vehicleInstanceId, byte seatIndex)
        {
            if (vehicles.TryGetValue(vehicleInstanceId, out var vehicle) &&
                !vehicle.IsExploded &&
                vehicle.Seats.TryGetValue(seatIndex, out var seat))
            {
                return seat.StockTurretItemId;
            }

            return 0;
        }

        public void SetPassengerState(uint vehicleInstanceId, byte seatIndex, byte[] state)
        {
            if (state == null || state.Length < 18)
            {
                return;
            }

            if (vehicles.TryGetValue(vehicleInstanceId, out var vehicle) &&
                !vehicle.IsExploded &&
                vehicle.Seats.TryGetValue(seatIndex, out var seat))
            {
                if (seat.PassengerState != null && seat.PassengerState.Length == state.Length)
                {
                    if (!ReferenceEquals(seat.PassengerState, state))
                    {
                        Buffer.BlockCopy(state, 0, seat.PassengerState, 0, state.Length);
                    }
                }
                else
                {
                    seat.PassengerState = VehicleWeaponStateRepository.CloneBytes(state);
                }

                SetPassengerStateCalls.Add((vehicleInstanceId, seatIndex, VehicleWeaponStateRepository.CloneBytes(state)));
            }
        }

        public bool EquipTurretWeapon(ulong playerId, ushort itemId, byte[] state)
        {
            if (itemId == 0 || state == null || state.Length < 18)
            {
                return false;
            }

            if (!players.TryGetValue(playerId, out var player) || !player.IsTurret || !player.IsAlive)
            {
                return false;
            }

            player.EquippedItemId = itemId;
            player.EquipmentState = state; // Matches PlayerEquipment.ReceiveEquip (_state = newState).
            EquipCalls.Add((playerId, itemId, VehicleWeaponStateRepository.CloneBytes(state)));
            return true;
        }

        public void SendUpdateState(ulong playerId)
        {
            SendUpdateStateCalls.Add(playerId);
        }

        public IReadOnlyCollection<uint> GetActiveVehicleInstanceIds()
        {
            var result = new HashSet<uint>();
            foreach (var pair in vehicles)
            {
                if (!pair.Value.IsExploded)
                {
                    result.Add(pair.Key);
                }
            }

            return result;
        }

        public IReadOnlyList<SeatedPassengerInfo> GetCurrentlySeatedTurretPassengers()
        {
            var result = new List<SeatedPassengerInfo>();
            foreach (var vehicle in vehicles.Values)
            {
                if (vehicle.IsExploded)
                {
                    continue;
                }

                foreach (var seat in vehicle.Seats.Values)
                {
                    if (seat.StockTurretItemId == 0 || seat.OccupantPlayerId == 0)
                    {
                        continue;
                    }

                    if (players.TryGetValue(seat.OccupantPlayerId, out var player) && player.IsAlive)
                    {
                        result.Add(new SeatedPassengerInfo(
                            player.PlayerId,
                            vehicle.InstanceId,
                            vehicle.VehicleId,
                            vehicle.VehicleGuid,
                            seat.SeatIndex));
                    }
                }
            }

            return result;
        }

        private FakeWeaponAsset ResolveAsset(WeaponSlotConfig slot)
        {
            if (slot == null)
            {
                return null;
            }

            if (slot.ParsedItemGuid != Guid.Empty && assetsByGuid.TryGetValue(slot.ParsedItemGuid, out var byGuid))
            {
                return byGuid;
            }

            if (slot.ItemId != 0 && assetsById.TryGetValue(slot.ItemId, out var byId))
            {
                return byId;
            }

            return null;
        }
    }
}
