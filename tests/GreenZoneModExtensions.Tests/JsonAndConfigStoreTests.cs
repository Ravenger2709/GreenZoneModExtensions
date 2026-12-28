using System;
using System.IO;
using System.Text;
using System.Text.Json;
using GreenZone.ModExtensions.Core;
using GreenZone.ModExtensions.Modules.GuidedOrdnance;
using GreenZone.ModExtensions.Modules.VehicleMultiWeapon;

namespace GreenZone.ModExtensions.Tests
{
    internal static class JsonAndConfigStoreTests
    {
        public static void RunAll()
        {
            TestMinimalJsonRoundTripAndValidation();
            TestAutoCreatesDefaultGreenZoneProfilesAndMatchesSystemTextJson();
            TestConfigStoreReloadsCustomProfilesAndFiltersInvalidEntries();
            TestConfigStoreNormalizesOutOfRangeValuesAndMalformedGuids();
            TestCarbonP12_VehicleMultiWeaponV1ToV2MigrationAppendsAbramsAndM1117PreservingCustom();
            TestPlaytest4V35_M240CoaxAndAvengerSingleSeatVSwitchAndV2ToV3Migration();
            TestPlaytest6V37_Stryker5621And33023CommanderM257SmokeAndV3ToV4Migration();
            TestPlaytest7V38_GuidedOrdnanceV10ToV11MigrationAndArmingDistanceRoundTrip();
            TestPlaytest7V38_WeaponZoomSplitsV4ToV5Migration();
            TestPlaytest8V39_Lav25CoaxSmokeAndStrykerMgsCrowsV5ToV6Migration();
            TestAstraA6_V2ToV3DoesNotMutateAdminCustomizedBradleyOrLinebacker();
            TestConfigStoreFailsClosedOnCorruptJsonWithoutOverwritingFile();
            TestProfileMatchingPrecedenceGuidOverLegacyId();
        }

        private static void TestMinimalJsonRoundTripAndValidation()
        {
            var raw = "\uFEFF{\"text\":\"hello\\n\\\"world\\\"\\u0021\",\"num\":-42,\"flt\":3.5,\"ok\":true,\"no\":false,\"nil\":null,\"arr\":[1,2,3]}";
            var parsed = MinimalJson.Parse(raw);
            var obj = parsed.AsObject();
            AssertEx.Require(obj != null, "parsed root must be JsonObject");
            AssertEx.Require(obj.TryGetValue("TEXT", out var textVal), "lookup must be case-insensitive");
            AssertEx.Equal("hello\n\"world\"!", textVal.AsString(), "string escapes and \\uXXXX must decode");
            AssertEx.Require(obj.TryGetValue("num", out var numVal) && numVal.TryGetInt32(out var numInt) && numInt == -42, "negative int");
            AssertEx.Require(obj.TryGetValue("flt", out var fltVal) && fltVal.TryGetDouble(out var fltDbl) && Math.Abs(fltDbl - 3.5) < 1e-9, "float");
            AssertEx.Require(obj.TryGetValue("ok", out var okVal) && okVal.AsBoolean(), "boolean true");
            AssertEx.Require(obj.TryGetValue("no", out var noVal) && !noVal.AsBoolean(), "boolean false");
            AssertEx.Require(obj.TryGetValue("nil", out var nilVal) && nilVal.Kind == Core.JsonValueKind.Null, "null");

            var serialized = MinimalJson.Serialize(parsed, indented: true);
            using var doc = JsonDocument.Parse(serialized);
            AssertEx.Equal("hello\n\"world\"!", doc.RootElement.GetProperty("text").GetString(), "System.Text.Json must parse serialized output identically");

            AssertEx.Throws<FormatException>(() => MinimalJson.Parse("{unquoted: 1}"), "unquoted key must fail");
            AssertEx.Throws<FormatException>(() => MinimalJson.Parse("{\"a\":1} trailing"), "trailing content must fail");
            AssertEx.Throws<FormatException>(() => MinimalJson.Parse(new string('[', 70) + new string(']', 70)), "excessive nesting depth must fail");
        }

        private static void TestAutoCreatesDefaultGreenZoneProfilesAndMatchesSystemTextJson()
        {
            using var temp = new TempDirectoryScope("defaults");
            var host = new RecordingHost(temp.DirectoryPath);
            var store = new VehicleMultiWeaponConfigStore(temp.DirectoryPath);

            AssertEx.Require(!File.Exists(store.ConfigFilePath), "config file should not exist initially");
            var config = store.LoadOrCreate(host);
            AssertEx.Require(File.Exists(store.ConfigFilePath), "LoadOrCreate must auto-create vehicle-multi-weapon.json");

            // Validate generated JSON using .NET's System.Text.Json as an independent RFC-8259 oracle.
            var rawJson = File.ReadAllText(store.ConfigFilePath, Encoding.UTF8);
            using var doc = JsonDocument.Parse(rawJson);
            var jsonProfiles = doc.RootElement.GetProperty("profiles");
            AssertEx.Equal(29, jsonProfiles.GetArrayLength(), "default JSON must contain exactly 29 GreenZone profiles");

            // Reload from disk to prove deterministic lossless round-trip.
            var reloaded = store.LoadOrCreate(host);
            AssertEx.Equal(29, reloaded.Profiles.Count, "reloaded default config must have 29 profiles");

            // 1. BRDM-2
            var brdm = reloaded.Profiles[0];
            AssertEx.Equal((ushort)4401, brdm.VehicleId, "BRDM-2 vehicleId");
            AssertEx.Equal(Guid.Parse("78eff58bc0de4a43b80a5d974c8f74dc"), brdm.ParsedVehicleGuid, "BRDM-2 vehicleGuid");
            AssertEx.Equal((byte)1, brdm.SeatIndex, "BRDM-2 seatIndex");
            AssertEx.Equal(2, brdm.Weapons.Count, "BRDM-2 weapons count");
            AssertEx.Equal("kpvt", brdm.Weapons[0].SlotKey, "BRDM-2 slot 0 key");
            AssertEx.Equal((ushort)12345, brdm.Weapons[0].ItemId, "BRDM-2 slot 0 itemId");
            AssertEx.Equal((byte)2, brdm.Weapons[0].DefaultFiremode, "BRDM-2 slot 0 defaultFiremode AUTO");
            AssertEx.Equal(550, brdm.Weapons[0].SwitchCooldownMs, "BRDM-2 slot 0 cooldown");
            AssertEx.Equal("coax_pkt", brdm.Weapons[1].SlotKey, "BRDM-2 slot 1 key");
            AssertEx.Equal((ushort)49410, brdm.Weapons[1].ItemId, "BRDM-2 slot 1 itemId");

            // 2. Vodnik BPPU
            var vodnik = reloaded.Profiles[1];
            AssertEx.Equal((ushort)401, vodnik.VehicleId, "Vodnik BPPU vehicleId");
            AssertEx.Equal(Guid.Parse("86300534db494860af3773e2c58528b3"), vodnik.ParsedVehicleGuid, "Vodnik BPPU vehicleGuid");
            AssertEx.Equal((byte)1, vodnik.SeatIndex, "Vodnik BPPU seatIndex");
            AssertEx.Equal("2a42", vodnik.Weapons[0].SlotKey, "Vodnik slot 0 key");
            AssertEx.Equal((ushort)15455, vodnik.Weapons[0].ItemId, "Vodnik slot 0 itemId");
            AssertEx.Equal("coax_pkt", vodnik.Weapons[1].SlotKey, "Vodnik slot 1 key");
            AssertEx.Equal((ushort)49411, vodnik.Weapons[1].ItemId, "Vodnik slot 1 itemId");

            // 3. Mi-24P Hind-F Pilot Seat 0
            var mi24 = reloaded.Profiles[2];
            AssertEx.Equal((ushort)12003, mi24.VehicleId, "Mi-24P vehicleId");
            AssertEx.Equal(Guid.Parse("d53eb8fc18b74281a8eb53bb60c990a1"), mi24.ParsedVehicleGuid, "Mi-24P vehicleGuid");
            AssertEx.Equal((byte)0, mi24.SeatIndex, "Mi-24P seatIndex");
            AssertEx.Equal("gsh30_2k", mi24.Weapons[0].SlotKey, "Mi-24P slot 0 key");
            AssertEx.Equal((ushort)55830, mi24.Weapons[0].ItemId, "Mi-24P slot 0 itemId");
            AssertEx.Equal("s5_nar", mi24.Weapons[1].SlotKey, "Mi-24P slot 1 key");
            AssertEx.Equal((ushort)55832, mi24.Weapons[1].ItemId, "Mi-24P slot 1 itemId");

            // 4. Mi-24V Hind-E Operator Seat 1 (YakB-12.7 BURST <-> 9M114 Shturm-V ATGM SEMI)
            var mi24v = reloaded.Profiles[3];
            AssertEx.Equal("mi24v_gunner", mi24v.ProfileId, "Mi-24V profileId");
            AssertEx.Require(mi24v.Enabled, "Mi-24V profile enabled");
            AssertEx.Equal((ushort)12004, mi24v.VehicleId, "Mi-24V vehicleId");
            AssertEx.Equal(Guid.Parse("d159d6e497084aec8e7ffbfc40ad7da1"), mi24v.ParsedVehicleGuid, "Mi-24V vehicleGuid");
            AssertEx.Equal((byte)1, mi24v.SeatIndex, "Mi-24V seatIndex");
            AssertEx.Equal(2, mi24v.Weapons.Count, "Mi-24V weapons count");
            AssertEx.Equal("yakb_127", mi24v.Weapons[0].SlotKey, "Mi-24V slot 0 key");
            AssertEx.Equal((ushort)55823, mi24v.Weapons[0].ItemId, "Mi-24V slot 0 itemId");
            AssertEx.Equal((byte)3, mi24v.Weapons[0].DefaultFiremode, "Mi-24V slot 0 defaultFiremode BURST (3)");
            AssertEx.Equal(550, mi24v.Weapons[0].SwitchCooldownMs, "Mi-24V slot 0 cooldown");
            AssertEx.Equal("shturm_atgm", mi24v.Weapons[1].SlotKey, "Mi-24V slot 1 key");
            AssertEx.Equal((ushort)55834, mi24v.Weapons[1].ItemId, "Mi-24V slot 1 itemId");
            AssertEx.Equal((byte)1, mi24v.Weapons[1].DefaultFiremode, "Mi-24V slot 1 defaultFiremode SEMI (1)");
            AssertEx.Equal(550, mi24v.Weapons[1].SwitchCooldownMs, "Mi-24V slot 1 cooldown");

            var jsonMi24vWeapons = jsonProfiles[3].GetProperty("weapons");
            AssertEx.Equal(3, jsonMi24vWeapons[0].GetProperty("defaultFiremode").GetInt32(), "Mi-24V JSON slot 0 defaultFiremode BURST (3)");
            AssertEx.Equal(1, jsonMi24vWeapons[1].GetProperty("defaultFiremode").GetInt32(), "Mi-24V JSON slot 1 defaultFiremode SEMI (1)");

            // 5. BMP-3 Gunner Seat 1 (4-way V-switch: 100mm 2A70 -> 30mm 2A72 -> 9M117M1 Bastion ATGM -> Coax PKT)
            var bmp3 = reloaded.Profiles[4];
            AssertEx.Equal("bmp3_gunner", bmp3.ProfileId, "BMP-3 profileId");
            AssertEx.Require(bmp3.Enabled, "BMP-3 profile enabled");
            AssertEx.Equal((ushort)18994, bmp3.VehicleId, "BMP-3 vehicleId");
            AssertEx.Equal(Guid.Parse("e0bae970910046a4847b8a30fa0f13d3"), bmp3.ParsedVehicleGuid, "BMP-3 vehicleGuid");
            AssertEx.Equal((byte)1, bmp3.SeatIndex, "BMP-3 seatIndex");
            AssertEx.Equal(4, bmp3.Weapons.Count, "BMP-3 4-slot weapon count");
            AssertEx.Equal("2a70_100mm", bmp3.Weapons[0].SlotKey, "BMP-3 slot 0 key");
            AssertEx.Equal((ushort)20501, bmp3.Weapons[0].ItemId, "BMP-3 slot 0 2A70 ID");
            AssertEx.Equal((byte)1, bmp3.Weapons[0].DefaultFiremode, "BMP-3 slot 0 SEMI");
            AssertEx.Equal("2a72_30mm", bmp3.Weapons[1].SlotKey, "BMP-3 slot 1 key");
            AssertEx.Equal((ushort)49412, bmp3.Weapons[1].ItemId, "BMP-3 slot 1 2A72 ID");
            AssertEx.Equal((byte)2, bmp3.Weapons[1].DefaultFiremode, "BMP-3 slot 1 AUTO");
            AssertEx.Equal("9m117_atgm", bmp3.Weapons[2].SlotKey, "BMP-3 slot 2 key");
            AssertEx.Equal((ushort)49413, bmp3.Weapons[2].ItemId, "BMP-3 slot 2 9M117 ATGM ID");
            AssertEx.Equal((byte)1, bmp3.Weapons[2].DefaultFiremode, "BMP-3 slot 2 SEMI");
            AssertEx.Equal("coax_pkt", bmp3.Weapons[3].SlotKey, "BMP-3 slot 3 key");
            AssertEx.Equal((ushort)49414, bmp3.Weapons[3].ItemId, "BMP-3 slot 3 Coax PKT ID");
            AssertEx.Equal((byte)2, bmp3.Weapons[3].DefaultFiremode, "BMP-3 slot 3 AUTO");

            // 6. BTR-90 Gunner Seat 1 (4-way V-switch: 30mm 2A42 -> Coax PKT -> 30mm AG-17 -> 9M113 Konkurs ATGM)
            var btr90 = reloaded.Profiles[5];
            AssertEx.Equal("btr90_gunner", btr90.ProfileId, "BTR-90 profileId");
            AssertEx.Equal((ushort)403, btr90.VehicleId, "BTR-90 vehicleId");
            AssertEx.Equal(Guid.Parse("40540eef13174a238d878f42e276ce0c"), btr90.ParsedVehicleGuid, "BTR-90 vehicleGuid");
            AssertEx.Equal(4, btr90.Weapons.Count, "BTR-90 4-slot weapon count");
            AssertEx.Equal((ushort)15455, btr90.Weapons[0].ItemId, "BTR-90 slot 0 2A42");
            AssertEx.Equal((ushort)49417, btr90.Weapons[1].ItemId, "BTR-90 slot 1 Coax PKT");
            AssertEx.Equal((ushort)49418, btr90.Weapons[2].ItemId, "BTR-90 slot 2 AG-17");
            AssertEx.Equal((ushort)49419, btr90.Weapons[3].ItemId, "BTR-90 slot 3 9M113 Konkurs");
            AssertEx.Equal((byte)1, btr90.Weapons[3].DefaultFiremode, "BTR-90 slot 3 SEMI");

            // 7. BTR-60PB Gunner Seat 1 (2-way V-switch: 14.5mm KPVT <-> Coax PKT)
            var btr60 = reloaded.Profiles[6];
            AssertEx.Equal("btr60_gunner", btr60.ProfileId, "BTR-60 profileId");
            AssertEx.Equal((ushort)402, btr60.VehicleId, "BTR-60 vehicleId");
            AssertEx.Equal(Guid.Parse("3ecf189daa334cfebc19963c8cf003f8"), btr60.ParsedVehicleGuid, "BTR-60 vehicleGuid");
            AssertEx.Equal(2, btr60.Weapons.Count, "BTR-60 2-slot weapon count");
            AssertEx.Equal((ushort)12345, btr60.Weapons[0].ItemId, "BTR-60 slot 0 KPVT");
            AssertEx.Equal((ushort)49420, btr60.Weapons[1].ItemId, "BTR-60 slot 1 Coax PKT");

            // 8. Vodnik KPVT Gunner Seat 1 (2-way V-switch: 14.5mm KPVT <-> Coax PKT)
            var vodKpvt = reloaded.Profiles[7];
            AssertEx.Equal("vodnik_kpvt_gunner", vodKpvt.ProfileId, "Vodnik KPVT profileId");
            AssertEx.Equal((ushort)47714, vodKpvt.VehicleId, "Vodnik KPVT vehicleId");
            AssertEx.Equal(Guid.Parse("7c39371e8f2a4b6d90a5e14c47714002"), vodKpvt.ParsedVehicleGuid, "Vodnik KPVT vehicleGuid");
            AssertEx.Equal(2, vodKpvt.Weapons.Count, "Vodnik KPVT 2-slot weapon count");
            AssertEx.Equal((ushort)12345, vodKpvt.Weapons[0].ItemId, "Vodnik KPVT slot 0 KPVT");
            AssertEx.Equal((ushort)49420, vodKpvt.Weapons[1].ItemId, "Vodnik KPVT slot 1 Coax PKT");

            // M1A2 SEP Abrams Commander Seat 2 (M2HB 34703 Auto <-> M257 Smoke 31019 Semi)
            var abramsCmdr = reloaded.FindMatchingProfile(Guid.Parse("7cb6137e79c74b0ba0d95a648bf8a0a1"), 19002, seatIndex: 2);
            AssertEx.Require(abramsCmdr != null && abramsCmdr.ProfileId == "m1a2_abrams_commander", "M1A2 Abrams commander profile present");
            AssertEx.Equal(2, abramsCmdr.Weapons.Count, "M1A2 Abrams commander 2-slot weapon count");
            AssertEx.Equal("m2hb_50cal", abramsCmdr.Weapons[0].SlotKey, "Abrams slot 0 key");
            AssertEx.Equal((ushort)34703, abramsCmdr.Weapons[0].ItemId, "Abrams slot 0 M2HB");
            AssertEx.Equal((byte)2, abramsCmdr.Weapons[0].DefaultFiremode, "Abrams slot 0 AUTO");
            AssertEx.Equal("m257_smoke", abramsCmdr.Weapons[1].SlotKey, "Abrams slot 1 key");
            AssertEx.Equal((ushort)31019, abramsCmdr.Weapons[1].ItemId, "Abrams slot 1 M257 Smoke");
            AssertEx.Equal((byte)1, abramsCmdr.Weapons[1].DefaultFiremode, "Abrams slot 1 SEMI");

            AssertEx.Equal(config.Profiles.Count, reloaded.Profiles.Count, "initial and reloaded count match");
        }

        private static void TestConfigStoreReloadsCustomProfilesAndFiltersInvalidEntries()
        {
            using var temp = new TempDirectoryScope("custom-config");
            var host = new RecordingHost(temp.DirectoryPath);
            var store = new VehicleMultiWeaponConfigStore(temp.DirectoryPath);

            var customJson = @"{
  ""schemaVersion"": 6,
  ""persistDebounceSeconds"": 2.5,
  ""orphanCleanupIntervalSeconds"": 30,
  ""profiles"": [
    {
      ""profileId"": ""invalid_single_weapon"",
      ""enabled"": true,
      ""vehicleId"": 9001,
      ""seatIndex"": 1,
      ""weapons"": [
        { ""slotKey"": ""only_one"", ""itemId"": 100 }
      ]
    },
    {
      ""profileId"": ""btr82_custom"",
      ""enabled"": true,
      ""vehicleId"": 9002,
      ""vehicleGuid"": ""11111111-2222-3333-4444-555555555555"",
      ""seatIndex"": 2,
      ""weapons"": [
        { ""slotKey"": ""main_30mm"", ""itemId"": 60001, ""defaultFiremode"": 2, ""switchCooldownMs"": 400 },
        { ""slotKey"": ""coax"", ""itemId"": 0, ""itemGuid"": ""aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee"", ""defaultFiremode"": 2, ""switchCooldownMs"": 400 },
        { ""slotKey"": ""atgm"", ""itemId"": 60003, ""defaultFiremode"": 1, ""switchCooldownMs"": 1000 },
        { ""slotKey"": ""atgm"", ""itemId"": 60004 }
      ]
    }
  ]
}";
            Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);
            File.WriteAllText(store.ConfigFilePath, customJson, Encoding.UTF8);

            var loaded = store.LoadOrCreate(host);
            AssertEx.Equal(1, loaded.Profiles.Count, "invalid single-weapon profile must be skipped while valid custom profile loads");
            var p = loaded.Profiles[0];
            AssertEx.Equal("btr82_custom", p.ProfileId, "custom profileId");
            AssertEx.Equal(3, p.Weapons.Count, "duplicate slotKey must be skipped while keeping 3 distinct slots");
            AssertEx.Equal(Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee"), p.Weapons[1].ParsedItemGuid, "itemGuid parsed");
            AssertEx.Equal((byte)1, p.Weapons[2].DefaultFiremode, "custom defaultFiremode preserved");
            AssertEx.Equal(1000, p.Weapons[2].SwitchCooldownMs, "custom cooldown preserved");
            AssertEx.Require(host.Warnings.Count >= 2, "invalid profile and duplicate slot must log warnings");
        }

        private static void TestConfigStoreNormalizesOutOfRangeValuesAndMalformedGuids()
        {
            using var temp = new TempDirectoryScope("normalize-config");
            var host = new RecordingHost(temp.DirectoryPath);
            var store = new VehicleMultiWeaponConfigStore(temp.DirectoryPath);

            var json = @"{
  ""schemaVersion"": 6,
  ""profiles"": [
    {
      ""profileId"": ""normalized_profile"",
      ""enabled"": true,
      ""vehicleId"": 5500,
      ""vehicleGuid"": ""not-a-valid-guid"",
      ""seatIndex"": 1,
      ""weapons"": [
        { ""slotKey"": ""w0"", ""itemId"": 1001, ""itemGuid"": ""bad-guid"", ""defaultFiremode"": 99, ""switchCooldownMs"": -50 },
        { ""slotKey"": ""w1"", ""itemId"": 1002, ""defaultFiremode"": 2, ""switchCooldownMs"": 0 }
      ]
    }
  ]
}";
            Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);
            File.WriteAllText(store.ConfigFilePath, json, Encoding.UTF8);

            var loaded = store.LoadOrCreate(host);
            AssertEx.Equal(1, loaded.Profiles.Count, "profile with malformed GUID but valid ID must load via fallback");
            var p = loaded.Profiles[0];
            AssertEx.Equal(Guid.Empty, p.ParsedVehicleGuid, "malformed vehicleGuid cleared");
            AssertEx.Equal(Guid.Empty, p.Weapons[0].ParsedItemGuid, "malformed itemGuid cleared");
            AssertEx.Equal((byte)2, p.Weapons[0].DefaultFiremode, "out-of-range firemode clamped to default AUTO (2)");
            AssertEx.Equal(550, p.Weapons[0].SwitchCooldownMs, "negative cooldown reset to default 550ms");
            AssertEx.Equal(0, p.Weapons[1].SwitchCooldownMs, "explicit zero cooldown allowed");
            AssertEx.Require(host.Warnings.Count >= 2, "malformed GUIDs must log warnings");
        }

        private static void TestCarbonP12_VehicleMultiWeaponV1ToV2MigrationAppendsAbramsAndM1117PreservingCustom()
        {
            using (var temp = new TempDirectoryScope("vmw-v1-to-v2"))
            {
                var host = new RecordingHost(temp.DirectoryPath);
                var store = new VehicleMultiWeaponConfigStore(temp.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

                var legacyV1Json = @"{
  ""schemaVersion"": 1,
  ""persistDebounceSeconds"": 7.5,
  ""profiles"": [
    {
      ""profileId"": ""brdm2_gunner"",
      ""enabled"": false,
      ""vehicleId"": 4401,
      ""vehicleGuid"": ""78eff58bc0de4a43b80a5d974c8f74dc"",
      ""seatIndex"": 1,
      ""weapons"": [
        { ""slotKey"": ""kpvt"", ""itemId"": 12345, ""defaultFiremode"": 2 },
        { ""slotKey"": ""coax_pkt"", ""itemId"": 49410, ""defaultFiremode"": 2 }
      ]
    },
    {
      ""profileId"": ""custom_operator_ifv"",
      ""enabled"": true,
      ""vehicleId"": 61999,
      ""seatIndex"": 1,
      ""weapons"": [
        { ""slotKey"": ""main_gun"", ""itemId"": 61001, ""defaultFiremode"": 2 },
        { ""slotKey"": ""coax_mg"", ""itemId"": 61002, ""defaultFiremode"": 2 }
      ]
    }
  ]
}";
                File.WriteAllText(store.ConfigFilePath, legacyV1Json, Encoding.UTF8);

                var migrated = store.LoadOrCreate(host);
                AssertEx.Equal(VehicleMultiWeaponConfig.CurrentSchemaVersion, migrated.SchemaVersion, "P1-2: VehicleMultiWeapon migrated v1 -> v3");
                AssertEx.Require(File.Exists(store.ConfigFilePath + ".v1.bak"), "P1-2: .v1.bak rollback backup written");
                AssertEx.Equal(7.5f, migrated.PersistDebounceSeconds, "P1-2: Operator persistDebounceSeconds preserved");

                var brdm = migrated.Profiles.Find(p => p.ProfileId == "brdm2_gunner");
                AssertEx.Require(brdm != null && !brdm.Enabled, "P1-2: Operator disabled flag on built-in profile preserved");

                var custom = migrated.Profiles.Find(p => p.ProfileId == "custom_operator_ifv");
                AssertEx.Require(custom != null && custom.VehicleId == 61999, "P1-2: Operator custom profile preserved");

                var abrams = migrated.FindMatchingProfile(Guid.Parse("7cb6137e79c74b0ba0d95a648bf8a0a1"), 19002, 2);
                AssertEx.Require(abrams != null && abrams.ProfileId == "m1a2_abrams_commander",
                    "P1-2: m1a2_abrams_commander (19002 Seat 2) appended by v1->v2 migration");

                var m1117 = migrated.FindMatchingProfile(Guid.Parse("7f23df5ab1a049b89a8504edfe18e77e"), 33043, 1);
                AssertEx.Require(m1117 != null && m1117.ProfileId == "m1117_asv_gunner",
                    "P1-2: m1117_asv_gunner (33043 Seat 1) appended by v1->v2 migration");
            }

            // Backup failure MUST refuse overwrite!
            using (var bakFail = new TempDirectoryScope("vmw-v1-bakfail"))
            {
                var host = new RecordingHost(bakFail.DirectoryPath);
                var store = new VehicleMultiWeaponConfigStore(bakFail.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);
                var origV1 = "{\"schemaVersion\":1,\"profiles\":[]}";
                File.WriteAllText(store.ConfigFilePath, origV1, Encoding.UTF8);
                Directory.CreateDirectory(store.ConfigFilePath + ".v1.bak");

                var loaded = store.LoadOrCreate(host);
                AssertEx.Equal(1, loaded.SchemaVersion, "P1-2: Backup failure aborts v1->v2 migration");
                AssertEx.Equal(origV1, File.ReadAllText(store.ConfigFilePath, Encoding.UTF8), "P1-2: Original v1 file untouched on backup failure");
            }
        }

        private static void TestPlaytest4V35_M240CoaxAndAvengerSingleSeatVSwitchAndV2ToV3Migration()
        {
            var def = VehicleMultiWeaponConfig.CreateDefault();
            AssertEx.Require(VehicleMultiWeaponConfig.CurrentSchemaVersion >= 5, "VehicleMultiWeapon schema version >= 5");

            // 1. M2A3 Bradley (19001 Seat 1): 25mm M242 (13940) -> Coax M240C (49713) -> BGM-71 TOW-2 (24304)
            var bradley = def.FindMatchingProfile(Guid.Parse("a66d7b95dd204953a0d0f7e5012a2ffe"), 19001, seatIndex: 1);
            AssertEx.Require(bradley != null && bradley.ProfileId == "m2a3_bradley_gunner", "Bradley gunner profile found");
            AssertEx.Equal(3, bradley.Weapons.Count, "Bradley has 3 V-switch weapons (M242, Coax M240C, TOW-2)");
            AssertEx.Equal((ushort)13940, bradley.Weapons[0].ItemId, "Bradley slot 0 = 25mm M242");
            AssertEx.Equal("coax_m240c", bradley.Weapons[1].SlotKey, "Bradley slot 1 = coax_m240c");
            AssertEx.Equal((ushort)49713, bradley.Weapons[1].ItemId, "Bradley slot 1 = digital IBAS coax M240C 7.62mm (49713)");
            AssertEx.Equal((ushort)24304, bradley.Weapons[2].ItemId, "Bradley slot 2 = BGM-71 TOW-2 (24304)");

            // 2. M6 Linebacker (47730 Seat 1): 25mm M242 (13940) -> Coax M240C (49713) -> FIM-92 Stinger (31014), ZERO TOW!
            var linebacker = def.FindMatchingProfile(Guid.Parse("c320f8f5e41c4f6d9addb1a4f8849066"), 47730, seatIndex: 1);
            AssertEx.Require(linebacker != null && linebacker.ProfileId == "m6_linebacker_gunner", "Linebacker gunner profile found");
            AssertEx.Equal(3, linebacker.Weapons.Count, "Linebacker has 3 V-switch weapons (M242, Coax M240C, Stinger)");
            AssertEx.Equal((ushort)13940, linebacker.Weapons[0].ItemId, "Linebacker slot 0 = 25mm M242");
            AssertEx.Equal((ushort)49713, linebacker.Weapons[1].ItemId, "Linebacker slot 1 = digital IBAS coax M240C 7.62mm (49713)");
            AssertEx.Equal((ushort)31014, linebacker.Weapons[2].ItemId, "Linebacker slot 2 = FIM-92 Stinger (31014)");
            AssertEx.Require(linebacker.Weapons.TrueForAll(w => w.ItemId != 24304 && w.ItemId != 31019), "Linebacker contains ZERO TOW/smoke guns");

            // 3. HMMWV M1097 Avenger (47736 Seat 2): single-seat V-switch FIM-92 Stinger (31014) <-> M3P .50cal (34703)
            var avenger = def.FindMatchingProfile(Guid.Parse("e011f79995734d69a407a20bd8a20a48"), 47736, seatIndex: 2);
            AssertEx.Require(avenger != null && avenger.ProfileId == "hmmwv_avenger_gunner", "Avenger gunner Seat 2 profile found");
            AssertEx.Equal(2, avenger.Weapons.Count, "Avenger Seat 2 has 2 V-switch weapons");
            AssertEx.Equal((ushort)31014, avenger.Weapons[0].ItemId, "Avenger slot 0 = FIM-92 Stinger (31014)");
            AssertEx.Equal((ushort)34703, avenger.Weapons[1].ItemId, "Avenger slot 1 = M3P .50cal (34703)");

            // 4. Non-destructive v2 -> v3 migration inserts coax_m240c into existing Bradley/Linebacker profiles + appends Avenger while preserving custom profiles!
            using var temp = new TempDirectoryScope("vmw-v2-to-v3");
            var host = new RecordingHost(temp.DirectoryPath);
            var store = new VehicleMultiWeaponConfigStore(temp.DirectoryPath);
            Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

            var legacyV2 = @"{
  ""schemaVersion"": 2,
  ""profiles"": [
    {
      ""profileId"": ""m2a3_bradley_gunner"",
      ""enabled"": true,
      ""vehicleId"": 19001,
      ""vehicleGuid"": ""a66d7b95dd204953a0d0f7e5012a2ffe"",
      ""seatIndex"": 1,
      ""weapons"": [
        { ""slotKey"": ""m242_25mm"", ""itemId"": 13940, ""defaultFiremode"": 2 },
        { ""slotKey"": ""bgm71_tow2"", ""itemId"": 24304, ""defaultFiremode"": 1 }
      ]
    },
    {
      ""profileId"": ""m6_linebacker_gunner"",
      ""enabled"": true,
      ""vehicleId"": 47730,
      ""vehicleGuid"": ""c320f8f5e41c4f6d9addb1a4f8849066"",
      ""seatIndex"": 1,
      ""weapons"": [
        { ""slotKey"": ""m242_25mm"", ""itemId"": 13940, ""defaultFiremode"": 2 },
        { ""slotKey"": ""fim92_stinger"", ""itemId"": 31014, ""defaultFiremode"": 1 }
      ]
    },
    {
      ""profileId"": ""custom_admin_vehicle"",
      ""enabled"": true,
      ""vehicleId"": 61777,
      ""seatIndex"": 1,
      ""weapons"": [
        { ""slotKey"": ""w1"", ""itemId"": 61001, ""defaultFiremode"": 2 },
        { ""slotKey"": ""w2"", ""itemId"": 61002, ""defaultFiremode"": 1 }
      ]
    }
  ]
}";
            File.WriteAllText(store.ConfigFilePath, legacyV2, Encoding.UTF8);
            var mig = store.LoadOrCreate(host);
            AssertEx.Equal(VehicleMultiWeaponConfig.CurrentSchemaVersion, mig.SchemaVersion, "v2 -> current migration bumped schemaVersion");
            AssertEx.Require(File.Exists(store.ConfigFilePath + ".v2.bak"), "v2 -> v3 migration wrote .v2.bak");

            var migBrad = mig.FindMatchingProfile(Guid.Parse("a66d7b95dd204953a0d0f7e5012a2ffe"), 19001, 1);
            AssertEx.Require(migBrad != null && migBrad.Weapons.Count == 3 && migBrad.Weapons[1].ItemId == 49713,
                "v2 -> v5 migration inserted coax_m240c and upgraded it to split digital coax ID 49713 in m2a3_bradley_gunner");
            var migLb = mig.FindMatchingProfile(Guid.Parse("c320f8f5e41c4f6d9addb1a4f8849066"), 47730, 1);
            AssertEx.Require(migLb != null && migLb.Weapons.Count == 3 && migLb.Weapons[1].ItemId == 49713,
                "v2 -> v5 migration inserted coax_m240c and upgraded it to split digital coax ID 49713 in m6_linebacker_gunner");
            var migAv = mig.FindMatchingProfile(Guid.Parse("e011f79995734d69a407a20bd8a20a48"), 47736, 2);
            AssertEx.Require(migAv != null && migAv.ProfileId == "hmmwv_avenger_gunner" && migAv.Weapons.Count == 2,
                "v2 -> v3 migration appended hmmwv_avenger_gunner (47736 Seat 2)");
            AssertEx.Require(mig.Profiles.Exists(p => p.ProfileId == "custom_admin_vehicle"),
                "v2 -> v3 migration preserved custom operator profile");
        }

        private static void TestConfigStoreFailsClosedOnCorruptJsonWithoutOverwritingFile()
        {
            using var temp = new TempDirectoryScope("corrupt-config");
            var host = new RecordingHost(temp.DirectoryPath);
            var store = new VehicleMultiWeaponConfigStore(temp.DirectoryPath);

            const string brokenContent = "{ \"profiles\": [ BROKEN JSON ";
            Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);
            File.WriteAllText(store.ConfigFilePath, brokenContent, Encoding.UTF8);

            var loaded = store.LoadOrCreate(host);
            AssertEx.Equal(0, loaded.Profiles.Count, "corrupt JSON must fail closed with zero active profiles");
            AssertEx.Equal(1, host.Errors.Count, "corrupt JSON must log an error");
            AssertEx.Equal(brokenContent, File.ReadAllText(store.ConfigFilePath, Encoding.UTF8), "corrupt operator file must NOT be overwritten");
        }

        private static void TestProfileMatchingPrecedenceGuidOverLegacyId()
        {
            var guidA = Guid.Parse("78eff58b-c0de-4a43-b80a-5d974c8f74dc");
            var guidB = Guid.Parse("99999999-8888-7777-6666-555555555555");

            var config = new VehicleMultiWeaponConfig
            {
                Profiles =
                {
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "legacy_id_only",
                        Enabled = true,
                        VehicleId = 4401,
                        VehicleGuid = string.Empty,
                        SeatIndex = 1,
                        Weapons =
                        {
                            new WeaponSlotConfig { SlotKey = "a", ItemId = 1 },
                            new WeaponSlotConfig { SlotKey = "b", ItemId = 2 }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "guid_specific_brdm",
                        Enabled = true,
                        VehicleId = 4401,
                        VehicleGuid = "78eff58bc0de4a43b80a5d974c8f74dc",
                        SeatIndex = 1,
                        Weapons =
                        {
                            new WeaponSlotConfig { SlotKey = "kpvt", ItemId = 12345 },
                            new WeaponSlotConfig { SlotKey = "coax_pkt", ItemId = 49410 }
                        }
                    },
                    new VehicleWeaponProfileConfig
                    {
                        ProfileId = "disabled_guid_profile",
                        Enabled = false,
                        VehicleId = 7777,
                        VehicleGuid = guidB.ToString("N"),
                        SeatIndex = 0,
                        Weapons =
                        {
                            new WeaponSlotConfig { SlotKey = "x", ItemId = 10 },
                            new WeaponSlotConfig { SlotKey = "y", ItemId = 11 }
                        }
                    }
                }
            };

            // Even though legacy_id_only is listed first, exact GUID match MUST win!
            var matchedGuid = config.FindMatchingProfile(guidA, 4401, 1);
            AssertEx.Require(matchedGuid != null, "GUID match must succeed");
            AssertEx.Equal("guid_specific_brdm", matchedGuid.ProfileId, "GUID match must beat ID-only match");

            // Fallback to ID when GUID is empty or different.
            var matchedFallback = config.FindMatchingProfile(Guid.Empty, 4401, 1);
            AssertEx.Require(matchedFallback != null, "ID fallback must succeed");
            AssertEx.Equal("legacy_id_only", matchedFallback.ProfileId, "empty GUID should select ID-only match");

            // Disabled profile must never match.
            var disabledMatch = config.FindMatchingProfile(guidB, 7777, 0);
            AssertEx.Require(disabledMatch == null, "disabled profile must not match");

            // Wrong seat index must not match.
            var wrongSeat = config.FindMatchingProfile(guidA, 4401, 0);
            AssertEx.Require(wrongSeat == null, "wrong seatIndex must not match");
        }

        private static void TestAstraA6_V2ToV3DoesNotMutateAdminCustomizedBradleyOrLinebacker()
        {
            using var temp = new TempDirectoryScope("vmw-a6-custom-v2");
            var host = new RecordingHost(temp.DirectoryPath);
            var store = new VehicleMultiWeaponConfigStore(temp.DirectoryPath);
            Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

            // Admin customized Bradley (changed slot 1 from TOW 24304 -> custom 61234) and Linebacker (already 3 custom slots).
            var customV2 = @"{
  ""schemaVersion"": 2,
  ""profiles"": [
    {
      ""profileId"": ""m2a3_bradley_gunner"",
      ""enabled"": true,
      ""vehicleId"": 19001,
      ""vehicleGuid"": ""a66d7b95dd204953a0d0f7e5012a2ffe"",
      ""seatIndex"": 1,
      ""weapons"": [
        { ""slotKey"": ""m242_25mm"", ""itemId"": 13940, ""defaultFiremode"": 2 },
        { ""slotKey"": ""custom_atgm"", ""itemId"": 61234, ""defaultFiremode"": 1 }
      ]
    },
    {
      ""profileId"": ""m6_linebacker_gunner"",
      ""enabled"": true,
      ""vehicleId"": 47730,
      ""vehicleGuid"": ""c320f8f5e41c4f6d9addb1a4f8849066"",
      ""seatIndex"": 1,
      ""weapons"": [
        { ""slotKey"": ""m242_25mm"", ""itemId"": 13940, ""defaultFiremode"": 2 },
        { ""slotKey"": ""custom_mg"", ""itemId"": 61235, ""defaultFiremode"": 2 },
        { ""slotKey"": ""fim92_stinger"", ""itemId"": 31014, ""defaultFiremode"": 1 }
      ]
    }
  ]
}";
            File.WriteAllText(store.ConfigFilePath, customV2, Encoding.UTF8);
            var mig = store.LoadOrCreate(host);

            var brad = mig.FindMatchingProfile(Guid.Parse("a66d7b95dd204953a0d0f7e5012a2ffe"), 19001, 1);
            AssertEx.Require(brad != null && brad.Weapons.Count == 2 && brad.Weapons[1].ItemId == 61234,
                "A6: Admin-customized Bradley profile MUST NOT have 49708 inserted during v2->v3");

            var lb = mig.FindMatchingProfile(Guid.Parse("c320f8f5e41c4f6d9addb1a4f8849066"), 47730, 1);
            AssertEx.Require(lb != null && lb.Weapons.Count == 3 && lb.Weapons[1].ItemId == 61235,
                "A6: Admin-customized 3-slot Linebacker profile MUST NOT have 49708 inserted during v2->v3");
        }

        private static void TestPlaytest6V37_Stryker5621And33023CommanderM257SmokeAndV3ToV4Migration()
        {
            var def = VehicleMultiWeaponConfig.CreateDefault();
            AssertEx.Require(VehicleMultiWeaponConfig.CurrentSchemaVersion >= 5, "VehicleMultiWeapon schema version >= 5");

            // 1. M1126 Stryker ICV (5621, Seat 1 CROWS II): M2HB .50cal (34703 AUTO) <-> M257 Smoke (31019 SEMI)
            var icv = def.FindMatchingProfile(Guid.Parse("5b8e5bfa6ab1467eaa45b875f23c36b7"), 5621, seatIndex: 1);
            AssertEx.Require(icv != null && icv.ProfileId == "stryker_m1126_icv_commander", "M1126 Stryker ICV commander profile present");
            AssertEx.Equal(2, icv.Weapons.Count, "Stryker ICV Seat 1 has 2 V-switch slots");
            AssertEx.Equal("m2hb_50cal", icv.Weapons[0].SlotKey, "Stryker ICV slot 0 = m2hb_50cal");
            AssertEx.Equal((ushort)34703, icv.Weapons[0].ItemId, "Stryker ICV slot 0 = 34703 CROWS M2HB");
            AssertEx.Equal(WeaponSlotConfig.DefaultAutoFiremode, icv.Weapons[0].DefaultFiremode, "Stryker ICV slot 0 AUTO");
            AssertEx.Equal("m257_smoke", icv.Weapons[1].SlotKey, "Stryker ICV slot 1 = m257_smoke");
            AssertEx.Equal((ushort)31019, icv.Weapons[1].ItemId, "Stryker ICV slot 1 = 31019 M257 Smoke");
            AssertEx.Equal(WeaponSlotConfig.SemiFiremode, icv.Weapons[1].DefaultFiremode, "Stryker ICV slot 1 SEMI");
            AssertEx.Require(def.FindMatchingProfile(Guid.Parse("5b8e5bfa6ab1467eaa45b875f23c36b7"), 5621, seatIndex: 0) == null,
                "Stryker ICV Seat 0 (driver) has no multi-weapon profile");

            // 2. M1128 Stryker MGS (33023, Seat 2 Commander): digital CROWS II M2HB .50cal (34703 AUTO) <-> M257 Smoke (31019 SEMI)
            var mgs = def.FindMatchingProfile(Guid.Parse("3322df3ae565455c8cff7fca0db79174"), 33023, seatIndex: 2);
            AssertEx.Require(mgs != null && mgs.ProfileId == "stryker_m1128_mgs_commander", "M1128 Stryker MGS commander profile present");
            AssertEx.Equal(2, mgs.Weapons.Count, "Stryker MGS Seat 2 has 2 V-switch slots");
            AssertEx.Equal("m2hb_50cal", mgs.Weapons[0].SlotKey, "Stryker MGS slot 0 = m2hb_50cal");
            AssertEx.Equal((ushort)34703, mgs.Weapons[0].ItemId, "Stryker MGS slot 0 = 34703 CROWS II M2HB");
            AssertEx.Equal(WeaponSlotConfig.DefaultAutoFiremode, mgs.Weapons[0].DefaultFiremode, "Stryker MGS slot 0 AUTO");
            AssertEx.Equal("m257_smoke", mgs.Weapons[1].SlotKey, "Stryker MGS slot 1 = m257_smoke");
            AssertEx.Equal((ushort)31019, mgs.Weapons[1].ItemId, "Stryker MGS slot 1 = 31019 M257 Smoke");
            AssertEx.Equal(WeaponSlotConfig.SemiFiremode, mgs.Weapons[1].DefaultFiremode, "Stryker MGS slot 1 SEMI");
            AssertEx.Require(def.FindMatchingProfile(Guid.Parse("3322df3ae565455c8cff7fca0db79174"), 33023, seatIndex: 1) == null,
                "Stryker MGS Seat 1 (105mm main gun) has no multi-weapon profile");

            // 3. v3 -> v4 migration appends both Stryker commander smoke profiles, writes .v3.bak, and preserves custom/disabled overrides.
            using var temp = new TempDirectoryScope("vmw-v3-to-v4");
            var host = new RecordingHost(temp.DirectoryPath);
            var store = new VehicleMultiWeaponConfigStore(temp.DirectoryPath);
            Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

            var legacyV3 = @"{
  ""schemaVersion"": 3,
  ""profiles"": [
    {
      ""profileId"": ""m1a2_abrams_commander"",
      ""enabled"": false,
      ""vehicleId"": 19002,
      ""vehicleGuid"": ""7cb6137e79c74b0ba0d95a648bf8a0a1"",
      ""seatIndex"": 2,
      ""weapons"": [
        { ""slotKey"": ""m2hb_50cal"", ""itemId"": 34703, ""defaultFiremode"": 2 },
        { ""slotKey"": ""m257_smoke"", ""itemId"": 31019, ""defaultFiremode"": 1 }
      ]
    },
    {
      ""profileId"": ""custom_v3_vehicle"",
      ""enabled"": true,
      ""vehicleId"": 61888,
      ""seatIndex"": 1,
      ""weapons"": [
        { ""slotKey"": ""gun_a"", ""itemId"": 61010, ""defaultFiremode"": 2 },
        { ""slotKey"": ""gun_b"", ""itemId"": 61011, ""defaultFiremode"": 1 }
      ]
    }
  ]
}";
            File.WriteAllText(store.ConfigFilePath, legacyV3, Encoding.UTF8);

            var mig = store.LoadOrCreate(host);
            AssertEx.Equal(VehicleMultiWeaponConfig.CurrentSchemaVersion, mig.SchemaVersion, "v3 -> current bumped schemaVersion");
            AssertEx.Require(File.Exists(store.ConfigFilePath + ".v3.bak"), "v3 -> current wrote .v3.bak rollback backup");

            var migIcv = mig.FindMatchingProfile(Guid.Parse("5b8e5bfa6ab1467eaa45b875f23c36b7"), 5621, 1);
            AssertEx.Require(migIcv != null && migIcv.Weapons.Count == 2 && migIcv.Weapons[1].ItemId == 31019,
                "v3 -> current appended stryker_m1126_icv_commander with M257 smoke (31019)");

            var migMgs = mig.FindMatchingProfile(Guid.Parse("3322df3ae565455c8cff7fca0db79174"), 33023, 2);
            AssertEx.Require(migMgs != null && migMgs.Weapons.Count == 2 && migMgs.Weapons[0].ItemId == 34703 && migMgs.Weapons[1].ItemId == 31019,
                "v3 -> current appended stryker_m1128_mgs_commander with CROWS II M2HB (34703) and M257 smoke (31019)");

            var migAbrams = mig.Profiles.Find(p => p.ProfileId == "m1a2_abrams_commander");
            AssertEx.Require(migAbrams != null && !migAbrams.Enabled, "v3 -> current preserved disabled operator override");
            AssertEx.Require(mig.Profiles.Exists(p => p.ProfileId == "custom_v3_vehicle"), "v3 -> current preserved custom operator profile");

            // Idempotent reload on current schema creates no .bak!
            var reloaded = store.LoadOrCreate(host);
            AssertEx.Equal(VehicleMultiWeaponConfig.CurrentSchemaVersion, reloaded.SchemaVersion, "current reload stays current");
            AssertEx.Require(!File.Exists(store.ConfigFilePath + $".v{VehicleMultiWeaponConfig.CurrentSchemaVersion}.bak"), "current reload does NOT re-run migration");
        }

        private static void TestPlaytest7V38_GuidedOrdnanceV10ToV11MigrationAndArmingDistanceRoundTrip()
        {
            using (var temp = new TempDirectoryScope("guided-store-v10-v11"))
            {
                var host = new RecordingHost(temp.DirectoryPath);
                var store = new GuidedOrdnanceConfigStore(temp.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

                var legacyV10 = @"{
  ""schemaVersion"": 10,
  ""classMatrix"": {
    ""AA_VEHICLE"": { ""defaultArmingDistanceMeters"": 14 },
    ""AT_GROUND_VEHICLE"": { ""defaultArmingDistanceMeters"": 14 },
    ""AT_HANDHELD"": { ""defaultArmingDistanceMeters"": 16 },
    ""AGM_AIR_TO_GROUND"": { ""defaultArmingDistanceMeters"": 7.5 }
  },
  ""weapons"": [
    { ""profileId"": ""tow2_digital_atgm"", ""enabled"": true, ""weaponItemId"": 24304, ""weaponClass"": ""AtGroundVehicle"", ""guidanceKind"": ""AtgmSaclos"", ""armingDistanceMeters"": 14, ""vehicleDamage"": 4850 },
    { ""profileId"": ""konkurs_9m113_atgm"", ""enabled"": true, ""weaponItemId"": 49419, ""weaponClass"": ""AtGroundVehicle"", ""guidanceKind"": ""AtgmSaclos"", ""armingDistanceMeters"": 6.5, ""vehicleDamage"": 4550 },
    { ""profileId"": ""tunguska_9m311_sam"", ""enabled"": true, ""weaponItemId"": 49443, ""vehicleId"": 47727, ""weaponClass"": ""AaVehicle"", ""guidanceKind"": ""SamAircraftOnly"", ""armingDistanceMeters"": 14 }
  ]
}";
                File.WriteAllText(store.ConfigFilePath, legacyV10, Encoding.UTF8);

                var mig = store.LoadOrCreate(host);
                AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, mig.SchemaVersion, "GuidedOrdnanceConfigStore migrated v10 -> current");
                AssertEx.Require(File.Exists(store.ConfigFilePath + ".v10.bak"), "v10 -> current created .v10.bak backup");
                AssertEx.Equal(2.5f, mig.ClassMatrix.AtGroundVehicle.DefaultArmingDistanceMeters, "AT_GROUND_VEHICLE default arming migrated 14 -> 2.5");
                AssertEx.Equal(2.5f, mig.ClassMatrix.AtHandheld.DefaultArmingDistanceMeters, "AT_HANDHELD default arming migrated 16 -> 2.5");
                AssertEx.Equal(7.5f, mig.ClassMatrix.AgmAirToGround.DefaultArmingDistanceMeters, "Custom AGM_AIR_TO_GROUND default arming 7.5 preserved");
                AssertEx.Equal(14f, mig.ClassMatrix.AaVehicle.DefaultArmingDistanceMeters, "AA_VEHICLE default arming 14 preserved");
                AssertEx.Equal(2.5f, mig.Weapons.Find(w => w.ProfileId == "tow2_digital_atgm")!.ArmingDistanceMeters, "TOW-2 legacy 14 -> 2.5");
                AssertEx.Equal(6.5f, mig.Weapons.Find(w => w.ProfileId == "konkurs_9m113_atgm")!.ArmingDistanceMeters, "Konkurs custom operator 6.5 preserved");
                AssertEx.Equal(14f, mig.Weapons.Find(w => w.ProfileId == "tunguska_9m311_sam")!.ArmingDistanceMeters, "Tunguska SAM 14 preserved");

                // Validate RFC-8259 JSON roundtrip with System.Text.Json!
                using var doc = JsonDocument.Parse(File.ReadAllText(store.ConfigFilePath, Encoding.UTF8));
                AssertEx.Equal(GuidedOrdnanceConfig.CurrentSchemaVersion, doc.RootElement.GetProperty("schemaVersion").GetInt32(), "Serialized schemaVersion == current");
                AssertEx.Equal(
                    2.5,
                    doc.RootElement.GetProperty("classMatrix").GetProperty("AT_GROUND_VEHICLE").GetProperty("defaultArmingDistanceMeters").GetDouble(),
                    "Serialized AT_GROUND_VEHICLE.defaultArmingDistanceMeters == 2.5");
            }

            // Backup failure MUST refuse v10 -> v12 overwrite!
            using (var bakFail = new TempDirectoryScope("guided-store-v10-bakfail"))
            {
                var host = new RecordingHost(bakFail.DirectoryPath);
                var store = new GuidedOrdnanceConfigStore(bakFail.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);
                const string origV10 = "{\"schemaVersion\":10,\"weapons\":[]}";
                File.WriteAllText(store.ConfigFilePath, origV10, Encoding.UTF8);
                Directory.CreateDirectory(store.ConfigFilePath + ".v10.bak");

                var loaded = store.LoadOrCreate(host);
                AssertEx.Equal(10, loaded.SchemaVersion, "Backup failure aborts GuidedOrdnance v10 -> v12 migration");
                AssertEx.Equal(origV10, File.ReadAllText(store.ConfigFilePath, Encoding.UTF8), "Original v10 file untouched on backup failure");
            }
        }

        private static void TestPlaytest7V38_WeaponZoomSplitsV4ToV5Migration()
        {
            using var temp = new TempDirectoryScope("vmw-v4-to-v5");
            var host = new RecordingHost(temp.DirectoryPath);
            var store = new VehicleMultiWeaponConfigStore(temp.DirectoryPath);
            Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

            var legacyV4 = @"{
  ""schemaVersion"": 4,
  ""profiles"": [
    {
      ""profileId"": ""m2a3_bradley_gunner"",
      ""enabled"": true,
      ""vehicleId"": 19001,
      ""vehicleGuid"": ""a66d7b95dd204953a0d0f7e5012a2ffe"",
      ""seatIndex"": 1,
      ""weapons"": [
        { ""slotKey"": ""m242_25mm"", ""itemId"": 13940, ""defaultFiremode"": 2 },
        { ""slotKey"": ""coax_m240c"", ""itemId"": 49708, ""defaultFiremode"": 2 },
        { ""slotKey"": ""bgm71_tow2"", ""itemId"": 24304, ""defaultFiremode"": 1 }
      ]
    },
    {
      ""profileId"": ""m6_linebacker_gunner"",
      ""enabled"": true,
      ""vehicleId"": 47730,
      ""vehicleGuid"": ""c320f8f5e41c4f6d9addb1a4f8849066"",
      ""seatIndex"": 1,
      ""weapons"": [
        { ""slotKey"": ""m242_25mm"", ""itemId"": 13940, ""defaultFiremode"": 2 },
        { ""slotKey"": ""coax_m240c"", ""itemId"": 49708, ""defaultFiremode"": 2 },
        { ""slotKey"": ""fim92_stinger"", ""itemId"": 31014, ""defaultFiremode"": 1 }
      ]
    },
    {
      ""profileId"": ""stryker_m1128_mgs_commander"",
      ""enabled"": true,
      ""vehicleId"": 33023,
      ""vehicleGuid"": ""3322df3ae565455c8cff7fca0db79174"",
      ""seatIndex"": 2,
      ""weapons"": [
        { ""slotKey"": ""m2hb_50cal"", ""itemId"": 34703, ""defaultFiremode"": 2 },
        { ""slotKey"": ""m257_smoke"", ""itemId"": 31019, ""defaultFiremode"": 1 }
      ]
    },
    {
      ""profileId"": ""m1117_asv_gunner"",
      ""enabled"": false,
      ""vehicleId"": 33043,
      ""vehicleGuid"": ""7f23df5ab1a049b89a8504edfe18e77e"",
      ""seatIndex"": 1,
      ""weapons"": [
        { ""slotKey"": ""mk19_40mm"", ""itemId"": 49704, ""defaultFiremode"": 2 },
        { ""slotKey"": ""m2hb_50cal"", ""itemId"": 34703, ""defaultFiremode"": 2 }
      ]
    },
    {
      ""profileId"": ""m1a2_abrams_commander"",
      ""enabled"": true,
      ""vehicleId"": 19002,
      ""vehicleGuid"": ""7cb6137e79c74b0ba0d95a648bf8a0a1"",
      ""seatIndex"": 2,
      ""weapons"": [
        { ""slotKey"": ""m2hb_50cal"", ""itemId"": 34703, ""defaultFiremode"": 2 },
        { ""slotKey"": ""m257_smoke"", ""itemId"": 31019, ""defaultFiremode"": 1 }
      ]
    },
    {
      ""profileId"": ""ah1z_viper_pilot"",
      ""enabled"": true,
      ""vehicleId"": 12006,
      ""vehicleGuid"": ""d339b41a1df8438bb173ed94dbe4072f"",
      ""seatIndex"": 0,
      ""weapons"": [
        { ""slotKey"": ""hydra70_nar"", ""itemId"": 34700, ""defaultFiremode"": 2 },
        { ""slotKey"": ""aim9m_sidewinder"", ""itemId"": 49706, ""defaultFiremode"": 1 }
      ]
    }
  ]
}";
            File.WriteAllText(store.ConfigFilePath, legacyV4, Encoding.UTF8);

            // Default v5 config MUST NOT contain ah1z_viper_pilot; Sidewinder (49706) lives ONLY on ah1z_viper_gunner (Seat 1).
            var def = VehicleMultiWeaponConfig.CreateDefault();
            AssertEx.Require(!def.Profiles.Exists(p => p.ProfileId == "ah1z_viper_pilot"),
                "Default v5 VehicleMultiWeaponConfig has NO ah1z_viper_pilot profile");
            AssertEx.Require(def.FindMatchingProfile(Guid.Parse("d339b41a1df8438bb173ed94dbe4072f"), 12006, 0) == null,
                "AH-1Z Viper Seat 0 (pilot) has NO multi-weapon V-switch profile");
            var sidewinderProfiles = def.Profiles.FindAll(p => p.Weapons.Exists(w => w.ItemId == 49706));
            AssertEx.Equal(1, sidewinderProfiles.Count, "AIM-9M Sidewinder (49706) exists on EXACTLY 1 VehicleMultiWeapon profile");
            AssertEx.Equal("ah1z_viper_gunner", sidewinderProfiles[0].ProfileId, "Only ah1z_viper_gunner owns Sidewinder (49706)");
            AssertEx.Equal((byte)1, sidewinderProfiles[0].SeatIndex, "Sidewinder (49706) owner is Seat 1 (gunner)");

            var mig = store.LoadOrCreate(host);
            AssertEx.Equal(VehicleMultiWeaponConfig.CurrentSchemaVersion, mig.SchemaVersion, "v4 -> current bumped schemaVersion");
            AssertEx.Require(File.Exists(store.ConfigFilePath + ".v4.bak"), "v4 -> current created .v4.bak backup");
            AssertEx.Equal((ushort)49713, mig.Profiles.Find(p => p.ProfileId == "m2a3_bradley_gunner")!.Weapons[1].ItemId, "Bradley coax upgraded to 49713");
            AssertEx.Equal((ushort)49713, mig.Profiles.Find(p => p.ProfileId == "m6_linebacker_gunner")!.Weapons[1].ItemId, "Linebacker coax upgraded to 49713");
            AssertEx.Equal((ushort)34703, mig.Profiles.Find(p => p.ProfileId == "stryker_m1128_mgs_commander")!.Weapons[0].ItemId, "Stryker MGS retains digital CROWS II 34703");
            var m1117 = mig.Profiles.Find(p => p.ProfileId == "m1117_asv_gunner")!;
            AssertEx.Require(!m1117.Enabled && m1117.Weapons[1].ItemId == 49712, "M1117 preserved disabled flag and upgraded coax M2HB to 49712");
            AssertEx.Equal((ushort)34703, mig.Profiles.Find(p => p.ProfileId == "m1a2_abrams_commander")!.Weapons[0].ItemId, "Abrams CROWS stays 34703");
            AssertEx.Require(!mig.Profiles.Exists(p => p.ProfileId == "ah1z_viper_pilot"),
                "v4 -> current migration removed legacy ah1z_viper_pilot duplicate Sidewinder profile");
            AssertEx.Require(mig.Profiles.Exists(p => p.ProfileId == "ah1z_viper_gunner" && p.Weapons.Exists(w => w.ItemId == 49706)),
                "v4 -> current migration kept Sidewinder (49706) on ah1z_viper_gunner (Seat 1)");

            // Admin-customized ah1z_viper_pilot MUST NOT be removed during v4 -> v5 migration.
            using var customTemp = new TempDirectoryScope("vmw-v4-to-v5-custom-viper");
            var customStore = new VehicleMultiWeaponConfigStore(customTemp.DirectoryPath);
            Directory.CreateDirectory(Path.GetDirectoryName(customStore.ConfigFilePath)!);
            var customV4 = @"{
  ""schemaVersion"": 4,
  ""profiles"": [
    {
      ""profileId"": ""ah1z_viper_pilot"",
      ""enabled"": true,
      ""vehicleId"": 12006,
      ""seatIndex"": 0,
      ""weapons"": [
        { ""slotKey"": ""hydra70_nar"", ""itemId"": 34700, ""defaultFiremode"": 2 },
        { ""slotKey"": ""custom_gun"", ""itemId"": 61999, ""defaultFiremode"": 1 }
      ]
    }
  ]
}";
            File.WriteAllText(customStore.ConfigFilePath, customV4, Encoding.UTF8);
            var customMig = customStore.LoadOrCreate(host);
            AssertEx.Require(customMig.Profiles.Exists(p => p.ProfileId == "ah1z_viper_pilot" && p.Weapons[1].ItemId == 61999),
                "v4 -> v5 migration preserved admin-customized ah1z_viper_pilot profile");
        }

        private static void TestPlaytest8V39_Lav25CoaxSmokeAndStrykerMgsCrowsV5ToV6Migration()
        {
            AssertEx.Equal(6, VehicleMultiWeaponConfig.CurrentSchemaVersion, "v39 VehicleMultiWeapon schema version == 6");
            var def = VehicleMultiWeaponConfig.CreateDefault();

            // 1. Default LAV-25 (5802, Seat 1 Gunner) has 25mm M242 (13940) + coax M240C (49713) + M257 Smoke (31019).
            var lavGuid = Guid.Parse("6495875b43da40b89f4e38f3c87d7c0c");
            var lav = def.FindMatchingProfile(lavGuid, 5802, seatIndex: 1);
            AssertEx.Require(lav != null && lav.ProfileId == "lav25_gunner", "Default v6 config contains lav25_gunner");
            AssertEx.Equal(3, lav.Weapons.Count, "LAV-25 Seat 1 has 3 V-switch slots");
            AssertEx.Equal("m242_25mm", lav.Weapons[0].SlotKey, "LAV-25 slot 0 key");
            AssertEx.Equal((ushort)13940, lav.Weapons[0].ItemId, "LAV-25 slot 0 = 13940 M242");
            AssertEx.Equal(WeaponSlotConfig.DefaultAutoFiremode, lav.Weapons[0].DefaultFiremode, "LAV-25 M242 AUTO");
            AssertEx.Equal("coax_m240c", lav.Weapons[1].SlotKey, "LAV-25 slot 1 key");
            AssertEx.Equal((ushort)49713, lav.Weapons[1].ItemId, "LAV-25 slot 1 = 49713 coax M240C");
            AssertEx.Equal(WeaponSlotConfig.DefaultAutoFiremode, lav.Weapons[1].DefaultFiremode, "LAV-25 coax M240C AUTO");
            AssertEx.Equal("m257_smoke", lav.Weapons[2].SlotKey, "LAV-25 slot 2 key");
            AssertEx.Equal((ushort)31019, lav.Weapons[2].ItemId, "LAV-25 slot 2 = 31019 M257 Smoke");
            AssertEx.Equal(WeaponSlotConfig.SemiFiremode, lav.Weapons[2].DefaultFiremode, "LAV-25 M257 Smoke SEMI");
            AssertEx.Require(def.FindMatchingProfile(lavGuid, 5802, seatIndex: 0) == null, "LAV-25 Seat 0 driver has no V-switch profile");
            AssertEx.Require(def.FindMatchingProfile(lavGuid, 5802, seatIndex: 2) == null, "LAV-25 Seat 2 pintle M240G has no V-switch profile");

            // 2. End-to-end V-switch cycle on LAV-25 Seat 1: 13940 -> 49713 -> 31019 -> 13940 preserving ammo & firemodes.
            using (var coordTemp = new TempDirectoryScope("lav25-coord-vswitch"))
            {
                var coordHost = new RecordingHost(coordTemp.DirectoryPath);
                var repo = new VehicleWeaponStateRepository(coordTemp.DirectoryPath);
                repo.Load(coordHost);
                var adapter = new FakeTurretEquipmentAdapter();
                adapter.RegisterAsset(new FakeWeaponAsset(13940, Guid.Empty, 49566, defaultAmmo: 60, defaultFiremode: WeaponSlotConfig.DefaultAutoFiremode));
                adapter.RegisterAsset(new FakeWeaponAsset(49713, Guid.Empty, 49576, defaultAmmo: 200, defaultFiremode: WeaponSlotConfig.DefaultAutoFiremode));
                adapter.RegisterAsset(new FakeWeaponAsset(31019, Guid.Empty, 24201, defaultAmmo: 8, defaultFiremode: WeaponSlotConfig.SemiFiremode));
                var coordinator = new VehicleMultiWeaponCoordinator(def, repo, adapter, coordHost);

                var lavVeh = new FakeVehicle(580201, 5802, lavGuid);
                lavVeh.Seats[0] = new FakeVehicleSeat(0, 0, Array.Empty<byte>());
                lavVeh.Seats[1] = new FakeVehicleSeat(1, 13940, FakeWeaponAsset.CreateWeaponState(49566, 60, WeaponSlotConfig.DefaultAutoFiremode));
                lavVeh.Seats[2] = new FakeVehicleSeat(2, 49708, FakeWeaponAsset.CreateWeaponState(49576, 200, WeaponSlotConfig.DefaultAutoFiremode));
                adapter.AddVehicle(lavVeh);

                const ulong gunnerId = 76561198000058021UL;
                var gunner = adapter.AddPlayer(gunnerId);
                adapter.SimulateVanillaEnterSeat(gunnerId, 580201, 1);
                coordinator.OnPassengerEntered(gunnerId, 580201, 5802, lavGuid, 1);
                AssertEx.Equal((ushort)13940, gunner.EquippedItemId, "LAV-25 gunner starts on M242 (13940)");
                gunner.EquipmentState[10] = 44;
                coordinator.OnFixedTick(0.02f);

                adapter.NowMilliseconds += 600;
                adapter.SimulatePressV(gunnerId, newFiremode: WeaponSlotConfig.SemiFiremode);
                coordinator.OnFixedTick(0.02f);
                AssertEx.Equal((ushort)49713, gunner.EquippedItemId, "LAV-25 V #1 switches to coax M240C (49713)");
                AssertEx.Equal(WeaponSlotConfig.DefaultAutoFiremode, gunner.EquipmentState[11], "LAV-25 coax M240C enforced AUTO");
                gunner.EquipmentState[10] = 177;
                coordinator.OnFixedTick(0.02f);

                adapter.NowMilliseconds += 600;
                adapter.SimulatePressV(gunnerId, newFiremode: WeaponSlotConfig.SemiFiremode);
                coordinator.OnFixedTick(0.02f);
                AssertEx.Equal((ushort)31019, gunner.EquippedItemId, "LAV-25 V #2 switches to M257 Smoke (31019)");
                AssertEx.Equal(WeaponSlotConfig.SemiFiremode, gunner.EquipmentState[11], "LAV-25 M257 Smoke enforced SEMI");

                adapter.NowMilliseconds += 600;
                adapter.SimulatePressV(gunnerId, newFiremode: WeaponSlotConfig.DefaultAutoFiremode);
                coordinator.OnFixedTick(0.02f);
                AssertEx.Equal((ushort)13940, gunner.EquippedItemId, "LAV-25 V #3 cycles back to M242 (13940)");
                AssertEx.Equal((byte)44, gunner.EquipmentState[10], "LAV-25 M242 preserved 44 rounds");
            }

            // 3. v5 -> v6 in-place migration: writes .v5.bak, appends lav25_gunner, restores Stryker MGS 49712 -> 34703,
            //    keeps M1117 49712, preserves disabled flag & custom profiles, and stays idempotent on reload!
            using (var temp = new TempDirectoryScope("vmw-v5-to-v6"))
            {
                var host = new RecordingHost(temp.DirectoryPath);
                var store = new VehicleMultiWeaponConfigStore(temp.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

                var legacyV5 = @"{
  ""schemaVersion"": 5,
  ""profiles"": [
    {
      ""profileId"": ""stryker_m1128_mgs_commander"",
      ""enabled"": false,
      ""vehicleId"": 33023,
      ""vehicleGuid"": ""3322df3ae565455c8cff7fca0db79174"",
      ""seatIndex"": 2,
      ""weapons"": [
        { ""slotKey"": ""m2hb_50cal"", ""itemId"": 49712, ""defaultFiremode"": 2 },
        { ""slotKey"": ""m257_smoke"", ""itemId"": 31019, ""defaultFiremode"": 1 }
      ]
    },
    {
      ""profileId"": ""m1117_asv_gunner"",
      ""enabled"": true,
      ""vehicleId"": 33043,
      ""vehicleGuid"": ""7f23df5ab1a049b89a8504edfe18e77e"",
      ""seatIndex"": 1,
      ""weapons"": [
        { ""slotKey"": ""mk19_40mm"", ""itemId"": 49704, ""defaultFiremode"": 2 },
        { ""slotKey"": ""m2hb_50cal"", ""itemId"": 49712, ""defaultFiremode"": 2 }
      ]
    },
    {
      ""profileId"": ""custom_v5_profile"",
      ""enabled"": true,
      ""vehicleId"": 61555,
      ""seatIndex"": 1,
      ""weapons"": [
        { ""slotKey"": ""primary"", ""itemId"": 61001, ""defaultFiremode"": 2 },
        { ""slotKey"": ""secondary"", ""itemId"": 61002, ""defaultFiremode"": 1 }
      ]
    }
  ]
}";
                File.WriteAllText(store.ConfigFilePath, legacyV5, Encoding.UTF8);

                var mig = store.LoadOrCreate(host);
                AssertEx.Equal(6, mig.SchemaVersion, "v5 -> v6 bumped schemaVersion to 6");
                AssertEx.Require(File.Exists(store.ConfigFilePath + ".v5.bak"), "v5 -> v6 wrote .v5.bak rollback backup");

                var migMgs = mig.Profiles.Find(p => p.ProfileId == "stryker_m1128_mgs_commander")!;
                AssertEx.Require(!migMgs.Enabled, "v5 -> v6 preserved Stryker MGS disabled override");
                AssertEx.Equal((ushort)34703, migMgs.Weapons[0].ItemId, "v5 -> v6 restored Stryker MGS m2hb_50cal 49712 -> 34703");
                AssertEx.Equal((ushort)31019, migMgs.Weapons[1].ItemId, "v5 -> v6 kept Stryker MGS M257 smoke 31019");

                var migM1117 = mig.Profiles.Find(p => p.ProfileId == "m1117_asv_gunner")!;
                AssertEx.Equal((ushort)49712, migM1117.Weapons[1].ItemId, "v5 -> v6 kept M1117 coax M2HB at 49712");

                var migLav = mig.FindMatchingProfile(lavGuid, 5802, 1);
                AssertEx.Require(migLav != null && migLav.Weapons.Count == 3 &&
                    migLav.Weapons[0].ItemId == 13940 && migLav.Weapons[1].ItemId == 49713 && migLav.Weapons[2].ItemId == 31019,
                    "v5 -> v6 appended lav25_gunner (5802 S1: 13940 / 49713 / 31019)");
                AssertEx.Require(mig.Profiles.Exists(p => p.ProfileId == "custom_v5_profile"), "v5 -> v6 preserved custom operator profile");

                var reloaded = store.LoadOrCreate(host);
                AssertEx.Equal(6, reloaded.SchemaVersion, "v6 reload stays v6");
                AssertEx.Require(!File.Exists(store.ConfigFilePath + ".v6.bak"), "v6 reload does NOT re-run migration");
            }

            // 4. Custom operator override on stryker_m1128_mgs_commander / lav25_gunner MUST NOT be overwritten during v5 -> v6!
            using (var customTemp = new TempDirectoryScope("vmw-v5-to-v6-custom"))
            {
                var host = new RecordingHost(customTemp.DirectoryPath);
                var store = new VehicleMultiWeaponConfigStore(customTemp.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

                var customV5 = @"{
  ""schemaVersion"": 5,
  ""profiles"": [
    {
      ""profileId"": ""stryker_m1128_mgs_commander"",
      ""enabled"": true,
      ""vehicleId"": 33023,
      ""seatIndex"": 2,
      ""weapons"": [
        { ""slotKey"": ""m2hb_50cal"", ""itemId"": 61999, ""defaultFiremode"": 2 },
        { ""slotKey"": ""m257_smoke"", ""itemId"": 31019, ""defaultFiremode"": 1 }
      ]
    },
    {
      ""profileId"": ""lav25_gunner"",
      ""enabled"": true,
      ""vehicleId"": 5802,
      ""seatIndex"": 1,
      ""weapons"": [
        { ""slotKey"": ""m242_25mm"", ""itemId"": 13940, ""defaultFiremode"": 2 },
        { ""slotKey"": ""custom_coax"", ""itemId"": 61888, ""defaultFiremode"": 2 }
      ]
    }
  ]
}";
                File.WriteAllText(store.ConfigFilePath, customV5, Encoding.UTF8);
                var mig = store.LoadOrCreate(host);
                AssertEx.Equal((ushort)61999, mig.Profiles.Find(p => p.ProfileId == "stryker_m1128_mgs_commander")!.Weapons[0].ItemId,
                    "v5 -> v6 preserved custom Stryker MGS operator itemId 61999");
                var customLav = mig.Profiles.Find(p => p.ProfileId == "lav25_gunner")!;
                AssertEx.Require(customLav.Weapons.Count == 2 && customLav.Weapons[1].ItemId == 61888,
                    "v5 -> v6 preserved custom operator lav25_gunner profile");
            }

            // 5. Backup failure MUST abort v5 -> v6 migration without overwriting original v5 file!
            using (var bakFail = new TempDirectoryScope("vmw-v5-to-v6-bakfail"))
            {
                var host = new RecordingHost(bakFail.DirectoryPath);
                var store = new VehicleMultiWeaponConfigStore(bakFail.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);
                const string origV5 = "{\"schemaVersion\":5,\"profiles\":[]}";
                File.WriteAllText(store.ConfigFilePath, origV5, Encoding.UTF8);
                Directory.CreateDirectory(store.ConfigFilePath + ".v5.bak");

                var loaded = store.LoadOrCreate(host);
                AssertEx.Equal(5, loaded.SchemaVersion, "Backup failure aborts v5 -> v6 migration");
                AssertEx.Equal(origV5, File.ReadAllText(store.ConfigFilePath, Encoding.UTF8), "Original v5 file untouched on backup failure");
            }
        }
    }
}
