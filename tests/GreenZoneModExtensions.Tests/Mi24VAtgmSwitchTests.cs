using System;
using System.IO;
using GreenZone.ModExtensions.Modules.VehicleMultiWeapon;

namespace GreenZone.ModExtensions.Tests
{
    internal static class Mi24VAtgmSwitchTests
    {
        private const ulong OperatorA = 76561198000002401UL;
        private const ulong OperatorB = 76561198000002402UL;
        private const ulong PilotA = 76561198000002403UL;

        private const ushort Mi24VVehicleId = 12004;
        private const ushort Mi24PVehicleId = 12003;

        private const ushort S8NarItemId = 2711;
        private const ushort S8NarMagId = 2712;
        private const ushort YakB127ItemId = 55823;
        private const ushort YakB127MagId = 55824;
        private const ushort Gsh30ItemId = 55830;
        private const ushort Gsh30MagId = 55831;
        private const ushort S5NarItemId = 55832;
        private const ushort S5NarMagId = 55833;
        private const ushort ShturmAtgmItemId = 55834;
        private const ushort ShturmAtgmMagId = 55835;

        private const byte FiremodeSemi = 1;
        private const byte FiremodeAuto = 2;
        private const byte FiremodeBurst = 3;

        private static readonly Guid Mi24VGuid = Guid.Parse("d159d6e497084aec8e7ffbfc40ad7da1");
        private static readonly Guid Mi24PGuid = Guid.Parse("d53eb8fc18b74281a8eb53bb60c990a1");

        public static void RunAll()
        {
            TestMi24VSeat1SwitchCycleMixedFiremodesAndBackportSafety();
            TestMi24VAtgmAmmoPersistsAcrossExitReentryReloadAndRestart();
            TestMi24VHasNoCollisionWithSeat0OrMi24P();
            TestOnFixedTickReconcilesMissedEnterAndSwapWithoutDisruptingActiveSessions();
            TestMi24PPilotAndMi24VGunnerFullRoundTripsPreserveAmmoAndLog();
        }

        private static (FakeTurretEquipmentAdapter Adapter, VehicleWeaponStateRepository Repo, VehicleMultiWeaponCoordinator Coordinator, RecordingHost Host)
            CreateMi24Harness(string pluginDir)
        {
            var host = new RecordingHost(pluginDir);
            var config = VehicleMultiWeaponConfig.CreateDefault();
            var repo = new VehicleWeaponStateRepository(pluginDir);
            repo.Load(host);

            var adapter = new FakeTurretEquipmentAdapter();
            // Intentionally register Shturm asset with raw defaultFiremode=2 to verify coordinator enforces SEMI (1).
            adapter.RegisterAsset(new FakeWeaponAsset(S8NarItemId, Guid.Empty, S8NarMagId, defaultAmmo: 40, defaultFiremode: FiremodeAuto));
            adapter.RegisterAsset(new FakeWeaponAsset(YakB127ItemId, Guid.Empty, YakB127MagId, defaultAmmo: 250, defaultFiremode: FiremodeBurst));
            adapter.RegisterAsset(new FakeWeaponAsset(ShturmAtgmItemId, Guid.Empty, ShturmAtgmMagId, defaultAmmo: 4, defaultFiremode: FiremodeAuto));
            adapter.RegisterAsset(new FakeWeaponAsset(Gsh30ItemId, Guid.Empty, Gsh30MagId, defaultAmmo: 150, defaultFiremode: FiremodeAuto));
            adapter.RegisterAsset(new FakeWeaponAsset(S5NarItemId, Guid.Empty, S5NarMagId, defaultAmmo: 64, defaultFiremode: FiremodeAuto));

            var coordinator = new VehicleMultiWeaponCoordinator(config, repo, adapter, host);
            return (adapter, repo, coordinator, host);
        }

        private static FakeVehicle CreateMi24V(
            FakeTurretEquipmentAdapter adapter,
            uint instanceId,
            byte yakbAmmo = 250,
            byte yakbFiremode = FiremodeBurst,
            Guid? guidOverride = null)
        {
            var vehicle = new FakeVehicle(instanceId, Mi24VVehicleId, guidOverride ?? Mi24VGuid);
            vehicle.Seats[0] = new FakeVehicleSeat(0, S8NarItemId, FakeWeaponAsset.CreateWeaponState(S8NarMagId, 40, FiremodeAuto));
            vehicle.Seats[1] = new FakeVehicleSeat(1, YakB127ItemId, FakeWeaponAsset.CreateWeaponState(YakB127MagId, yakbAmmo, yakbFiremode));
            return adapter.AddVehicle(vehicle);
        }

        private static FakeVehicle CreateMi24P(FakeTurretEquipmentAdapter adapter, uint instanceId, Guid? guidOverride = null)
        {
            var vehicle = new FakeVehicle(instanceId, Mi24PVehicleId, guidOverride ?? Mi24PGuid);
            vehicle.Seats[0] = new FakeVehicleSeat(0, Gsh30ItemId, FakeWeaponAsset.CreateWeaponState(Gsh30MagId, 150, FiremodeAuto));
            vehicle.Seats[1] = new FakeVehicleSeat(1, ShturmAtgmItemId, FakeWeaponAsset.CreateWeaponState(ShturmAtgmMagId, 4, FiremodeSemi));
            return adapter.AddVehicle(vehicle);
        }

        private static void TestMi24VSeat1SwitchCycleMixedFiremodesAndBackportSafety()
        {
            using var temp = new TempDirectoryScope("mi24v-cycle");
            var (adapter, repo, coordinator, _) = CreateMi24Harness(temp.DirectoryPath);

            var mi24v = CreateMi24V(adapter, instanceId: 2401, yakbAmmo: 250, yakbFiremode: FiremodeBurst);
            var gunner = adapter.AddPlayer(OperatorA);

            // 1. Operator enters Seat 1 -> stock YakB-12.7 (55823) enforced to 3-round BURST (3).
            adapter.SimulateVanillaEnterSeat(OperatorA, 2401, seatIndex: 1);
            coordinator.OnPassengerEntered(OperatorA, 2401, Mi24VVehicleId, Mi24VGuid, seatIndex: 1);
            AssertEx.Equal(1, coordinator.ActiveGunnerCount, "Mi-24V Seat 1 operator must be tracked");
            AssertEx.Equal(YakB127ItemId, gunner.EquippedItemId, "initial Mi-24V Seat 1 weapon is YakB-12.7 (55823)");
            AssertEx.Equal(FiremodeBurst, gunner.EquipmentState[11], "YakB-12.7 starts in BURST (3)");

            // Spend 60 rounds of YakB-12.7 (250 -> 190).
            gunner.EquipmentState[10] = 190;
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((byte)190, mi24v.Seats[1].PassengerState[10], "YakB-12.7 ammo synced into passenger.state");
            AssertEx.Require(!repo.IsDirty, "slot-0 YakB firing must not dirty secondary state repository");

            // 2. Press V on YakB (BURST -> AUTO) -> switches to 9M114 Shturm-V (55834) in SEMI (1)!
            adapter.SimulatePressV(OperatorA, newFiremode: FiremodeAuto);
            coordinator.OnFixedTick(0.02f);

            AssertEx.Equal(ShturmAtgmItemId, gunner.EquippedItemId, "V press must switch Mi-24V Seat 1 to Shturm ATGM (55834)");
            AssertEx.Equal(ShturmAtgmMagId, BitConverter.ToUInt16(gunner.EquipmentState, 8), "Shturm initialized with 9M114 container mag (55835)");
            AssertEx.Equal((byte)4, gunner.EquipmentState[10], "Shturm initialized with 4 ATGMs");
            AssertEx.Equal(FiremodeSemi, gunner.EquipmentState[11], "Shturm ATGM must be equipped in SEMI (1) to prevent double-fire");
            AssertEx.Require(!ReferenceEquals(gunner.EquipmentState, mi24v.Seats[1].PassengerState), "Shturm buffer must never alias passenger.state");

            // Slot 0 YakB-12.7 in passenger.state must be restored to BURST (3) and preserved intact.
            AssertEx.Equal(YakB127MagId, BitConverter.ToUInt16(mi24v.Seats[1].PassengerState, 8), "passenger.state mag must stay YakB-12.7 (55824)");
            AssertEx.Equal((byte)190, mi24v.Seats[1].PassengerState[10], "passenger.state ammo must stay 190 YakB rounds");
            AssertEx.Equal(FiremodeBurst, mi24v.Seats[1].PassengerState[11], "passenger.state firemode must be restored to BURST (3)");

            // 3. Fire 2 ATGMs in SEMI (4 -> 3 -> 2).
            gunner.EquipmentState[10] = 3;
            coordinator.OnFixedTick(0.02f);
            gunner.EquipmentState[10] = 2;
            coordinator.OnFixedTick(0.02f);

            AssertEx.Equal(ShturmAtgmItemId, gunner.EquippedItemId, "steady-state firing in SEMI must not trigger switch");
            AssertEx.Equal((byte)190, mi24v.Seats[1].PassengerState[10], "ATGM consumption must never overwrite YakB passenger.state");
            AssertEx.Require(repo.TryGetSecondarySlotState(new VehicleSeatKey(2401, 1), "shturm_atgm", out var midAtgm), "Shturm state persisted in repo");
            AssertEx.Equal((byte)2, midAtgm[10], "Shturm ammo 2 recorded in repo");
            AssertEx.Equal(FiremodeSemi, midAtgm[11], "Shturm firemode stays SEMI (1) in repo");

            // 4. Anti-spam cooldown while in SEMI (1): pressing V after 200ms (< 550ms) reverts state[11] to SEMI (1).
            adapter.NowMilliseconds += 200;
            adapter.SimulatePressV(OperatorA, newFiremode: FiremodeAuto);
            coordinator.OnFixedTick(0.02f);

            AssertEx.Equal(ShturmAtgmItemId, gunner.EquippedItemId, "premature V press inside 550ms cooldown must stay on Shturm");
            AssertEx.Equal(FiremodeSemi, gunner.EquipmentState[11], "blocked V press on Shturm must revert state[11] back to SEMI (1)");
            AssertEx.Equal(1, adapter.SendUpdateStateCalls.Count, "blocked V press on Shturm must call SendUpdateState");

            // Passing cooldown without pressing V again must not cause a delayed switch.
            adapter.NowMilliseconds += 400;
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal(ShturmAtgmItemId, gunner.EquippedItemId, "no phantom delayed switch after cooldown expires");

            // 5. Press V in SEMI -> Unturned changes state[11] to AUTO (2) -> switches back to YakB-12.7 (AUTO)
            //    and resets saved shturm_atgm state[11] back to SEMI (1)!
            adapter.SimulatePressV(OperatorA, newFiremode: FiremodeAuto);
            coordinator.OnFixedTick(0.02f);

            AssertEx.Equal(YakB127ItemId, gunner.EquippedItemId, "V press on Shturm must switch back to YakB-12.7 (55823)");
            AssertEx.Equal(YakB127MagId, BitConverter.ToUInt16(gunner.EquipmentState, 8), "YakB mag (55824) restored");
            AssertEx.Equal((byte)190, gunner.EquipmentState[10], "YakB ammo 190 restored");
            AssertEx.Equal(FiremodeBurst, gunner.EquipmentState[11], "YakB equipped in BURST (3)");

            AssertEx.Require(repo.TryGetSecondarySlotState(new VehicleSeatKey(2401, 1), "shturm_atgm", out var savedAtgm), "Shturm state saved on switch back");
            AssertEx.Equal(ShturmAtgmMagId, BitConverter.ToUInt16(savedAtgm, 8), "saved Shturm mag preserved");
            AssertEx.Equal((byte)2, savedAtgm[10], "saved Shturm ammo 2 preserved");
            AssertEx.Equal(FiremodeSemi, savedAtgm[11], "saved Shturm state[11] must be reset back to SEMI (1), not left in AUTO (2)");

            // 6. Switch V back to Shturm after cooldown -> restores exact 2 remaining ATGMs in SEMI (1).
            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(OperatorA, newFiremode: FiremodeSemi);
            coordinator.OnFixedTick(0.02f);

            AssertEx.Equal(ShturmAtgmItemId, gunner.EquippedItemId, "switching back equips Shturm (55834)");
            AssertEx.Equal((byte)2, gunner.EquipmentState[10], "remaining 2 ATGMs preserved");
            AssertEx.Equal(FiremodeSemi, gunner.EquipmentState[11], "re-equipped Shturm stays in SEMI (1)");
        }

        private static void TestMi24VAtgmAmmoPersistsAcrossExitReentryReloadAndRestart()
        {
            using var temp = new TempDirectoryScope("mi24v-persist");
            var (adapter, repo, coordinator, host) = CreateMi24Harness(temp.DirectoryPath);

            var mi24v = CreateMi24V(adapter, instanceId: 2402, yakbAmmo: 215, yakbFiremode: FiremodeBurst);
            var gunnerA = adapter.AddPlayer(OperatorA);
            var gunnerB = adapter.AddPlayer(OperatorB);

            // Operator A enters Seat 1, switches to Shturm, fires 3 missiles (4 -> 1), and exits immediately without intermediate tick.
            adapter.SimulateVanillaEnterSeat(OperatorA, 2402, seatIndex: 1);
            coordinator.OnPassengerEntered(OperatorA, 2402, Mi24VVehicleId, Mi24VGuid, seatIndex: 1);
            adapter.SimulatePressV(OperatorA, newFiremode: FiremodeSemi);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal(ShturmAtgmItemId, gunnerA.EquippedItemId, "Operator A on Shturm");

            gunnerA.EquipmentState[10] = 1;
            coordinator.OnBeforePassengerLeaveOrSwap(OperatorA);
            adapter.SimulateVanillaExitSeat(OperatorA, 2402, seatIndex: 1);
            coordinator.OnPassengerRemoved(OperatorA, 2402, seatIndex: 1);

            AssertEx.Equal(0, coordinator.ActiveGunnerCount, "Operator A detached on exit");
            AssertEx.Equal(YakB127MagId, BitConverter.ToUInt16(mi24v.Seats[1].PassengerState, 8), "passenger.state remains pure YakB-12.7");
            AssertEx.Equal((byte)215, mi24v.Seats[1].PassengerState[10], "YakB ammo 215 untouched on exit");

            // Operator B enters Seat 1 -> immediately restores active Shturm slot with 1 ATGM in SEMI (1).
            adapter.SimulateVanillaEnterSeat(OperatorB, 2402, seatIndex: 1);
            coordinator.OnPassengerEntered(OperatorB, 2402, Mi24VVehicleId, Mi24VGuid, seatIndex: 1);
            AssertEx.Equal(ShturmAtgmItemId, gunnerB.EquippedItemId, "Operator B inherits active Shturm slot");
            AssertEx.Equal((byte)1, gunnerB.EquipmentState[10], "Operator B sees exact 1 remaining ATGM");
            AssertEx.Equal(FiremodeSemi, gunnerB.EquipmentState[11], "Operator B inherits Shturm in SEMI (1)");

            // Operator B fires last missile (1 -> 0), reloads a fresh 9M114 container (4 missiles), and fires 1 (4 -> 3).
            gunnerB.EquipmentState[10] = 0;
            coordinator.OnFixedTick(0.02f);

            gunnerB.IsBusy = true;
            Buffer.BlockCopy(BitConverter.GetBytes(ShturmAtgmMagId), 0, gunnerB.EquipmentState, 8, 2);
            gunnerB.EquipmentState[10] = 4;
            coordinator.OnFixedTick(0.02f);
            gunnerB.IsBusy = false;
            gunnerB.EquipmentState[10] = 3;
            coordinator.OnFixedTick(0.02f);

            // Simulate /gzmodext reload while Operator B remains seated with Shturm equipped!
            coordinator.Shutdown();
            AssertEx.Require(File.Exists(repo.StateFilePath), "Shutdown must flush Mi-24V Shturm state to disk");
            var equipCallsBeforeHotReload = adapter.EquipCalls.Count;

            var repoAfterHotReload = new VehicleWeaponStateRepository(temp.DirectoryPath);
            repoAfterHotReload.Load(host);
            var coordinatorAfterHotReload = new VehicleMultiWeaponCoordinator(
                VehicleMultiWeaponConfig.CreateDefault(),
                repoAfterHotReload,
                adapter,
                host);
            coordinatorAfterHotReload.ReconcileSeatedPassengers();

            AssertEx.Equal(1, coordinatorAfterHotReload.ActiveGunnerCount, "Operator B reconciled after hot-reload");
            AssertEx.Equal(equipCallsBeforeHotReload, adapter.EquipCalls.Count, "hot-reload must not redundantly re-equip Shturm");
            AssertEx.Equal(ShturmAtgmItemId, gunnerB.EquippedItemId, "Operator B still holds Shturm after hot-reload");
            AssertEx.Equal((byte)3, gunnerB.EquipmentState[10], "reloaded 3 ATGMs intact after hot-reload");
            AssertEx.Equal(FiremodeSemi, gunnerB.EquipmentState[11], "Shturm remains in SEMI (1) after hot-reload");

            // Pressing V after hot-reload switches cleanly to YakB-12.7 (AUTO) while preserving 3 ATGMs (SEMI) on disk.
            adapter.SimulatePressV(OperatorB, newFiremode: FiremodeAuto);
            coordinatorAfterHotReload.OnFixedTick(0.02f);
            AssertEx.Equal(YakB127ItemId, gunnerB.EquippedItemId, "V press after hot-reload returns to YakB-12.7");
            AssertEx.Equal(FiremodeBurst, gunnerB.EquipmentState[11], "YakB-12.7 restored in BURST (3)");
            AssertEx.Equal((byte)215, gunnerB.EquipmentState[10], "YakB-12.7 ammo 215 preserved");

            // Simulate full server restart (Shutdown -> exit -> new repo/coordinator -> re-enter Seat 1 -> V to Shturm).
            coordinatorAfterHotReload.Shutdown();
            adapter.SimulateVanillaExitSeat(OperatorB, 2402, seatIndex: 1);

            var repoAfterRestart = new VehicleWeaponStateRepository(temp.DirectoryPath);
            repoAfterRestart.Load(host);
            var coordinatorAfterRestart = new VehicleMultiWeaponCoordinator(
                VehicleMultiWeaponConfig.CreateDefault(),
                repoAfterRestart,
                adapter,
                host);

            adapter.SimulateVanillaEnterSeat(OperatorA, 2402, seatIndex: 1);
            coordinatorAfterRestart.OnPassengerEntered(OperatorA, 2402, Mi24VVehicleId, Mi24VGuid, seatIndex: 1);
            AssertEx.Equal(YakB127ItemId, gunnerA.EquippedItemId, "post-restart active slot 0 is YakB-12.7");
            AssertEx.Equal(FiremodeBurst, gunnerA.EquipmentState[11], "post-restart YakB-12.7 is BURST (3)");

            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(OperatorA, newFiremode: FiremodeSemi);
            coordinatorAfterRestart.OnFixedTick(0.02f);

            AssertEx.Equal(ShturmAtgmItemId, gunnerA.EquippedItemId, "post-restart V press equips Shturm (55834)");
            AssertEx.Equal((byte)3, gunnerA.EquipmentState[10], "post-restart Shturm remembers reloaded 3 ATGMs");
            AssertEx.Equal(FiremodeSemi, gunnerA.EquipmentState[11], "post-restart Shturm stays in SEMI (1)");
        }

        private static void TestMi24VHasNoCollisionWithSeat0OrMi24P()
        {
            using var temp = new TempDirectoryScope("mi24v-mi24p-isolation");
            var (adapter, _, coordinator, _) = CreateMi24Harness(temp.DirectoryPath);

            var defaultConfig = VehicleMultiWeaponConfig.CreateDefault();

            // Profile matching matrix (both GUID and legacy VehicleId fallback):
            AssertEx.Require(defaultConfig.FindMatchingProfile(Mi24VGuid, Mi24VVehicleId, 0) == null, "Mi-24V Seat 0 (S-8 NAR pilot) must have no switch profile");
            AssertEx.Require(defaultConfig.FindMatchingProfile(Guid.Empty, Mi24VVehicleId, 0) == null, "Mi-24V Seat 0 fallback by ID must have no switch profile");

            var mi24vGunnerByGuid = defaultConfig.FindMatchingProfile(Mi24VGuid, Mi24VVehicleId, 1);
            AssertEx.Require(mi24vGunnerByGuid != null, "Mi-24V Seat 1 must match by GUID");
            AssertEx.Equal("mi24v_gunner", mi24vGunnerByGuid.ProfileId, "Mi-24V Seat 1 matches mi24v_gunner");

            var mi24vGunnerById = defaultConfig.FindMatchingProfile(Guid.Empty, Mi24VVehicleId, 1);
            AssertEx.Require(mi24vGunnerById != null, "Mi-24V Seat 1 must match by legacy ID fallback");
            AssertEx.Equal("mi24v_gunner", mi24vGunnerById.ProfileId, "Mi-24V Seat 1 ID fallback matches mi24v_gunner");

            var mi24pPilotByGuid = defaultConfig.FindMatchingProfile(Mi24PGuid, Mi24PVehicleId, 0);
            AssertEx.Require(mi24pPilotByGuid != null, "Mi-24P Seat 0 must match by GUID");
            AssertEx.Equal("mi24p_pilot", mi24pPilotByGuid.ProfileId, "Mi-24P Seat 0 matches mi24p_pilot");

            AssertEx.Require(defaultConfig.FindMatchingProfile(Mi24PGuid, Mi24PVehicleId, 1) == null, "Mi-24P Seat 1 (stock Shturm only) must NOT collide with mi24v_gunner");
            AssertEx.Require(defaultConfig.FindMatchingProfile(Guid.Empty, Mi24PVehicleId, 1) == null, "Mi-24P Seat 1 fallback by ID must NOT collide with mi24v_gunner");

            // Runtime check: Mi-24V Seat 0 pilot stays strictly on S-8 NAR (2711); Mi-24P Seat 1 gunner stays on stock Shturm (55834);
            // simultaneous Mi-24V Seat 1 and Mi-24P Seat 0 switch independently with zero interference.
            CreateMi24V(adapter, instanceId: 2410);
            CreateMi24P(adapter, instanceId: 2411);

            var pilot = adapter.AddPlayer(PilotA);
            var mi24vGunner = adapter.AddPlayer(OperatorA);
            var mi24pGunner = adapter.AddPlayer(OperatorB);

            // Mi-24V Seat 0 pilot: not tracked, V press does nothing.
            adapter.SimulateVanillaEnterSeat(PilotA, 2410, seatIndex: 0);
            coordinator.OnPassengerEntered(PilotA, 2410, Mi24VVehicleId, Mi24VGuid, seatIndex: 0);
            AssertEx.Equal(0, coordinator.ActiveGunnerCount, "Mi-24V Seat 0 pilot must not be tracked");
            adapter.SimulatePressV(PilotA, newFiremode: FiremodeSemi);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal(S8NarItemId, pilot.EquippedItemId, "Mi-24V Seat 0 pilot remains on S-8 NAR (2711)");

            // Mi-24P Seat 1 operator: not tracked, V press does nothing.
            adapter.SimulateVanillaEnterSeat(OperatorB, 2411, seatIndex: 1);
            coordinator.OnPassengerEntered(OperatorB, 2411, Mi24PVehicleId, Mi24PGuid, seatIndex: 1);
            AssertEx.Equal(0, coordinator.ActiveGunnerCount, "Mi-24P Seat 1 operator must not be tracked");
            adapter.SimulatePressV(OperatorB, newFiremode: FiremodeAuto);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal(ShturmAtgmItemId, mi24pGunner.EquippedItemId, "Mi-24P Seat 1 operator remains strictly on stock Shturm (55834)");

            // Mi-24V Seat 1 operator + Mi-24P Seat 0 pilot simultaneously active: both switch to their own secondary slots.
            adapter.SimulateVanillaEnterSeat(OperatorA, 2410, seatIndex: 1);
            coordinator.OnPassengerEntered(OperatorA, 2410, Mi24VVehicleId, Mi24VGuid, seatIndex: 1);

            adapter.SimulateVanillaExitSeat(PilotA, 2410, seatIndex: 0);
            adapter.SimulateVanillaEnterSeat(PilotA, 2411, seatIndex: 0);
            coordinator.OnPassengerEntered(PilotA, 2411, Mi24PVehicleId, Mi24PGuid, seatIndex: 0);

            AssertEx.Equal(2, coordinator.ActiveGunnerCount, "Mi-24V Seat 1 and Mi-24P Seat 0 tracked simultaneously");

            adapter.SimulatePressV(OperatorA, newFiremode: FiremodeSemi);
            adapter.SimulatePressV(PilotA, newFiremode: FiremodeSemi);
            coordinator.OnFixedTick(0.02f);

            AssertEx.Equal(ShturmAtgmItemId, mi24vGunner.EquippedItemId, "Mi-24V Seat 1 switches to Shturm (55834)");
            AssertEx.Equal(FiremodeSemi, mi24vGunner.EquipmentState[11], "Mi-24V Seat 1 Shturm is in SEMI (1)");
            AssertEx.Equal(S5NarItemId, pilot.EquippedItemId, "Mi-24P Seat 0 switches to S-5 NAR (55832)");
            AssertEx.Equal(FiremodeAuto, pilot.EquipmentState[11], "Mi-24P Seat 0 S-5 NAR is in AUTO (2)");
            AssertEx.Equal(ShturmAtgmItemId, mi24pGunner.EquippedItemId, "Mi-24P Seat 1 remains unaffected on stock Shturm");
        }

        private static void TestOnFixedTickReconcilesMissedEnterAndSwapWithoutDisruptingActiveSessions()
        {
            using var temp = new TempDirectoryScope("mi24-reconcile-tick");
            var (adapter, _, coordinator, host) = CreateMi24Harness(temp.DirectoryPath);

            CreateMi24V(adapter, instanceId: 2420, yakbAmmo: 250, yakbFiremode: FiremodeAuto);
            CreateMi24P(adapter, instanceId: 2421);
            var gunner = adapter.AddPlayer(OperatorA);
            var pilot = adapter.AddPlayer(PilotA);

            // 1. Pilot enters Mi-24P Seat 0 while pendingVehicle mismatch temporarily hides seat occupancy.
            adapter.SimulateVanillaEnterSeat(PilotA, 2421, seatIndex: 0);
            adapter.SimulatePendingVehicleMismatch = true;
            coordinator.OnPassengerEntered(PilotA, 2421, Mi24PVehicleId, Mi24PGuid, seatIndex: 0);
            AssertEx.Equal(0, coordinator.ActiveGunnerCount, "initial OnPassengerEntered returns when snapshot reports !IsInSameVehicleAndSeat");

            // Pending vehicle change applies on next physics tick; periodic 0.5s reconciliation attaches pilot!
            adapter.SimulatePendingVehicleMismatch = false;
            coordinator.OnFixedTick(0.25f);
            AssertEx.Equal(0, coordinator.ActiveGunnerCount, "reconciliation waits for 0.5s interval");
            coordinator.OnFixedTick(0.30f);
            AssertEx.Equal(1, coordinator.ActiveGunnerCount, "OnFixedTick 0.5s reconciliation must recover missed Mi-24P Seat 0 gunner");

            // Pilot switches to S-5 NAR (55832) and fires 10 rockets (64 -> 54).
            adapter.SimulatePressV(PilotA, newFiremode: FiremodeSemi);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal(S5NarItemId, pilot.EquippedItemId, "reconciled Mi-24P pilot switches to S-5 NAR");
            pilot.EquipmentState[10] = 54;
            var equipCallsAfterPilotSwitch = adapter.EquipCalls.Count;

            // 2. Operator swaps from Mi-24V Seat 0 (unconfigured) -> Seat 1 (configured) while pendingVehicle lags.
            adapter.SimulateVanillaEnterSeat(OperatorA, 2420, seatIndex: 0);
            adapter.SimulateVanillaSwapSeat(OperatorA, 2420, fromSeatIndex: 0, toSeatIndex: 1);
            adapter.SimulatePendingVehicleMismatch = true;
            coordinator.OnPassengerChangedSeats(OperatorA, 2420, Mi24VVehicleId, Mi24VGuid, fromSeatIndex: 0, toSeatIndex: 1);
            AssertEx.Equal(1, coordinator.ActiveGunnerCount, "missed swap initially leaves only already-tracked pilot");

            // Clear pendingVehicle mismatch and advance 0.5s -> OperatorA attached WITHOUT disrupting PilotA's active session/cooldown!
            adapter.SimulatePendingVehicleMismatch = false;
            coordinator.OnFixedTick(0.55f);

            AssertEx.Equal(2, coordinator.ActiveGunnerCount, "OnFixedTick reconciliation attaches swapped Mi-24V Seat 1 operator");
            AssertEx.Equal(equipCallsAfterPilotSwitch, adapter.EquipCalls.Count, "reconciliation must NOT re-equip or disrupt already-tracked pilot");
            AssertEx.Equal(S5NarItemId, pilot.EquippedItemId, "pilot stays undisturbed on S-5 NAR");
            AssertEx.Equal((byte)54, pilot.EquipmentState[10], "pilot's 54 remaining rockets preserved across reconciliation");

            // Pilot cooldown must remain intact (pressing V within 200ms after switch is still blocked, proving session wasn't reset!).
            adapter.NowMilliseconds += 200;
            adapter.SimulatePressV(PilotA, newFiremode: FiremodeSemi);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal(S5NarItemId, pilot.EquippedItemId, "reconciliation must not reset active session cooldown");

            // OperatorA's YakB-12.7 was normalized from vanilla AUTO (2) to BURST (3) on reconciliation attach and switches on V!
            AssertEx.Equal(FiremodeBurst, gunner.EquipmentState[11], "reconciled YakB-12.7 normalized to BURST (3)");
            adapter.SimulatePressV(OperatorA, newFiremode: FiremodeAuto);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal(ShturmAtgmItemId, gunner.EquippedItemId, "reconciled Mi-24V Seat 1 operator switches cleanly to Shturm ATGM");
            AssertEx.Require(host.Infos.Count >= 4, "attach and switch Info logs recorded");
        }

        private static void TestMi24PPilotAndMi24VGunnerFullRoundTripsPreserveAmmoAndLog()
        {
            using var temp = new TempDirectoryScope("mi24-full-roundtrips");
            var (adapter, repo, coordinator, host) = CreateMi24Harness(temp.DirectoryPath);

            // Start Mi-24V Seat 1 with raw vanilla AUTO (2) as ItemGunAsset.getState() produces on fresh vehicle spawn!
            var mi24v = CreateMi24V(adapter, instanceId: 2430, yakbAmmo: 250, yakbFiremode: FiremodeAuto);
            var mi24p = CreateMi24P(adapter, instanceId: 2431);
            var gunner = adapter.AddPlayer(OperatorA);
            var pilot = adapter.AddPlayer(PilotA);

            // --- Mi-24V Seat 1 (55823 BURST <-> 55834 SEMI) ---
            adapter.SimulateVanillaEnterSeat(OperatorA, 2430, seatIndex: 1);
            coordinator.OnPassengerEntered(OperatorA, 2430, Mi24VVehicleId, Mi24VGuid, seatIndex: 1);
            AssertEx.Equal(FiremodeBurst, gunner.EquipmentState[11], "fresh Mi-24V YakB normalized from AUTO (2) to BURST (3)");
            AssertEx.Equal(1, adapter.SendUpdateStateCalls.Count, "normalization broadcasts SendUpdateState to sync UseableGun.firemode=3 on client");

            // Fire YakB (250 -> 175), press V (BURST 3 -> AUTO 2) -> Shturm (55834, SEMI 1)
            gunner.EquipmentState[10] = 175;
            coordinator.OnFixedTick(0.02f);
            adapter.SimulatePressV(OperatorA, newFiremode: FiremodeAuto);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal(ShturmAtgmItemId, gunner.EquippedItemId, "Mi-24V V press equips Shturm (55834)");
            AssertEx.Equal(FiremodeSemi, gunner.EquipmentState[11], "Shturm equipped in SEMI (1)");
            AssertEx.Equal((byte)4, gunner.EquipmentState[10], "Shturm starts with 4 missiles");

            // Fire 1 ATGM (4 -> 3), wait cooldown, press V (SEMI 1 -> AUTO 2) -> YakB (55823, BURST 3, 175 rounds)
            gunner.EquipmentState[10] = 3;
            coordinator.OnFixedTick(0.02f);
            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(OperatorA, newFiremode: FiremodeAuto);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal(YakB127ItemId, gunner.EquippedItemId, "Mi-24V returns to YakB-12.7 (55823)");
            AssertEx.Equal(FiremodeBurst, gunner.EquipmentState[11], "YakB restored in BURST (3)");
            AssertEx.Equal((byte)175, gunner.EquipmentState[10], "YakB preserves 175 rounds");
            AssertEx.Equal((byte)175, mi24v.Seats[1].PassengerState[10], "passenger.state holds 175 YakB rounds");

            // Switch back to Shturm -> still 3 missiles in SEMI (1)
            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(OperatorA, newFiremode: FiremodeAuto);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal(ShturmAtgmItemId, gunner.EquippedItemId, "Mi-24V second toggle returns to Shturm");
            AssertEx.Equal((byte)3, gunner.EquipmentState[10], "Shturm preserves 3 remaining ATGMs");
            AssertEx.Equal(FiremodeSemi, gunner.EquipmentState[11], "Shturm stays SEMI (1)");

            // --- Mi-24P Seat 0 (55830 AUTO <-> 55832 AUTO) ---
            adapter.SimulateVanillaEnterSeat(PilotA, 2431, seatIndex: 0);
            coordinator.OnPassengerEntered(PilotA, 2431, Mi24PVehicleId, Mi24PGuid, seatIndex: 0);
            AssertEx.Equal(Gsh30ItemId, pilot.EquippedItemId, "Mi-24P pilot starts on GSh-30-2K (55830)");
            AssertEx.Equal(FiremodeAuto, pilot.EquipmentState[11], "GSh-30-2K starts in AUTO (2)");

            // Fire GSh-30-2K (150 -> 112), press V (AUTO 2 -> SEMI 1) -> S-5 NAR (55832, AUTO 2, 64 rockets)
            pilot.EquipmentState[10] = 112;
            coordinator.OnFixedTick(0.02f);
            adapter.SimulatePressV(PilotA, newFiremode: FiremodeSemi);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal(S5NarItemId, pilot.EquippedItemId, "Mi-24P V press equips S-5 NAR (55832)");
            AssertEx.Equal(FiremodeAuto, pilot.EquipmentState[11], "S-5 NAR equipped in AUTO (2)");
            AssertEx.Equal((byte)64, pilot.EquipmentState[10], "S-5 NAR starts with 64 rockets");

            // Fire 20 S-5 rockets (64 -> 44), wait cooldown, press V -> GSh-30-2K (55830, AUTO 2, 112 rounds)
            pilot.EquipmentState[10] = 44;
            coordinator.OnFixedTick(0.02f);
            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(PilotA, newFiremode: FiremodeSemi);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal(Gsh30ItemId, pilot.EquippedItemId, "Mi-24P returns to GSh-30-2K (55830)");
            AssertEx.Equal(FiremodeAuto, pilot.EquipmentState[11], "GSh-30-2K restored in AUTO (2)");
            AssertEx.Equal((byte)112, pilot.EquipmentState[10], "GSh-30-2K preserves 112 rounds");
            AssertEx.Equal((byte)112, mi24p.Seats[0].PassengerState[10], "Mi-24P passenger.state holds 112 GSh-30 rounds");

            // Switch back to S-5 NAR -> still 44 rockets
            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(PilotA, newFiremode: FiremodeSemi);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal(S5NarItemId, pilot.EquippedItemId, "Mi-24P second toggle returns to S-5 NAR");
            AssertEx.Equal((byte)44, pilot.EquipmentState[10], "S-5 NAR preserves 44 remaining rockets");
            AssertEx.Require(repo.TryGetSecondarySlotState(new VehicleSeatKey(2431, 0), "s5_nar", out var savedS5) && savedS5[10] == 44, "S-5 NAR persisted in repo");

            // Verify structured attach & switch Info logs were emitted for both helicopters
            AssertEx.Require(host.Infos.Exists(l => l.Message.Contains("mi24v_gunner") && l.Message.Contains("Attached gunner")), "mi24v_gunner attach log recorded");
            AssertEx.Require(host.Infos.Exists(l => l.Message.Contains("mi24v_gunner") && l.Message.Contains("Switched gunner")), "mi24v_gunner switch log recorded");
            AssertEx.Require(host.Infos.Exists(l => l.Message.Contains("mi24p_pilot") && l.Message.Contains("Attached gunner")), "mi24p_pilot attach log recorded");
            AssertEx.Require(host.Infos.Exists(l => l.Message.Contains("mi24p_pilot") && l.Message.Contains("Switched gunner")), "mi24p_pilot switch log recorded");
        }
    }
}
