using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using GreenZone.ModExtensions.Modules.VehicleMultiWeapon;
using GreenZone.VehicleState.Contracts;

namespace GreenZone.ModExtensions.Tests
{
    internal static class VehicleStateExtensionTests
    {
        private const ulong PlayerA = 76561198000000201UL;
        private const ulong PlayerB = 76561198000000202UL;

        private static readonly Guid BrdmGuid = Guid.Parse("78eff58bc0de4a43b80a5d974c8f74dc");
        private static readonly Guid Mi24PGuid = Guid.Parse("d53eb8fc18b74281a8eb53bb60c990a1");

        public static void RunAll()
        {
            TestFullParkDestroyRespawnCyclePreservesActiveSlotAndAmmo();
            TestMultiSeatVehicleExportsAndImportsByExactSeatIndex();
            TestAntiDupeEmptySecondaryAmmoWithActiveSlotZeroPreservedAcrossGarage();
            TestSeatedGunnerFlushedOnExportWithoutIntermediateFixedTick();
            TestReadOnlyExportDoesNotEraseLivingVehicleStateOnAbortedPark();
            TestCorruptJsonMismatchedProfileAndInvalidSlotsIgnoredSafely();
            TestVehicleStateExtensionRegistryRegisterUnregisterAndSnapshotIsolation();
            TestAstraA6AndA7_LegacyV1VirtualGarageBradleyLinebackerRemapAndImmediateFlush();
        }

        private static (FakeTurretEquipmentAdapter Adapter, VehicleWeaponStateRepository Repo, VehicleMultiWeaponCoordinator Coordinator, RecordingHost Host)
            CreateHarness(string pluginDir, VehicleMultiWeaponConfig customConfig = null)
        {
            var host = new RecordingHost(pluginDir);
            var config = customConfig ?? VehicleMultiWeaponConfig.CreateDefault();
            var repo = new VehicleWeaponStateRepository(pluginDir);
            repo.Load(host);

            var adapter = new FakeTurretEquipmentAdapter();
            adapter.RegisterAsset(new FakeWeaponAsset(12345, Guid.Empty, defaultMagazineId: 12346, defaultAmmo: 50, defaultFiremode: 2));  // BRDM KPVT
            adapter.RegisterAsset(new FakeWeaponAsset(49410, Guid.Empty, defaultMagazineId: 49420, defaultAmmo: 250, defaultFiremode: 2)); // BRDM PKT
            adapter.RegisterAsset(new FakeWeaponAsset(15455, Guid.Empty, defaultMagazineId: 15456, defaultAmmo: 100, defaultFiremode: 2)); // Vodnik 2A42
            adapter.RegisterAsset(new FakeWeaponAsset(49411, Guid.Empty, defaultMagazineId: 49420, defaultAmmo: 250, defaultFiremode: 2)); // Vodnik PKT
            adapter.RegisterAsset(new FakeWeaponAsset(55830, Guid.Empty, defaultMagazineId: 55831, defaultAmmo: 150, defaultFiremode: 2)); // Mi-24P GSh-30-2K
            adapter.RegisterAsset(new FakeWeaponAsset(55832, Guid.Empty, defaultMagazineId: 55833, defaultAmmo: 64, defaultFiremode: 2));  // Mi-24P S-5 NAR

            var coordinator = new VehicleMultiWeaponCoordinator(config, repo, adapter, host);
            return (adapter, repo, coordinator, host);
        }

        private static FakeVehicle CreateBrdm2(FakeTurretEquipmentAdapter adapter, uint instanceId, byte kpvtAmmo = 50)
        {
            var vehicle = new FakeVehicle(instanceId, 4401, BrdmGuid);
            vehicle.Seats[0] = new FakeVehicleSeat(0, stockTurretItemId: 0, passengerState: null);
            vehicle.Seats[1] = new FakeVehicleSeat(1, stockTurretItemId: 12345, FakeWeaponAsset.CreateWeaponState(12346, kpvtAmmo, firemode: 2));
            return adapter.AddVehicle(vehicle);
        }

        private static FakeVehicle CreateMi24P(FakeTurretEquipmentAdapter adapter, uint instanceId, byte cannonAmmo = 150)
        {
            var vehicle = new FakeVehicle(instanceId, 12003, Mi24PGuid);
            vehicle.Seats[0] = new FakeVehicleSeat(0, stockTurretItemId: 55830, FakeWeaponAsset.CreateWeaponState(55831, cannonAmmo, firemode: 2));
            return adapter.AddVehicle(vehicle);
        }

        private static void TestFullParkDestroyRespawnCyclePreservesActiveSlotAndAmmo()
        {
            using var temp = new TempDirectoryScope("ext-full-cycle");
            var (adapter, repo, coordinator, _) = CreateHarness(temp.DirectoryPath);

            var oldBrdm = CreateBrdm2(adapter, instanceId: 1001, kpvtAmmo: 50);
            var player = adapter.AddPlayer(PlayerA);

            // Untouched vehicle has no secondary state -> Export must return null.
            AssertEx.Require(coordinator.ExportVehicleStateJson(1001, 4401, BrdmGuid) == null,
                "untouched vehicle must export null");

            // Enter seat 1, fire KPVT to 33, switch to PKT, reload custom mag 49421 with 137 rounds, exit.
            adapter.SimulateVanillaEnterSeat(PlayerA, 1001, 1);
            coordinator.OnPassengerEntered(PlayerA, 1001, 4401, BrdmGuid, 1);
            player.EquipmentState[10] = 33;
            coordinator.OnFixedTick(0.02f);

            adapter.SimulatePressV(PlayerA, newFiremode: 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49410, player.EquippedItemId, "switched to PKT");
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)49421), 0, player.EquipmentState, 8, 2);
            player.EquipmentState[10] = 137;

            coordinator.OnBeforePassengerLeaveOrSwap(PlayerA);
            adapter.SimulateVanillaExitSeat(PlayerA, 1001, 1);
            coordinator.OnPassengerRemoved(PlayerA, 1001, 1);

            // 1. Export state for old vehicle instance 1001.
            var payload = coordinator.ExportVehicleStateJson(1001, 4401, BrdmGuid);
            AssertEx.Require(payload != null && payload.Length > 0, "export must return non-empty JSON bytes");

            // Independently verify JSON schema via System.Text.Json (keyed by seatIndex=1, NOT turret index 0).
            using (var doc = JsonDocument.Parse(Encoding.UTF8.GetString(payload)))
            {
                AssertEx.Equal(VehicleMultiWeaponCoordinator.ExportPayloadVersion, doc.RootElement.GetProperty("version").GetInt32(), "payload version == 2");
                var seats = doc.RootElement.GetProperty("seats");
                AssertEx.Equal(1, seats.GetArrayLength(), "exactly 1 seat exported");
                var seat = seats[0];
                AssertEx.Equal(1, seat.GetProperty("seatIndex").GetInt32(), "seatIndex must be 1 (not turret array index 0)");
                AssertEx.Equal("brdm2_gunner", seat.GetProperty("profileId").GetString(), "profileId preserved");
                AssertEx.Equal(1, seat.GetProperty("activeSlotIndex").GetInt32(), "activeSlotIndex == 1 preserved");
                AssertEx.Equal("coax_pkt", seat.GetProperty("activeSlotKey").GetString(), "activeSlotKey == coax_pkt persisted");
                AssertEx.Equal(49410, seat.GetProperty("activeItemId").GetInt32(), "activeItemId == 49410 persisted");
                var pktB64 = seat.GetProperty("secondarySlots").GetProperty("coax_pkt").GetString();
                var pktBytes = Convert.FromBase64String(pktB64!);
                AssertEx.Equal((ushort)49421, BitConverter.ToUInt16(pktBytes, 8), "exported PKT mag ID preserved");
                AssertEx.Equal((byte)137, pktBytes[10], "exported PKT ammo preserved");
            }

            // Capture vanilla Slot 0 state as VirtualGarage would (Passenger.state).
            var savedSlot0State = VehicleWeaponStateRepository.CloneBytes(oldBrdm.Seats[1].PassengerState);
            AssertEx.Equal((byte)33, savedSlot0State[10], "vanilla Slot 0 state holds KPVT 33 rounds");

            // 2. Old vehicle destroyed on park -> oldId purged from repo.
            coordinator.OnVehicleDestroyed(1001);
            adapter.RemoveVehicle(1001);
            AssertEx.Equal(0, repo.SeatRecordCount, "old vehicle instance purged after OnVehicleDestroyed");

            // 3. New vehicle spawned with new instanceID 2002 and vanilla Slot 0 state restored.
            var newBrdm = new FakeVehicle(2002, 4401, BrdmGuid);
            newBrdm.Seats[0] = new FakeVehicleSeat(0, 0, null);
            newBrdm.Seats[1] = new FakeVehicleSeat(1, 12345, VehicleWeaponStateRepository.CloneBytes(savedSlot0State));
            adapter.AddVehicle(newBrdm);

            var passengerWritesBeforeImport = adapter.SetPassengerStateCalls.Count;
            coordinator.ImportVehicleStateJson(2002, 4401, BrdmGuid, payload);

            // CRITICAL: Import must NEVER touch Passenger.state!
            AssertEx.Equal(passengerWritesBeforeImport, adapter.SetPassengerStateCalls.Count,
                "ImportVehicleStateJson must never mutate Passenger.state");
            AssertEx.BytesEqual(savedSlot0State, newBrdm.Seats[1].PassengerState,
                "new vehicle Passenger.state remains pure Slot 0 KPVT");

            // 4. Player enters respawned vehicle -> immediately restores active PKT slot and exact 137 rounds!
            adapter.SimulateVanillaEnterSeat(PlayerA, 2002, 1);
            coordinator.OnPassengerEntered(PlayerA, 2002, 4401, BrdmGuid, 1);

            AssertEx.Equal((ushort)49410, player.EquippedItemId, "respawned BRDM immediately equips PKT");
            AssertEx.Equal((ushort)49421, BitConverter.ToUInt16(player.EquipmentState, 8), "respawned PKT mag 49421 preserved");
            AssertEx.Equal((byte)137, player.EquipmentState[10], "respawned PKT ammo 137 preserved");

            // Switch back to Slot 0 -> KPVT 33 rounds preserved!
            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(PlayerA, newFiremode: 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)12345, player.EquippedItemId, "switch back to KPVT after respawn");
            AssertEx.Equal((byte)33, player.EquipmentState[10], "KPVT 33 rounds preserved after respawn");
        }

        private static void TestMultiSeatVehicleExportsAndImportsByExactSeatIndex()
        {
            using var temp = new TempDirectoryScope("ext-multi-seat");
            var dualConfig = new VehicleMultiWeaponConfig
            {
                Profiles =
                {
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "gunship_seat1",
                        Enabled = true,
                        VehicleId = 7001,
                        SeatIndex = 1,
                        Weapons =
                        {
                            new WeaponSlotConfig { SlotKey = "s1_main", ItemId = 12345 },
                            new WeaponSlotConfig { SlotKey = "s1_aux", ItemId = 49410 }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "gunship_seat3",
                        Enabled = true,
                        VehicleId = 7001,
                        SeatIndex = 3,
                        Weapons =
                        {
                            new WeaponSlotConfig { SlotKey = "s3_main", ItemId = 15455 },
                            new WeaponSlotConfig { SlotKey = "s3_aux", ItemId = 49411 }
                        }
                    }
                }
            };

            var (adapter, repo, coordinator, _) = CreateHarness(temp.DirectoryPath, dualConfig);
            var oldShip = new FakeVehicle(7000, 7001, Guid.Empty);
            oldShip.Seats[1] = new FakeVehicleSeat(1, 12345, FakeWeaponAsset.CreateWeaponState(12346, 50));
            oldShip.Seats[3] = new FakeVehicleSeat(3, 15455, FakeWeaponAsset.CreateWeaponState(15456, 100));
            adapter.AddVehicle(oldShip);

            var pA = adapter.AddPlayer(PlayerA);
            var pB = adapter.AddPlayer(PlayerB);

            // Seat 1 stays on secondary slot 1 with 88 rounds; Seat 3 fires aux to 0 and returns to slot 0.
            adapter.SimulateVanillaEnterSeat(PlayerA, 7000, 1);
            coordinator.OnPassengerEntered(PlayerA, 7000, 7001, Guid.Empty, 1);
            adapter.SimulatePressV(PlayerA, 1);
            coordinator.OnFixedTick(0.02f);
            pA.EquipmentState[10] = 88;
            coordinator.OnBeforePassengerLeaveOrSwap(PlayerA);
            adapter.SimulateVanillaExitSeat(PlayerA, 7000, 1);
            coordinator.OnPassengerRemoved(PlayerA, 7000, 1);

            adapter.SimulateVanillaEnterSeat(PlayerB, 7000, 3);
            coordinator.OnPassengerEntered(PlayerB, 7000, 7001, Guid.Empty, 3);
            adapter.SimulatePressV(PlayerB, 1);
            coordinator.OnFixedTick(0.02f);
            pB.EquipmentState[10] = 0;
            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(PlayerB, 1);
            coordinator.OnFixedTick(0.02f);
            coordinator.OnBeforePassengerLeaveOrSwap(PlayerB);
            adapter.SimulateVanillaExitSeat(PlayerB, 7000, 3);
            coordinator.OnPassengerRemoved(PlayerB, 7000, 3);

            var payload = coordinator.ExportVehicleStateJson(7000, 7001, Guid.Empty);
            AssertEx.Require(payload != null, "multi-seat export must succeed");
            using (var doc = JsonDocument.Parse(Encoding.UTF8.GetString(payload)))
            {
                var seats = doc.RootElement.GetProperty("seats");
                AssertEx.Equal(2, seats.GetArrayLength(), "both seats exported");
                AssertEx.Equal(1, seats[0].GetProperty("seatIndex").GetInt32(), "first exported seat is seatIndex 1");
                AssertEx.Equal(3, seats[1].GetProperty("seatIndex").GetInt32(), "second exported seat is seatIndex 3");
            }

            coordinator.OnVehicleDestroyed(7000);
            adapter.RemoveVehicle(7000);
            AssertEx.Equal(0, repo.SeatRecordCount, "old gunship purged");

            var newShip = new FakeVehicle(7002, 7001, Guid.Empty);
            newShip.Seats[1] = new FakeVehicleSeat(1, 12345, FakeWeaponAsset.CreateWeaponState(12346, 50));
            newShip.Seats[3] = new FakeVehicleSeat(3, 15455, FakeWeaponAsset.CreateWeaponState(15456, 100));
            adapter.AddVehicle(newShip);

            coordinator.ImportVehicleStateJson(7002, 7001, Guid.Empty, payload);
            AssertEx.Equal(2, repo.SeatRecordCount, "both seats restored on new vehicle instance");

            adapter.SimulateVanillaEnterSeat(PlayerA, 7002, 1);
            coordinator.OnPassengerEntered(PlayerA, 7002, 7001, Guid.Empty, 1);
            AssertEx.Equal((ushort)49410, pA.EquippedItemId, "seat 1 restored to aux weapon");
            AssertEx.Equal((byte)88, pA.EquipmentState[10], "seat 1 restored 88 rounds");

            adapter.SimulateVanillaEnterSeat(PlayerB, 7002, 3);
            coordinator.OnPassengerEntered(PlayerB, 7002, 7001, Guid.Empty, 3);
            AssertEx.Equal((ushort)15455, pB.EquippedItemId, "seat 3 restored to stock slot 0");
            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(PlayerB, 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49411, pB.EquippedItemId, "seat 3 switches to aux weapon");
            AssertEx.Equal((byte)0, pB.EquipmentState[10], "seat 3 aux preserves 0 ammo anti-dupe");
        }

        private static void TestAntiDupeEmptySecondaryAmmoWithActiveSlotZeroPreservedAcrossGarage()
        {
            using var temp = new TempDirectoryScope("ext-anti-dupe-zero");
            var (adapter, repo, coordinator, _) = CreateHarness(temp.DirectoryPath);

            // --- Scenario A: Mi-24P S-5 NAR fired to 0 rockets, returned to Slot 0 (GSh-30-2K) ---
            CreateMi24P(adapter, instanceId: 3001, cannonAmmo: 140);
            var pilot = adapter.AddPlayer(PlayerA);

            adapter.SimulateVanillaEnterSeat(PlayerA, 3001, 0);
            coordinator.OnPassengerEntered(PlayerA, 3001, 12003, Mi24PGuid, 0);

            // Switch to S-5 NAR, expend ALL 64 rockets down to 0!
            adapter.SimulatePressV(PlayerA, 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)55832, pilot.EquippedItemId, "Mi-24P switched to S-5 NAR");
            pilot.EquipmentState[10] = 0;

            // Switch back to Slot 0 (GSh-30-2K) before parking!
            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(PlayerA, 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)55830, pilot.EquippedItemId, "Mi-24P returned to Slot 0 GSh-30-2K");

            coordinator.OnBeforePassengerLeaveOrSwap(PlayerA);
            adapter.SimulateVanillaExitSeat(PlayerA, 3001, 0);
            coordinator.OnPassengerRemoved(PlayerA, 3001, 0);

            var mi24Payload = coordinator.ExportVehicleStateJson(3001, 12003, Mi24PGuid);
            AssertEx.Require(mi24Payload != null && mi24Payload.Length > 0,
                "activeSlotIndex == 0 with 0-ammo secondary MUST still export non-null payload");

            using (var doc = JsonDocument.Parse(Encoding.UTF8.GetString(mi24Payload)))
            {
                var seat = doc.RootElement.GetProperty("seats")[0];
                AssertEx.Equal(0, seat.GetProperty("seatIndex").GetInt32(), "Mi-24P pilot seatIndex == 0");
                AssertEx.Equal(0, seat.GetProperty("activeSlotIndex").GetInt32(), "Mi-24P activeSlotIndex == 0");
                var s5Bytes = Convert.FromBase64String(seat.GetProperty("secondarySlots").GetProperty("s5_nar").GetString()!);
                AssertEx.Equal((byte)0, s5Bytes[10], "exported S-5 NAR ammo is 0");
            }

            coordinator.OnVehicleDestroyed(3001);
            adapter.RemoveVehicle(3001);
            AssertEx.Equal(0, repo.SeatRecordCount, "old Mi-24P purged");

            CreateMi24P(adapter, instanceId: 3002, cannonAmmo: 140);
            coordinator.ImportVehicleStateJson(3002, 12003, Mi24PGuid, mi24Payload);

            // Pilot enters respawned Mi-24P: starts on Slot 0, then presses V -> S-5 NAR MUST STILL BE 0 (NOT 64)!
            adapter.SimulateVanillaEnterSeat(PlayerA, 3002, 0);
            coordinator.OnPassengerEntered(PlayerA, 3002, 12003, Mi24PGuid, 0);
            AssertEx.Equal((ushort)55830, pilot.EquippedItemId, "respawned Mi-24P starts on Slot 0 GSh-30-2K");

            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(PlayerA, 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)55832, pilot.EquippedItemId, "switched to S-5 NAR on respawned Mi-24P");
            AssertEx.Equal((byte)0, pilot.EquipmentState[10], "ANTI-DUPE: respawned S-5 NAR must have 0 rockets, NOT default 64");

            // --- Scenario B: BRDM-2 PKT fired to 0 rounds, returned to Slot 0 (KPVT) ---
            CreateBrdm2(adapter, instanceId: 3101, kpvtAmmo: 25);
            var gunner = adapter.AddPlayer(PlayerB);

            adapter.SimulateVanillaEnterSeat(PlayerB, 3101, 1);
            coordinator.OnPassengerEntered(PlayerB, 3101, 4401, BrdmGuid, 1);
            adapter.SimulatePressV(PlayerB, 1);
            coordinator.OnFixedTick(0.02f);
            gunner.EquipmentState[10] = 0;

            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(PlayerB, 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)12345, gunner.EquippedItemId, "BRDM returned to KPVT");

            coordinator.OnBeforePassengerLeaveOrSwap(PlayerB);
            adapter.SimulateVanillaExitSeat(PlayerB, 3101, 1);
            coordinator.OnPassengerRemoved(PlayerB, 3101, 1);

            var brdmPayload = coordinator.ExportVehicleStateJson(3101, 4401, BrdmGuid);
            AssertEx.Require(brdmPayload != null, "BRDM 0-ammo PKT with Slot 0 active must export non-null");
            coordinator.OnVehicleDestroyed(3101);
            adapter.RemoveVehicle(3101);

            CreateBrdm2(adapter, instanceId: 3102, kpvtAmmo: 25);
            coordinator.ImportVehicleStateJson(3102, 4401, BrdmGuid, brdmPayload);

            adapter.SimulateVanillaEnterSeat(PlayerB, 3102, 1);
            coordinator.OnPassengerEntered(PlayerB, 3102, 4401, BrdmGuid, 1);
            AssertEx.Equal((ushort)12345, gunner.EquippedItemId, "respawned BRDM starts on KPVT");

            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(PlayerB, 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49410, gunner.EquippedItemId, "switched to PKT on respawned BRDM");
            AssertEx.Equal((byte)0, gunner.EquipmentState[10], "ANTI-DUPE: respawned PKT must have 0 rounds, NOT default 250");
        }

        private static void TestSeatedGunnerFlushedOnExportWithoutIntermediateFixedTick()
        {
            using var temp = new TempDirectoryScope("ext-seated-flush");
            var (adapter, _, coordinator, _) = CreateHarness(temp.DirectoryPath);

            var brdm = CreateBrdm2(adapter, instanceId: 4001, kpvtAmmo: 50);
            var player = adapter.AddPlayer(PlayerA);

            adapter.SimulateVanillaEnterSeat(PlayerA, 4001, 1);
            coordinator.OnPassengerEntered(PlayerA, 4001, 4401, BrdmGuid, 1);

            // Switch to PKT, then shoot and reload WITHOUT calling OnFixedTick!
            adapter.SimulatePressV(PlayerA, 1);
            coordinator.OnFixedTick(0.02f);
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)49422), 0, player.EquipmentState, 8, 2);
            player.EquipmentState[10] = 42;

            // Export immediately without OnFixedTick -> SaveSessionState must capture live 42 rounds + mag 49422!
            var payloadOnSlot1 = coordinator.ExportVehicleStateJson(4001, 4401, BrdmGuid);
            AssertEx.Require(payloadOnSlot1 != null, "seated export must return payload");
            using (var doc = JsonDocument.Parse(Encoding.UTF8.GetString(payloadOnSlot1)))
            {
                var pktB64 = doc.RootElement.GetProperty("seats")[0].GetProperty("secondarySlots").GetProperty("coax_pkt").GetString();
                var pktBytes = Convert.FromBase64String(pktB64!);
                AssertEx.Equal((ushort)49422, BitConverter.ToUInt16(pktBytes, 8), "un-ticked mag reload flushed on export");
                AssertEx.Equal((byte)42, pktBytes[10], "un-ticked shots (42 rounds) flushed on export");
            }

            // Now switch back to Slot 0 (KPVT), replace live equipment array with a detached buffer simulating
            // un-ticked shots on Slot 0, and verify Export also flushes Slot 0 into Passenger.state!
            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(PlayerA, 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)12345, player.EquippedItemId, "back on Slot 0 KPVT");
            player.EquipmentState = FakeWeaponAsset.CreateWeaponState(12346, ammo: 19, firemode: 1);

            var payloadOnSlot0 = coordinator.ExportVehicleStateJson(4001, 4401, BrdmGuid);
            AssertEx.Require(payloadOnSlot0 != null, "Slot 0 export with saved secondary still returns payload");
            AssertEx.Equal((byte)19, brdm.Seats[1].PassengerState[10], "un-ticked Slot 0 shots flushed to Passenger.state on export");
            AssertEx.Equal((byte)2, brdm.Seats[1].PassengerState[11], "flushed Slot 0 firemode normalized to AUTO (2)");
        }

        private static void TestReadOnlyExportDoesNotEraseLivingVehicleStateOnAbortedPark()
        {
            using var temp = new TempDirectoryScope("ext-readonly");
            var (adapter, repo, coordinator, host) = CreateHarness(temp.DirectoryPath);

            CreateBrdm2(adapter, instanceId: 5001, kpvtAmmo: 40);
            var player = adapter.AddPlayer(PlayerA);

            adapter.SimulateVanillaEnterSeat(PlayerA, 5001, 1);
            coordinator.OnPassengerEntered(PlayerA, 5001, 4401, BrdmGuid, 1);
            adapter.SimulatePressV(PlayerA, 1);
            coordinator.OnFixedTick(0.02f);
            player.EquipmentState[10] = 115;

            coordinator.OnBeforePassengerLeaveOrSwap(PlayerA);
            adapter.SimulateVanillaExitSeat(PlayerA, 5001, 1);
            coordinator.OnPassengerRemoved(PlayerA, 5001, 1);
            AssertEx.Require(repo.SaveIfDirty(host), "flush repo clean before aborted park");

            // Simulate VirtualGarage snapshot followed by aborted park (NO OnVehicleDestroyed!).
            var payload = coordinator.ExportVehicleStateJson(5001, 4401, BrdmGuid);
            AssertEx.Require(payload != null && payload.Length > 0, "aborted park export succeeded");

            // Living vehicle state MUST remain completely intact and clean!
            AssertEx.Equal(1, repo.SeatRecordCount, "living vehicle record must NOT be deleted by Export");
            AssertEx.Require(!repo.IsDirty, "read-only Export on unoccupied vehicle must not dirty repo");
            AssertEx.Require(repo.TryGetActiveSlotIndex(new VehicleSeatKey(5001, 1), out var activeSlot) && activeSlot == 1,
                "active slot still 1 on living vehicle");
            AssertEx.Require(repo.TryGetSecondarySlotState(new VehicleSeatKey(5001, 1), "coax_pkt", out var savedPkt),
                "secondary state still present on living vehicle");
            AssertEx.Equal((byte)115, savedPkt[10], "PKT ammo 115 still intact on living vehicle");

            // Re-entering the living vehicle after failed park must still restore PKT with 115 rounds!
            adapter.SimulateVanillaEnterSeat(PlayerA, 5001, 1);
            coordinator.OnPassengerEntered(PlayerA, 5001, 4401, BrdmGuid, 1);
            AssertEx.Equal((ushort)49410, player.EquippedItemId, "living vehicle still equips PKT after aborted park");
            AssertEx.Equal((byte)115, player.EquipmentState[10], "living vehicle still has 115 PKT rounds after aborted park");
        }

        private static void TestCorruptJsonMismatchedProfileAndInvalidSlotsIgnoredSafely()
        {
            using var temp = new TempDirectoryScope("ext-corrupt");
            var (adapter, repo, coordinator, host) = CreateHarness(temp.DirectoryPath);

            var brdm = CreateBrdm2(adapter, instanceId: 6001, kpvtAmmo: 50);
            var originalPassengerState = VehicleWeaponStateRepository.CloneBytes(brdm.Seats[1].PassengerState);

            // 1. Null, empty, invalid UTF-8, broken JSON, wrong root, wrong version, bad seats array.
            coordinator.ImportVehicleStateJson(6001, 4401, BrdmGuid, null);
            coordinator.ImportVehicleStateJson(6001, 4401, BrdmGuid, Array.Empty<byte>());
            coordinator.ImportVehicleStateJson(6001, 4401, BrdmGuid, new byte[] { 0xFF, 0xFE, 0xFD });
            coordinator.ImportVehicleStateJson(6001, 4401, BrdmGuid, Encoding.UTF8.GetBytes("{ broken json"));
            coordinator.ImportVehicleStateJson(6001, 4401, BrdmGuid, Encoding.UTF8.GetBytes("[]"));
            coordinator.ImportVehicleStateJson(6001, 4401, BrdmGuid, Encoding.UTF8.GetBytes("{\"version\":99,\"seats\":[]}"));
            coordinator.ImportVehicleStateJson(6001, 4401, BrdmGuid, Encoding.UTF8.GetBytes("{\"version\":1,\"seats\":\"not-an-array\"}"));
            AssertEx.Equal(0, repo.SeatRecordCount, "corrupt payloads must import nothing");
            AssertEx.Require(host.Warnings.Count >= 5, "corrupt payloads must log warnings");

            // 2. Non-matching vehicle (no configured profile for vehicleId 9999).
            var validStateB64 = Convert.ToBase64String(FakeWeaponAsset.CreateWeaponState(49420, ammo: 77, firemode: 1));
            var brdmPayload = Encoding.UTF8.GetBytes(
                $"{{\"version\":1,\"seats\":[{{\"seatIndex\":1,\"profileId\":\"brdm2_gunner\",\"activeSlotIndex\":1,\"secondarySlots\":{{\"coax_pkt\":\"{validStateB64}\"}}}}]}}");
            coordinator.ImportVehicleStateJson(6001, 9999, Guid.NewGuid(), brdmPayload);
            AssertEx.Equal(0, repo.SeatRecordCount, "unmatched vehicle profile must be skipped");

            // 3. Mismatched profileId on matching vehicleId/seatIndex.
            var mismatchedProfilePayload = Encoding.UTF8.GetBytes(
                $"{{\"version\":1,\"seats\":[{{\"seatIndex\":1,\"profileId\":\"vodnik_bppu_gunner\",\"activeSlotIndex\":1,\"secondarySlots\":{{\"coax_pkt\":\"{validStateB64}\"}}}}]}}");
            coordinator.ImportVehicleStateJson(6001, 4401, BrdmGuid, mismatchedProfilePayload);
            AssertEx.Equal(0, repo.SeatRecordCount, "mismatched profileId must be skipped");

            // 4. Unknown slotKey, Slot 0 key injection, malformed Base64, short buffer (< 18 bytes), out-of-range activeSlotIndex.
            var shortBufferB64 = Convert.ToBase64String(new byte[10]);
            var allInvalidSlotsPayload = Encoding.UTF8.GetBytes(
                $"{{\"version\":1,\"seats\":[{{\"seatIndex\":1,\"profileId\":\"brdm2_gunner\",\"activeSlotIndex\":1,\"secondarySlots\":{{\"kpvt\":\"{validStateB64}\",\"unknown_slot\":\"{validStateB64}\",\"coax_pkt\":\"{shortBufferB64}\"}}}}]}}");
            coordinator.ImportVehicleStateJson(6001, 4401, BrdmGuid, allInvalidSlotsPayload);
            AssertEx.Equal(0, repo.SeatRecordCount, "all-invalid slots must not create repository record");

            var badBase64Payload = Encoding.UTF8.GetBytes(
                "{\"version\":1,\"seats\":[{\"seatIndex\":1,\"profileId\":\"brdm2_gunner\",\"activeSlotIndex\":1,\"secondarySlots\":{\"coax_pkt\":\"!!!not-base64!!!\"}}]}");
            coordinator.ImportVehicleStateJson(6001, 4401, BrdmGuid, badBase64Payload);
            AssertEx.Equal(0, repo.SeatRecordCount, "malformed Base64 slot must be skipped");

            // 5. Partial valid payload: valid secondary slot with non-default firemode (SEMI=1) + bad sibling slot + out-of-range activeSlotIndex (99).
            //    Valid slot MUST be imported with FiremodeStateIndex normalized to DefaultFiremode (AUTO=2), activeSlotIndex safely reset to 0!
            var partialValidPayload = Encoding.UTF8.GetBytes(
                $"{{\"version\":1,\"seats\":[{{\"seatIndex\":1,\"profileId\":\"brdm2_gunner\",\"activeSlotIndex\":99,\"secondarySlots\":{{\"bogus\":\"{validStateB64}\",\"coax_pkt\":\"{validStateB64}\"}}}}]}}");
            coordinator.ImportVehicleStateJson(6001, 4401, BrdmGuid, partialValidPayload);
            AssertEx.Equal(1, repo.SeatRecordCount, "valid secondary slot imported while invalid sibling skipped");
            AssertEx.Require(repo.TryGetActiveSlotIndex(new VehicleSeatKey(6001, 1), out var sanitizedSlot) && sanitizedSlot == 0,
                "out-of-range activeSlotIndex safely reset to 0");
            AssertEx.Require(repo.TryGetSecondarySlotState(new VehicleSeatKey(6001, 1), "coax_pkt", out var normalizedPkt),
                "valid coax_pkt imported");
            AssertEx.Equal((byte)77, normalizedPkt[10], "imported ammo preserved");
            AssertEx.Equal((byte)2, normalizedPkt[VehicleMultiWeaponCoordinator.FiremodeStateIndex],
                "imported FiremodeStateIndex normalized to slot.DefaultFiremode (AUTO=2)");

            // Verify Passenger.state was NEVER touched across all negative/partial import tests.
            AssertEx.Equal(0, adapter.SetPassengerStateCalls.Count, "Import must never call SetPassengerState");
            AssertEx.BytesEqual(originalPassengerState, brdm.Seats[1].PassengerState, "Passenger.state completely untouched");
        }

        private static void TestVehicleStateExtensionRegistryRegisterUnregisterAndSnapshotIsolation()
        {
            var extA = new FakeVehicleStateExtension("test.vehicle-ext.alpha");
            var extADuplicateId = new FakeVehicleStateExtension("TEST.VEHICLE-EXT.ALPHA");
            var extB = new FakeVehicleStateExtension("test.vehicle-ext.beta");
            var extAReloaded = new FakeVehicleStateExtension("test.vehicle-ext.alpha");

            try
            {
                // Argument validation.
                AssertEx.Throws<ArgumentNullException>(
                    () => GreenZoneVehicleStateExtensionRegistry.TryRegister(null),
                    "TryRegister(null) throws ArgumentNullException");
                AssertEx.Throws<ArgumentException>(
                    () => GreenZoneVehicleStateExtensionRegistry.TryRegister(new FakeVehicleStateExtension("   ")),
                    "TryRegister with whitespace ExtensionId throws ArgumentException");

                // Unregister null or unknown instance is a safe no-op.
                GreenZoneVehicleStateExtensionRegistry.Unregister(null);
                GreenZoneVehicleStateExtensionRegistry.Unregister(extA);

                // Register extA and extB.
                AssertEx.Require(GreenZoneVehicleStateExtensionRegistry.TryRegister(extA), "first registration of extA succeeds");
                AssertEx.Require(!GreenZoneVehicleStateExtensionRegistry.TryRegister(extA), "duplicate same-instance registration returns false");
                AssertEx.Require(!GreenZoneVehicleStateExtensionRegistry.TryRegister(extADuplicateId), "duplicate case-insensitive ExtensionId returns false");
                AssertEx.Require(GreenZoneVehicleStateExtensionRegistry.TryRegister(extB), "distinct extension extB registers");

                var snapshotBefore = GreenZoneVehicleStateExtensionRegistry.GetRegistered();
                AssertEx.Require(ContainsReference(snapshotBefore, extA), "snapshot contains extA");
                AssertEx.Require(ContainsReference(snapshotBefore, extB), "snapshot contains extB");

                // Unregister with wrong instance sharing the same ExtensionId must NOT remove extA.
                GreenZoneVehicleStateExtensionRegistry.Unregister(extADuplicateId);
                AssertEx.Require(ContainsReference(GreenZoneVehicleStateExtensionRegistry.GetRegistered(), extA),
                    "Unregister must match exact instance reference");

                // Reload flow: unregister extA, then register extAReloaded with same ExtensionId.
                GreenZoneVehicleStateExtensionRegistry.Unregister(extA);
                AssertEx.Require(!ContainsReference(GreenZoneVehicleStateExtensionRegistry.GetRegistered(), extA),
                    "extA removed after Unregister");
                AssertEx.Require(GreenZoneVehicleStateExtensionRegistry.TryRegister(extAReloaded),
                    "re-registration after Unregister succeeds (reload flow)");

                // Snapshot isolation: snapshotBefore must remain unchanged!
                AssertEx.Require(ContainsReference(snapshotBefore, extA), "earlier snapshot remains immutable after Unregister");
                AssertEx.Require(!ContainsReference(snapshotBefore, extAReloaded), "earlier snapshot does not reflect later TryRegister");

                var snapshotAfter = GreenZoneVehicleStateExtensionRegistry.GetRegistered();
                AssertEx.Require(ContainsReference(snapshotAfter, extAReloaded), "new snapshot contains extAReloaded");
                AssertEx.Require(ContainsReference(snapshotAfter, extB), "new snapshot still contains extB");
            }
            finally
            {
                GreenZoneVehicleStateExtensionRegistry.Unregister(extA);
                GreenZoneVehicleStateExtensionRegistry.Unregister(extADuplicateId);
                GreenZoneVehicleStateExtensionRegistry.Unregister(extB);
                GreenZoneVehicleStateExtensionRegistry.Unregister(extAReloaded);
            }
        }

        private static void TestAstraA6AndA7_LegacyV1VirtualGarageBradleyLinebackerRemapAndImmediateFlush()
        {
            using var temp = new TempDirectoryScope("ext-a6-a7");
            var host = new RecordingHost(temp.DirectoryPath);
            var config = VehicleMultiWeaponConfig.CreateDefault();
            var repo = new VehicleWeaponStateRepository(temp.DirectoryPath);
            repo.Load(host);

            var adapter = new FakeTurretEquipmentAdapter();
            adapter.RegisterAsset(new FakeWeaponAsset(13940, Guid.Empty, defaultMagazineId: 13941, defaultAmmo: 100, defaultFiremode: 2)); // M242
            adapter.RegisterAsset(new FakeWeaponAsset(49713, Guid.Empty, defaultMagazineId: 49576, defaultAmmo: 200, defaultFiremode: 2)); // M240C coax (digital 3.5x)
            adapter.RegisterAsset(new FakeWeaponAsset(24304, Guid.Empty, defaultMagazineId: 24305, defaultAmmo: 2, defaultFiremode: 1));   // TOW-2
            adapter.RegisterAsset(new FakeWeaponAsset(31014, Guid.Empty, defaultMagazineId: 31015, defaultAmmo: 4, defaultFiremode: 1));   // Stinger
            var coordinator = new VehicleMultiWeaponCoordinator(config, repo, adapter, host);

            var bradleyGuid = Guid.Parse("a66d7b95dd204953a0d0f7e5012a2ffe");
            var linebackerGuid = Guid.Parse("c320f8f5e41c4f6d9addb1a4f8849066");

            var bradley = new FakeVehicle(7101, 19001, bradleyGuid);
            bradley.Seats[1] = new FakeVehicleSeat(1, 13940, FakeWeaponAsset.CreateWeaponState(13941, 80, firemode: 2));
            adapter.AddVehicle(bradley);

            var linebacker = new FakeVehicle(7102, 47730, linebackerGuid);
            linebacker.Seats[1] = new FakeVehicleSeat(1, 13940, FakeWeaponAsset.CreateWeaponState(13941, 90, firemode: 2));
            adapter.AddVehicle(linebacker);

            // Legacy v1 VirtualGarage payloads saved before coax_m240c was inserted at slot 1!
            var towStateB64 = Convert.ToBase64String(FakeWeaponAsset.CreateWeaponState(24305, ammo: 1, firemode: 1));
            var v1BradleyPayload = Encoding.UTF8.GetBytes(
                $"{{\"version\":1,\"seats\":[{{\"seatIndex\":1,\"profileId\":\"m2a3_bradley_gunner\",\"activeSlotIndex\":1,\"secondarySlots\":{{\"bgm71_tow2\":\"{towStateB64}\"}}}}]}}");

            var stingerStateB64 = Convert.ToBase64String(FakeWeaponAsset.CreateWeaponState(31015, ammo: 3, firemode: 1));
            var v1LinebackerPayload = Encoding.UTF8.GetBytes(
                $"{{\"version\":1,\"seats\":[{{\"seatIndex\":1,\"profileId\":\"m6_linebacker_gunner\",\"activeSlotIndex\":1,\"secondarySlots\":{{\"fim92_stinger\":\"{stingerStateB64}\"}}}}]}}");

            coordinator.ImportVehicleStateJson(7101, 19001, bradleyGuid, v1BradleyPayload);
            // A7: ImportVehicleStateJson flushes immediately to disk without waiting 5s debounce!
            AssertEx.Require(!repo.IsDirty && System.IO.File.Exists(repo.StateFilePath),
                "A7: ImportVehicleStateJson flushes repository immediately to disk");

            coordinator.ImportVehicleStateJson(7102, 47730, linebackerGuid, v1LinebackerPayload);

            var pA = adapter.AddPlayer(PlayerA);
            adapter.SimulateVanillaEnterSeat(PlayerA, 7101, 1);
            coordinator.OnPassengerEntered(PlayerA, 7101, 19001, bradleyGuid, 1);
            AssertEx.Equal((ushort)24304, pA.EquippedItemId,
                "A6: Legacy v1 VirtualGarage Bradley activeSlotIndex=1 remaps to TOW-2 (24304, slot 2), NOT M240C");
            AssertEx.Equal((byte)1, pA.EquipmentState[10], "A6: Legacy Bradley TOW-2 1-missile ammo preserved");

            var pB = adapter.AddPlayer(PlayerB);
            adapter.SimulateVanillaEnterSeat(PlayerB, 7102, 1);
            coordinator.OnPassengerEntered(PlayerB, 7102, 47730, linebackerGuid, 1);
            AssertEx.Equal((ushort)31014, pB.EquippedItemId,
                "A6: Legacy v1 VirtualGarage Linebacker activeSlotIndex=1 remaps to Stinger (31014, slot 2), NOT M240C");
            AssertEx.Equal((byte)3, pB.EquipmentState[10], "A6: Legacy Linebacker Stinger 3-missile ammo preserved");

            // A7: ExportVehicleStateJson and OnVehicleDestroyed also flush immediately to disk!
            pA.EquipmentState[10] = 0;
            var exportedV2 = coordinator.ExportVehicleStateJson(7101, 19001, bradleyGuid);
            AssertEx.Require(exportedV2 != null && !repo.IsDirty, "A7: ExportVehicleStateJson flushes seated gunner state immediately");

            coordinator.OnVehicleDestroyed(7101);
            AssertEx.Require(!repo.IsDirty, "A7: OnVehicleDestroyed flushes vehicle removal immediately to disk");
            var repoAfterDestroy = new VehicleWeaponStateRepository(temp.DirectoryPath);
            repoAfterDestroy.Load(host);
            AssertEx.Equal(1, repoAfterDestroy.SeatRecordCount, "A7: Destroyed vehicle 7101 absent on fresh disk reload (only 7102 remains)");
        }

        private static bool ContainsReference(IReadOnlyList<IVehicleStateExtension> list, IVehicleStateExtension target)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if (ReferenceEquals(list[i], target))
                {
                    return true;
                }
            }

            return false;
        }

        private sealed class FakeVehicleStateExtension : IVehicleStateExtension
        {
            public FakeVehicleStateExtension(string extensionId)
            {
                ExtensionId = extensionId;
            }

            public string ExtensionId { get; }

            public byte[] CaptureVehicleState(uint vehicleInstanceId, ushort vehicleId, Guid vehicleGuid) => null;

            public void RestoreVehicleState(uint newVehicleInstanceId, ushort vehicleId, Guid vehicleGuid, byte[] payload)
            {
            }
        }
    }
}
