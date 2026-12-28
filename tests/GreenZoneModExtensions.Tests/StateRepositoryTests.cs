using System;
using System.IO;
using System.Text;
using System.Text.Json;
using GreenZone.ModExtensions.Modules.VehicleMultiWeapon;

namespace GreenZone.ModExtensions.Tests
{
    internal static class StateRepositoryTests
    {
        public static void RunAll()
        {
            TestEmptyLoadAndDirtyTrackingAndDefensiveCloning();
            TestPersistAndReloadRoundTripValidatedBySystemTextJson();
            TestRemoveVehicleAndPruneMissingVehicles();
            TestCorruptStateFileHandledGracefully();
            TestExportAndImportVehicleRecords();
            TestAstraA6_ActiveSlotKeyAndItemIdRoundTripAndLegacyV1Detection();
        }

        private static void TestEmptyLoadAndDirtyTrackingAndDefensiveCloning()
        {
            using var temp = new TempDirectoryScope("repo-clone");
            var host = new RecordingHost(temp.DirectoryPath);
            var repo = new VehicleWeaponStateRepository(temp.DirectoryPath);

            repo.Load(host);
            AssertEx.Equal(0, repo.SeatRecordCount, "fresh repo has 0 seats");
            AssertEx.Require(!repo.IsDirty, "fresh repo is not dirty");
            AssertEx.Require(!repo.SaveIfDirty(host), "SaveIfDirty returns false when clean");

            var key = new VehicleSeatKey(1001, 1);
            var pktState = FakeWeaponAsset.CreateWeaponState(49420, 215, 2);

            AssertEx.Require(repo.SetSecondarySlotState(key, "brdm2_gunner", "coax_pkt", pktState), "first write marks dirty");
            AssertEx.Require(repo.IsDirty, "repo is dirty after secondary write");

            // Mutate caller array after storing -> must not affect repository!
            pktState[10] = 0;
            AssertEx.Require(repo.TryGetSecondarySlotState(key, "coax_pkt", out var fetched), "stored state must be retrievable");
            AssertEx.Equal((byte)215, fetched[10], "caller mutation after SetSecondarySlotState must not corrupt repo");

            // Mutate fetched array -> must not affect repository!
            fetched[10] = 99;
            AssertEx.Require(repo.TryGetSecondarySlotState(key, "coax_pkt", out var fetchedAgain), "second fetch");
            AssertEx.Equal((byte)215, fetchedAgain[10], "caller mutation of fetched copy must not corrupt repo");

            // Writing identical bytes must be a no-op (no dirty flag set after save).
            AssertEx.Require(repo.SaveIfDirty(host), "SaveIfDirty must flush dirty state");
            AssertEx.Require(!repo.IsDirty, "IsDirty cleared after save");
            AssertEx.Require(!repo.SetSecondarySlotState(key, "brdm2_gunner", "coax_pkt", fetchedAgain), "identical bytes must return false");
            AssertEx.Require(!repo.IsDirty, "identical bytes must not re-dirty repository");
        }

        private static void TestPersistAndReloadRoundTripValidatedBySystemTextJson()
        {
            using var temp = new TempDirectoryScope("repo-roundtrip");
            var host = new RecordingHost(temp.DirectoryPath);
            var repo1 = new VehicleWeaponStateRepository(temp.DirectoryPath);

            var brdmKey = new VehicleSeatKey(500, 1);
            var mi24Key = new VehicleSeatKey(501, 0);
            var pktBytes = FakeWeaponAsset.CreateWeaponState(49420, 173, 2, 88);
            var s5Bytes = FakeWeaponAsset.CreateWeaponState(55833, 24, 2, 100);

            repo1.SetSecondarySlotState(brdmKey, "brdm2_gunner", "coax_pkt", pktBytes);
            repo1.SetActiveSlotIndex(brdmKey, "brdm2_gunner", 1);
            repo1.SetSecondarySlotState(mi24Key, "mi24p_pilot", "s5_nar", s5Bytes);
            repo1.SetActiveSlotIndex(mi24Key, "mi24p_pilot", 0);

            AssertEx.Require(repo1.SaveIfDirty(host), "save must write state file");
            AssertEx.Require(File.Exists(repo1.StateFilePath), "state JSON file must exist");

            // Validate JSON independently with System.Text.Json.
            var raw = File.ReadAllText(repo1.StateFilePath, Encoding.UTF8);
            using var doc = JsonDocument.Parse(raw);
            AssertEx.Equal(VehicleWeaponStateRepository.CurrentSchemaVersion, doc.RootElement.GetProperty("schemaVersion").GetInt32(), "schemaVersion == 2");
            AssertEx.Equal(2, doc.RootElement.GetProperty("seats").GetArrayLength(), "2 seat records persisted");

            // Load into a fresh repository instance.
            var repo2 = new VehicleWeaponStateRepository(temp.DirectoryPath);
            repo2.Load(host);
            AssertEx.Equal(2, repo2.SeatRecordCount, "reloaded repo has 2 seats");
            AssertEx.Require(!repo2.IsDirty, "reloaded repo starts clean");

            AssertEx.Require(repo2.TryGetActiveSlotIndex(brdmKey, out var brdmSlot) && brdmSlot == 1, "BRDM activeSlotIndex restored");
            AssertEx.Require(repo2.TryGetSecondarySlotState(brdmKey, "coax_pkt", out var reloadedPkt), "BRDM PKT restored");
            AssertEx.BytesEqual(pktBytes, reloadedPkt, "BRDM PKT bytes must round-trip losslessly");

            AssertEx.Require(repo2.TryGetActiveSlotIndex(mi24Key, out var mi24Slot) && mi24Slot == 0, "Mi-24P activeSlotIndex restored");
            AssertEx.Require(repo2.TryGetSecondarySlotState(mi24Key, "s5_nar", out var reloadedS5), "Mi-24P S-5 restored");
            AssertEx.BytesEqual(s5Bytes, reloadedS5, "Mi-24P S-5 bytes must round-trip losslessly");
        }

        private static void TestRemoveVehicleAndPruneMissingVehicles()
        {
            using var temp = new TempDirectoryScope("repo-prune");
            var repo = new VehicleWeaponStateRepository(temp.DirectoryPath);

            var v10Seat1 = new VehicleSeatKey(10, 1);
            var v10Seat2 = new VehicleSeatKey(10, 2);
            var v20Seat0 = new VehicleSeatKey(20, 0);
            var v30Seat1 = new VehicleSeatKey(30, 1);
            var sample = FakeWeaponAsset.CreateWeaponState(49420, 100);

            repo.SetSecondarySlotState(v10Seat1, "p", "s1", sample);
            repo.SetSecondarySlotState(v10Seat2, "p", "s2", sample);
            repo.SetSecondarySlotState(v20Seat0, "p", "s1", sample);
            repo.SetSecondarySlotState(v30Seat1, "p", "s1", sample);
            AssertEx.Equal(4, repo.SeatRecordCount, "4 seat records");

            var removedV10 = repo.RemoveVehicle(10);
            AssertEx.Equal(2, removedV10, "RemoveVehicle must remove all seats belonging to vehicle 10");
            AssertEx.Equal(2, repo.SeatRecordCount, "2 seats remain");

            var pruned = repo.PruneMissingVehicles(new uint[] { 20 });
            AssertEx.Equal(1, pruned, "PruneMissingVehicles must remove missing vehicle 30");
            AssertEx.Equal(1, repo.SeatRecordCount, "vehicle 20 seat remains");
            AssertEx.Require(repo.TryGetSecondarySlotState(v20Seat0, "s1", out _), "live vehicle 20 state intact");
        }

        private static void TestCorruptStateFileHandledGracefully()
        {
            using var temp = new TempDirectoryScope("repo-corrupt");
            var host = new RecordingHost(temp.DirectoryPath);
            var repo = new VehicleWeaponStateRepository(temp.DirectoryPath);

            Directory.CreateDirectory(Path.GetDirectoryName(repo.StateFilePath)!);
            File.WriteAllText(repo.StateFilePath, "{ corrupt state !!!", Encoding.UTF8);

            repo.Load(host);
            AssertEx.Equal(0, repo.SeatRecordCount, "corrupt state file resets to empty memory state");
            AssertEx.Require(!repo.IsDirty, "corrupt load does not mark dirty");
            AssertEx.Equal(1, host.Errors.Count, "corrupt state file logs an error");
        }

        private static void TestExportAndImportVehicleRecords()
        {
            using var temp = new TempDirectoryScope("repo-export-import");
            var host = new RecordingHost(temp.DirectoryPath);
            var repo = new VehicleWeaponStateRepository(temp.DirectoryPath);

            // Empty export returns empty list and keeps repo clean.
            var empty = repo.ExportVehicleRecords(777);
            AssertEx.Equal(0, empty.Count, "missing vehicle exports 0 records");
            AssertEx.Require(!repo.IsDirty, "export must not dirty repository");

            var seat2Key = new VehicleSeatKey(777, 2);
            var seat0Key = new VehicleSeatKey(777, 0);
            var otherVehicleKey = new VehicleSeatKey(888, 1);

            var emptyAmmoState = FakeWeaponAsset.CreateWeaponState(55833, ammo: 0, firemode: 2);
            var activeState = FakeWeaponAsset.CreateWeaponState(49420, ammo: 112, firemode: 2);
            var otherState = FakeWeaponAsset.CreateWeaponState(49420, ammo: 250, firemode: 2);

            repo.SetSecondarySlotState(seat2Key, "gunship_seat2", "aux_gun", activeState);
            repo.SetActiveSlotIndex(seat2Key, "gunship_seat2", 1);
            repo.SetSecondarySlotState(seat0Key, "mi24p_pilot", "s5_nar", emptyAmmoState);
            repo.SetActiveSlotIndex(seat0Key, "mi24p_pilot", 0);
            repo.SetSecondarySlotState(otherVehicleKey, "brdm2_gunner", "coax_pkt", otherState);
            AssertEx.Require(repo.SaveIfDirty(host), "flush clean baseline");

            var exported = repo.ExportVehicleRecords(777);
            AssertEx.Require(!repo.IsDirty, "ExportVehicleRecords must remain strictly read-only (not dirty)");
            AssertEx.Equal(3, repo.SeatRecordCount, "ExportVehicleRecords must not remove any records");
            AssertEx.Equal(2, exported.Count, "only seats for vehicle 777 exported");
            AssertEx.Equal((byte)0, exported[0].SeatIndex, "exported seats sorted ascending by seatIndex (0 first)");
            AssertEx.Equal(0, exported[0].ActiveSlotIndex, "seat 0 activeSlotIndex == 0 preserved");
            AssertEx.Equal((byte)0, exported[0].SecondarySlots["s5_nar"][10], "0-ammo secondary slot preserved in export");
            AssertEx.Equal((byte)2, exported[1].SeatIndex, "seat 2 exported second");
            AssertEx.Equal(1, exported[1].ActiveSlotIndex, "seat 2 activeSlotIndex == 1 preserved");

            // Mutating exported byte buffer must not affect repository.
            exported[0].SecondarySlots["s5_nar"][10] = 64;
            AssertEx.Require(repo.TryGetSecondarySlotState(seat0Key, "s5_nar", out var untouched), "repo still intact");
            AssertEx.Equal((byte)0, untouched[10], "mutating exported snapshot must not mutate repository");

            // Restore 0 ammo in snapshot before importing onto new vehicle instance 999.
            exported[0].SecondarySlots["s5_nar"][10] = 0;
            var importedCount = repo.ImportVehicleRecords(999, exported);
            AssertEx.Equal(2, importedCount, "2 seats imported onto vehicle 999");
            AssertEx.Require(repo.TryGetActiveSlotIndex(new VehicleSeatKey(999, 0), out var newSeat0Slot) && newSeat0Slot == 0,
                "imported seat 0 preserves activeSlotIndex == 0");
            AssertEx.Require(repo.TryGetSecondarySlotState(new VehicleSeatKey(999, 0), "s5_nar", out var importedZeroAmmo),
                "imported seat 0 preserves 0-ammo secondary slot (SetSecondarySlotState before SetActiveSlotIndex)");
            AssertEx.Equal((byte)0, importedZeroAmmo[10], "imported 0-ammo count stays 0");
            AssertEx.Require(repo.TryGetActiveSlotIndex(new VehicleSeatKey(999, 2), out var newSeat2Slot) && newSeat2Slot == 1,
                "imported seat 2 preserves activeSlotIndex == 1");
            AssertEx.Require(repo.TryGetSecondarySlotState(new VehicleSeatKey(999, 2), "aux_gun", out var importedAux),
                "imported seat 2 secondary slot present");
            AssertEx.Equal((byte)112, importedAux[10], "imported seat 2 ammo preserved");
        }

        private static void TestAstraA6_ActiveSlotKeyAndItemIdRoundTripAndLegacyV1Detection()
        {
            using var temp = new TempDirectoryScope("repo-a6-slotkey");
            var host = new RecordingHost(temp.DirectoryPath);
            var repo1 = new VehicleWeaponStateRepository(temp.DirectoryPath);

            var key = new VehicleSeatKey(610, 1);
            var towBytes = FakeWeaponAsset.CreateWeaponState(24305, ammo: 2, firemode: 1);
            repo1.SetSecondarySlotState(key, "m2a3_bradley_gunner", "bgm71_tow2", towBytes);
            repo1.SetActiveSlot(key, "m2a3_bradley_gunner", 2, "bgm71_tow2", 24304);
            AssertEx.Require(repo1.SaveIfDirty(host), "v2 repo saved");

            var repo2 = new VehicleWeaponStateRepository(temp.DirectoryPath);
            repo2.Load(host);
            AssertEx.Require(repo2.TryGetActiveSlot(key, out var idx, out var slotKey, out var itemId, out var isLegacy),
                "A6: TryGetActiveSlot reads v2 identity");
            AssertEx.Equal(2, idx, "A6: activeSlotIndex == 2");
            AssertEx.Equal("bgm71_tow2", slotKey, "A6: activeSlotKey round-tripped");
            AssertEx.Equal((ushort)24304, itemId, "A6: activeItemId round-tripped");
            AssertEx.Require(!isLegacy, "A6: v2 record is NOT legacy index-only");

            // Write a legacy v1 file (no activeSlotKey / activeItemId) and confirm isLegacyIndexOnly == true.
            var v1Json =
                "{\n" +
                "  \"schemaVersion\": 1,\n" +
                "  \"seats\": [\n" +
                $"    {{\"vehicleInstanceId\": 611, \"seatIndex\": 1, \"profileId\": \"m2a3_bradley_gunner\", \"activeSlotIndex\": 1, \"secondarySlots\": {{\"bgm71_tow2\": \"{Convert.ToBase64String(towBytes)}\"}}}}\n" +
                "  ]\n" +
                "}\n";
            File.WriteAllText(repo1.StateFilePath, v1Json, Encoding.UTF8);
            var repoLegacy = new VehicleWeaponStateRepository(temp.DirectoryPath);
            repoLegacy.Load(host);
            AssertEx.Require(repoLegacy.TryGetActiveSlot(new VehicleSeatKey(611, 1), out var legIdx, out var legKey, out var legItem, out var legOnly),
                "A6: Legacy v1 record loaded");
            AssertEx.Equal(1, legIdx, "A6: legacy index == 1");
            AssertEx.Equal(string.Empty, legKey, "A6: legacy slotKey empty");
            AssertEx.Equal((ushort)0, legItem, "A6: legacy itemId == 0");
            AssertEx.Require(legOnly, "A6: legacy v1 record flagged isLegacyIndexOnly == true");
        }
    }
}
