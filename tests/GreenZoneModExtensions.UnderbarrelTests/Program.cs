using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GreenZone.ModExtensions.Modules.UnderbarrelLauncher;

namespace GreenZoneModExtensions.UnderbarrelTests
{
    public static class Program
    {
        private const ulong PlayerA = 76561198000000001UL;
        private const ulong PlayerB = 76561198000000002UL;

        private const ushort M16RifleId = 49600;
        private const ushort M16LauncherId = 49601;
        private const ushort M406GrenadeId = 49602;
        private const ushort Ak74RifleId = 49610;
        private const ushort Ak74LauncherId = 49611;
        private const ushort Vog25GrenadeId = 49612;

        private const ushort SightAcogId = 13401;
        private const ushort TacticalLaserId = 13402;
        private const ushort BarrelSuppressorId = 13403;
        private const ushort BarrelNewCompId = 13409;
        private const ushort Mag556Id = 13303;
        private const ushort Mag545Id = 13310;
        private const ushort SecondaryPistolId = 97;

        public static int Main()
        {
            var tests = new (string Name, Action Run)[]
            {
                ("ConfigStore_CreatesAndReloadsDefaultGreenZonePairs", TestConfigStoreDefaultsAndReload),
                ("GunAttachmentState_EncodesAndDecodesAll18BytesAccurately", TestGunAttachmentStateBytes),
                ("ToggleCycle_M16A3_M203_WritesJournalBeforeMutationAndPreservesAllState", TestFullToggleCycleM16A3),
                ("ToggleCycle_AK74_GP25_PreservesGrenadeChamberAndClearsAfterFiring", TestFullToggleCycleAk74AndFire),
                ("Cooldown_BlocksRapidSwitchUntilSwitchCooldownMsElapses", TestSwitchCooldown),
                ("AntiDupe_DequipRequest_RevertsToRifleAndKeepsGrenadeInMemory", TestDequipRevertsToRifle),
                ("AntiDupe_DirectSlotSwitch_RevertsPrimaryWithoutDisturbingSecondary", TestSlotSwitchRevertsPrimary),
                ("AntiDupe_DropLauncherRequest_CancelsDropConvertsToRifleAndRefundsGrenade", TestDropLauncherRequest),
                ("AntiDupe_DropRifleWithCachedGrenade_RefundsGrenadeAndClearsCache", TestDropRifleRefundsCachedGrenade),
                ("AntiDupe_DragToStorage_ConvertsStorageItemToRifleAndRefundsGrenade", TestDragToStorageAntiDupe),
                ("AntiDupe_ExternalRemove_ClosesSessionWithoutSpawningDuplicateRifle", TestExternalRemoveNoDupe),
                ("AntiLoss_PlayerDeath_RevertsBeforeLootDropAndDropsGrenadeWhenFull", TestPlayerDeathPreDropRevert),
                ("AntiLoss_PlayerDisconnect_RevertsToRifleAndReturnsGrenadeToInventory", TestPlayerDisconnectRevert),
                ("AntiLoss_PlayerDisconnect_SaveFailureRetainsJournalAndRecoversOnReconnect", TestPlayerDisconnectSaveFailureRetainsJournal),
                ("AntiLoss_PlayerDisconnect_InRifleModeWithCachedGrenadePersistsRefund", TestPlayerDisconnectCachedGrenadePersistsRefund),
                ("Reload_AttachGrenadeRemovesMagFromInventoryWithoutRevertingAndLogs", TestReloadAttachGrenadeFromInventory),
                ("AntiLoss_ModuleShutdown_RevertsAllActivePlayersAndClearsJournal", TestModuleShutdownRevertsAll),
                ("CrashRecovery_ReconnectRestoresRifleSightMagAndLoadedGrenadeFromJournal", TestCrashRecoveryOnReconnect),
                ("CrashRecovery_StaleJournalWithoutLauncherCleansUpWithoutDuping", TestStaleCrashRecoveryNoDupe),
                ("OrphanLauncher_ConvertedSafelyToRifleWithoutCrashing", TestOrphanLauncherCleanup),
                ("FailClosed_AbortsSwitchWhenInventoryReplaceFailsAndRollsBackJournal", TestReplaceFailureRollsBackJournal),
                ("PvEBots_SyntheticPlayersAreCompletelyIgnoredAcrossLifecycle", TestSyntheticPvEBotsAreCompletelyIgnored),
                ("StaticContract_NoHarmonyNoReflectionNoChatSpamAndExactModuleId", TestStaticSourceContract)
            };

            int passed = 0;
            foreach ((string name, Action run) in tests)
            {
                try
                {
                    run();
                    Console.WriteLine($"[PASS] {name}");
                    passed++;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"[FAIL] {name}: {ex}");
                    return 1;
                }
            }

            Console.WriteLine($"All {passed}/{tests.Length} UnderbarrelLauncher tests passed.");
            return 0;
        }

        private static string CreateTempPluginDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "gz-ubgl-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void CleanupDir(string dir)
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }

        private static byte[] MakeSampleRifleState(
            ushort sightId,
            byte sightQ,
            ushort tacticalId,
            byte tacticalQ,
            byte tacticalActive,
            ushort barrelId,
            byte barrelQ,
            ushort magId,
            byte ammo,
            byte magQ,
            byte firemode)
        {
            return new GunAttachmentState(
                sightId, sightQ,
                tacticalId, tacticalQ,
                gripId: 0, gripQuality: 0,
                barrelId, barrelQ,
                magId, ammo, magQ,
                firemode, tacticalActive).ToBytes();
        }

        private static void TestConfigStoreDefaultsAndReload()
        {
            string dir = CreateTempPluginDir();
            try
            {
                var store = new UnderbarrelConfigStore(dir);
                UnderbarrelLauncherConfig cfg = store.LoadOrCreateDefault();

                AssertTrue(File.Exists(store.ConfigPath), "Default config file must be created.");
                AssertTrue(cfg.Enabled, "Default config must be enabled.");
                AssertEqual(2, cfg.Pairs.Count, "Default config must define 2 pairs.");

                UnderbarrelWeaponPairConfig m16 = cfg.Pairs[0];
                AssertEqual(M16RifleId, m16.RifleItemId, "M16 rifleItemId");
                AssertEqual(M16LauncherId, m16.LauncherItemId, "M16 launcherItemId");
                AssertEqual((ushort)4960, m16.GrenadeCaliber, "M16 grenadeCaliber");
                AssertEqual(M406GrenadeId, m16.DefaultGrenadeMagId, "M16 defaultGrenadeMagId");
                AssertEqual((byte)3, m16.TriggerFiremode, "M16 triggerFiremode");
                AssertEqual(450, m16.SwitchCooldownMs, "M16 switchCooldownMs");

                UnderbarrelWeaponPairConfig ak = cfg.Pairs[1];
                AssertEqual(Ak74RifleId, ak.RifleItemId, "AK74 rifleItemId");
                AssertEqual(Ak74LauncherId, ak.LauncherItemId, "AK74 launcherItemId");
                AssertEqual((ushort)4961, ak.GrenadeCaliber, "AK74 grenadeCaliber");
                AssertEqual(Vog25GrenadeId, ak.DefaultGrenadeMagId, "AK74 defaultGrenadeMagId");
                AssertEqual((byte)3, ak.TriggerFiremode, "AK74 triggerFiremode");
                AssertEqual(450, ak.SwitchCooldownMs, "AK74 switchCooldownMs");

                UnderbarrelLauncherConfig reloaded = store.LoadOrCreateDefault();
                AssertEqual(2, reloaded.Pairs.Count, "Reloaded pair count");
                AssertEqual(Ak74LauncherId, reloaded.Pairs[1].LauncherItemId, "Reloaded AK launcher ID");
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestGunAttachmentStateBytes()
        {
            byte[] raw = MakeSampleRifleState(
                SightAcogId, 92,
                TacticalLaserId, 88, 1,
                BarrelSuppressorId, 77,
                Mag556Id, 27, 95,
                GunAttachmentState.FiremodeBurst);

            AssertEqual(18, raw.Length, "Gun state length");
            AssertEqual((byte)(SightAcogId & 0xFF), raw[0], "Sight low byte");
            AssertEqual((byte)(SightAcogId >> 8), raw[1], "Sight high byte");
            AssertEqual((byte)92, raw[13], "Sight quality byte");
            AssertEqual((byte)88, raw[14], "Tactical quality byte");
            AssertEqual((byte)77, raw[16], "Barrel quality byte");
            AssertEqual((byte)27, raw[10], "Ammo byte");
            AssertEqual((byte)3, raw[11], "Firemode byte");
            AssertEqual((byte)1, raw[12], "Tactical active byte");
            AssertEqual((byte)95, raw[17], "Mag quality byte");

            GunAttachmentState decoded = GunAttachmentState.FromBytes(raw);
            byte[] glBytes = GunAttachmentState.BuildLauncherState(decoded, new GrenadeChamberState(M406GrenadeId, 1, 100));
            GunAttachmentState gl = GunAttachmentState.FromBytes(glBytes);

            AssertEqual((ushort)0, gl.SightId, "GL SightId must be 0");
            AssertEqual((byte)0, gl.SightQuality, "GL SightQuality must be 0");
            AssertEqual((ushort)0, gl.GripId, "GL GripId must be 0");
            AssertEqual(TacticalLaserId, gl.TacticalId, "GL preserves TacticalId");
            AssertEqual((byte)88, gl.TacticalQuality, "GL preserves TacticalQuality");
            AssertEqual((byte)1, gl.TacticalActive, "GL preserves TacticalActive");
            AssertEqual(BarrelSuppressorId, gl.BarrelId, "GL preserves BarrelId");
            AssertEqual((byte)77, gl.BarrelQuality, "GL preserves BarrelQuality");
            AssertEqual(M406GrenadeId, gl.MagazineId, "GL injects 40mm mag");
            AssertEqual((byte)1, gl.Ammo, "GL injects 40mm ammo");
            AssertEqual((byte)100, gl.MagazineQuality, "GL injects 40mm quality");
            AssertEqual(GunAttachmentState.FiremodeSemi, gl.Firemode, "GL starts on SEMI");
        }

        private static void TestFullToggleCycleM16A3()
        {
            string dir = CreateTempPluginDir();
            try
            {
                var clock = new FakeClock();
                var adapter = new FakeWeaponInventoryAdapter();
                var host = new FakeModExtensionsHost(dir);
                var module = new UnderbarrelLauncherModule(() => adapter, clock);
                module.Initialize(host);

                string journalPath = Path.Combine(dir, "Data", "underbarrel-recovery-journal.json");
                bool journalExistedBeforeMutation = false;
                adapter.OnBeforeReplaceItem = (sid, fromId, toId) =>
                {
                    if (fromId == M16RifleId && toId == M16LauncherId)
                    {
                        journalExistedBeforeMutation = File.Exists(journalPath) &&
                            File.ReadAllText(journalPath).Contains(sid.ToString());
                    }
                };

                adapter.AddPlayer(PlayerA, fireConnectedEvent: true);
                var primarySlot = new WeaponSlotLocation(0, 0, 0, 0);
                byte[] initialState = MakeSampleRifleState(
                    SightAcogId, 91,
                    TacticalLaserId, 85, 1,
                    BarrelSuppressorId, 64,
                    Mag556Id, 26, 99,
                    GunAttachmentState.FiremodeAuto);

                adapter.PlaceAndEquipWeapon(PlayerA, M16RifleId, 97, initialState, primarySlot);
                module.OnFixedTick(0.02f); // observes AUTO

                // Player presses V -> BURST (3)
                adapter.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeBurst);
                module.OnFixedTick(0.02f);

                AssertTrue(journalExistedBeforeMutation, "Crash-recovery journal MUST be flushed to disk BEFORE inventory mutation!");

                EquippedWeaponSnapshot eqGl = adapter.GetEquippedWeapon(PlayerA);
                AssertTrue(eqGl != null && eqGl.ItemId == M16LauncherId, "Player must now hold M16A3+M203 GL (49601).");
                AssertEqual((byte)97, eqGl.Quality, "Weapon quality preserved");
                GunAttachmentState glState = GunAttachmentState.FromBytes(eqGl.State);
                AssertEqual((ushort)0, glState.SightId, "GL Sight must be 0");
                AssertEqual((byte)0, glState.SightQuality, "GL Sight quality must be 0");
                AssertEqual(TacticalLaserId, glState.TacticalId, "GL keeps tactical");
                AssertEqual(BarrelSuppressorId, glState.BarrelId, "GL keeps barrel");
                AssertEqual((ushort)0, glState.MagazineId, "Fresh GL starts unloaded (0)");
                AssertEqual(GunAttachmentState.FiremodeSemi, glState.Firemode, "GL starts on SEMI");

                // Player loads 40mm M406, turns laser OFF, and swaps barrel attachment while in GL mode
                adapter.SimulateLoadGrenadeInEquippedLauncher(PlayerA, M406GrenadeId, 1, 100);
                adapter.SimulateUpdateTacticalAndBarrelOnEquipped(PlayerA, TacticalLaserId, 85, 0, BarrelNewCompId, 100);
                module.OnFixedTick(0.02f);

                // Advance past 450ms cooldown and press V on GL (SEMI -> AUTO)
                clock.AdvanceMs(500);
                adapter.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeAuto);
                module.OnFixedTick(0.02f);

                EquippedWeaponSnapshot eqRifle = adapter.GetEquippedWeapon(PlayerA);
                AssertTrue(eqRifle != null && eqRifle.ItemId == M16RifleId, "Player must return to M16A3 rifle (49600).");
                GunAttachmentState restored = GunAttachmentState.FromBytes(eqRifle.State);
                AssertEqual(SightAcogId, restored.SightId, "Original rifle Sight restored");
                AssertEqual((byte)91, restored.SightQuality, "Original rifle Sight quality restored");
                AssertEqual(Mag556Id, restored.MagazineId, "Original 5.56 mag restored");
                AssertEqual((byte)26, restored.Ammo, "Original 5.56 ammo count restored");
                AssertEqual((byte)99, restored.MagazineQuality, "Original 5.56 mag quality restored");
                AssertEqual(GunAttachmentState.FiremodeSemi, restored.Firemode, "Restored rifle firemode must be SEMI");
                AssertEqual((byte)0, restored.TacticalActive, "Updated laser OFF state synced back from GL");
                AssertEqual(BarrelNewCompId, restored.BarrelId, "Updated barrel attachment synced back from GL");
                AssertEqual((byte)100, restored.BarrelQuality, "Updated barrel quality synced back from GL");

                // Journal must now have 0 entries
                var verifyJournal = new RecoveryJournalStore(dir);
                AssertEqual(0, verifyJournal.LoadFromDisk(), "Journal must be cleared after clean return to rifle");

                // Switch back to GL -> previously loaded 40mm M406 must still be chambered!
                clock.AdvanceMs(500);
                adapter.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeBurst);
                module.OnFixedTick(0.02f);

                EquippedWeaponSnapshot eqGlAgain = adapter.GetEquippedWeapon(PlayerA);
                AssertEqual(M16LauncherId, eqGlAgain.ItemId, "Back in GL mode");
                GunAttachmentState glAgain = GunAttachmentState.FromBytes(eqGlAgain.State);
                AssertEqual(M406GrenadeId, glAgain.MagazineId, "Previously loaded M406 grenade must be chambered");
                AssertEqual((byte)1, glAgain.Ammo, "Chambered M406 ammo must be 1");

                module.Shutdown();
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestFullToggleCycleAk74AndFire()
        {
            string dir = CreateTempPluginDir();
            try
            {
                var clock = new FakeClock();
                var adapter = new FakeWeaponInventoryAdapter();
                var host = new FakeModExtensionsHost(dir);
                var module = new UnderbarrelLauncherModule(() => adapter, clock);
                module.Initialize(host);

                adapter.AddPlayer(PlayerA, fireConnectedEvent: true);
                var slot = new WeaponSlotLocation(0, 0, 0, 0);
                adapter.PlaceAndEquipWeapon(
                    PlayerA,
                    Ak74RifleId,
                    100,
                    MakeSampleRifleState(SightAcogId, 100, 0, 0, 0, BarrelSuppressorId, 80, Mag545Id, 30, 100, GunAttachmentState.FiremodeSemi),
                    slot);

                adapter.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeBurst);
                module.OnFixedTick(0.02f);
                AssertEqual(Ak74LauncherId, adapter.GetEquippedWeapon(PlayerA).ItemId, "Switched to AK-74+GP-25 GL");

                // Load VOG-25, then fire it!
                adapter.SimulateLoadGrenadeInEquippedLauncher(PlayerA, Vog25GrenadeId, 1, 100);
                module.OnFixedTick(0.02f);
                adapter.SimulateFireEquippedLauncher(PlayerA);
                module.OnFixedTick(0.02f);

                // Toggle back to rifle
                clock.AdvanceMs(500);
                adapter.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeAuto);
                module.OnFixedTick(0.02f);
                AssertEqual(Ak74RifleId, adapter.GetEquippedWeapon(PlayerA).ItemId, "Returned to AK-74 rifle");

                // Toggle to GL again -> must be empty (0 ammo), never duping the fired VOG-25!
                clock.AdvanceMs(500);
                adapter.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeBurst);
                module.OnFixedTick(0.02f);
                GunAttachmentState glState = GunAttachmentState.FromBytes(adapter.GetEquippedWeapon(PlayerA).State);
                AssertEqual((ushort)0, glState.MagazineId, "Fired VOG-25 must NOT reappear");
                AssertEqual((byte)0, glState.Ammo, "Fired VOG-25 ammo must remain 0");

                module.Shutdown();
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestSwitchCooldown()
        {
            string dir = CreateTempPluginDir();
            try
            {
                var clock = new FakeClock();
                var adapter = new FakeWeaponInventoryAdapter();
                var host = new FakeModExtensionsHost(dir);
                var module = new UnderbarrelLauncherModule(() => adapter, clock);
                module.Initialize(host);

                adapter.AddPlayer(PlayerA, fireConnectedEvent: true);
                adapter.PlaceAndEquipWeapon(
                    PlayerA,
                    M16RifleId,
                    100,
                    MakeSampleRifleState(0, 0, 0, 0, 0, 0, 0, Mag556Id, 30, 100, GunAttachmentState.FiremodeAuto),
                    new WeaponSlotLocation(0, 0, 0, 0));

                adapter.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeBurst);
                module.OnFixedTick(0.02f);
                AssertEqual(M16LauncherId, adapter.GetEquippedWeapon(PlayerA).ItemId, "Initial switch succeeds");

                // Immediate spam within 200ms (< 450ms cooldown)
                clock.AdvanceMs(200);
                adapter.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeAuto);
                module.OnFixedTick(0.02f);
                AssertEqual(M16LauncherId, adapter.GetEquippedWeapon(PlayerA).ItemId, "Cooldown must block switch at 200ms");

                // Advance past 450ms -> now switches cleanly
                clock.AdvanceMs(260);
                module.OnFixedTick(0.02f);
                AssertEqual(M16RifleId, adapter.GetEquippedWeapon(PlayerA).ItemId, "Switch executes once cooldown elapses");

                module.Shutdown();
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestDequipRevertsToRifle()
        {
            string dir = CreateTempPluginDir();
            try
            {
                var clock = new FakeClock();
                var adapter = new FakeWeaponInventoryAdapter();
                var host = new FakeModExtensionsHost(dir);
                var module = new UnderbarrelLauncherModule(() => adapter, clock);
                module.Initialize(host);

                adapter.AddPlayer(PlayerA, fireConnectedEvent: true);
                var slot = new WeaponSlotLocation(0, 0, 0, 0);
                adapter.PlaceAndEquipWeapon(
                    PlayerA,
                    M16RifleId,
                    90,
                    MakeSampleRifleState(SightAcogId, 88, 0, 0, 0, 0, 0, Mag556Id, 20, 90, GunAttachmentState.FiremodeAuto),
                    slot);

                adapter.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeBurst);
                module.OnFixedTick(0.02f);
                adapter.SimulateLoadGrenadeInEquippedLauncher(PlayerA, M406GrenadeId, 1, 100);

                adapter.SimulateDequipRequest(PlayerA);

                InventoryItemSnapshot item = adapter.GetItemAtSlot(PlayerA, slot);
                AssertTrue(item != null && item.ItemId == M16RifleId, "Dequip must revert GL -> rifle immediately");
                GunAttachmentState s = GunAttachmentState.FromBytes(item.State);
                AssertEqual(SightAcogId, s.SightId, "Sight restored on dequip");
                AssertEqual(Mag556Id, s.MagazineId, "Mag restored on dequip");
                AssertEqual((byte)20, s.Ammo, "Ammo restored on dequip");

                // Re-equipping rifle and toggling V preserves the loaded 40mm grenade without duping
                adapter.SimulateSwitchToSlot(PlayerA, slot);
                clock.AdvanceMs(500);
                adapter.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeBurst);
                module.OnFixedTick(0.02f);
                GunAttachmentState gl = GunAttachmentState.FromBytes(adapter.GetEquippedWeapon(PlayerA).State);
                AssertEqual(M406GrenadeId, gl.MagazineId, "Grenade preserved across dequip/re-equip");
                AssertEqual((byte)1, gl.Ammo, "Grenade ammo == 1");
                AssertEqual(0, adapter.FindItemsById(PlayerA, M406GrenadeId).Count, "No duplicate grenade spawned in backpack");

                module.Shutdown();
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestSlotSwitchRevertsPrimary()
        {
            string dir = CreateTempPluginDir();
            try
            {
                var clock = new FakeClock();
                var adapter = new FakeWeaponInventoryAdapter();
                var host = new FakeModExtensionsHost(dir);
                var module = new UnderbarrelLauncherModule(() => adapter, clock);
                module.Initialize(host);

                adapter.AddPlayer(PlayerA, fireConnectedEvent: true);
                var primarySlot = new WeaponSlotLocation(0, 0, 0, 0);
                var secondarySlot = new WeaponSlotLocation(1, 0, 0, 0);
                adapter.PlaceItem(PlayerA, SecondaryPistolId, 1, 100, new byte[18], secondarySlot);
                adapter.PlaceAndEquipWeapon(
                    PlayerA,
                    Ak74RifleId,
                    95,
                    MakeSampleRifleState(SightAcogId, 100, 0, 0, 0, 0, 0, Mag545Id, 25, 100, GunAttachmentState.FiremodeAuto),
                    primarySlot);

                adapter.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeBurst);
                module.OnFixedTick(0.02f);
                AssertEqual(Ak74LauncherId, adapter.GetEquippedWeapon(PlayerA).ItemId, "In GP-25 mode");

                // Direct hotkey switch to secondary pistol (slot 1)
                adapter.SimulateSwitchToSlot(PlayerA, secondarySlot);

                AssertEqual(SecondaryPistolId, adapter.GetEquippedWeapon(PlayerA).ItemId, "Secondary pistol stays equipped");
                InventoryItemSnapshot primary = adapter.GetItemAtSlot(PlayerA, primarySlot);
                AssertTrue(primary != null && primary.ItemId == Ak74RifleId, "Primary slot reverted to AK-74 rifle");
                AssertEqual(SightAcogId, GunAttachmentState.FromBytes(primary.State).SightId, "Sight restored on slot switch");

                module.Shutdown();
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestDropLauncherRequest()
        {
            string dir = CreateTempPluginDir();
            try
            {
                var clock = new FakeClock();
                var adapter = new FakeWeaponInventoryAdapter();
                var host = new FakeModExtensionsHost(dir);
                var module = new UnderbarrelLauncherModule(() => adapter, clock);
                module.Initialize(host);

                adapter.AddPlayer(PlayerA, fireConnectedEvent: true);
                var slot = new WeaponSlotLocation(0, 0, 0, 0);
                adapter.PlaceAndEquipWeapon(
                    PlayerA,
                    M16RifleId,
                    95,
                    MakeSampleRifleState(SightAcogId, 90, 0, 0, 0, 0, 0, Mag556Id, 28, 95, GunAttachmentState.FiremodeAuto),
                    slot);

                adapter.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeBurst);
                module.OnFixedTick(0.02f);
                adapter.SimulateLoadGrenadeInEquippedLauncher(PlayerA, M406GrenadeId, 1, 98);

                bool dropped = adapter.SimulateDropRequest(PlayerA, slot);
                AssertFalse(dropped, "Dropping *_gl directly must be cancelled");

                InventoryItemSnapshot slotItem = adapter.GetItemAtSlot(PlayerA, slot);
                AssertTrue(slotItem != null && slotItem.ItemId == M16RifleId, "Slot converted to *_rifle instead of dropping *_gl");
                AssertEqual(SightAcogId, GunAttachmentState.FromBytes(slotItem.State).SightId, "Sight restored");
                AssertEqual(1, adapter.FindItemsById(PlayerA, M406GrenadeId).Count, "Loaded 40mm grenade returned to inventory");
                AssertEqual(0, adapter.GetPlayer(PlayerA).DroppedItems.Count, "No *_gl dropped on the ground");

                module.Shutdown();
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestDropRifleRefundsCachedGrenade()
        {
            string dir = CreateTempPluginDir();
            try
            {
                var clock = new FakeClock();
                var adapter = new FakeWeaponInventoryAdapter();
                var host = new FakeModExtensionsHost(dir);
                var module = new UnderbarrelLauncherModule(() => adapter, clock);
                module.Initialize(host);

                adapter.AddPlayer(PlayerA, fireConnectedEvent: true);
                var slot = new WeaponSlotLocation(0, 0, 0, 0);
                adapter.PlaceAndEquipWeapon(
                    PlayerA,
                    Ak74RifleId,
                    100,
                    MakeSampleRifleState(0, 0, 0, 0, 0, 0, 0, Mag545Id, 30, 100, GunAttachmentState.FiremodeAuto),
                    slot);

                // Load VOG-25 in GL then toggle back to rifle (grenade is now in memory cache)
                adapter.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeBurst);
                module.OnFixedTick(0.02f);
                adapter.SimulateLoadGrenadeInEquippedLauncher(PlayerA, Vog25GrenadeId, 1, 100);
                clock.AdvanceMs(500);
                adapter.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeAuto);
                module.OnFixedTick(0.02f);

                // Now player drops the rifle -> cached VOG-25 must be refunded and cleared (zero ghost round!)
                bool allowed = adapter.SimulateDropRequest(PlayerA, slot);
                AssertTrue(allowed, "Dropping *_rifle must succeed");
                AssertEqual(1, adapter.FindItemsById(PlayerA, Vog25GrenadeId).Count, "Cached VOG-25 refunded to inventory");

                // Equip another fresh AK-74+GP-25 and toggle -> must be EMPTY (no free duped grenade!)
                adapter.PlaceAndEquipWeapon(
                    PlayerA,
                    Ak74RifleId,
                    100,
                    MakeSampleRifleState(0, 0, 0, 0, 0, 0, 0, Mag545Id, 30, 100, GunAttachmentState.FiremodeAuto),
                    slot);
                clock.AdvanceMs(500);
                adapter.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeBurst);
                module.OnFixedTick(0.02f);
                AssertEqual((ushort)0, GunAttachmentState.FromBytes(adapter.GetEquippedWeapon(PlayerA).State).MagazineId, "Fresh rifle GL must be empty");

                module.Shutdown();
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestDragToStorageAntiDupe()
        {
            string dir = CreateTempPluginDir();
            try
            {
                var clock = new FakeClock();
                var adapter = new FakeWeaponInventoryAdapter();
                var host = new FakeModExtensionsHost(dir);
                var module = new UnderbarrelLauncherModule(() => adapter, clock);
                module.Initialize(host);

                adapter.AddPlayer(PlayerA, fireConnectedEvent: true);
                var primarySlot = new WeaponSlotLocation(0, 0, 0, 0);
                var trunkSlot = new WeaponSlotLocation(FakeWeaponInventoryAdapter.StoragePage, 0, 0, 0);
                adapter.PlaceAndEquipWeapon(
                    PlayerA,
                    M16RifleId,
                    92,
                    MakeSampleRifleState(SightAcogId, 85, 0, 0, 0, BarrelSuppressorId, 75, Mag556Id, 19, 92, GunAttachmentState.FiremodeAuto),
                    primarySlot);

                adapter.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeBurst);
                module.OnFixedTick(0.02f);
                adapter.SimulateLoadGrenadeInEquippedLauncher(PlayerA, M406GrenadeId, 1, 100);

                // Drag GL directly into open trunk/storage
                adapter.SimulateDragToStorage(PlayerA, primarySlot, trunkSlot);
                module.OnFixedTick(0.02f);

                InventoryItemSnapshot stored = adapter.GetItemAtSlot(PlayerA, trunkSlot);
                AssertTrue(stored != null && stored.ItemId == M16RifleId, "Storage item must be converted to *_rifle, NEVER *_gl");
                GunAttachmentState storedState = GunAttachmentState.FromBytes(stored.State);
                AssertEqual(SightAcogId, storedState.SightId, "Stored rifle has Sight restored");
                AssertEqual(Mag556Id, storedState.MagazineId, "Stored rifle has 5.56 mag restored");
                AssertEqual((byte)19, storedState.Ammo, "Stored rifle has exact 19 rounds");
                AssertEqual(0, adapter.FindItemsById(PlayerA, M16LauncherId, includeOpenStorage: true).Count, "Zero *_gl anywhere");
                AssertEqual(1, adapter.FindItemsById(PlayerA, M16RifleId, includeOpenStorage: true).Count, "Exactly 1 rifle (no dupe)");
                AssertEqual(1, adapter.FindItemsById(PlayerA, M406GrenadeId).Count, "Loaded 40mm grenade refunded once");

                module.Shutdown();
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestExternalRemoveNoDupe()
        {
            string dir = CreateTempPluginDir();
            try
            {
                var clock = new FakeClock();
                var adapter = new FakeWeaponInventoryAdapter();
                var host = new FakeModExtensionsHost(dir);
                var module = new UnderbarrelLauncherModule(() => adapter, clock);
                module.Initialize(host);

                adapter.AddPlayer(PlayerA, fireConnectedEvent: true);
                var slot = new WeaponSlotLocation(0, 0, 0, 0);
                adapter.PlaceAndEquipWeapon(
                    PlayerA,
                    M16RifleId,
                    100,
                    MakeSampleRifleState(SightAcogId, 100, 0, 0, 0, 0, 0, Mag556Id, 30, 100, GunAttachmentState.FiremodeAuto),
                    slot);

                adapter.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeBurst);
                module.OnFixedTick(0.02f);

                // External plugin deletes the weapon completely
                adapter.SimulateExternalRemove(PlayerA, slot);
                module.OnFixedTick(0.02f);

                AssertEqual(0, adapter.FindItemsById(PlayerA, M16RifleId).Count, "Must NOT spawn duplicate rifle on external delete");
                AssertEqual(0, adapter.FindItemsById(PlayerA, M16LauncherId).Count, "No launcher present");

                var verifyJournal = new RecoveryJournalStore(dir);
                AssertEqual(0, verifyJournal.LoadFromDisk(), "Journal cleaned up");

                module.Shutdown();
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestPlayerDeathPreDropRevert()
        {
            string dir = CreateTempPluginDir();
            try
            {
                var clock = new FakeClock();
                var adapter = new FakeWeaponInventoryAdapter();
                var host = new FakeModExtensionsHost(dir);
                var module = new UnderbarrelLauncherModule(() => adapter, clock);
                module.Initialize(host);

                FakePlayerState p = adapter.AddPlayer(PlayerA, fireConnectedEvent: true);
                p.InventoryFullForGrenades = true;
                var slot = new WeaponSlotLocation(0, 0, 0, 0);
                adapter.PlaceAndEquipWeapon(
                    PlayerA,
                    Ak74RifleId,
                    88,
                    MakeSampleRifleState(SightAcogId, 80, TacticalLaserId, 75, 1, BarrelSuppressorId, 60, Mag545Id, 22, 90, GunAttachmentState.FiremodeAuto),
                    slot);

                adapter.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeBurst);
                module.OnFixedTick(0.02f);
                adapter.SimulateLoadGrenadeInEquippedLauncher(PlayerA, Vog25GrenadeId, 1, 95);

                adapter.SimulateDeath(PlayerA);

                // Loot dropped on death must contain *_rifle (with Sight + 5.45 mag) AND the VOG-25 grenade, NEVER *_gl!
                AssertTrue(p.DroppedItems.All(d => d.ItemId != Ak74LauncherId), "Dead player must NEVER drop *_gl!");
                FakeItemRecord droppedRifle = p.DroppedItems.FirstOrDefault(d => d.ItemId == Ak74RifleId);
                AssertTrue(droppedRifle != null, "Dead player must drop restored AK-74 rifle");
                GunAttachmentState droppedState = GunAttachmentState.FromBytes(droppedRifle.State);
                AssertEqual(SightAcogId, droppedState.SightId, "Dropped rifle keeps Sight");
                AssertEqual(Mag545Id, droppedState.MagazineId, "Dropped rifle keeps 5.45 mag");
                AssertEqual((byte)22, droppedState.Ammo, "Dropped rifle keeps 22 rounds");

                FakeItemRecord droppedGrenade = p.DroppedItems.FirstOrDefault(d => d.ItemId == Vog25GrenadeId);
                AssertTrue(droppedGrenade != null && droppedGrenade.Amount == 1, "Loaded VOG-25 dropped fairly when inv full");

                var verifyJournal = new RecoveryJournalStore(dir);
                AssertEqual(0, verifyJournal.LoadFromDisk(), "Journal cleared on death");

                module.Shutdown();
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestPlayerDisconnectRevert()
        {
            string dir = CreateTempPluginDir();
            try
            {
                var clock = new FakeClock();
                var adapter = new FakeWeaponInventoryAdapter();
                var host = new FakeModExtensionsHost(dir);
                var module = new UnderbarrelLauncherModule(() => adapter, clock);
                module.Initialize(host);

                FakePlayerState p = adapter.AddPlayer(PlayerA, fireConnectedEvent: true);
                var slot = new WeaponSlotLocation(0, 0, 0, 0);
                adapter.PlaceAndEquipWeapon(
                    PlayerA,
                    M16RifleId,
                    100,
                    MakeSampleRifleState(SightAcogId, 100, 0, 0, 0, 0, 0, Mag556Id, 30, 100, GunAttachmentState.FiremodeAuto),
                    slot);

                adapter.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeBurst);
                module.OnFixedTick(0.02f);
                adapter.SimulateLoadGrenadeInEquippedLauncher(PlayerA, M406GrenadeId, 1, 100);

                adapter.SimulateDisconnect(PlayerA);

                // Inspect BOTH in-memory state AND persisted Inventory.dat snapshot after SaveManager ran first!
                AssertTrue(p.Items.Any(i => i.ItemId == M16RifleId), "Rifle restored in memory on disconnect");
                AssertTrue(p.Items.All(i => i.ItemId != M16LauncherId), "No *_gl in memory on disconnect");
                AssertTrue(p.Items.Any(i => i.ItemId == M406GrenadeId && i.Amount == 1), "40mm grenade returned in memory on disconnect");

                AssertTrue(adapter.SaveInventoryCallCount >= 1, "Disconnect must re-save PlayerInventory after SaveManager");
                List<FakeItemRecord> diskItems = adapter.SavedInventoryOnDisk[PlayerA];
                AssertTrue(diskItems.Any(i => i.ItemId == M16RifleId), "Persisted Inventory.dat on disk must contain restored M16A3 rifle");
                AssertTrue(diskItems.All(i => i.ItemId != M16LauncherId), "Persisted Inventory.dat on disk must NEVER retain *_gl");
                AssertTrue(diskItems.Any(i => i.ItemId == M406GrenadeId && i.Amount == 1), "Persisted Inventory.dat on disk must contain refunded M406 grenade");

                var verifyJournal = new RecoveryJournalStore(dir);
                AssertEqual(0, verifyJournal.LoadFromDisk(), "Journal cleared once Inventory.dat re-save succeeds");

                module.Shutdown();
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestPlayerDisconnectSaveFailureRetainsJournal()
        {
            string dir = CreateTempPluginDir();
            try
            {
                // Phase 1: Player disconnects in GL mode, SaveManager already saved *_gl to disk,
                // and plugin's follow-up TrySavePlayerInventory FAILS -> journal MUST be retained!
                var clock1 = new FakeClock();
                var adapter1 = new FakeWeaponInventoryAdapter { ForceSaveFailure = true };
                var host1 = new FakeModExtensionsHost(dir);
                var module1 = new UnderbarrelLauncherModule(() => adapter1, clock1);
                module1.Initialize(host1);

                adapter1.AddPlayer(PlayerA, fireConnectedEvent: true);
                var slot = new WeaponSlotLocation(0, 0, 0, 0);
                adapter1.PlaceAndEquipWeapon(
                    PlayerA,
                    M16RifleId,
                    96,
                    MakeSampleRifleState(SightAcogId, 89, TacticalLaserId, 84, 1, BarrelSuppressorId, 77, Mag556Id, 23, 98, GunAttachmentState.FiremodeAuto),
                    slot);

                adapter1.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeBurst);
                module1.OnFixedTick(0.02f);
                adapter1.SimulateLoadGrenadeInEquippedLauncher(PlayerA, M406GrenadeId, 1, 100);
                module1.OnFixedTick(0.02f);

                adapter1.SimulateDisconnect(PlayerA);

                // Disk Inventory.dat still holds 49601 because ForceSaveFailure blocked re-save!
                List<FakeItemRecord> staleDisk = adapter1.SavedInventoryOnDisk[PlayerA];
                AssertTrue(staleDisk.Any(i => i.ItemId == M16LauncherId), "Simulated stale Inventory.dat holds 49601");

                // CRITICAL: Recovery journal MUST remain on disk so reconnect restores rifle Sight + Mag instead of stripping!
                var verifyJournal = new RecoveryJournalStore(dir);
                AssertEqual(1, verifyJournal.LoadFromDisk(), "Journal MUST be retained when disconnect re-save fails");

                // Phase 2: Player reconnects with stale disk inventory containing 49601 -> full recovery!
                var clock2 = new FakeClock();
                var adapter2 = new FakeWeaponInventoryAdapter();
                var host2 = new FakeModExtensionsHost(dir);
                var module2 = new UnderbarrelLauncherModule(() => adapter2, clock2);
                module2.Initialize(host2);

                adapter2.AddPlayer(PlayerA, fireConnectedEvent: false);
                foreach (FakeItemRecord rec in staleDisk)
                {
                    adapter2.PlaceItem(PlayerA, rec.ItemId, rec.Amount, rec.Quality, rec.State, rec.Slot);
                }

                adapter2.SimulatePlayerConnected(PlayerA);

                InventoryItemSnapshot recovered = adapter2.GetItemAtSlot(PlayerA, slot);
                AssertTrue(recovered != null && recovered.ItemId == M16RifleId, "Reconnect recovered M16A3 rifle from retained journal");
                GunAttachmentState recState = GunAttachmentState.FromBytes(recovered.State);
                AssertEqual(SightAcogId, recState.SightId, "Reconnect restored rifle Sight (not wiped by orphan cleanup)");
                AssertEqual(Mag556Id, recState.MagazineId, "Reconnect restored rifle 5.56 mag (not wiped by orphan cleanup)");
                AssertEqual((byte)23, recState.Ammo, "Reconnect restored exact 23 rifle rounds");
                AssertEqual(1, adapter2.FindItemsById(PlayerA, M406GrenadeId).Count, "Reconnect refunded chambered M406 grenade");

                var verifyJournalAfter = new RecoveryJournalStore(dir);
                AssertEqual(0, verifyJournalAfter.LoadFromDisk(), "Journal cleared once reconnect recovery completes");

                module2.Shutdown();
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestPlayerDisconnectCachedGrenadePersistsRefund()
        {
            string dir = CreateTempPluginDir();
            try
            {
                var clock = new FakeClock();
                var adapter = new FakeWeaponInventoryAdapter();
                var host = new FakeModExtensionsHost(dir);
                var module = new UnderbarrelLauncherModule(() => adapter, clock);
                module.Initialize(host);

                adapter.AddPlayer(PlayerA, fireConnectedEvent: true);
                var slot = new WeaponSlotLocation(0, 0, 0, 0);
                adapter.PlaceAndEquipWeapon(
                    PlayerA,
                    Ak74RifleId,
                    100,
                    MakeSampleRifleState(SightAcogId, 100, 0, 0, 0, 0, 0, Mag545Id, 30, 100, GunAttachmentState.FiremodeAuto),
                    slot);

                // Load VOG-25 in GL, then switch back to rifle (grenade now sits in in-memory _chamberCache).
                adapter.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeBurst);
                module.OnFixedTick(0.02f);
                adapter.SimulateLoadGrenadeInEquippedLauncher(PlayerA, Vog25GrenadeId, 1, 100);
                module.OnFixedTick(0.02f);
                clock.AdvanceMs(500);
                adapter.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeAuto);
                module.OnFixedTick(0.02f);
                AssertEqual(Ak74RifleId, adapter.GetEquippedWeapon(PlayerA).ItemId, "Back in rifle mode with cached VOG-25");

                // Disconnect in rifle mode -> cached VOG-25 must be refunded AND persisted to Inventory.dat!
                adapter.SimulateDisconnect(PlayerA);

                List<FakeItemRecord> diskItems = adapter.SavedInventoryOnDisk[PlayerA];
                AssertTrue(diskItems.Any(i => i.ItemId == Ak74RifleId), "AK-74 rifle persisted on disk");
                AssertTrue(diskItems.Any(i => i.ItemId == Vog25GrenadeId && i.Amount == 1), "Cached VOG-25 persisted to Inventory.dat on disconnect");

                module.Shutdown();
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestReloadAttachGrenadeFromInventory()
        {
            string dir = CreateTempPluginDir();
            try
            {
                var clock = new FakeClock();
                var adapter = new FakeWeaponInventoryAdapter();
                var host = new FakeModExtensionsHost(dir);
                var module = new UnderbarrelLauncherModule(() => adapter, clock);
                module.Initialize(host);

                adapter.AddPlayer(PlayerA, fireConnectedEvent: true);
                var primarySlot = new WeaponSlotLocation(0, 0, 0, 0);
                var grenadeSlot = new WeaponSlotLocation(2, 1, 0, 0);
                adapter.PlaceAndEquipWeapon(
                    PlayerA,
                    M16RifleId,
                    100,
                    MakeSampleRifleState(SightAcogId, 100, 0, 0, 0, 0, 0, Mag556Id, 30, 100, GunAttachmentState.FiremodeAuto),
                    primarySlot);
                adapter.PlaceItem(PlayerA, M406GrenadeId, 1, 100, Array.Empty<byte>(), grenadeSlot);

                // Switch to M203 GL mode.
                adapter.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeBurst);
                module.OnFixedTick(0.02f);
                AssertEqual(M16LauncherId, adapter.GetEquippedWeapon(PlayerA).ItemId, "Entered M203 GL mode");

                // Simulate UseableGun.ReceiveAttachMagazine removing 49602 from backpack + updating state!
                adapter.SimulateAttachGrenadeFromInventory(PlayerA, grenadeSlot);
                module.OnFixedTick(0.02f);

                // Must remain in GL mode with 49602 chambered, backpack item consumed, and Info log recorded!
                EquippedWeaponSnapshot eq = adapter.GetEquippedWeapon(PlayerA);
                AssertTrue(eq != null && eq.ItemId == M16LauncherId, "Loading 40mm grenade must NOT revert active GL session");
                GunAttachmentState st = GunAttachmentState.FromBytes(eq.State);
                AssertEqual(M406GrenadeId, st.MagazineId, "M406 loaded into M203 chamber");
                AssertEqual((byte)1, st.Ammo, "M203 chamber ammo == 1");
                AssertEqual(0, adapter.FindItemsById(PlayerA, M406GrenadeId).Count, "M406 removed from backpack on reload");

                // Fire the grenade -> logs fire event cleanly!
                adapter.SimulateFireEquippedLauncher(PlayerA);
                module.OnFixedTick(0.02f);

                AssertTrue(host.InfoLogs.Any(l => l.Contains("Switched") && l.Contains("49600") && l.Contains("49601")), "Rifle->GL switch logged");
                AssertTrue(host.InfoLogs.Any(l => l.Contains("Grenade loaded") && l.Contains("49602")), "Grenade load logged");
                AssertTrue(host.InfoLogs.Any(l => l.Contains("Grenade fired/unloaded")), "Grenade fire logged");

                module.Shutdown();
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestModuleShutdownRevertsAll()
        {
            string dir = CreateTempPluginDir();
            try
            {
                var clock = new FakeClock();
                var adapter = new FakeWeaponInventoryAdapter();
                var host = new FakeModExtensionsHost(dir);
                var module = new UnderbarrelLauncherModule(() => adapter, clock);
                module.Initialize(host);

                adapter.AddPlayer(PlayerA, fireConnectedEvent: true);
                adapter.AddPlayer(PlayerB, fireConnectedEvent: true);
                var slot = new WeaponSlotLocation(0, 0, 0, 0);

                adapter.PlaceAndEquipWeapon(PlayerA, M16RifleId, 100, MakeSampleRifleState(SightAcogId, 95, 0, 0, 0, 0, 0, Mag556Id, 30, 100, GunAttachmentState.FiremodeAuto), slot);
                adapter.PlaceAndEquipWeapon(PlayerB, Ak74RifleId, 100, MakeSampleRifleState(SightAcogId, 90, 0, 0, 0, 0, 0, Mag545Id, 24, 100, GunAttachmentState.FiremodeAuto), slot);

                adapter.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeBurst);
                adapter.SimulateFiremodePress(PlayerB, GunAttachmentState.FiremodeBurst);
                module.OnFixedTick(0.02f);

                adapter.SimulateLoadGrenadeInEquippedLauncher(PlayerA, M406GrenadeId, 1, 100);
                adapter.SimulateLoadGrenadeInEquippedLauncher(PlayerB, Vog25GrenadeId, 1, 100);

                module.Shutdown();

                AssertEqual(M16RifleId, adapter.GetItemAtSlot(PlayerA, slot).ItemId, "PlayerA reverted on shutdown");
                AssertEqual(Ak74RifleId, adapter.GetItemAtSlot(PlayerB, slot).ItemId, "PlayerB reverted on shutdown");
                AssertEqual(1, adapter.FindItemsById(PlayerA, M406GrenadeId).Count, "PlayerA grenade refunded on shutdown");
                AssertEqual(1, adapter.FindItemsById(PlayerB, Vog25GrenadeId).Count, "PlayerB grenade refunded on shutdown");
                AssertFalse(adapter.IsListening, "Adapter unsubscribed on shutdown");

                var verifyJournal = new RecoveryJournalStore(dir);
                AssertEqual(0, verifyJournal.LoadFromDisk(), "Journal completely empty after shutdown");
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestCrashRecoveryOnReconnect()
        {
            string dir = CreateTempPluginDir();
            try
            {
                // Phase 1: Player switches to AK-74+GP-25 GL, loads VOG-25, then server HARD CRASHES (no Shutdown()!).
                var clock1 = new FakeClock();
                var adapter1 = new FakeWeaponInventoryAdapter();
                var host1 = new FakeModExtensionsHost(dir);
                var module1 = new UnderbarrelLauncherModule(() => adapter1, clock1);
                module1.Initialize(host1);

                adapter1.AddPlayer(PlayerA, fireConnectedEvent: true);
                var slot = new WeaponSlotLocation(0, 0, 0, 0);
                adapter1.PlaceAndEquipWeapon(
                    PlayerA,
                    Ak74RifleId,
                    93,
                    MakeSampleRifleState(SightAcogId, 87, TacticalLaserId, 82, 1, BarrelSuppressorId, 71, Mag545Id, 24, 96, GunAttachmentState.FiremodeAuto),
                    slot);

                adapter1.SimulateFiremodePress(PlayerA, GunAttachmentState.FiremodeBurst);
                module1.OnFixedTick(0.02f);
                adapter1.SimulateLoadGrenadeInEquippedLauncher(PlayerA, Vog25GrenadeId, 1, 99);
                module1.OnFixedTick(0.02f);

                // Capture the persisted GL state from disk/save before simulated hard crash
                InventoryItemSnapshot savedGlAtCrash = adapter1.GetItemAtSlot(PlayerA, slot);
                AssertEqual(Ak74LauncherId, savedGlAtCrash.ItemId, "Player held *_gl at crash time");

                // Phase 2: Fresh server boot with new module instance (loads journal from disk), player reconnects with *_gl in slot
                var clock2 = new FakeClock();
                var adapter2 = new FakeWeaponInventoryAdapter();
                var host2 = new FakeModExtensionsHost(dir);
                var module2 = new UnderbarrelLauncherModule(() => adapter2, clock2);
                module2.Initialize(host2);

                adapter2.AddPlayer(PlayerA, fireConnectedEvent: false);
                adapter2.PlaceItem(PlayerA, savedGlAtCrash.ItemId, 1, savedGlAtCrash.Quality, savedGlAtCrash.State, slot);
                adapter2.SimulatePlayerConnected(PlayerA);

                InventoryItemSnapshot recovered = adapter2.GetItemAtSlot(PlayerA, slot);
                AssertTrue(recovered != null && recovered.ItemId == Ak74RifleId, "Crash recovery must restore AK-74 rifle");
                GunAttachmentState recState = GunAttachmentState.FromBytes(recovered.State);
                AssertEqual(SightAcogId, recState.SightId, "Crash recovery restores Sight");
                AssertEqual((byte)87, recState.SightQuality, "Crash recovery restores Sight quality");
                AssertEqual(Mag545Id, recState.MagazineId, "Crash recovery restores 5.45 mag");
                AssertEqual((byte)24, recState.Ammo, "Crash recovery restores 24 rounds");
                AssertEqual(BarrelSuppressorId, recState.BarrelId, "Crash recovery preserves Barrel");
                AssertEqual(TacticalLaserId, recState.TacticalId, "Crash recovery preserves Tactical");
                AssertEqual(GunAttachmentState.FiremodeSemi, recState.Firemode, "Crash recovery sets SEMI");

                AssertEqual(1, adapter2.FindItemsById(PlayerA, Vog25GrenadeId).Count, "Crash recovery returns loaded VOG-25 grenade");

                var verifyJournal = new RecoveryJournalStore(dir);
                AssertEqual(0, verifyJournal.LoadFromDisk(), "Journal entry removed once crash recovery succeeds");

                module2.Shutdown();
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestStaleCrashRecoveryNoDupe()
        {
            string dir = CreateTempPluginDir();
            try
            {
                var journal = new RecoveryJournalStore(dir);
                journal.UpsertAndFlush(new RecoveryJournalEntry
                {
                    SteamId = PlayerA,
                    RifleItemId = M16RifleId,
                    LauncherItemId = M16LauncherId,
                    Page = 0,
                    X = 0,
                    Y = 0,
                    Rotation = 0,
                    RifleQuality = 100,
                    PreviousFiremode = GunAttachmentState.FiremodeAuto,
                    SavedRifleState = MakeSampleRifleState(SightAcogId, 100, 0, 0, 0, 0, 0, Mag556Id, 30, 100, GunAttachmentState.FiremodeAuto),
                    LoadedGrenadeMagId = M406GrenadeId,
                    LoadedGrenadeAmmo = 1,
                    LoadedGrenadeQuality = 100,
                    CreatedAtUtc = "2026-12-16T12:00:00Z"
                });

                var clock = new FakeClock();
                var adapter = new FakeWeaponInventoryAdapter();
                var host = new FakeModExtensionsHost(dir);
                var module = new UnderbarrelLauncherModule(() => adapter, clock);
                module.Initialize(host);

                // Player reconnects with ONLY their original rifle (save predates switch) -> must NOT dupe anything!
                adapter.AddPlayer(PlayerA, fireConnectedEvent: false);
                adapter.PlaceItem(PlayerA, M16RifleId, 1, 100, new byte[18], new WeaponSlotLocation(0, 0, 0, 0));
                adapter.SimulatePlayerConnected(PlayerA);

                AssertEqual(1, adapter.FindItemsById(PlayerA, M16RifleId).Count, "Exactly 1 rifle");
                AssertEqual(0, adapter.FindItemsById(PlayerA, M406GrenadeId).Count, "Must NOT dupe grenade on stale recovery");

                var verifyJournal = new RecoveryJournalStore(dir);
                AssertEqual(0, verifyJournal.LoadFromDisk(), "Stale journal entry cleared");

                module.Shutdown();
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestOrphanLauncherCleanup()
        {
            string dir = CreateTempPluginDir();
            try
            {
                var clock = new FakeClock();
                var adapter = new FakeWeaponInventoryAdapter();
                var host = new FakeModExtensionsHost(dir);
                var module = new UnderbarrelLauncherModule(() => adapter, clock);
                module.Initialize(host);

                // Admin spawns orphan M16 GL (49601) directly into player's inventory with no journal
                adapter.AddPlayer(PlayerA, fireConnectedEvent: false);
                var slot = new WeaponSlotLocation(0, 0, 0, 0);
                adapter.PlaceItem(
                    PlayerA,
                    M16LauncherId,
                    1,
                    90,
                    MakeSampleRifleState(0, 0, TacticalLaserId, 80, 1, BarrelSuppressorId, 70, M406GrenadeId, 1, 100, GunAttachmentState.FiremodeSemi),
                    slot);
                adapter.SimulatePlayerConnected(PlayerA);

                InventoryItemSnapshot item = adapter.GetItemAtSlot(PlayerA, slot);
                AssertEqual(M16RifleId, item.ItemId, "Orphan GL converted to base rifle");
                GunAttachmentState s = GunAttachmentState.FromBytes(item.State);
                AssertEqual(TacticalLaserId, s.TacticalId, "Orphan conversion keeps Tactical");
                AssertEqual(BarrelSuppressorId, s.BarrelId, "Orphan conversion keeps Barrel");
                AssertEqual((ushort)0, s.MagazineId, "Orphan conversion clears incompatible 40mm mag from rifle");
                AssertEqual(1, adapter.FindItemsById(PlayerA, M406GrenadeId).Count, "Orphan conversion refunds loaded 40mm grenade");

                module.Shutdown();
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestReplaceFailureRollsBackJournal()
        {
            string dir = CreateTempPluginDir();
            try
            {
                var clock = new FakeClock();
                var adapter = new FakeWeaponInventoryAdapter { ForceReplaceFailure = true };
                var host = new FakeModExtensionsHost(dir);
                var module = new UnderbarrelLauncherModule(() => adapter, clock);
                module.Initialize(host);

                adapter.AddPlayer(PlayerA, fireConnectedEvent: true);
                adapter.PlaceAndEquipWeapon(
                    PlayerA,
                    M16RifleId,
                    100,
                    MakeSampleRifleState(SightAcogId, 100, 0, 0, 0, 0, 0, Mag556Id, 30, 100, GunAttachmentState.FiremodeBurst),
                    new WeaponSlotLocation(0, 0, 0, 0));

                module.OnFixedTick(0.02f);

                AssertEqual(M16RifleId, adapter.GetEquippedWeapon(PlayerA).ItemId, "Rifle untouched on replace failure");
                var verifyJournal = new RecoveryJournalStore(dir);
                AssertEqual(0, verifyJournal.LoadFromDisk(), "Journal rolled back when inventory replace fails");

                module.Shutdown();
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestSyntheticPvEBotsAreCompletelyIgnored()
        {
            string dir = CreateTempPluginDir();
            try
            {
                const ulong anonBotId = 117093594606600326UL;
                var clock = new FakeClock();
                var adapter = new FakeWeaponInventoryAdapter();
                var host = new FakeModExtensionsHost(dir);
                var module = new UnderbarrelLauncherModule(() => adapter, clock);
                module.Initialize(host);

                var slot = new WeaponSlotLocation(0, 0, 0, 0);
                // Bot connects while holding a rifle with trigger firemode (BURST) and even an orphan launcher
                adapter.AddPlayer(anonBotId, fireConnectedEvent: true);
                adapter.PlaceAndEquipWeapon(
                    anonBotId,
                    M16RifleId,
                    100,
                    MakeSampleRifleState(SightAcogId, 100, 0, 0, 0, 0, 0, Mag556Id, 30, 100, GunAttachmentState.FiremodeBurst),
                    slot);

                module.OnFixedTick(0.02f);
                AssertEqual(M16RifleId, adapter.GetEquippedWeapon(anonBotId).ItemId, "Synthetic PvE bot rifle must not toggle to UBGL");

                // Even if a synthetic PvE bot has an orphan GL or drops/dies/disconnects, coordinator ignores it completely
                adapter.PlaceAndEquipWeapon(
                    anonBotId,
                    M16LauncherId,
                    100,
                    MakeSampleRifleState(0, 0, 0, 0, 0, 0, 0, M406GrenadeId, 1, 100, GunAttachmentState.FiremodeSemi),
                    slot);
                adapter.SimulatePlayerConnected(anonBotId);
                module.OnFixedTick(0.02f);
                AssertEqual(M16LauncherId, adapter.GetItemAtSlot(anonBotId, slot).ItemId, "Synthetic PvE bot inventory must never be mutated on join/tick");

                bool allowDrop = adapter.SimulateDropRequest(anonBotId, slot);
                AssertTrue(allowDrop, "Synthetic PvE bot drop must never be intercepted by UnderbarrelLauncher");

                adapter.PlaceAndEquipWeapon(
                    anonBotId,
                    M16LauncherId,
                    100,
                    MakeSampleRifleState(0, 0, 0, 0, 0, 0, 0, M406GrenadeId, 1, 100, GunAttachmentState.FiremodeSemi),
                    slot);
                adapter.SimulateDeath(anonBotId);
                adapter.SimulateDisconnect(anonBotId);

                AssertEqual(0, adapter.SaveInventoryCallCount, "Synthetic PvE bot must never trigger PlayerInventory.save()");
                var verifyJournal = new RecoveryJournalStore(dir);
                AssertEqual(0, verifyJournal.LoadFromDisk(), "Synthetic PvE bot must never create recovery journal entries");

                module.Shutdown();
            }
            finally
            {
                CleanupDir(dir);
            }
        }

        private static void TestStaticSourceContract()
        {
            var module = new UnderbarrelLauncherModule(() => new FakeWeaponInventoryAdapter(), new FakeClock());
            AssertEqual("underbarrel-launcher", module.ModuleId, "Exact ModuleId contract");

            string srcDir = Path.GetFullPath(Path.Combine(
                AppContext.BaseDirectory, "..", "..", "..", "..", "..",
                "src", "GreenZoneModExtensions", "Modules", "UnderbarrelLauncher"));

            AssertTrue(Directory.Exists(srcDir), $"Expected source directory to exist: {srcDir}");
            string[] csFiles = Directory.GetFiles(srcDir, "*.cs", SearchOption.AllDirectories);
            AssertTrue(csFiles.Length >= 10, "Expected modular source files under Modules/UnderbarrelLauncher");

            string adapterSource = File.ReadAllText(Path.Combine(srcDir, "UnturnedPlayerWeaponInventoryAdapter.cs"));
            AssertTrue(adapterSource.Contains("SyntheticPlayerGuard.", StringComparison.Ordinal),
                "UnturnedPlayerWeaponInventoryAdapter must exclude synthetic PvE bots via SyntheticPlayerGuard");

            foreach (string file in csFiles)
            {
                string content = File.ReadAllText(file);
                AssertFalse(content.Contains("HarmonyLib", StringComparison.Ordinal), $"{Path.GetFileName(file)} must not use Harmony");
                AssertFalse(content.Contains("System.Reflection", StringComparison.Ordinal), $"{Path.GetFileName(file)} must not use reflection");
                AssertFalse(content.Contains("ChatManager", StringComparison.Ordinal), $"{Path.GetFileName(file)} must not spam chat");
                AssertFalse(content.Contains("UnturnedChat", StringComparison.Ordinal), $"{Path.GetFileName(file)} must not spam chat");
                AssertFalse(content.Contains("interface IModFeatureModule", StringComparison.Ordinal), $"{Path.GetFileName(file)} must not duplicate IModFeatureModule in src/");
                AssertFalse(content.Contains("interface IModExtensionsHost", StringComparison.Ordinal), $"{Path.GetFileName(file)} must not duplicate IModExtensionsHost in src/");
            }
        }

        private static void AssertTrue(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException($"Assertion failed: {message}");
            }
        }

        private static void AssertFalse(bool condition, string message)
        {
            if (condition)
            {
                throw new InvalidOperationException($"Assertion failed (expected false): {message}");
            }
        }

        private static void AssertEqual<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new InvalidOperationException($"Assertion failed ({message}): expected '{expected}', got '{actual}'.");
            }
        }
    }
}
