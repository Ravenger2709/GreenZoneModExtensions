using System;
using System.IO;
using System.Text;
using System.Text.Json;
using GreenZone.ModExtensions.Core;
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
            AssertEx.Equal(14, jsonProfiles.GetArrayLength(), "default JSON must contain exactly 14 GreenZone profiles");

            // Reload from disk to prove deterministic lossless round-trip.
            var reloaded = store.LoadOrCreate(host);
            AssertEx.Equal(14, reloaded.Profiles.Count, "reloaded default config must have 14 profiles");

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

            AssertEx.Equal(config.Profiles.Count, reloaded.Profiles.Count, "initial and reloaded count match");
        }

        private static void TestConfigStoreReloadsCustomProfilesAndFiltersInvalidEntries()
        {
            using var temp = new TempDirectoryScope("custom-config");
            var host = new RecordingHost(temp.DirectoryPath);
            var store = new VehicleMultiWeaponConfigStore(temp.DirectoryPath);

            var customJson = @"{
  ""schemaVersion"": 1,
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
    }
}
