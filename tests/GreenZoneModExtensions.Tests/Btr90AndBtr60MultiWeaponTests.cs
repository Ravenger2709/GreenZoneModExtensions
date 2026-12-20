using System;
using GreenZone.ModExtensions.Modules.VehicleMultiWeapon;

namespace GreenZone.ModExtensions.Tests
{
    internal static class Btr90AndBtr60MultiWeaponTests
    {
        private const ulong GunnerA = 76561198000004401UL;
        private const ulong CommanderA = 76561198000004402UL;

        private const ushort Btr90Id = 403;
        private static readonly Guid Btr90Guid = Guid.Parse("40540eef13174a238d878f42e276ce0c");
        private const ushort Btr60Id = 402;
        private static readonly Guid Btr60Guid = Guid.Parse("3ecf189daa334cfebc19963c8cf003f8");
        private const ushort VodnikKpvtId = 47714;
        private static readonly Guid VodnikKpvtGuid = Guid.Parse("7c39371e8f2a4b6d90a5e14c47714002");

        private const byte FiremodeSemi = 1;
        private const byte FiremodeAuto = 2;

        public static void RunAll()
        {
            TestBtr90FourWayCyclePreservesAmmoAndIsolatesCommanderSmoke();
            TestBtr60AndVodnikKpvtTwoWaySwitchPreservesAmmo();
        }

        private static void TestBtr90FourWayCyclePreservesAmmoAndIsolatesCommanderSmoke()
        {
            using var temp = new TempDirectoryScope("btr90-4way");
            var host = new RecordingHost(temp.DirectoryPath);
            var config = VehicleMultiWeaponConfig.CreateDefault();
            var repo = new VehicleWeaponStateRepository(temp.DirectoryPath);
            repo.Load(host);

            var adapter = new FakeTurretEquipmentAdapter();
            adapter.RegisterAsset(new FakeWeaponAsset(15455, Guid.Empty, 11938, defaultAmmo: 250, defaultFiremode: FiremodeAuto));
            adapter.RegisterAsset(new FakeWeaponAsset(49417, Guid.Empty, 28026, defaultAmmo: 250, defaultFiremode: FiremodeAuto));
            adapter.RegisterAsset(new FakeWeaponAsset(49418, Guid.Empty, 49520, defaultAmmo: 29, defaultFiremode: FiremodeAuto));
            adapter.RegisterAsset(new FakeWeaponAsset(49419, Guid.Empty, 49531, defaultAmmo: 5, defaultFiremode: FiremodeSemi));
            adapter.RegisterAsset(new FakeWeaponAsset(24301, Guid.Empty, 24201, defaultAmmo: 6, defaultFiremode: FiremodeSemi));

            var coordinator = new VehicleMultiWeaponCoordinator(config, repo, adapter, host);

            var btr90 = new FakeVehicle(4001, Btr90Id, Btr90Guid);
            btr90.Seats[0] = new FakeVehicleSeat(0, 0, Array.Empty<byte>());
            btr90.Seats[1] = new FakeVehicleSeat(1, 15455, FakeWeaponAsset.CreateWeaponState(11938, 250, FiremodeAuto));
            btr90.Seats[2] = new FakeVehicleSeat(2, 24301, FakeWeaponAsset.CreateWeaponState(24201, 6, FiremodeSemi));
            adapter.AddVehicle(btr90);

            var gunner = adapter.AddPlayer(GunnerA);
            var cmdr = adapter.AddPlayer(CommanderA);

            adapter.SimulateVanillaEnterSeat(CommanderA, 4001, 2);
            coordinator.OnPassengerEntered(CommanderA, 4001, Btr90Id, Btr90Guid, 2);
            AssertEx.Equal(0, coordinator.ActiveGunnerCount, "BTR-90 commander smoke seat stays native vanilla");
            AssertEx.Equal((ushort)24301, cmdr.EquippedItemId, "BTR-90 commander retains 902V Tucha");

            adapter.SimulateVanillaEnterSeat(GunnerA, 4001, 1);
            coordinator.OnPassengerEntered(GunnerA, 4001, Btr90Id, Btr90Guid, 1);
            AssertEx.Equal((ushort)15455, gunner.EquippedItemId, "starts on 30mm 2A42");
            gunner.EquipmentState[10] = 210;
            coordinator.OnFixedTick(0.02f);

            // V #1 -> Coax PKT (49417) (pressing V flips AUTO -> SEMI, coordinator intercepts and restores AUTO!)
            adapter.SimulatePressV(GunnerA, newFiremode: FiremodeSemi);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49417, gunner.EquippedItemId, "V #1 switches to BTR-90 Coax PKT");
            gunner.EquipmentState[10] = 180;
            coordinator.OnFixedTick(0.02f);

            // V #2 -> AG-17 (49418)
            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(GunnerA, newFiremode: FiremodeSemi);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49418, gunner.EquippedItemId, "V #2 switches to BTR-90 AG-17");
            gunner.EquipmentState[10] = 20;
            coordinator.OnFixedTick(0.02f);

            // V #3 -> 9M113 Konkurs ATGM (49419, enforced SEMI)
            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(GunnerA, newFiremode: FiremodeSemi);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49419, gunner.EquippedItemId, "V #3 switches to 9M113 Konkurs ATGM");
            AssertEx.Equal(FiremodeSemi, gunner.EquipmentState[11], "9M113 Konkurs enforced SEMI");
            gunner.EquipmentState[10] = 3;
            coordinator.OnFixedTick(0.02f);

            // V #4 -> Wraps back to 2A42 with exact 210 rounds (SEMI -> AUTO press!)
            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(GunnerA, newFiremode: FiremodeAuto);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)15455, gunner.EquippedItemId, "V #4 wraps back to 2A42");
            AssertEx.Equal((byte)210, gunner.EquipmentState[10], "2A42 preserved 210 rounds");

            var key = new VehicleSeatKey(4001, 1);
            AssertEx.Require(repo.TryGetSecondarySlotState(key, "coax_pkt", out var sPkt), "BTR-90 PKT persisted");
            AssertEx.Require(repo.TryGetSecondarySlotState(key, "ag17_30mm", out var sAg), "BTR-90 AG-17 persisted");
            AssertEx.Require(repo.TryGetSecondarySlotState(key, "9m113_konkurs", out var sAtgm), "BTR-90 Konkurs persisted");
            AssertEx.Equal((byte)180, sPkt[10], "PKT 180");
            AssertEx.Equal((byte)20, sAg[10], "AG-17 20");
            AssertEx.Equal((byte)3, sAtgm[10], "Konkurs 3");
        }

        private static void TestBtr60AndVodnikKpvtTwoWaySwitchPreservesAmmo()
        {
            using var temp = new TempDirectoryScope("btr60-vodnik-kpvt");
            var host = new RecordingHost(temp.DirectoryPath);
            var config = VehicleMultiWeaponConfig.CreateDefault();
            var repo = new VehicleWeaponStateRepository(temp.DirectoryPath);
            repo.Load(host);

            var adapter = new FakeTurretEquipmentAdapter();
            adapter.RegisterAsset(new FakeWeaponAsset(12345, Guid.Empty, 18056, defaultAmmo: 50, defaultFiremode: FiremodeAuto));
            adapter.RegisterAsset(new FakeWeaponAsset(49420, Guid.Empty, 28026, defaultAmmo: 250, defaultFiremode: FiremodeAuto));
            adapter.RegisterAsset(new FakeWeaponAsset(49410, Guid.Empty, 28026, defaultAmmo: 250, defaultFiremode: FiremodeAuto));

            var coordinator = new VehicleMultiWeaponCoordinator(config, repo, adapter, host);

            // BTR-60PB
            var btr60 = new FakeVehicle(4002, Btr60Id, Btr60Guid);
            btr60.Seats[0] = new FakeVehicleSeat(0, 0, Array.Empty<byte>());
            btr60.Seats[1] = new FakeVehicleSeat(1, 12345, FakeWeaponAsset.CreateWeaponState(18056, 50, FiremodeAuto));
            adapter.AddVehicle(btr60);

            var gunner = adapter.AddPlayer(GunnerA);
            adapter.SimulateVanillaEnterSeat(GunnerA, 4002, 1);
            coordinator.OnPassengerEntered(GunnerA, 4002, Btr60Id, Btr60Guid, 1);
            gunner.EquipmentState[10] = 32;
            coordinator.OnFixedTick(0.02f);

            adapter.SimulatePressV(GunnerA, newFiremode: FiremodeSemi);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49420, gunner.EquippedItemId, "BTR-60PB switches to Coax PKT 49420");
            gunner.EquipmentState[10] = 200;
            coordinator.OnFixedTick(0.02f);

            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(GunnerA, newFiremode: FiremodeSemi);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)12345, gunner.EquippedItemId, "BTR-60PB wraps back to KPVT 12345");
            AssertEx.Equal((byte)32, gunner.EquipmentState[10], "BTR-60PB KPVT preserved 32 rounds");
            coordinator.OnBeforePassengerLeaveOrSwap(GunnerA);
            coordinator.OnPassengerRemoved(GunnerA, 4002, 1);

            // Vodnik KPVT
            var vodnik = new FakeVehicle(4003, VodnikKpvtId, VodnikKpvtGuid);
            vodnik.Seats[0] = new FakeVehicleSeat(0, 0, Array.Empty<byte>());
            vodnik.Seats[1] = new FakeVehicleSeat(1, 12345, FakeWeaponAsset.CreateWeaponState(18056, 50, FiremodeAuto));
            adapter.AddVehicle(vodnik);

            adapter.NowMilliseconds += 600;
            adapter.SimulateVanillaEnterSeat(GunnerA, 4003, 1);
            coordinator.OnPassengerEntered(GunnerA, 4003, VodnikKpvtId, VodnikKpvtGuid, 1);
            adapter.SimulatePressV(GunnerA, newFiremode: FiremodeSemi);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49420, gunner.EquippedItemId, "Vodnik KPVT switches to Coax PKT 49420");
        }
    }
}
