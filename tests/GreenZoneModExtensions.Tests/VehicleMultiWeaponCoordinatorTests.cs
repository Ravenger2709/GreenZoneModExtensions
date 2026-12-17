using System;
using System.IO;
using GreenZone.ModExtensions.Modules.VehicleMultiWeapon;

namespace GreenZone.ModExtensions.Tests
{
    internal static class VehicleMultiWeaponCoordinatorTests
    {
        private const ulong PlayerA = 76561198000000101UL;
        private const ulong PlayerB = 76561198000000102UL;

        private static readonly Guid BrdmGuid = Guid.Parse("78eff58bc0de4a43b80a5d974c8f74dc");
        private static readonly Guid VodnikGuid = Guid.Parse("86300534db494860af3773e2c58528b3");

        public static void RunAll()
        {
            TestBrdm2SwitchCycleAndBackportSafety();
            TestVodnikBppuAndMi24PPilotSeat0();
            TestThreeWeaponCustomProfileAndItemGuidResolution();
            TestEntryNormalizesNonDefaultFiremode();
            TestCooldownAntiSpamPreventsPrematureAndDelayedSwitch();
            TestBusyGuardDelaysSwitchUntilIdle();
            TestExitReentryAndSimulatedRestartPersistence();
            TestSeatSwapBetweenTwoConfiguredTurretsHasZeroCrossSeatBleed();
            TestDeathAndDisconnectPreserveSecondaryAmmo();
            TestVehicleExplosionDestructionAndPeriodicOrphanGc();
            TestHotReloadReconcilesSeatedGunnerWithoutRedundantEquip();
            TestMissingSecondaryAssetFailsSafely();
            TestMultipleVehicleInstancesAreStrictlyIsolated();
            TestUnconfiguredSeatNullPlayerRemovalAndStaleOccupantReplacement();
        }

        private static (FakeTurretEquipmentAdapter Adapter, VehicleWeaponStateRepository Repo, VehicleMultiWeaponCoordinator Coordinator, RecordingHost Host)
            CreateStandardHarness(string pluginDir, VehicleMultiWeaponConfig customConfig = null)
        {
            var host = new RecordingHost(pluginDir);
            var config = customConfig ?? VehicleMultiWeaponConfig.CreateDefault();
            var repo = new VehicleWeaponStateRepository(pluginDir);
            repo.Load(host);

            var adapter = new FakeTurretEquipmentAdapter();
            // Register default GreenZone vehicle weapons:
            adapter.RegisterAsset(new FakeWeaponAsset(12345, Guid.Empty, defaultMagazineId: 12346, defaultAmmo: 50, defaultFiremode: 2));  // BRDM KPVT
            adapter.RegisterAsset(new FakeWeaponAsset(49410, Guid.Empty, defaultMagazineId: 49420, defaultAmmo: 250, defaultFiremode: 2)); // BRDM PKT
            adapter.RegisterAsset(new FakeWeaponAsset(15455, Guid.Empty, defaultMagazineId: 15456, defaultAmmo: 100, defaultFiremode: 2)); // Vodnik 2A42
            adapter.RegisterAsset(new FakeWeaponAsset(49411, Guid.Empty, defaultMagazineId: 49420, defaultAmmo: 250, defaultFiremode: 2)); // Vodnik PKT
            adapter.RegisterAsset(new FakeWeaponAsset(55830, Guid.Empty, defaultMagazineId: 55831, defaultAmmo: 150, defaultFiremode: 2)); // Mi-24P GSh-30-2K
            adapter.RegisterAsset(new FakeWeaponAsset(55832, Guid.Empty, defaultMagazineId: 55833, defaultAmmo: 64, defaultFiremode: 2));  // Mi-24P S-5 NAR

            var coordinator = new VehicleMultiWeaponCoordinator(config, repo, adapter, host);
            return (adapter, repo, coordinator, host);
        }

        private static FakeVehicle CreateBrdm2(FakeTurretEquipmentAdapter adapter, uint instanceId, byte kpvtAmmo = 50, byte kpvtFiremode = 2)
        {
            var vehicle = new FakeVehicle(instanceId, 4401, BrdmGuid);
            vehicle.Seats[0] = new FakeVehicleSeat(0, stockTurretItemId: 0, passengerState: null);
            vehicle.Seats[1] = new FakeVehicleSeat(1, stockTurretItemId: 12345, FakeWeaponAsset.CreateWeaponState(12346, kpvtAmmo, kpvtFiremode));
            return adapter.AddVehicle(vehicle);
        }

        private static void TestBrdm2SwitchCycleAndBackportSafety()
        {
            using var temp = new TempDirectoryScope("brdm2-cycle");
            var (adapter, repo, coordinator, _) = CreateStandardHarness(temp.DirectoryPath);

            var brdm = CreateBrdm2(adapter, instanceId: 100, kpvtAmmo: 50);
            var player = adapter.AddPlayer(PlayerA);

            adapter.SimulateVanillaEnterSeat(PlayerA, 100, 1);
            coordinator.OnPassengerEntered(PlayerA, 100, 4401, BrdmGuid, 1);
            AssertEx.Equal(1, coordinator.ActiveGunnerCount, "BRDM gunner tracked");
            AssertEx.Equal((ushort)12345, player.EquippedItemId, "initial slot 0 is KPVT");

            // Fire 15 rounds of KPVT (50 -> 35).
            player.EquipmentState[10] = 35;
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((byte)35, brdm.Seats[1].PassengerState[10], "KPVT ammo updated in passenger.state");
            AssertEx.Require(!repo.IsDirty, "slot-0-only shooting must not dirty secondary state repo");

            // Press V -> Unturned changes state[11] to SEMI (1).
            adapter.SimulatePressV(PlayerA, newFiremode: 1);
            coordinator.OnFixedTick(0.02f);

            AssertEx.Equal((ushort)49410, player.EquippedItemId, "must switch to BRDM coax PKT (49410)");
            AssertEx.Equal((byte)250, player.EquipmentState[10], "PKT initialized with default 250 ammo");
            AssertEx.Equal((byte)2, player.EquipmentState[11], "PKT equipped in AUTO (2)");
            AssertEx.Require(!ReferenceEquals(player.EquipmentState, brdm.Seats[1].PassengerState), "PKT buffer must NEVER alias passenger.state");

            // Verify Slot 0 (KPVT) in passenger.state was restored to AUTO and untouched by PKT!
            AssertEx.Equal((ushort)12346, BitConverter.ToUInt16(brdm.Seats[1].PassengerState, 8), "passenger.state mag must stay KPVT (12346)");
            AssertEx.Equal((byte)35, brdm.Seats[1].PassengerState[10], "passenger.state ammo must stay KPVT 35");
            AssertEx.Equal((byte)2, brdm.Seats[1].PassengerState[11], "passenger.state firemode must be restored to AUTO (2)");

            // Fire 70 rounds of PKT (250 -> 180) and reload a fresh box (mag 49421, 200 rounds).
            player.EquipmentState[10] = 180;
            coordinator.OnFixedTick(0.02f);
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)49421), 0, player.EquipmentState, 8, 2);
            player.EquipmentState[10] = 200;
            coordinator.OnFixedTick(0.02f);

            // CRITICAL BACKPORT SAFETY CHECK: passenger.state MUST STILL hold KPVT (12346, 35 rounds)!
            AssertEx.Equal((ushort)12346, BitConverter.ToUInt16(brdm.Seats[1].PassengerState, 8), "PKT reload must NEVER overwrite passenger.state magazine");
            AssertEx.Equal((byte)35, brdm.Seats[1].PassengerState[10], "PKT firing/reloading must NEVER overwrite passenger.state ammo");

            // Wait past cooldown (550ms) and press V -> switch back to KPVT.
            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(PlayerA, newFiremode: 1);
            coordinator.OnFixedTick(0.02f);

            AssertEx.Equal((ushort)12345, player.EquippedItemId, "second V press must return to KPVT (12345)");
            AssertEx.Equal((ushort)12346, BitConverter.ToUInt16(player.EquipmentState, 8), "KPVT mag preserved");
            AssertEx.Equal((byte)35, player.EquipmentState[10], "KPVT ammo 35 preserved");
            AssertEx.Equal((byte)2, player.EquipmentState[11], "KPVT firemode is AUTO (2)");

            // Verify PKT's reloaded state (mag 49421, ammo 200, firemode AUTO) is stored in repository!
            AssertEx.Require(repo.TryGetSecondarySlotState(new VehicleSeatKey(100, 1), "coax_pkt", out var savedPkt), "PKT state saved in repo");
            AssertEx.Equal((ushort)49421, BitConverter.ToUInt16(savedPkt, 8), "saved PKT mag ID preserved");
            AssertEx.Equal((byte)200, savedPkt[10], "saved PKT ammo preserved");
            AssertEx.Equal((byte)2, savedPkt[11], "saved PKT firemode restored to AUTO (2)");
        }

        private static void TestVodnikBppuAndMi24PPilotSeat0()
        {
            using var temp = new TempDirectoryScope("vodnik-mi24");
            var (adapter, _, coordinator, _) = CreateStandardHarness(temp.DirectoryPath);

            // Vodnik BPPU (matched by GUID, seat 1)
            var vodnik = new FakeVehicle(200, 401, VodnikGuid);
            vodnik.Seats[1] = new FakeVehicleSeat(1, 15455, FakeWeaponAsset.CreateWeaponState(15456, 100));
            adapter.AddVehicle(vodnik);
            var gunner = adapter.AddPlayer(PlayerA);

            adapter.SimulateVanillaEnterSeat(PlayerA, 200, 1);
            coordinator.OnPassengerEntered(PlayerA, 200, 401, VodnikGuid, 1);
            adapter.SimulatePressV(PlayerA, 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49411, gunner.EquippedItemId, "Vodnik switches 2A42 -> coax_pkt (49411)");

            // Mi-24P Hind-F Pilot (Seat 0, matched by legacy vehicleId 12003 with empty GUID)
            var mi24 = new FakeVehicle(201, 12003, Guid.NewGuid());
            mi24.Seats[0] = new FakeVehicleSeat(0, 55830, FakeWeaponAsset.CreateWeaponState(55831, 150));
            adapter.AddVehicle(mi24);
            var pilot = adapter.AddPlayer(PlayerB);

            adapter.SimulateVanillaEnterSeat(PlayerB, 201, 0);
            coordinator.OnPassengerEntered(PlayerB, 201, 12003, mi24.VehicleGuid, 0);
            AssertEx.Equal((ushort)55830, pilot.EquippedItemId, "Mi-24P pilot starts on GSh-30-2K (55830)");

            adapter.SimulatePressV(PlayerB, 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)55832, pilot.EquippedItemId, "Mi-24P pilot switches to S-5 NAR (55832)");
            AssertEx.Equal((byte)64, pilot.EquipmentState[10], "S-5 NAR initialized with 64 rockets");
            pilot.EquipmentState[10] = 48; // fire 16 rockets

            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(PlayerB, 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)55830, pilot.EquippedItemId, "Mi-24P pilot returns to GSh-30-2K (55830)");
            AssertEx.Equal((byte)150, pilot.EquipmentState[10], "GSh-30-2K ammo untouched");

            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(PlayerB, 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)55832, pilot.EquippedItemId, "Mi-24P pilot switches back to S-5 NAR");
            AssertEx.Equal((byte)48, pilot.EquipmentState[10], "S-5 NAR remembers 48 remaining rockets");
        }

        private static void TestThreeWeaponCustomProfileAndItemGuidResolution()
        {
            using var temp = new TempDirectoryScope("three-weapons");
            var slot2Guid = Guid.Parse("cccccccc-1111-2222-3333-444444444444");
            var customConfig = new VehicleMultiWeaponConfig
            {
                Profiles =
                {
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "bmp3_triple",
                        Enabled = true,
                        VehicleId = 8801,
                        SeatIndex = 1,
                        Weapons =
                        {
                            new WeaponSlotConfig { SlotKey = "cannon_100", ItemId = 61000, DefaultFiremode = 1, SwitchCooldownMs = 300 },
                            new WeaponSlotConfig { SlotKey = "autocannon_30", ItemId = 61001, DefaultFiremode = 2, SwitchCooldownMs = 300 },
                            new WeaponSlotConfig { SlotKey = "coax_guid", ItemId = 0, ItemGuid = slot2Guid.ToString("N"), DefaultFiremode = 2, SwitchCooldownMs = 300 }
                        }
                    }
                }
            };

            var (adapter, _, coordinator, _) = CreateStandardHarness(temp.DirectoryPath, customConfig);
            adapter.RegisterAsset(new FakeWeaponAsset(61000, Guid.Empty, 61010, 20, defaultFiremode: 1));
            adapter.RegisterAsset(new FakeWeaponAsset(61001, Guid.Empty, 61011, 200, defaultFiremode: 2));
            adapter.RegisterAsset(new FakeWeaponAsset(61002, slot2Guid, 61012, 250, defaultFiremode: 2));

            var bmp = new FakeVehicle(300, 8801, Guid.Empty);
            bmp.Seats[1] = new FakeVehicleSeat(1, 61000, FakeWeaponAsset.CreateWeaponState(61010, 20, firemode: 1));
            adapter.AddVehicle(bmp);
            var player = adapter.AddPlayer(PlayerA);

            adapter.SimulateVanillaEnterSeat(PlayerA, 300, 1);
            coordinator.OnPassengerEntered(PlayerA, 300, 8801, Guid.Empty, 1);

            // Slot 0 -> Slot 1
            adapter.SimulatePressV(PlayerA, newFiremode: 0);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)61001, player.EquippedItemId, "slot 0 -> slot 1");
            player.EquipmentState[10] = 175;

            // Slot 1 -> Slot 2 (resolved strictly via itemGuid!)
            adapter.NowMilliseconds += 350;
            adapter.SimulatePressV(PlayerA, newFiremode: 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)61002, player.EquippedItemId, "slot 1 -> slot 2 resolved by itemGuid");
            player.EquipmentState[10] = 220;

            // Slot 2 -> Slot 0
            adapter.NowMilliseconds += 350;
            adapter.SimulatePressV(PlayerA, newFiremode: 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)61000, player.EquippedItemId, "slot 2 -> slot 0 wrap-around");
            AssertEx.Equal((byte)1, player.EquipmentState[11], "slot 0 custom defaultFiremode SEMI (1) restored");
            AssertEx.Equal((byte)20, bmp.Seats[1].PassengerState[10], "slot 0 ammo untouched");
        }

        private static void TestEntryNormalizesNonDefaultFiremode()
        {
            using var temp = new TempDirectoryScope("entry-firemode");
            var (adapter, _, coordinator, _) = CreateStandardHarness(temp.DirectoryPath);

            // Vehicle spawned/saved with firemode = SEMI (1) instead of AUTO (2).
            var brdm = CreateBrdm2(adapter, instanceId: 101, kpvtAmmo: 40, kpvtFiremode: 1);
            var player = adapter.AddPlayer(PlayerA);

            adapter.SimulateVanillaEnterSeat(PlayerA, 101, 1);
            coordinator.OnPassengerEntered(PlayerA, 101, 4401, BrdmGuid, 1);

            AssertEx.Equal((byte)2, player.EquipmentState[11], "entry must normalize slot 0 firemode to AUTO (2)");
            AssertEx.Equal((byte)2, brdm.Seats[1].PassengerState[11], "passenger.state firemode normalized to AUTO (2)");
            AssertEx.Equal(1, adapter.SendUpdateStateCalls.Count, "SendUpdateState must broadcast normalized firemode");

            // Next tick must NOT falsely trigger a weapon switch!
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)12345, player.EquippedItemId, "no phantom switch after firemode normalization");
        }

        private static void TestCooldownAntiSpamPreventsPrematureAndDelayedSwitch()
        {
            using var temp = new TempDirectoryScope("cooldown");
            var (adapter, _, coordinator, _) = CreateStandardHarness(temp.DirectoryPath);

            CreateBrdm2(adapter, instanceId: 102);
            var player = adapter.AddPlayer(PlayerA);

            adapter.SimulateVanillaEnterSeat(PlayerA, 102, 1);
            coordinator.OnPassengerEntered(PlayerA, 102, 4401, BrdmGuid, 1);

            // First switch succeeds immediately (KPVT -> PKT).
            adapter.SimulatePressV(PlayerA, 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49410, player.EquippedItemId, "initial switch to PKT");

            // Press V after only 200ms (< 550ms cooldown): MUST be blocked and firemode restored!
            adapter.NowMilliseconds += 200;
            adapter.SimulatePressV(PlayerA, 1);
            coordinator.OnFixedTick(0.02f);

            AssertEx.Equal((ushort)49410, player.EquippedItemId, "premature V press must NOT switch weapon");
            AssertEx.Equal((byte)2, player.EquipmentState[11], "blocked V press must restore firemode to AUTO (2)");
            AssertEx.Equal(1, adapter.SendUpdateStateCalls.Count, "blocked V press must call SendUpdateState");

            // Advance past 550ms without pressing V again -> must NOT trigger delayed phantom switch!
            adapter.NowMilliseconds += 400;
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49410, player.EquippedItemId, "reverted firemode must not cause delayed switch");

            // Now press V again -> switches back to KPVT!
            adapter.SimulatePressV(PlayerA, 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)12345, player.EquippedItemId, "V press after cooldown must switch back to KPVT");
        }

        private static void TestBusyGuardDelaysSwitchUntilIdle()
        {
            using var temp = new TempDirectoryScope("busy-guard");
            var (adapter, _, coordinator, _) = CreateStandardHarness(temp.DirectoryPath);

            CreateBrdm2(adapter, instanceId: 103);
            var player = adapter.AddPlayer(PlayerA);

            adapter.SimulateVanillaEnterSeat(PlayerA, 103, 1);
            coordinator.OnPassengerEntered(PlayerA, 103, 4401, BrdmGuid, 1);

            player.IsBusy = true;
            adapter.SimulatePressV(PlayerA, 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)12345, player.EquippedItemId, "must not switch while equipment.isBusy == true");

            player.IsBusy = false;
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49410, player.EquippedItemId, "switches once equipment is no longer busy");
        }

        private static void TestExitReentryAndSimulatedRestartPersistence()
        {
            using var temp = new TempDirectoryScope("exit-restart");
            var (adapter, repo, coordinator, host) = CreateStandardHarness(temp.DirectoryPath);

            var brdm = CreateBrdm2(adapter, instanceId: 104, kpvtAmmo: 44);
            var playerA = adapter.AddPlayer(PlayerA);
            var playerB = adapter.AddPlayer(PlayerB);

            // Player A enters, switches to PKT, fires down to 137 rounds, and exits.
            adapter.SimulateVanillaEnterSeat(PlayerA, 104, 1);
            coordinator.OnPassengerEntered(PlayerA, 104, 4401, BrdmGuid, 1);
            adapter.SimulatePressV(PlayerA, 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49410, playerA.EquippedItemId, "Player A on PKT");

            playerA.EquipmentState[10] = 137;
            // Exit immediately (WITHOUT an intermediate FixedTick!) -> verifies exit hooks capture final ammo!
            coordinator.OnBeforePassengerLeaveOrSwap(PlayerA);
            adapter.SimulateVanillaExitSeat(PlayerA, 104, 1);
            coordinator.OnPassengerRemoved(PlayerA, 104, 1);

            AssertEx.Equal(0, coordinator.ActiveGunnerCount, "Player A detached after exit");
            AssertEx.Equal((ushort)12346, BitConverter.ToUInt16(brdm.Seats[1].PassengerState, 8), "passenger.state still pure KPVT");
            AssertEx.Equal((byte)44, brdm.Seats[1].PassengerState[10], "KPVT ammo 44 untouched on exit");

            // Player B enters the same BRDM-2 seat -> must immediately equip PKT with 137 rounds!
            adapter.SimulateVanillaEnterSeat(PlayerB, 104, 1);
            coordinator.OnPassengerEntered(PlayerB, 104, 4401, BrdmGuid, 1);
            AssertEx.Equal((ushort)49410, playerB.EquippedItemId, "Player B inherits active PKT slot");
            AssertEx.Equal((byte)137, playerB.EquipmentState[10], "Player B sees exact 137 PKT rounds");

            // Player B fires down to 92 rounds, then server shuts down plugin!
            playerB.EquipmentState[10] = 92;
            coordinator.Shutdown();
            AssertEx.Require(File.Exists(repo.StateFilePath), "Shutdown must synchronously flush dirty state to disk");

            // Simulate server restart: new repository + new coordinator loaded from disk; Player B re-enters!
            adapter.SimulateVanillaExitSeat(PlayerB, 104, 1);
            var repoAfterRestart = new VehicleWeaponStateRepository(temp.DirectoryPath);
            repoAfterRestart.Load(host);
            var coordinatorAfterRestart = new VehicleMultiWeaponCoordinator(
                VehicleMultiWeaponConfig.CreateDefault(),
                repoAfterRestart,
                adapter,
                host);

            adapter.SimulateVanillaEnterSeat(PlayerB, 104, 1);
            coordinatorAfterRestart.OnPassengerEntered(PlayerB, 104, 4401, BrdmGuid, 1);

            AssertEx.Equal((ushort)49410, playerB.EquippedItemId, "post-restart re-entry restores active PKT slot");
            AssertEx.Equal((byte)92, playerB.EquipmentState[10], "post-restart re-entry restores exact 92 PKT rounds");
            AssertEx.Equal((byte)44, brdm.Seats[1].PassengerState[10], "slot 0 KPVT passenger.state remains completely uncorrupted");
        }

        private static void TestSeatSwapBetweenTwoConfiguredTurretsHasZeroCrossSeatBleed()
        {
            using var temp = new TempDirectoryScope("dual-turret-swap");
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
                        ProfileId = "gunship_seat2",
                        Enabled = true,
                        VehicleId = 7001,
                        SeatIndex = 2,
                        Weapons =
                        {
                            new WeaponSlotConfig { SlotKey = "s2_main", ItemId = 15455 },
                            new WeaponSlotConfig { SlotKey = "s2_aux", ItemId = 49411 }
                        }
                    }
                }
            };

            var (adapter, repo, coordinator, _) = CreateStandardHarness(temp.DirectoryPath, dualConfig);
            var gunship = new FakeVehicle(400, 7001, Guid.Empty);
            gunship.Seats[1] = new FakeVehicleSeat(1, 12345, FakeWeaponAsset.CreateWeaponState(12346, 50));
            gunship.Seats[2] = new FakeVehicleSeat(2, 15455, FakeWeaponAsset.CreateWeaponState(15456, 100));
            adapter.AddVehicle(gunship);

            var player = adapter.AddPlayer(PlayerA);
            adapter.SimulateVanillaEnterSeat(PlayerA, 400, 1);
            coordinator.OnPassengerEntered(PlayerA, 400, 7001, Guid.Empty, 1);

            // Switch Seat 1 to s1_aux (49410) and fire down to 111 rounds.
            adapter.SimulatePressV(PlayerA, 1);
            coordinator.OnFixedTick(0.02f);
            player.EquipmentState[10] = 111;

            // Simulate vanilla swapPlayer directly (even WITHOUT onSwapSeatRequested!) so equipment.state
            // has ALREADY been overwritten with Seat 2's stock 2A42 (ammo=100) before OnPassengerChangedSeats fires!
            adapter.SimulateVanillaSwapSeat(PlayerA, 400, fromSeatIndex: 1, toSeatIndex: 2);
            coordinator.OnPassengerChangedSeats(PlayerA, 400, 7001, Guid.Empty, fromSeatIndex: 1, toSeatIndex: 2);

            // Seat 1's s1_aux MUST retain 111 (from LiveStateBuffer), NOT 100 from Seat 2!
            AssertEx.Require(repo.TryGetSecondarySlotState(new VehicleSeatKey(400, 1), "s1_aux", out var s1Aux), "Seat 1 aux saved");
            AssertEx.Equal((byte)111, s1Aux[10], "Seat 1 aux must NOT be contaminated by Seat 2's equipment.state");
            AssertEx.Equal((ushort)15455, player.EquippedItemId, "Seat 2 now active with stock 2A42");
        }

        private static void TestDeathAndDisconnectPreserveSecondaryAmmo()
        {
            using var temp = new TempDirectoryScope("death-disconnect");
            var (adapter, repo, coordinator, _) = CreateStandardHarness(temp.DirectoryPath);

            CreateBrdm2(adapter, instanceId: 500);
            var playerA = adapter.AddPlayer(PlayerA);
            var playerB = adapter.AddPlayer(PlayerB);

            // Player A switches to PKT, fires to 188, dies.
            adapter.SimulateVanillaEnterSeat(PlayerA, 500, 1);
            coordinator.OnPassengerEntered(PlayerA, 500, 4401, BrdmGuid, 1);
            adapter.SimulatePressV(PlayerA, 1);
            coordinator.OnFixedTick(0.02f);
            playerA.EquipmentState[10] = 188;

            coordinator.OnBeforePassengerLeaveOrSwap(PlayerA); // OnPreDeath
            playerA.IsAlive = false;
            adapter.SimulateVanillaExitSeat(PlayerA, 500, 1);
            coordinator.OnPassengerRemoved(PlayerA, 500, 1);
            coordinator.OnPlayerDied(PlayerA);

            AssertEx.Equal(0, coordinator.ActiveGunnerCount, "dead player detached");
            AssertEx.Require(repo.TryGetSecondarySlotState(new VehicleSeatKey(500, 1), "coax_pkt", out var afterDeath), "saved after death");
            AssertEx.Equal((byte)188, afterDeath[10], "PKT ammo 188 preserved after death");

            // Player B enters, inherits 188, fires to 77, then disconnects abruptly without exit callback!
            adapter.SimulateVanillaEnterSeat(PlayerB, 500, 1);
            coordinator.OnPassengerEntered(PlayerB, 500, 4401, BrdmGuid, 1);
            AssertEx.Equal((byte)188, playerB.EquipmentState[10], "Player B starts at 188");
            playerB.EquipmentState[10] = 77;

            adapter.RemovePlayer(PlayerB);
            coordinator.OnPlayerDisconnected(PlayerB);

            AssertEx.Equal(0, coordinator.ActiveGunnerCount, "disconnected player detached");
            AssertEx.Require(repo.TryGetSecondarySlotState(new VehicleSeatKey(500, 1), "coax_pkt", out var afterDisconnect), "saved after disconnect");
            AssertEx.Equal((byte)77, afterDisconnect[10], "PKT ammo 77 preserved after abrupt disconnect");
        }

        private static void TestVehicleExplosionDestructionAndPeriodicOrphanGc()
        {
            using var temp = new TempDirectoryScope("gc-destroy");
            var cfg = VehicleMultiWeaponConfig.CreateDefault();
            cfg.PersistDebounceSeconds = 2.0f;
            cfg.OrphanCleanupIntervalSeconds = 10.0f;

            var (adapter, repo, coordinator, _) = CreateStandardHarness(temp.DirectoryPath, cfg);
            CreateBrdm2(adapter, instanceId: 601);
            CreateBrdm2(adapter, instanceId: 602);
            var player = adapter.AddPlayer(PlayerA);

            // Create persisted state on vehicle 601 and 602.
            adapter.SimulateVanillaEnterSeat(PlayerA, 601, 1);
            coordinator.OnPassengerEntered(PlayerA, 601, 4401, BrdmGuid, 1);
            adapter.SimulatePressV(PlayerA, 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal(1, repo.SeatRecordCount, "601 tracked in repo");

            // Debounce check: file must NOT be written before 2.0s elapse.
            coordinator.OnFixedTick(1.0f);
            AssertEx.Require(!File.Exists(repo.StateFilePath), "debounced write must wait until PersistDebounceSeconds");
            coordinator.OnFixedTick(1.2f);
            AssertEx.Require(File.Exists(repo.StateFilePath), "debounced write must flush once PersistDebounceSeconds elapses");
            AssertEx.Require(!repo.IsDirty, "IsDirty cleared after debounced save");

            // Explode vehicle 601 -> drops active session and removes 601 from repo!
            coordinator.OnVehicleDestroyed(601);
            AssertEx.Equal(0, coordinator.ActiveGunnerCount, "destroyed vehicle drops active gunner session");
            AssertEx.Equal(0, repo.SeatRecordCount, "destroyed vehicle purged from repo");

            // Inject an orphaned record for non-existent vehicle 999 and a live record for 602.
            repo.SetSecondarySlotState(new VehicleSeatKey(999, 1), "brdm2_gunner", "coax_pkt", FakeWeaponAsset.CreateWeaponState(49420, 55));
            repo.SetSecondarySlotState(new VehicleSeatKey(602, 1), "brdm2_gunner", "coax_pkt", FakeWeaponAsset.CreateWeaponState(49420, 88));

            // While world is NOT yet loaded, orphan GC must NOT run (protects state during startup)!
            adapter.IsWorldLoaded = false;
            coordinator.OnFixedTick(15.0f);
            AssertEx.Equal(2, repo.SeatRecordCount, "orphan GC must NOT prune while IsWorldLoaded == false");

            // Once world IS loaded and OrphanCleanupIntervalSeconds passes, vehicle 999 is pruned while live 602 stays!
            adapter.IsWorldLoaded = true;
            coordinator.OnFixedTick(10.5f);
            AssertEx.Equal(1, repo.SeatRecordCount, "orphan vehicle 999 pruned while live vehicle 602 retained");
            AssertEx.Require(repo.TryGetSecondarySlotState(new VehicleSeatKey(602, 1), "coax_pkt", out _), "live vehicle 602 intact");
        }

        private static void TestHotReloadReconcilesSeatedGunnerWithoutRedundantEquip()
        {
            using var temp = new TempDirectoryScope("hot-reload");
            var (adapter, repo, coordinator1, host) = CreateStandardHarness(temp.DirectoryPath);

            CreateBrdm2(adapter, instanceId: 700);
            var player = adapter.AddPlayer(PlayerA);

            adapter.SimulateVanillaEnterSeat(PlayerA, 700, 1);
            coordinator1.OnPassengerEntered(PlayerA, 700, 4401, BrdmGuid, 1);
            adapter.SimulatePressV(PlayerA, 1);
            coordinator1.OnFixedTick(0.02f);
            player.EquipmentState[10] = 160;
            AssertEx.Equal((ushort)49410, player.EquippedItemId, "player currently holds PKT");

            // Simulate /gzmodext reload while player stays seated with PKT equipped!
            coordinator1.Shutdown();
            var equipCallsBeforeReload = adapter.EquipCalls.Count;

            var repo2 = new VehicleWeaponStateRepository(temp.DirectoryPath);
            repo2.Load(host);
            var coordinator2 = new VehicleMultiWeaponCoordinator(
                VehicleMultiWeaponConfig.CreateDefault(),
                repo2,
                adapter,
                host);
            coordinator2.ReconcileSeatedPassengers();

            AssertEx.Equal(1, coordinator2.ActiveGunnerCount, "seated gunner re-attached on reload");
            AssertEx.Equal(equipCallsBeforeReload, adapter.EquipCalls.Count, "must NOT trigger jarring redundant turretEquipServer when already holding active slot");
            AssertEx.Equal((ushort)49410, player.EquippedItemId, "still holding PKT");

            // Pressing V after reload must seamlessly switch back to KPVT!
            adapter.SimulatePressV(PlayerA, 1);
            coordinator2.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)12345, player.EquippedItemId, "V press after hot-reload switches cleanly to KPVT");
            AssertEx.Require(repo2.TryGetSecondarySlotState(new VehicleSeatKey(700, 1), "coax_pkt", out var saved), "PKT saved");
            AssertEx.Equal((byte)160, saved[10], "PKT ammo 160 preserved across hot-reload");
        }

        private static void TestMissingSecondaryAssetFailsSafely()
        {
            using var temp = new TempDirectoryScope("missing-asset");
            var (adapter, _, coordinator, host) = CreateStandardHarness(temp.DirectoryPath);
            adapter.UnregisterAsset(49410); // Simulate missing mod item for BRDM PKT.

            CreateBrdm2(adapter, instanceId: 800);
            var player = adapter.AddPlayer(PlayerA);

            adapter.SimulateVanillaEnterSeat(PlayerA, 800, 1);
            coordinator.OnPassengerEntered(PlayerA, 800, 4401, BrdmGuid, 1);

            // Press V twice -> both attempts abort cleanly, firemode reverts to AUTO, warning deduplicated to 1.
            adapter.SimulatePressV(PlayerA, 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)12345, player.EquippedItemId, "remains safely on KPVT when secondary asset missing");
            AssertEx.Equal((byte)2, player.EquipmentState[11], "firemode reverted to AUTO (2)");
            AssertEx.Equal(1, adapter.SendUpdateStateCalls.Count, "SendUpdateState called on abort");

            adapter.SimulatePressV(PlayerA, 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal(1, host.Warnings.Count, "missing-asset warning must be deduplicated");
        }

        private static void TestMultipleVehicleInstancesAreStrictlyIsolated()
        {
            using var temp = new TempDirectoryScope("multi-instance");
            var (adapter, _, coordinator, _) = CreateStandardHarness(temp.DirectoryPath);

            CreateBrdm2(adapter, instanceId: 901);
            CreateBrdm2(adapter, instanceId: 902);
            var pA = adapter.AddPlayer(PlayerA);
            var pB = adapter.AddPlayer(PlayerB);

            adapter.SimulateVanillaEnterSeat(PlayerA, 901, 1);
            coordinator.OnPassengerEntered(PlayerA, 901, 4401, BrdmGuid, 1);
            adapter.SimulateVanillaEnterSeat(PlayerB, 902, 1);
            coordinator.OnPassengerEntered(PlayerB, 902, 4401, BrdmGuid, 1);

            // Player A switches BRDM 901 to PKT and shoots to 140; Player B stays on KPVT in BRDM 902.
            adapter.SimulatePressV(PlayerA, 1);
            coordinator.OnFixedTick(0.02f);
            pA.EquipmentState[10] = 140;
            coordinator.OnFixedTick(0.02f);

            AssertEx.Equal((ushort)49410, pA.EquippedItemId, "BRDM 901 switched to PKT");
            AssertEx.Equal((ushort)12345, pB.EquippedItemId, "BRDM 902 remains on KPVT");

            // Player B switches BRDM 902 to PKT -> must get fresh 250 ammo, NOT BRDM 901's 140!
            adapter.SimulatePressV(PlayerB, 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)49410, pB.EquippedItemId, "BRDM 902 switched to PKT");
            AssertEx.Equal((byte)250, pB.EquipmentState[10], "BRDM 902 PKT has independent fresh 250 ammo");
            AssertEx.Equal((byte)140, pA.EquipmentState[10], "BRDM 901 PKT still has 140 ammo");
        }

        private static void TestUnconfiguredSeatNullPlayerRemovalAndStaleOccupantReplacement()
        {
            using var temp = new TempDirectoryScope("edge-cases");
            var (adapter, repo, coordinator, _) = CreateStandardHarness(temp.DirectoryPath);

            var brdm = CreateBrdm2(adapter, instanceId: 950);
            var pA = adapter.AddPlayer(PlayerA);
            var pB = adapter.AddPlayer(PlayerB);

            // Entering unconfigured Seat 0 (driver) must not track or equip.
            adapter.SimulateVanillaEnterSeat(PlayerA, 950, 0);
            coordinator.OnPassengerEntered(PlayerA, 950, 4401, BrdmGuid, 0);
            AssertEx.Equal(0, coordinator.ActiveGunnerCount, "unconfigured seat 0 must not be tracked");
            AssertEx.Equal(0, adapter.EquipCalls.Count, "unconfigured seat must not trigger turretEquipServer");

            // Enter Seat 1, switch to PKT, shoot to 155, then trigger OnPassengerRemoved with null player (playerId = 0).
            adapter.SimulateVanillaEnterSeat(PlayerA, 950, 1);
            coordinator.OnPassengerEntered(PlayerA, 950, 4401, BrdmGuid, 1);
            adapter.SimulatePressV(PlayerA, 1);
            coordinator.OnFixedTick(0.02f);
            pA.EquipmentState[10] = 155;
            adapter.SimulateVanillaExitSeat(PlayerA, 950, 1);
            coordinator.OnPassengerRemoved(playerId: 0, vehicleInstanceId: 950, seatIndex: 1);

            AssertEx.Equal(0, coordinator.ActiveGunnerCount, "null-player OnPassengerRemoved must detach by seat key");
            AssertEx.Require(repo.TryGetSecondarySlotState(new VehicleSeatKey(950, 1), "coax_pkt", out var saved1), "null-player removal preserves PKT state");
            AssertEx.Equal((byte)155, saved1[10], "PKT ammo 155 preserved on null-player removal");

            // Re-enter with Player A, fire to 120, then Player B enters same seat WITHOUT Player A removal event (stale occupant cleanup).
            adapter.SimulateVanillaEnterSeat(PlayerA, 950, 1);
            coordinator.OnPassengerEntered(PlayerA, 950, 4401, BrdmGuid, 1);
            pA.EquipmentState[10] = 120;

            adapter.SimulateVanillaEnterSeat(PlayerB, 950, 1);
            coordinator.OnPassengerEntered(PlayerB, 950, 4401, BrdmGuid, 1);

            AssertEx.Equal(1, coordinator.ActiveGunnerCount, "stale occupant replaced so exactly 1 active gunner tracked");
            AssertEx.Equal((ushort)49410, pB.EquippedItemId, "Player B inherits PKT");
            AssertEx.Equal((byte)120, pB.EquipmentState[10], "Player B inherits exact 120 ammo from replaced stale occupant");

            // Null passenger.state recovery when switching back to Slot 0.
            brdm.Seats[1].PassengerState = null;
            adapter.NowMilliseconds += 600;
            adapter.SimulatePressV(PlayerB, 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal((ushort)12345, pB.EquippedItemId, "null passenger.state recovers cleanly via CreateDefaultWeaponState for Slot 0");
            AssertEx.Require(brdm.Seats[1].PassengerState != null && brdm.Seats[1].PassengerState.Length >= 18, "passenger.state restored for Slot 0");
            AssertEx.Equal((byte)50, brdm.Seats[1].PassengerState[10], "recovered Slot 0 has default 50 KPVT ammo");
        }
    }
}
