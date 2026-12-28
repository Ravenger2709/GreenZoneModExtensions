using System;
using GreenZone.ModExtensions.Modules.VehicleMultiWeapon;

namespace GreenZone.ModExtensions.Tests
{
    internal static class TanksMultiWeaponTests
    {
        private const ulong GunnerA = 76561198000007701UL;
        private const ulong CommanderA = 76561198000007702UL;

        private const ushort T34Id = 47717;
        private static readonly Guid T34Guid = Guid.Parse("7b9a41c2f83e4d059a6e1c4b2d803485");
        private const ushort T55Id = 47715;
        private static readonly Guid T55Guid = Guid.Parse("7b9a41c2f83e4d059a6e1c4b2d805501");
        private const ushort T72Id = 47716;
        private static readonly Guid T72Guid = Guid.Parse("7b9a41c2f83e4d059a6e1c4b2d807202");
        private const ushort T90Id = 18995;
        private static readonly Guid T90Guid = Guid.Parse("bed2e2b5e8324bb69840d6d601ad53fa");
        private const ushort M1A2AbramsId = 19002;
        private static readonly Guid M1A2AbramsGuid = Guid.Parse("7cb6137e79c74b0ba0d95a648bf8a0a1");
        private const ushort M1117AsvId = 33043;
        private static readonly Guid M1117AsvGuid = Guid.Parse("7f23df5ab1a049b89a8504edfe18e77e");

        private const byte FiremodeSemi = 1;
        private const byte FiremodeAuto = 2;

        public static void RunAll()
        {
            TestT90GunnerThreeWayAndCommanderTwoWaySwitch();
            TestT34T55T72TwoWayGunnerAndT72CommanderSmokeSwitch();
            TestM1A2AbramsCommanderSmokeAndM1117GunnerSwitch();
        }

        private static void TestT90GunnerThreeWayAndCommanderTwoWaySwitch()
        {
            using var temp = new TempDirectoryScope("t90-multiweapon");
            var host = new RecordingHost(temp.DirectoryPath);
            var config = VehicleMultiWeaponConfig.CreateDefault();
            var repo = new VehicleWeaponStateRepository(temp.DirectoryPath);
            repo.Load(host);

            var adapter = new FakeTurretEquipmentAdapter();
            adapter.RegisterAsset(new FakeWeaponAsset(31016, Guid.Empty, 49539, defaultAmmo: 22, defaultFiremode: FiremodeSemi));
            adapter.RegisterAsset(new FakeWeaponAsset(49429, Guid.Empty, 49541, defaultAmmo: 6, defaultFiremode: FiremodeSemi));
            adapter.RegisterAsset(new FakeWeaponAsset(49430, Guid.Empty, 28026, defaultAmmo: 250, defaultFiremode: FiremodeAuto));
            adapter.RegisterAsset(new FakeWeaponAsset(49431, Guid.Empty, 49542, defaultAmmo: 100, defaultFiremode: FiremodeAuto));
            adapter.RegisterAsset(new FakeWeaponAsset(49432, Guid.Empty, 24201, defaultAmmo: 6, defaultFiremode: FiremodeSemi));

            var coordinator = new VehicleMultiWeaponCoordinator(config, repo, adapter, host);

            var t90 = new FakeVehicle(9001, T90Id, T90Guid);
            t90.Seats[0] = new FakeVehicleSeat(0, 0, Array.Empty<byte>());
            t90.Seats[1] = new FakeVehicleSeat(1, 31016, FakeWeaponAsset.CreateWeaponState(49539, 22, FiremodeSemi));
            t90.Seats[2] = new FakeVehicleSeat(2, 49431, FakeWeaponAsset.CreateWeaponState(49542, 100, FiremodeAuto));
            adapter.AddVehicle(t90);

            var gunner = adapter.AddPlayer(GunnerA);
            var cmdr = adapter.AddPlayer(CommanderA);

            adapter.SimulateVanillaEnterSeat(GunnerA, 9001, 1);
            coordinator.OnPassengerEntered(GunnerA, 9001, T90Id, T90Guid, 1);
            AssertEx.Equal((ushort)31016, gunner.EquippedItemId, "T-90 gunner starts on 125mm 2A46M-2");
            gunner.EquipmentState[10] = 17;
            coordinator.OnFixedTick(0.02f);

            // V #1 -> 9M119M Refleks ATGM (49429)
            adapter.SimulatePressV(GunnerA, newFiremode: FiremodeAuto);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49429, gunner.EquippedItemId, "T-90 V #1 -> 9M119M Refleks ATGM");
            AssertEx.Equal(FiremodeSemi, gunner.EquipmentState[11], "Refleks ATGM enforced SEMI");
            gunner.EquipmentState[10] = 4;
            coordinator.OnFixedTick(0.02f);

            // V #2 -> Coax PKT (49430)
            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(GunnerA, newFiremode: FiremodeAuto);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49430, gunner.EquippedItemId, "T-90 V #2 -> Coax PKT");
            AssertEx.Equal(FiremodeAuto, gunner.EquipmentState[11], "T-90 PKT enforced AUTO");
            gunner.EquipmentState[10] = 195;
            coordinator.OnFixedTick(0.02f);

            // V #3 -> Back to 125mm 2A46M-2 with 17 rounds preserved
            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(GunnerA, newFiremode: FiremodeSemi);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)31016, gunner.EquippedItemId, "T-90 V #3 -> wraps back to 2A46M-2");
            AssertEx.Equal((byte)17, gunner.EquipmentState[10], "T-90 125mm preserved 17 rounds");

            // Commander seat: 12.7mm Kord (49431) <-> 902B Tucha Smoke (49432)
            adapter.SimulateVanillaEnterSeat(CommanderA, 9001, 2);
            coordinator.OnPassengerEntered(CommanderA, 9001, T90Id, T90Guid, 2);
            AssertEx.Equal((ushort)49431, cmdr.EquippedItemId, "T-90 commander starts on 12.7mm Kord");
            cmdr.EquipmentState[10] = 77;
            coordinator.OnFixedTick(0.02f);

            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(CommanderA, newFiremode: FiremodeSemi);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49432, cmdr.EquippedItemId, "T-90 commander V #1 -> 902B Tucha Smoke");
            AssertEx.Equal(FiremodeSemi, cmdr.EquipmentState[11], "Tucha smoke enforced SEMI");

            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(CommanderA, newFiremode: FiremodeAuto);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49431, cmdr.EquippedItemId, "T-90 commander V #2 -> back to 12.7mm Kord");
            AssertEx.Equal((byte)77, cmdr.EquipmentState[10], "T-90 Kord preserved 77 rounds");
        }

        private static void TestT34T55T72TwoWayGunnerAndT72CommanderSmokeSwitch()
        {
            using var temp = new TempDirectoryScope("t34-t55-t72-multiweapon");
            var host = new RecordingHost(temp.DirectoryPath);
            var config = VehicleMultiWeaponConfig.CreateDefault();
            var repo = new VehicleWeaponStateRepository(temp.DirectoryPath);
            repo.Load(host);

            var adapter = new FakeTurretEquipmentAdapter();
            adapter.RegisterAsset(new FakeWeaponAsset(49422, Guid.Empty, 49533, defaultAmmo: 20, defaultFiremode: FiremodeSemi));
            adapter.RegisterAsset(new FakeWeaponAsset(49423, Guid.Empty, 49534, defaultAmmo: 63, defaultFiremode: FiremodeAuto));
            adapter.RegisterAsset(new FakeWeaponAsset(49424, Guid.Empty, 49536, defaultAmmo: 20, defaultFiremode: FiremodeSemi));
            adapter.RegisterAsset(new FakeWeaponAsset(49425, Guid.Empty, 28026, defaultAmmo: 250, defaultFiremode: FiremodeAuto));
            adapter.RegisterAsset(new FakeWeaponAsset(49426, Guid.Empty, 49539, defaultAmmo: 22, defaultFiremode: FiremodeSemi));
            adapter.RegisterAsset(new FakeWeaponAsset(49427, Guid.Empty, 28026, defaultAmmo: 250, defaultFiremode: FiremodeAuto));
            adapter.RegisterAsset(new FakeWeaponAsset(49428, Guid.Empty, 49542, defaultAmmo: 100, defaultFiremode: FiremodeAuto));
            adapter.RegisterAsset(new FakeWeaponAsset(49432, Guid.Empty, 24201, defaultAmmo: 6, defaultFiremode: FiremodeSemi));

            var coordinator = new VehicleMultiWeaponCoordinator(config, repo, adapter, host);

            var t34 = new FakeVehicle(3401, T34Id, T34Guid);
            t34.Seats[1] = new FakeVehicleSeat(1, 49422, FakeWeaponAsset.CreateWeaponState(49533, 20, FiremodeSemi));
            adapter.AddVehicle(t34);

            var t55 = new FakeVehicle(5501, T55Id, T55Guid);
            t55.Seats[1] = new FakeVehicleSeat(1, 49424, FakeWeaponAsset.CreateWeaponState(49536, 20, FiremodeSemi));
            adapter.AddVehicle(t55);

            var t72 = new FakeVehicle(7201, T72Id, T72Guid);
            t72.Seats[1] = new FakeVehicleSeat(1, 49426, FakeWeaponAsset.CreateWeaponState(49539, 22, FiremodeSemi));
            t72.Seats[2] = new FakeVehicleSeat(2, 49428, FakeWeaponAsset.CreateWeaponState(49542, 100, FiremodeAuto));
            adapter.AddVehicle(t72);

            var gunner = adapter.AddPlayer(GunnerA);
            var cmdr = adapter.AddPlayer(CommanderA);

            // T-34-85: 85mm ZiS-S-53 <-> Coax DT
            adapter.SimulateVanillaEnterSeat(GunnerA, 3401, 1);
            coordinator.OnPassengerEntered(GunnerA, 3401, T34Id, T34Guid, 1);
            AssertEx.Equal((ushort)49422, gunner.EquippedItemId, "T-34-85 starts on 85mm ZiS-S-53");
            adapter.SimulatePressV(GunnerA, newFiremode: FiremodeAuto);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49423, gunner.EquippedItemId, "T-34-85 switches to Coax DT (63-rnd)");
            coordinator.OnPassengerRemoved(GunnerA, 3401, 1);

            // T-55: 100mm D-10T2S <-> Coax PKT
            adapter.NowMilliseconds += 600;
            adapter.SimulateVanillaEnterSeat(GunnerA, 5501, 1);
            coordinator.OnPassengerEntered(GunnerA, 5501, T55Id, T55Guid, 1);
            AssertEx.Equal((ushort)49424, gunner.EquippedItemId, "T-55 starts on 100mm D-10T2S");
            adapter.SimulatePressV(GunnerA, newFiremode: FiremodeAuto);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49425, gunner.EquippedItemId, "T-55 switches to Coax PKT");
            coordinator.OnPassengerRemoved(GunnerA, 5501, 1);

            // T-72: Gunner 125mm <-> PKT & Commander NSVT <-> Tucha Smoke
            adapter.NowMilliseconds += 600;
            adapter.SimulateVanillaEnterSeat(GunnerA, 7201, 1);
            coordinator.OnPassengerEntered(GunnerA, 7201, T72Id, T72Guid, 1);
            AssertEx.Equal((ushort)49426, gunner.EquippedItemId, "T-72 starts on 125mm 2A46M");
            adapter.SimulatePressV(GunnerA, newFiremode: FiremodeAuto);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49427, gunner.EquippedItemId, "T-72 switches to Coax PKT");

            adapter.SimulateVanillaEnterSeat(CommanderA, 7201, 2);
            coordinator.OnPassengerEntered(CommanderA, 7201, T72Id, T72Guid, 2);
            AssertEx.Equal((ushort)49428, cmdr.EquippedItemId, "T-72 commander starts on 12.7mm NSVT");
            adapter.SimulatePressV(CommanderA, newFiremode: FiremodeSemi);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49432, cmdr.EquippedItemId, "T-72 commander switches to 902B Tucha Smoke");
            AssertEx.Equal(true, VehicleMultiWeaponConfig.IsTuchaSmokeLauncher(24301), "APC Tucha 24301 fires 6-tube salvo");
            AssertEx.Equal(true, VehicleMultiWeaponConfig.IsTuchaSmokeLauncher(49432), "Tank Tucha 49432 fires 6-tube salvo");
            AssertEx.Equal(false, VehicleMultiWeaponConfig.IsTuchaSmokeLauncher(49428), "NSVT 49428 is not Tucha smoke");
        }

        private static void TestM1A2AbramsCommanderSmokeAndM1117GunnerSwitch()
        {
            using var temp = new TempDirectoryScope("abrams-m1117-multiweapon");
            var host = new RecordingHost(temp.DirectoryPath);
            var config = VehicleMultiWeaponConfig.CreateDefault();
            var repo = new VehicleWeaponStateRepository(temp.DirectoryPath);
            repo.Load(host);

            var adapter = new FakeTurretEquipmentAdapter();
            adapter.RegisterAsset(new FakeWeaponAsset(34703, Guid.Empty, 49542, defaultAmmo: 100, defaultFiremode: FiremodeAuto));
            adapter.RegisterAsset(new FakeWeaponAsset(49712, Guid.Empty, 49542, defaultAmmo: 100, defaultFiremode: FiremodeAuto));
            adapter.RegisterAsset(new FakeWeaponAsset(31019, Guid.Empty, 24201, defaultAmmo: 6, defaultFiremode: FiremodeSemi));
            adapter.RegisterAsset(new FakeWeaponAsset(49704, Guid.Empty, 49568, defaultAmmo: 32, defaultFiremode: FiremodeAuto));

            var coordinator = new VehicleMultiWeaponCoordinator(config, repo, adapter, host);

            // 1. M1A2 SEP Abrams (19002) Commander Seat 2 (F3): M2HB .50cal (34703 Auto) <-> M257 Smoke (31019 Semi)
            var abrams = new FakeVehicle(1900201, M1A2AbramsId, M1A2AbramsGuid);
            abrams.Seats[0] = new FakeVehicleSeat(0, 0, Array.Empty<byte>());
            abrams.Seats[1] = new FakeVehicleSeat(1, 19993, FakeWeaponAsset.CreateWeaponState(49539, 20, FiremodeSemi));
            abrams.Seats[2] = new FakeVehicleSeat(2, 34703, FakeWeaponAsset.CreateWeaponState(49542, 100, FiremodeAuto));
            adapter.AddVehicle(abrams);

            var cmdr = adapter.AddPlayer(CommanderA);
            adapter.SimulateVanillaEnterSeat(CommanderA, 1900201, 2);
            coordinator.OnPassengerEntered(CommanderA, 1900201, M1A2AbramsId, M1A2AbramsGuid, 2);
            AssertEx.Equal((ushort)34703, cmdr.EquippedItemId, "Abrams F3 commander starts on M2HB (34703)");
            cmdr.EquipmentState[10] = 84;
            coordinator.OnFixedTick(0.02f);

            // V #1 (34703 Auto -> Semi) -> M257 Smoke (31019 Semi)
            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(CommanderA, newFiremode: FiremodeSemi);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)31019, cmdr.EquippedItemId, "Abrams F3 V #1 switches to M257 Smoke (31019)");
            AssertEx.Equal(FiremodeSemi, cmdr.EquipmentState[11], "Abrams M257 Smoke enforced SEMI");
            cmdr.EquipmentState[10] = 4;
            coordinator.OnFixedTick(0.02f);

            // V #2 (31019 Semi -> Auto) -> back to M2HB (34703 Auto) with 84 rounds preserved
            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(CommanderA, newFiremode: FiremodeAuto);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)34703, cmdr.EquippedItemId, "Abrams F3 V #2 switches back to M2HB (34703)");
            AssertEx.Equal(FiremodeAuto, cmdr.EquipmentState[11], "Abrams M2HB enforced AUTO");
            AssertEx.Equal((byte)84, cmdr.EquipmentState[10], "Abrams M2HB preserved 84 rounds");

            // 2. M1117 ASV (33043) Gunner Seat 1 (F2): Mk19 40mm (49704 Auto) <-> open M2HB .50cal (49712 Auto)
            var m1117 = new FakeVehicle(3304301, M1117AsvId, M1117AsvGuid);
            m1117.Seats[0] = new FakeVehicleSeat(0, 0, Array.Empty<byte>());
            m1117.Seats[1] = new FakeVehicleSeat(1, 49704, FakeWeaponAsset.CreateWeaponState(49568, 32, FiremodeAuto));
            adapter.AddVehicle(m1117);

            var gunner = adapter.AddPlayer(GunnerA);
            adapter.SimulateVanillaEnterSeat(GunnerA, 3304301, 1);
            coordinator.OnPassengerEntered(GunnerA, 3304301, M1117AsvId, M1117AsvGuid, 1);
            AssertEx.Equal((ushort)49704, gunner.EquippedItemId, "M1117 gunner starts on Mk19 (49704)");
            gunner.EquipmentState[10] = 21;
            coordinator.OnFixedTick(0.02f);

            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(GunnerA, newFiremode: FiremodeSemi);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49712, gunner.EquippedItemId, "M1117 V #1 switches to open M2HB (49712)");
            AssertEx.Equal(FiremodeAuto, gunner.EquipmentState[11], "M1117 M2HB enforced AUTO");
            gunner.EquipmentState[10] = 73;
            coordinator.OnFixedTick(0.02f);

            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(GunnerA, newFiremode: FiremodeSemi);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49704, gunner.EquippedItemId, "M1117 V #2 switches cleanly back to Mk19 (49704)");
            AssertEx.Equal((byte)21, gunner.EquipmentState[10], "M1117 Mk19 preserved 21 grenades");
        }
    }
}
