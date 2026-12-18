using System;
using System.Collections.Generic;
using GreenZone.ModExtensions.Core;
using SDG.NetTransport;
using SDG.Unturned;
using Steamworks;
using UnityEngine;

namespace GreenZone.ModExtensions.Modules.RetractableTurretHatch
{
    /// <summary>
    /// Unturned server runtime implementation of <see cref="IRetractableHatchVehicleAdapter"/>
    /// built strictly on public U3-SDK APIs (zero Harmony, zero reflection).
    /// </summary>
    internal sealed class UnturnedRetractableHatchVehicleAdapter : IRetractableHatchVehicleAdapter
    {
        private static readonly Color NotificationColor = new Color(1.0f, 0.78f, 0.28f);

        private static readonly ClientStaticMethod<uint, byte, byte> SendSwapVehicleSeats =
            ClientStaticMethod<uint, byte, byte>.Get(VehicleManager.ReceiveSwapVehicleSeats);

        private static readonly ClientStaticMethod<uint, bool> SendVehicleSirens =
            ClientStaticMethod<uint, bool>.Get(VehicleManager.ReceiveVehicleSirens);

        /// <inheritdoc />
        public bool IsWorldLoaded => Provider.isServer && Level.isLoaded;

        /// <inheritdoc />
        public VehicleHatchSnapshot GetVehicleSnapshot(uint vehicleInstanceId)
        {
            if (vehicleInstanceId == 0)
            {
                return null;
            }

            var vehicle = VehicleManager.findVehicleByNetInstanceID(vehicleInstanceId);
            return CreateSnapshot(vehicle);
        }

        /// <inheritdoc />
        public IReadOnlyList<VehicleHatchSnapshot> GetLiveVehicles()
        {
            var vehicles = VehicleManager.vehicles;
            if (vehicles == null || vehicles.Count == 0)
            {
                return Array.Empty<VehicleHatchSnapshot>();
            }

            var result = new List<VehicleHatchSnapshot>();
            for (var i = 0; i < vehicles.Count; i++)
            {
                var snapshot = CreateSnapshot(vehicles[i]);
                if (snapshot != null)
                {
                    result.Add(snapshot);
                }
            }

            return result;
        }

        /// <inheritdoc />
        public bool TrySwapPlayerSeat(uint vehicleInstanceId, byte fromSeatIndex, byte toSeatIndex)
        {
            if (vehicleInstanceId == 0 || fromSeatIndex == toSeatIndex || SendSwapVehicleSeats == null)
            {
                return false;
            }

            var vehicle = VehicleManager.findVehicleByNetInstanceID(vehicleInstanceId);
            if (vehicle == null || vehicle.isExploded || vehicle.IsPendingDestroy || vehicle.passengers == null)
            {
                return false;
            }

            if (fromSeatIndex >= vehicle.passengers.Length || toSeatIndex >= vehicle.passengers.Length)
            {
                return false;
            }

            var sourcePassenger = vehicle.passengers[fromSeatIndex];
            var targetPassenger = vehicle.passengers[toSeatIndex];
            if (sourcePassenger?.player == null ||
                !SyntheticPlayerGuard.TryResolveRealPlayer(sourcePassenger.player, out _, out var player) ||
                targetPassenger == null ||
                targetPassenger.player != null)
            {
                return false;
            }

            if (!vehicle.trySwapPlayer(player, toSeatIndex, out var verifiedFromSeat) ||
                verifiedFromSeat != fromSeatIndex)
            {
                return false;
            }

            SendSwapVehicleSeats.InvokeAndLoopback(
                ENetReliability.Reliable,
                Provider.GatherRemoteClientConnections(),
                vehicle.instanceID,
                fromSeatIndex,
                toSeatIndex);

            return true;
        }

        /// <inheritdoc />
        public bool TrySetVehicleSirens(uint vehicleInstanceId, bool sirensOn)
        {
            if (vehicleInstanceId == 0 || SendVehicleSirens == null)
            {
                return false;
            }

            var vehicle = VehicleManager.findVehicleByNetInstanceID(vehicleInstanceId);
            if (vehicle == null || vehicle.isDead || vehicle.isExploded || vehicle.IsPendingDestroy)
            {
                return false;
            }

            if (sirensOn && !vehicle.canTurnOnLights)
            {
                return false;
            }

            if (vehicle.sirensOn == sirensOn)
            {
                return true;
            }

            SendVehicleSirens.InvokeAndLoopback(
                ENetReliability.Reliable,
                Provider.GatherRemoteClientConnections(),
                vehicle.instanceID,
                sirensOn);

            return true;
        }

        /// <inheritdoc />
        public bool TryForceRemovePlayer(uint vehicleInstanceId, ulong playerId)
        {
            if (vehicleInstanceId == 0 || SyntheticPlayerGuard.ShouldExclude(playerId))
            {
                return false;
            }

            var vehicle = VehicleManager.findVehicleByNetInstanceID(vehicleInstanceId);
            if (vehicle == null || vehicle.IsPendingDestroy)
            {
                return false;
            }

            var steamId = new CSteamID(playerId);
            if (!vehicle.findPlayerSeat(steamId, out _))
            {
                return false;
            }

            VehicleManager.forceRemovePlayer(vehicle, steamId);
            return true;
        }

        /// <inheritdoc />
        public void NotifyPlayer(ulong playerId, string message)
        {
            if (playerId == 0UL || string.IsNullOrWhiteSpace(message) || !Provider.isServer)
            {
                return;
            }

            if (!SyntheticPlayerGuard.TryFindRealSteamPlayer(playerId, out var steamPlayer))
            {
                return;
            }

            ChatManager.serverSendMessage(
                message,
                NotificationColor,
                fromPlayer: null,
                toPlayer: steamPlayer,
                mode: EChatMode.SAY,
                iconURL: null,
                useRichTextFormatting: false);
        }

        internal static VehicleHatchSnapshot CreateSnapshot(InteractableVehicle vehicle)
        {
            if (vehicle == null || vehicle.asset == null || vehicle.passengers == null ||
                vehicle.isExploded || vehicle.IsPendingDestroy || vehicle.instanceID == 0)
            {
                return null;
            }

            var occupants = new ulong[vehicle.passengers.Length];
            for (var i = 0; i < vehicle.passengers.Length; i++)
            {
                var passenger = vehicle.passengers[i];
                if (passenger?.player != null &&
                    SyntheticPlayerGuard.TryResolveRealPlayer(passenger.player, out var realSteamId, out _))
                {
                    occupants[i] = realSteamId;
                }
            }

            var canReopen = vehicle.canTurnOnLights &&
                            !vehicle.isDead &&
                            !vehicle.isExploded &&
                            !vehicle.IsPendingDestroy;

            return new VehicleHatchSnapshot(
                vehicle.instanceID,
                vehicle.asset.id,
                vehicle.asset.GUID,
                vehicle.sirensOn,
                canReopen,
                occupants);
        }
    }
}
