using System;
using GreenZone.ModExtensions.Modules.VehicleMultiWeapon;
using GreenZone.VehicleState.Contracts;

namespace GreenZone.ModExtensions.Tests
{
    internal static class Bmp3MultiWeaponTests
    {
        private const ulong GunnerA = 76561198000003301UL;
        private const ulong CommanderA = 76561198000003302UL;
        private const ulong BowGunnerL = 76561198000003303UL;

        private const ushort Bmp3VehicleId = 18994;
        private static readonly Guid Bmp3Guid = Guid.Parse("e0bae970910046a4847b8a30fa0f13d3");

        private const ushort Gun2A70ItemId = 20501;
        private const ushort Mag100MmId = 18995;
        private const ushort Gun2A72ItemId = 49412;
        private const ushort Mag30MmHeId = 11938;
        private const ushort Gun9M117ItemId = 49413;
        private const ushort Mag9M117Id = 49530;
        private const ushort GunCoaxPktItemId = 49414;
        private const ushort MagPkmId = 28026;
        private const ushort SmokeLauncherItemId = 24301;
        private const ushort MagSmoke3D6Id = 24201;
        private const ushort BowPktItemId = 49416;

        private const byte FiremodeSemi = 1;
        private const byte FiremodeAuto = 2;

        public static void RunAll()
        {
            TestBmp3FourWayCyclePreservesIndependentAmmoAcrossAllFourSlots();
            TestBmp3CommanderAndBowGunnersStayIsolatedFromMainGunnerMultiWeapon();
            TestBmp3GarageExportImportPreservesAllFourWeaponSlots();
        }

        private static (FakeTurretEquipmentAdapter Adapter, VehicleWeaponStateRepository Repo, VehicleMultiWeaponCoordinator Coordinator, RecordingHost Host)
            CreateBmp3Harness(string pluginDir)
        {
            var host = new RecordingHost(pluginDir);
            var config = VehicleMultiWeaponConfig.CreateDefault();
            var repo = new VehicleWeaponStateRepository(pluginDir);
            repo.Load(host);

            var adapter = new FakeTurretEquipmentAdapter();
            adapter.RegisterAsset(new FakeWeaponAsset(Gun2A70ItemId, Guid.Empty, Mag100MmId, defaultAmmo: 22, defaultFiremode: FiremodeSemi));
            adapter.RegisterAsset(new FakeWeaponAsset(Gun2A72ItemId, Guid.Empty, Mag30MmHeId, defaultAmmo: 250, defaultFiremode: FiremodeAuto));
            adapter.RegisterAsset(new FakeWeaponAsset(Gun9M117ItemId, Guid.Empty, Mag9M117Id, defaultAmmo: 8, defaultFiremode: FiremodeSemi));
            adapter.RegisterAsset(new FakeWeaponAsset(GunCoaxPktItemId, Guid.Empty, MagPkmId, defaultAmmo: 250, defaultFiremode: FiremodeAuto));
            adapter.RegisterAsset(new FakeWeaponAsset(SmokeLauncherItemId, Guid.Empty, MagSmoke3D6Id, defaultAmmo: 6, defaultFiremode: FiremodeSemi));
            adapter.RegisterAsset(new FakeWeaponAsset(BowPktItemId, Guid.Empty, MagPkmId, defaultAmmo: 250, defaultFiremode: FiremodeAuto));

            var coordinator = new VehicleMultiWeaponCoordinator(config, repo, adapter, host);
            return (adapter, repo, coordinator, host);
        }

        private static FakeVehicle CreateBmp3(FakeTurretEquipmentAdapter adapter, uint instanceId)
        {
            var vehicle = new FakeVehicle(instanceId, Bmp3VehicleId, Bmp3Guid);
            vehicle.Seats[0] = new FakeVehicleSeat(0, 0, Array.Empty<byte>());
            vehicle.Seats[1] = new FakeVehicleSeat(1, Gun2A70ItemId, FakeWeaponAsset.CreateWeaponState(Mag100MmId, 22, FiremodeSemi));
            vehicle.Seats[2] = new FakeVehicleSeat(2, SmokeLauncherItemId, FakeWeaponAsset.CreateWeaponState(MagSmoke3D6Id, 6, FiremodeSemi));
            vehicle.Seats[3] = new FakeVehicleSeat(3, BowPktItemId, FakeWeaponAsset.CreateWeaponState(MagPkmId, 250, FiremodeAuto));
            vehicle.Seats[4] = new FakeVehicleSeat(4, BowPktItemId, FakeWeaponAsset.CreateWeaponState(MagPkmId, 250, FiremodeAuto));
            return adapter.AddVehicle(vehicle);
        }

        private static void TestBmp3FourWayCyclePreservesIndependentAmmoAcrossAllFourSlots()
        {
            using var temp = new TempDirectoryScope("bmp3-4way");
            var (adapter, repo, coordinator, _) = CreateBmp3Harness(temp.DirectoryPath);

            var bmp3 = CreateBmp3(adapter, instanceId: 3001);
            var gunner = adapter.AddPlayer(GunnerA);

            // Enter Seat 1 -> Slot 0: 100mm 2A70 (SEMI, 22 rounds)
            adapter.SimulateVanillaEnterSeat(GunnerA, 3001, 1);
            coordinator.OnPassengerEntered(GunnerA, 3001, Bmp3VehicleId, Bmp3Guid, 1);
            AssertEx.Equal(Gun2A70ItemId, gunner.EquippedItemId, "starts on 100mm 2A70");
            AssertEx.Equal(FiremodeSemi, gunner.EquipmentState[11], "2A70 starts in SEMI");
            gunner.EquipmentState[10] = 17; // Fire 5x 100mm shells
            coordinator.OnFixedTick(0.02f);

            // V #1 -> Slot 1: 30mm 2A72 (AUTO, 250 rounds)
            adapter.SimulatePressV(GunnerA, newFiremode: FiremodeAuto);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal(Gun2A72ItemId, gunner.EquippedItemId, "V #1 switches to 30mm 2A72");
            AssertEx.Equal(FiremodeAuto, gunner.EquipmentState[11], "2A72 in AUTO");
            AssertEx.Equal((byte)250, gunner.EquipmentState[10], "2A72 fresh 250 rounds");
            gunner.EquipmentState[10] = 195; // Fire 55x 30mm rounds
            coordinator.OnFixedTick(0.02f);

            // V #2 -> Slot 2: 9M117M1 Bastion ATGM (SEMI, 8 missiles)
            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(GunnerA, newFiremode: FiremodeSemi);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal(Gun9M117ItemId, gunner.EquippedItemId, "V #2 switches to 9M117 ATGM");
            AssertEx.Equal(FiremodeSemi, gunner.EquipmentState[11], "9M117 ATGM enforced SEMI");
            AssertEx.Equal((byte)8, gunner.EquipmentState[10], "9M117 fresh 8 missiles");
            gunner.EquipmentState[10] = 5; // Fire 3x ATGMs
            coordinator.OnFixedTick(0.02f);

            // V #3 -> Slot 3: Coaxial 7.62mm PKT (AUTO, 250 rounds)
            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(GunnerA, newFiremode: FiremodeAuto);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal(GunCoaxPktItemId, gunner.EquippedItemId, "V #3 switches to Coax PKT");
            AssertEx.Equal(FiremodeAuto, gunner.EquipmentState[11], "Coax PKT in AUTO");
            AssertEx.Equal((byte)250, gunner.EquipmentState[10], "Coax PKT fresh 250 rounds");
            gunner.EquipmentState[10] = 112; // Fire 138x PKT rounds
            coordinator.OnFixedTick(0.02f);

            // V #4 -> Wraps back to Slot 0: 100mm 2A70 with exact 17 rounds remaining!
            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(GunnerA, newFiremode: FiremodeSemi);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal(Gun2A70ItemId, gunner.EquippedItemId, "V #4 wraps back to 100mm 2A70");
            AssertEx.Equal((byte)17, gunner.EquipmentState[10], "100mm 2A70 preserved 17 rounds");
            AssertEx.Equal((byte)17, bmp3.Seats[1].PassengerState[10], "passenger.state holds 17x 100mm rounds");

            // Verify all 3 secondary slots persisted independently in repo!
            var key = new VehicleSeatKey(3001, 1);
            AssertEx.Require(repo.TryGetSecondarySlotState(key, "2a72_30mm", out var s30), "30mm persisted");
            AssertEx.Require(repo.TryGetSecondarySlotState(key, "9m117_atgm", out var sAtgm), "ATGM persisted");
            AssertEx.Require(repo.TryGetSecondarySlotState(key, "coax_pkt", out var sPkt), "PKT persisted");
            AssertEx.Equal((byte)195, s30[10], "30mm 195 preserved");
            AssertEx.Equal((byte)5, sAtgm[10], "ATGM 5 preserved");
            AssertEx.Equal((byte)112, sPkt[10], "PKT 112 preserved");
        }

        private static void TestBmp3CommanderAndBowGunnersStayIsolatedFromMainGunnerMultiWeapon()
        {
            using var temp = new TempDirectoryScope("bmp3-seat-isolation");
            var (adapter, _, coordinator, _) = CreateBmp3Harness(temp.DirectoryPath);

            CreateBmp3(adapter, instanceId: 3002);
            var cmdr = adapter.AddPlayer(CommanderA);
            var bowL = adapter.AddPlayer(BowGunnerL);

            adapter.SimulateVanillaEnterSeat(CommanderA, 3002, 2);
            coordinator.OnPassengerEntered(CommanderA, 3002, Bmp3VehicleId, Bmp3Guid, 2);
            adapter.SimulateVanillaEnterSeat(BowGunnerL, 3002, 3);
            coordinator.OnPassengerEntered(BowGunnerL, 3002, Bmp3VehicleId, Bmp3Guid, 3);

            AssertEx.Equal(0, coordinator.ActiveGunnerCount, "Commander (Seat 2) and Bow PKT (Seat 3) must remain native vanilla seats");
            AssertEx.Equal(SmokeLauncherItemId, cmdr.EquippedItemId, "Commander keeps Tucha smoke launcher");
            AssertEx.Equal(BowPktItemId, bowL.EquippedItemId, "Bow gunner keeps bow PKT");
        }

        private static void TestBmp3GarageExportImportPreservesAllFourWeaponSlots()
        {
            using var temp = new TempDirectoryScope("bmp3-garage");
            var (adapter, repo, coordinator, _) = CreateBmp3Harness(temp.DirectoryPath);

            CreateBmp3(adapter, instanceId: 3003);
            var gunner = adapter.AddPlayer(GunnerA);

            adapter.SimulateVanillaEnterSeat(GunnerA, 3003, 1);
            coordinator.OnPassengerEntered(GunnerA, 3003, Bmp3VehicleId, Bmp3Guid, 1);

            // Cycle through all 3 secondary weapons and set distinct remaining ammo counts
            adapter.SimulatePressV(GunnerA, FiremodeAuto);
            coordinator.OnFixedTick(0.02f);
            gunner.EquipmentState[10] = 144;

            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(GunnerA, FiremodeSemi);
            coordinator.OnFixedTick(0.02f);
            gunner.EquipmentState[10] = 3;

            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(GunnerA, FiremodeAuto);
            coordinator.OnFixedTick(0.02f);
            gunner.EquipmentState[10] = 88;
            coordinator.OnFixedTick(0.02f);

            // Exit vehicle before storing into VirtualGarage
            adapter.SimulateVanillaExitSeat(GunnerA, 3003, 1);
            coordinator.OnPassengerRemoved(GunnerA, 3003, 1);

            var payload = coordinator.ExportVehicleStateJson(3003, Bmp3VehicleId, Bmp3Guid);
            AssertEx.Require(payload != null && payload.Length > 0, "BMP-3 garage export payload must be non-empty");

            // Retrieve as brand-new vehicle instance 4003 and import payload
            CreateBmp3(adapter, instanceId: 4003);
            coordinator.ImportVehicleStateJson(4003, Bmp3VehicleId, Bmp3Guid, payload);

            var newKey = new VehicleSeatKey(4003, 1);
            AssertEx.Require(repo.TryGetSecondarySlotState(newKey, "2a72_30mm", out var r30), "30mm restored after garage");
            AssertEx.Require(repo.TryGetSecondarySlotState(newKey, "9m117_atgm", out var rAtgm), "ATGM restored after garage");
            AssertEx.Require(repo.TryGetSecondarySlotState(newKey, "coax_pkt", out var rPkt), "PKT restored after garage");
            AssertEx.Equal((byte)144, r30[10], "30mm 144 preserved through garage");
            AssertEx.Equal((byte)3, rAtgm[10], "ATGM 3 preserved through garage");
            AssertEx.Equal((byte)88, rPkt[10], "PKT 88 preserved through garage");
        }
    }
}
