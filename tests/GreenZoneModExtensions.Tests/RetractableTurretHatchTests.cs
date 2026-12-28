using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using GreenZone.ModExtensions.Modules.RetractableTurretHatch;

namespace GreenZone.ModExtensions.Tests
{
    internal static class RetractableTurretHatchTests
    {
        private const ulong DriverId = 76561198000001000UL;
        private const ulong Passenger1Id = 76561198000001001UL;
        private const ulong Passenger2Id = 76561198000001002UL;
        private const ulong Passenger3Id = 76561198000001003UL;
        private const ulong GunnerId = 76561198000001004UL;
        private const ulong OutsiderId = 76561198000001005UL;

        private static readonly Guid ArmoredSuvGuid =
            Guid.Parse(RetractableTurretHatchConfig.DefaultArmoredSuvVehicleGuid);

        public static void RunAll()
        {
            TestDefaultArmoredSuvConfigCreationAndJsonRoundtrip();
            TestConfigStoreValidationFailClosedAndGuidPrecedence();
            TestSwapSeatBlockedWhenClosedAndAllowedWhenOpen();
            TestEnterVehicleBlockedOnlyWhenPredictedSeatIsClosedGunnerSeat();
            TestCloseRoofAutoSwapsGunnerIntoFirstFreeCabinSeat();
            TestCloseRoofWhenCabinFullReopensHatchSafelyWithReentrantLoopback();
            TestCloseRoofWhenCabinFullAndCannotReopenEjectsGunnerSafely();
            TestDefensiveOnPassengerAddedAndChangedSeatsGuards();
            TestReconcileCatchesMissedTransitionsReloadAndPruning();
            TestUnconfiguredVehiclesCompletelyUnaffected();
            TestStrykerM1129MortarBayClosedBlocksSeatAndRelocatesOnClose();
            TestStaticSourceContractNoHarmonyNoReflection();
        }

        private static void TestDefaultArmoredSuvConfigCreationAndJsonRoundtrip()
        {
            using var temp = new TempDirectoryScope("hatch-defaults");
            var host = new RecordingHost(temp.DirectoryPath);
            var store = new RetractableTurretHatchConfigStore(temp.DirectoryPath);

            AssertEx.Require(
                store.ConfigFilePath.EndsWith(
                    Path.Combine("Modules", "retractable-turret-hatch.config.json"),
                    StringComparison.Ordinal),
                "config path must be Modules/retractable-turret-hatch.config.json");
            AssertEx.Require(!File.Exists(store.ConfigFilePath), "config should not exist before LoadOrCreate");

            var created = store.LoadOrCreate(host);
            AssertEx.Require(File.Exists(store.ConfigFilePath), "LoadOrCreate must auto-create config file");

            // Validate RFC-8259 JSON via System.Text.Json as an independent oracle.
            var rawJson = File.ReadAllText(store.ConfigFilePath, Encoding.UTF8);
            using var doc = JsonDocument.Parse(rawJson);
            var root = doc.RootElement;
            AssertEx.Equal(1, root.GetProperty("schemaVersion").GetInt32(), "schemaVersion in JSON");
            var rules = root.GetProperty("rules");
            AssertEx.Equal(2, rules.GetArrayLength(), "default JSON must contain Armored SUV + Stryker M1129 MC rules");

            var suvJson = rules[0];
            AssertEx.Equal("armored_suv_roof_turret", suvJson.GetProperty("ruleId").GetString(), "default ruleId");
            AssertEx.Equal(47712, suvJson.GetProperty("vehicleId").GetInt32(), "Armored SUV vehicleId");
            AssertEx.Equal("4f8a2d19c6b34e7a91d5b8e3a7c24f10", suvJson.GetProperty("vehicleGuid").GetString(), "Armored SUV vehicleGuid");
            AssertEx.Equal(4, suvJson.GetProperty("gunnerSeatIndex").GetInt32(), "Armored SUV gunnerSeatIndex");
            AssertEx.Require(suvJson.GetProperty("requireRoofOpenForGunner").GetBoolean(), "requireRoofOpenForGunner");
            AssertEx.Require(suvJson.GetProperty("autoSwapGunnerOnClose").GetBoolean(), "autoSwapGunnerOnClose");
            AssertEx.Require(suvJson.GetProperty("reopenIfCabinFull").GetBoolean(), "reopenIfCabinFull");

            var fallbackJson = suvJson.GetProperty("fallbackCabinSeatIndices");
            AssertEx.Equal(3, fallbackJson.GetArrayLength(), "Armored SUV fallback cabin seats count");
            AssertEx.Equal(1, fallbackJson[0].GetInt32(), "fallback[0] == 1");
            AssertEx.Equal(2, fallbackJson[1].GetInt32(), "fallback[1] == 2");
            AssertEx.Equal(3, fallbackJson[2].GetInt32(), "fallback[2] == 3");

            // Reload from disk to prove lossless roundtrip.
            var reloaded = store.LoadOrCreate(host);
            AssertEx.Equal(created.Rules.Count, reloaded.Rules.Count, "reloaded rule count matches");
            var suv = reloaded.Rules[0];
            AssertEx.Equal("armored_suv_roof_turret", suv.RuleId, "reloaded ruleId");
            AssertEx.Require(suv.Enabled, "reloaded enabled");
            AssertEx.Equal((ushort)47712, suv.VehicleId, "reloaded vehicleId");
            AssertEx.Equal(ArmoredSuvGuid, suv.ParsedVehicleGuid, "reloaded parsed vehicleGuid");
            AssertEx.Equal((byte)4, suv.GunnerSeatIndex, "reloaded gunnerSeatIndex");
            AssertEx.Equal(3, suv.FallbackCabinSeatIndices.Count, "reloaded fallback seat count");
            AssertEx.Equal((byte)1, suv.FallbackCabinSeatIndices[0], "reloaded fallback[0]");
            AssertEx.Equal((byte)2, suv.FallbackCabinSeatIndices[1], "reloaded fallback[1]");
            AssertEx.Equal((byte)3, suv.FallbackCabinSeatIndices[2], "reloaded fallback[2]");
            AssertEx.Require(suv.RequireRoofOpenForGunner, "reloaded requireRoofOpenForGunner");
            AssertEx.Require(suv.AutoSwapGunnerOnClose, "reloaded autoSwapGunnerOnClose");
            AssertEx.Require(suv.ReopenIfCabinFull, "reloaded reopenIfCabinFull");
            AssertEx.Equal(
                RetractableTurretHatchConfig.DefaultBlockedEntryMessage,
                reloaded.BlockedEntryMessage,
                "reloaded blockedEntryMessage");
        }

        private static void TestConfigStoreValidationFailClosedAndGuidPrecedence()
        {
            using var temp = new TempDirectoryScope("hatch-validation");
            var host = new RecordingHost(temp.DirectoryPath);
            var store = new RetractableTurretHatchConfigStore(temp.DirectoryPath);

            var customJson = @"{
  ""schemaVersion"": 1,
  ""reconcileIntervalSeconds"": 0.5,
  ""blockedEntryMessage"": ""Custom open hatch message"",
  ""rules"": [
    {
      ""ruleId"": ""id_only_rule"",
      ""enabled"": true,
      ""vehicleId"": 47712,
      ""gunnerSeatIndex"": 3,
      ""fallbackCabinSeatIndices"": [1, 2, 3, 2]
    },
    {
      ""ruleId"": ""guid_exact_rule"",
      ""enabled"": true,
      ""vehicleId"": 47712,
      ""vehicleGuid"": ""4f8a2d19c6b34e7a91d5b8e3a7c24f10"",
      ""gunnerSeatIndex"": 4,
      ""fallbackCabinSeatIndices"": [1, 2, 3]
    },
    {
      ""ruleId"": ""guid_exact_rule"",
      ""enabled"": true,
      ""vehicleId"": 48000,
      ""gunnerSeatIndex"": 2,
      ""fallbackCabinSeatIndices"": [1]
    },
    {
      ""ruleId"": ""disabled_rule"",
      ""enabled"": false,
      ""vehicleId"": 49999,
      ""gunnerSeatIndex"": 2,
      ""fallbackCabinSeatIndices"": [1]
    },
    {
      ""ruleId"": ""bad_no_id_or_guid"",
      ""enabled"": true,
      ""vehicleId"": 0,
      ""vehicleGuid"": ""not-a-guid"",
      ""gunnerSeatIndex"": 2
    }
  ]
}";
            Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);
            File.WriteAllText(store.ConfigFilePath, customJson, Encoding.UTF8);

            var loaded = store.LoadOrCreate(host);
            AssertEx.Equal(3, loaded.Rules.Count, "invalid and duplicate rules must be filtered out");
            AssertEx.Equal("Custom open hatch message", loaded.BlockedEntryMessage, "custom message preserved");

            // Fallback deduplication and gunnerSeatIndex filtering on id_only_rule: [1, 2, 3, 2] with gunner=3 -> [1, 2].
            var idOnly = loaded.Rules[0];
            AssertEx.Equal(2, idOnly.FallbackCabinSeatIndices.Count, "gunnerSeatIndex and duplicate seats stripped from fallback list");
            AssertEx.Equal((byte)1, idOnly.FallbackCabinSeatIndices[0], "deduped fallback[0]");
            AssertEx.Equal((byte)2, idOnly.FallbackCabinSeatIndices[1], "deduped fallback[1]");

            // Exact GUID match must beat legacy ID-only match even when listed later.
            var byGuid = loaded.FindMatchingRule(ArmoredSuvGuid, 47712);
            AssertEx.Require(byGuid != null, "GUID match found");
            AssertEx.Equal("guid_exact_rule", byGuid.RuleId, "GUID match takes priority over legacy ID");

            // Empty GUID falls back to ID-only match.
            var byLegacyId = loaded.FindMatchingRule(Guid.Empty, 47712);
            AssertEx.Require(byLegacyId != null, "legacy ID match found");
            AssertEx.Equal("id_only_rule", byLegacyId.RuleId, "empty GUID uses legacy ID-only rule");

            // Disabled rule must never match.
            AssertEx.Require(loaded.FindMatchingRule(Guid.Empty, 49999) == null, "disabled rule must not match");

            // Corrupt JSON must fail closed without overwriting file.
            const string corruptJson = "{ \"rules\": [ BROKEN";
            File.WriteAllText(store.ConfigFilePath, corruptJson, Encoding.UTF8);
            var corruptHost = new RecordingHost(temp.DirectoryPath);
            var failedConfig = store.LoadOrCreate(corruptHost);
            AssertEx.Equal(0, failedConfig.Rules.Count, "corrupt JSON must return zero active rules");
            AssertEx.Equal(1, corruptHost.Errors.Count, "corrupt JSON must log an error");
            AssertEx.Equal(corruptJson, File.ReadAllText(store.ConfigFilePath, Encoding.UTF8), "corrupt file must not be overwritten");
        }

        private static void TestSwapSeatBlockedWhenClosedAndAllowedWhenOpen()
        {
            var adapter = new FakeHatchVehicleAdapter();
            var coordinator = new RetractableTurretHatchCoordinator(RetractableTurretHatchConfig.CreateDefault(), adapter);

            var suv = adapter.AddArmoredSuv(instanceId: 10, roofOpen: false);
            suv.Seats[0] = DriverId;
            suv.Seats[1] = Passenger1Id;

            // Swapping to gunner seat 4 while roof closed -> BLOCKED!
            var allowDriverSwapToTurret = coordinator.OnSwapSeatRequested(DriverId, 10, fromSeatIndex: 0, toSeatIndex: 4);
            AssertEx.Require(!allowDriverSwapToTurret, "swap to Seat_4 must be blocked when roof is closed");
            AssertEx.Equal(1, adapter.Notifications.Count, "blocked swap must notify player");
            AssertEx.Equal(DriverId, adapter.Notifications[0].PlayerId, "notification targets requesting player");
            AssertEx.Equal(
                RetractableTurretHatchConfig.DefaultBlockedEntryMessage,
                adapter.Notifications[0].Message,
                "blocked swap notification message");

            // Swapping to cabin seat 2 while roof closed -> ALLOWED!
            var allowPassengerSwapToCabin = coordinator.OnSwapSeatRequested(Passenger1Id, 10, fromSeatIndex: 1, toSeatIndex: 2);
            AssertEx.Require(allowPassengerSwapToCabin, "swap between cabin seats must be allowed when roof is closed");
            AssertEx.Equal(1, adapter.Notifications.Count, "allowed cabin swap must not send notification");

            // Open roof -> swapping to Seat_4 is now ALLOWED!
            suv.IsRoofOpen = true;
            var allowSwapWhenOpen = coordinator.OnSwapSeatRequested(Passenger1Id, 10, fromSeatIndex: 1, toSeatIndex: 4);
            AssertEx.Require(allowSwapWhenOpen, "swap to Seat_4 must be allowed when roof is open");
            AssertEx.Equal(1, adapter.Notifications.Count, "allowed open-roof swap must not send notification");
        }

        private static void TestEnterVehicleBlockedOnlyWhenPredictedSeatIsClosedGunnerSeat()
        {
            var adapter = new FakeHatchVehicleAdapter();
            var coordinator = new RetractableTurretHatchCoordinator(RetractableTurretHatchConfig.CreateDefault(), adapter);

            // Cabin seats 0, 1, 3 occupied; seat 2 free; roof closed -> enters Seat_2 (ALLOWED).
            var suv = adapter.AddArmoredSuv(instanceId: 20, roofOpen: false);
            suv.Seats[0] = DriverId;
            suv.Seats[1] = Passenger1Id;
            suv.Seats[3] = Passenger3Id;

            var allowWhenCabinHasFreeSeat = coordinator.OnEnterVehicleRequested(OutsiderId, 20);
            AssertEx.Require(allowWhenCabinHasFreeSeat, "entry must be allowed when a cabin seat (Seat_2) is free");
            AssertEx.Equal(0, adapter.Notifications.Count, "no notification when cabin seat is free");

            // Fill Seat_2 so seats 0..3 are ALL occupied and ONLY Seat_4 is free while roof closed -> BLOCKED!
            suv.Seats[2] = Passenger2Id;
            var allowWhenOnlyGunnerFreeClosed = coordinator.OnEnterVehicleRequested(OutsiderId, 20);
            AssertEx.Require(!allowWhenOnlyGunnerFreeClosed, "entry must be blocked when 0..3 are full and only closed Seat_4 is free");
            AssertEx.Equal(1, adapter.Notifications.Count, "blocked entry must notify player");
            AssertEx.Equal(OutsiderId, adapter.Notifications[0].PlayerId, "notification targets entering player");

            // Open roof -> entering Seat_4 when 0..3 are full is now ALLOWED!
            suv.IsRoofOpen = true;
            var allowWhenOnlyGunnerFreeOpen = coordinator.OnEnterVehicleRequested(OutsiderId, 20);
            AssertEx.Require(allowWhenOnlyGunnerFreeOpen, "entry into Seat_4 must be allowed when roof is open");
            AssertEx.Equal(1, adapter.Notifications.Count, "allowed open-roof entry must not send notification");
        }

        private static void TestCloseRoofAutoSwapsGunnerIntoFirstFreeCabinSeat()
        {
            var adapter = new FakeHatchVehicleAdapter();
            var coordinator = new RetractableTurretHatchCoordinator(RetractableTurretHatchConfig.CreateDefault(), adapter);

            // Case 1: Seats 1, 2, 3 all free -> gunner swaps 4 -> 1.
            var suv1 = adapter.AddArmoredSuv(instanceId: 30, roofOpen: true);
            suv1.Seats[0] = DriverId;
            suv1.Seats[4] = GunnerId;
            coordinator.OnPassengerAdded(30, 4, GunnerId);

            suv1.IsRoofOpen = false;
            coordinator.OnVehicleSirensUpdated(30);

            AssertEx.Equal(0UL, suv1.Seats[4], "Seat_4 cleared after relocation");
            AssertEx.Equal(GunnerId, suv1.Seats[1], "gunner relocated into first free cabin seat (Seat_1)");
            AssertEx.Require(!suv1.IsRoofOpen, "roof remains closed when cabin had space");
            AssertEx.Equal(1, adapter.SwapCalls.Count, "exact single swap recorded");
            AssertEx.Equal(0, adapter.SetSirensCalls.Count, "roof must not be re-opened when cabin had space");
            AssertEx.Equal(1, adapter.Notifications.Count, "relocated gunner notified");
            AssertEx.Equal(GunnerId, adapter.Notifications[0].PlayerId, "relocation notification targets gunner");

            // Case 2: Seat_1 occupied -> gunner swaps 4 -> 2.
            var suv2 = adapter.AddArmoredSuv(instanceId: 31, roofOpen: true);
            suv2.Seats[0] = DriverId;
            suv2.Seats[1] = Passenger1Id;
            suv2.Seats[4] = GunnerId;
            coordinator.OnPassengerAdded(31, 4, GunnerId);

            suv2.IsRoofOpen = false;
            coordinator.OnVehicleSirensUpdated(31);

            AssertEx.Equal(0UL, suv2.Seats[4], "Seat_4 cleared on suv2");
            AssertEx.Equal(GunnerId, suv2.Seats[2], "gunner relocated into Seat_2 when Seat_1 occupied");

            // Case 3: Seat_1 and Seat_2 occupied -> gunner swaps 4 -> 3.
            var suv3 = adapter.AddArmoredSuv(instanceId: 32, roofOpen: true);
            suv3.Seats[0] = DriverId;
            suv3.Seats[1] = Passenger1Id;
            suv3.Seats[2] = Passenger2Id;
            suv3.Seats[4] = GunnerId;
            coordinator.OnPassengerAdded(32, 4, GunnerId);

            suv3.IsRoofOpen = false;
            coordinator.OnVehicleSirensUpdated(32);

            AssertEx.Equal(0UL, suv3.Seats[4], "Seat_4 cleared on suv3");
            AssertEx.Equal(GunnerId, suv3.Seats[3], "gunner relocated into Seat_3 when Seats 1 & 2 occupied");

            // Case 4: No gunner in Seat_4 -> closing roof triggers zero actions.
            var suv4 = adapter.AddArmoredSuv(instanceId: 33, roofOpen: true);
            suv4.Seats[0] = DriverId;
            var swapsBefore = adapter.SwapCalls.Count;
            var notesBefore = adapter.Notifications.Count;
            suv4.IsRoofOpen = false;
            coordinator.OnVehicleSirensUpdated(33);
            AssertEx.Equal(swapsBefore, adapter.SwapCalls.Count, "no swap when Seat_4 is empty");
            AssertEx.Equal(notesBefore, adapter.Notifications.Count, "no notification when Seat_4 is empty");
        }

        private static void TestCloseRoofWhenCabinFullReopensHatchSafelyWithReentrantLoopback()
        {
            var adapter = new FakeHatchVehicleAdapter();
            var coordinator = new RetractableTurretHatchCoordinator(RetractableTurretHatchConfig.CreateDefault(), adapter);

            // Simulate Unturned's SendVehicleSirens.InvokeAndLoopback -> tellSirens -> onSirensUpdated synchronous recursion!
            adapter.OnSirensMutatedCallback = id => coordinator.OnVehicleSirensUpdated(id);

            var suv = adapter.AddArmoredSuv(instanceId: 40, roofOpen: true);
            suv.Seats[0] = DriverId;
            suv.Seats[1] = Passenger1Id;
            suv.Seats[2] = Passenger2Id;
            suv.Seats[3] = Passenger3Id;
            suv.Seats[4] = GunnerId;
            coordinator.OnPassengerAdded(40, 4, GunnerId);

            // Driver attempts to close roof while cabin 1..3 are ALL occupied!
            suv.IsRoofOpen = false;
            coordinator.OnVehicleSirensUpdated(40);

            AssertEx.Require(suv.IsRoofOpen, "roof hatch must be re-opened when cabin is full");
            AssertEx.Equal(GunnerId, suv.Seats[4], "gunner remains safely in Seat_4 with roof open");
            AssertEx.Equal(0, adapter.SwapCalls.Count, "no swap attempted when cabin is full");
            AssertEx.Equal(0, adapter.ForceRemoveCalls.Count, "no ejection when roof can be re-opened");
            AssertEx.Equal(1, adapter.SetSirensCalls.Count, "SetSirens(true) called exactly once despite re-entrant loopback");
            AssertEx.Require(adapter.SetSirensCalls[0].SirensOn, "SetSirens argument must be true");
            AssertEx.Equal(1, adapter.Notifications.Count, "driver notified that cabin is full");
            AssertEx.Equal(DriverId, adapter.Notifications[0].PlayerId, "cabin-full notification targets driver");
            AssertEx.Equal(
                RetractableTurretHatchConfig.DefaultCabinFullReopenMessage,
                adapter.Notifications[0].Message,
                "cabin-full notification message");
        }

        private static void TestCloseRoofWhenCabinFullAndCannotReopenEjectsGunnerSafely()
        {
            // Sub-case A: Battery died / vehicle underwater (CanReopenHatch = false) -> must NOT reopen (avoid infinite loop), ejects gunner!
            var adapter = new FakeHatchVehicleAdapter();
            var coordinator = new RetractableTurretHatchCoordinator(RetractableTurretHatchConfig.CreateDefault(), adapter);

            var suv = adapter.AddArmoredSuv(instanceId: 50, roofOpen: true, canReopenHatch: false);
            suv.Seats[0] = DriverId;
            suv.Seats[1] = Passenger1Id;
            suv.Seats[2] = Passenger2Id;
            suv.Seats[3] = Passenger3Id;
            suv.Seats[4] = GunnerId;
            coordinator.OnPassengerAdded(50, 4, GunnerId);

            suv.IsRoofOpen = false;
            coordinator.OnVehicleSirensUpdated(50);

            AssertEx.Equal(0, adapter.SetSirensCalls.Count, "must NOT call SetSirens(true) when CanReopenHatch is false");
            AssertEx.Equal(1, adapter.ForceRemoveCalls.Count, "gunner must be safely ejected when hatch cannot reopen and cabin is full");
            AssertEx.Equal(GunnerId, adapter.ForceRemoveCalls[0].PlayerId, "ejected player is gunner");
            AssertEx.Equal(0UL, suv.Seats[4], "Seat_4 emptied after ejection");
            AssertEx.Equal(1, adapter.Notifications.Count, "ejected gunner notified");
            AssertEx.Equal(GunnerId, adapter.Notifications[0].PlayerId, "ejection notification targets gunner");

            // Sub-case B: Rule explicitly sets ReopenIfCabinFull = false -> ejects gunner instead of reopening.
            var cfg = RetractableTurretHatchConfig.CreateDefault();
            cfg.Rules[0].ReopenIfCabinFull = false;
            var adapterB = new FakeHatchVehicleAdapter();
            var coordinatorB = new RetractableTurretHatchCoordinator(cfg, adapterB);

            var suvB = adapterB.AddArmoredSuv(instanceId: 51, roofOpen: true, canReopenHatch: true);
            suvB.Seats[0] = DriverId;
            suvB.Seats[1] = Passenger1Id;
            suvB.Seats[2] = Passenger2Id;
            suvB.Seats[3] = Passenger3Id;
            suvB.Seats[4] = GunnerId;

            suvB.IsRoofOpen = false;
            coordinatorB.OnVehicleSirensUpdated(51);

            AssertEx.Equal(0, adapterB.SetSirensCalls.Count, "must not reopen when ReopenIfCabinFull is false");
            AssertEx.Equal(1, adapterB.ForceRemoveCalls.Count, "ejects gunner when ReopenIfCabinFull is false and cabin full");
        }

        private static void TestDefensiveOnPassengerAddedAndChangedSeatsGuards()
        {
            var adapter = new FakeHatchVehicleAdapter();
            var coordinator = new RetractableTurretHatchCoordinator(RetractableTurretHatchConfig.CreateDefault(), adapter);

            // Guard A: Gunner force-added into closed Seat_4 while Seat_1 occupied & Seat_2 free -> relocated to Seat_2!
            var suvA = adapter.AddArmoredSuv(instanceId: 60, roofOpen: false);
            suvA.Seats[0] = DriverId;
            suvA.Seats[1] = Passenger1Id;
            suvA.Seats[4] = GunnerId;

            coordinator.OnPassengerAdded(60, seatIndex: 4, playerId: GunnerId);

            AssertEx.Equal(0UL, suvA.Seats[4], "defensive guard cleared closed Seat_4");
            AssertEx.Equal(GunnerId, suvA.Seats[2], "defensive guard relocated gunner to first free cabin seat (Seat_2)");
            AssertEx.Require(!suvA.IsRoofOpen, "defensive guard must NOT open roof for unauthorized gunner");
            AssertEx.Equal(0, adapter.SetSirensCalls.Count, "defensive guard never toggles sirens");
            AssertEx.Equal(1, adapter.Notifications.Count, "defensive guard notifies player");

            // Guard B: Gunner force-added into closed Seat_4 while cabin 1..3 ALL full -> ejected!
            var suvB = adapter.AddArmoredSuv(instanceId: 61, roofOpen: false);
            suvB.Seats[0] = DriverId;
            suvB.Seats[1] = Passenger1Id;
            suvB.Seats[2] = Passenger2Id;
            suvB.Seats[3] = Passenger3Id;
            suvB.Seats[4] = GunnerId;

            coordinator.OnPassengerAdded(61, seatIndex: 4, playerId: GunnerId);

            AssertEx.Equal(0UL, suvB.Seats[4], "defensive guard ejected gunner from closed Seat_4 when cabin full");
            AssertEx.Equal(1, adapter.ForceRemoveCalls.Count, "force-remove called when cabin full");
            AssertEx.Equal(GunnerId, adapter.ForceRemoveCalls[0].PlayerId, "ejected player matches gunner");
            AssertEx.Require(!suvB.IsRoofOpen, "roof remains closed");

            // Guard C: Gunner swapped into closed Seat_4 bypassing onSwapSeatRequested -> relocated back to cabin!
            var suvC = adapter.AddArmoredSuv(instanceId: 62, roofOpen: false);
            suvC.Seats[0] = DriverId;
            suvC.Seats[4] = GunnerId;

            coordinator.OnPassengerChangedSeats(62, fromSeatIndex: 1, toSeatIndex: 4, playerId: GunnerId);

            AssertEx.Equal(0UL, suvC.Seats[4], "defensive seat-change guard cleared Seat_4");
            AssertEx.Equal(GunnerId, suvC.Seats[1], "defensive seat-change guard moved gunner to Seat_1");

            // Guard D: Gunner added into Seat_4 while roof OPEN -> completely allowed!
            var suvD = adapter.AddArmoredSuv(instanceId: 63, roofOpen: true);
            suvD.Seats[0] = DriverId;
            suvD.Seats[4] = GunnerId;
            var swapsBefore = adapter.SwapCalls.Count;
            var ejectsBefore = adapter.ForceRemoveCalls.Count;

            coordinator.OnPassengerAdded(63, seatIndex: 4, playerId: GunnerId);

            AssertEx.Equal(GunnerId, suvD.Seats[4], "open-roof Seat_4 entry untouched");
            AssertEx.Equal(swapsBefore, adapter.SwapCalls.Count, "no swap when roof open");
            AssertEx.Equal(ejectsBefore, adapter.ForceRemoveCalls.Count, "no eject when roof open");
        }

        private static void TestReconcileCatchesMissedTransitionsReloadAndPruning()
        {
            var adapter = new FakeHatchVehicleAdapter();
            var coordinator = new RetractableTurretHatchCoordinator(RetractableTurretHatchConfig.CreateDefault(), adapter);

            // Track SUV with open roof and full cabin + gunner.
            var suv = adapter.AddArmoredSuv(instanceId: 70, roofOpen: true);
            suv.Seats[0] = DriverId;
            suv.Seats[1] = Passenger1Id;
            suv.Seats[2] = Passenger2Id;
            suv.Seats[3] = Passenger3Id;
            suv.Seats[4] = GunnerId;
            coordinator.ReconcileLiveVehicles();
            AssertEx.Equal(1, coordinator.TrackedVehicleCount, "occupied SUV tracked after reconcile");

            // Roof flips to false without event callback -> OnFixedTick catches true->false transition and re-opens roof!
            suv.IsRoofOpen = false;
            coordinator.OnFixedTick(0.10f); // below 0.25s interval
            AssertEx.Require(!suv.IsRoofOpen, "reconcile does not run before interval elapses");
            coordinator.OnFixedTick(0.20f); // total 0.30s >= 0.25s
            AssertEx.Require(suv.IsRoofOpen, "reconcile detected missed true->false close and re-opened full-cabin roof");

            // Simulate hot-reload: brand-new coordinator discovers gunner sitting in closed roof with free cabin seat.
            var suvReload = adapter.AddArmoredSuv(instanceId: 71, roofOpen: false);
            suvReload.Seats[0] = DriverId;
            suvReload.Seats[4] = GunnerId;
            var coordinatorAfterReload = new RetractableTurretHatchCoordinator(RetractableTurretHatchConfig.CreateDefault(), adapter);
            coordinatorAfterReload.ReconcileLiveVehicles();
            AssertEx.Equal(0UL, suvReload.Seats[4], "reload reconcile cleared gunner from closed turret");
            AssertEx.Equal(GunnerId, suvReload.Seats[1], "reload reconcile moved gunner to Seat_1");

            // Vehicle destruction / removal prunes tracked vehicles.
            coordinator.OnVehicleDestroyed(70);
            AssertEx.Equal(0, coordinator.TrackedVehicleCount, "destroyed vehicle removed from tracking");
        }

        private static void TestUnconfiguredVehiclesCompletelyUnaffected()
        {
            var adapter = new FakeHatchVehicleAdapter();
            var coordinator = new RetractableTurretHatchCoordinator(RetractableTurretHatchConfig.CreateDefault(), adapter);

            var ural = adapter.AddVehicle(instanceId: 99, vehicleId: 9999, vehicleGuid: Guid.NewGuid(), seatCount: 5, roofOpen: false);
            ural.Seats[0] = DriverId;
            ural.Seats[1] = Passenger1Id;
            ural.Seats[2] = Passenger2Id;
            ural.Seats[3] = Passenger3Id;

            AssertEx.Require(coordinator.OnEnterVehicleRequested(OutsiderId, 99), "unconfigured vehicle entry always allowed");
            AssertEx.Require(coordinator.OnSwapSeatRequested(Passenger1Id, 99, 1, 4), "unconfigured vehicle swap to seat 4 always allowed");

            ural.Seats[4] = GunnerId;
            coordinator.OnPassengerAdded(99, 4, GunnerId);
            coordinator.OnVehicleSirensUpdated(99);
            coordinator.ReconcileLiveVehicles();

            AssertEx.Equal(GunnerId, ural.Seats[4], "unconfigured vehicle Seat_4 occupant completely untouched");
            AssertEx.Equal(0, adapter.SwapCalls.Count, "zero swaps on unconfigured vehicle");
            AssertEx.Equal(0, adapter.SetSirensCalls.Count, "zero siren changes on unconfigured vehicle");
            AssertEx.Equal(0, adapter.ForceRemoveCalls.Count, "zero ejects on unconfigured vehicle");
            AssertEx.Equal(0, adapter.Notifications.Count, "zero notifications on unconfigured vehicle");
            AssertEx.Equal(0, coordinator.TrackedVehicleCount, "unconfigured vehicle is never tracked");
        }

        private static void TestStrykerM1129MortarBayClosedBlocksSeatAndRelocatesOnClose()
        {
            var adapter = new FakeHatchVehicleAdapter();
            var cfg = RetractableTurretHatchConfig.CreateDefault();
            var coordinator = new RetractableTurretHatchCoordinator(cfg, adapter);

            var strykerGuid = Guid.Parse(RetractableTurretHatchConfig.DefaultStrykerM1129VehicleGuid);
            var stryker = adapter.AddVehicle(
                instanceId: 88,
                vehicleId: RetractableTurretHatchConfig.DefaultStrykerM1129VehicleId,
                vehicleGuid: strykerGuid,
                seatCount: 5,
                roofOpen: false);
            stryker.Seats[0] = DriverId;
            stryker.Seats[1] = Passenger1Id;

            // Swap to mortar Seat_2 while roof doors are closed -> BLOCKED!
            AssertEx.Require(
                !coordinator.OnSwapSeatRequested(Passenger1Id, 88, fromSeatIndex: 1, toSeatIndex: 2),
                "Stryker M1129 MC must block swapping into mortar Seat_2 while mortar doors are closed");

            // Open doors -> allowed!
            stryker.IsRoofOpen = true;
            AssertEx.Require(
                coordinator.OnSwapSeatRequested(Passenger1Id, 88, fromSeatIndex: 1, toSeatIndex: 2),
                "Stryker M1129 MC must allow mortar Seat_2 when mortar doors are open");

            // Put gunner in Seat_2 and close doors -> auto-relocates to cabin Seat_3 (since Seat_1 occupied).
            stryker.Seats[2] = GunnerId;
            coordinator.OnPassengerAdded(88, 2, GunnerId);
            stryker.IsRoofOpen = false;
            coordinator.OnVehicleSirensUpdated(88);
            AssertEx.Equal(0UL, stryker.Seats[2], "Stryker mortar Seat_2 emptied on hatch close");
            AssertEx.Equal(GunnerId, stryker.Seats[3], "Stryker mortar gunner relocated into cabin Seat_3");
        }

        private static void TestStaticSourceContractNoHarmonyNoReflection()
        {
            var srcDir = Path.GetFullPath(Path.Combine(
                AppContext.BaseDirectory, "..", "..", "..", "..", "..",
                "src", "GreenZoneModExtensions", "Modules", "RetractableTurretHatch"));

            AssertEx.Require(Directory.Exists(srcDir), $"Expected source directory to exist: {srcDir}");
            var csFiles = Directory.GetFiles(srcDir, "*.cs", SearchOption.AllDirectories);
            AssertEx.Require(csFiles.Length >= 8, "Expected all RetractableTurretHatch module source files");

            var foundModuleId = false;
            foreach (var file in csFiles)
            {
                var content = File.ReadAllText(file, Encoding.UTF8);
                var name = Path.GetFileName(file);
                AssertEx.Require(!content.Contains("HarmonyLib", StringComparison.Ordinal), $"{name} must not reference HarmonyLib");
                AssertEx.Require(!content.Contains("System.Reflection", StringComparison.Ordinal), $"{name} must not use System.Reflection");
                AssertEx.Require(!content.Contains("BindingFlags", StringComparison.Ordinal), $"{name} must not use BindingFlags");
                if (name == "RetractableTurretHatchModule.cs" &&
                    content.Contains("public const string DefaultModuleId = \"retractable-turret-hatch\";", StringComparison.Ordinal))
                {
                    foundModuleId = true;
                }
            }

            AssertEx.Require(foundModuleId, "RetractableTurretHatchModule must expose exact DefaultModuleId = \"retractable-turret-hatch\"");
        }

        private sealed class FakeHatchVehicle
        {
            public FakeHatchVehicle(uint instanceId, ushort vehicleId, Guid vehicleGuid, int seatCount, bool roofOpen, bool canReopenHatch)
            {
                InstanceId = instanceId;
                VehicleId = vehicleId;
                VehicleGuid = vehicleGuid;
                Seats = new ulong[seatCount];
                IsRoofOpen = roofOpen;
                CanReopenHatch = canReopenHatch;
            }

            public uint InstanceId { get; }
            public ushort VehicleId { get; }
            public Guid VehicleGuid { get; }
            public ulong[] Seats { get; }
            public bool IsRoofOpen { get; set; }
            public bool CanReopenHatch { get; set; }

            public VehicleHatchSnapshot ToSnapshot()
            {
                var copy = new ulong[Seats.Length];
                Array.Copy(Seats, copy, Seats.Length);
                return new VehicleHatchSnapshot(InstanceId, VehicleId, VehicleGuid, IsRoofOpen, CanReopenHatch, copy);
            }
        }

        private sealed class FakeHatchVehicleAdapter : IRetractableHatchVehicleAdapter
        {
            private readonly Dictionary<uint, FakeHatchVehicle> vehicles = new();

            public bool IsWorldLoaded { get; set; } = true;

            public Action<uint> OnSirensMutatedCallback { get; set; }

            public List<(uint VehicleId, byte FromSeat, byte ToSeat)> SwapCalls { get; } = new();

            public List<(uint VehicleId, bool SirensOn)> SetSirensCalls { get; } = new();

            public List<(uint VehicleId, ulong PlayerId)> ForceRemoveCalls { get; } = new();

            public List<(ulong PlayerId, string Message)> Notifications { get; } = new();

            public FakeHatchVehicle AddArmoredSuv(uint instanceId, bool roofOpen = false, bool canReopenHatch = true)
            {
                return AddVehicle(
                    instanceId,
                    RetractableTurretHatchConfig.DefaultArmoredSuvVehicleId,
                    ArmoredSuvGuid,
                    seatCount: 5,
                    roofOpen: roofOpen,
                    canReopenHatch: canReopenHatch);
            }

            public FakeHatchVehicle AddVehicle(
                uint instanceId,
                ushort vehicleId,
                Guid vehicleGuid,
                int seatCount,
                bool roofOpen = false,
                bool canReopenHatch = true)
            {
                var v = new FakeHatchVehicle(instanceId, vehicleId, vehicleGuid, seatCount, roofOpen, canReopenHatch);
                vehicles[instanceId] = v;
                return v;
            }

            public VehicleHatchSnapshot GetVehicleSnapshot(uint vehicleInstanceId)
            {
                return vehicles.TryGetValue(vehicleInstanceId, out var v) ? v.ToSnapshot() : null;
            }

            public IReadOnlyList<VehicleHatchSnapshot> GetLiveVehicles()
            {
                var result = new List<VehicleHatchSnapshot>(vehicles.Count);
                foreach (var v in vehicles.Values)
                {
                    result.Add(v.ToSnapshot());
                }

                return result;
            }

            public bool TrySwapPlayerSeat(uint vehicleInstanceId, byte fromSeatIndex, byte toSeatIndex)
            {
                if (!vehicles.TryGetValue(vehicleInstanceId, out var v))
                {
                    return false;
                }

                if (fromSeatIndex >= v.Seats.Length || toSeatIndex >= v.Seats.Length || fromSeatIndex == toSeatIndex)
                {
                    return false;
                }

                if (v.Seats[fromSeatIndex] == 0UL || v.Seats[toSeatIndex] != 0UL)
                {
                    return false;
                }

                v.Seats[toSeatIndex] = v.Seats[fromSeatIndex];
                v.Seats[fromSeatIndex] = 0UL;
                SwapCalls.Add((vehicleInstanceId, fromSeatIndex, toSeatIndex));
                return true;
            }

            public bool TrySetVehicleSirens(uint vehicleInstanceId, bool sirensOn)
            {
                if (!vehicles.TryGetValue(vehicleInstanceId, out var v))
                {
                    return false;
                }

                if (sirensOn && !v.CanReopenHatch)
                {
                    return false;
                }

                v.IsRoofOpen = sirensOn;
                SetSirensCalls.Add((vehicleInstanceId, sirensOn));
                OnSirensMutatedCallback?.Invoke(vehicleInstanceId);
                return true;
            }

            public bool TryForceRemovePlayer(uint vehicleInstanceId, ulong playerId)
            {
                if (!vehicles.TryGetValue(vehicleInstanceId, out var v))
                {
                    return false;
                }

                for (var i = 0; i < v.Seats.Length; i++)
                {
                    if (v.Seats[i] == playerId)
                    {
                        v.Seats[i] = 0UL;
                        ForceRemoveCalls.Add((vehicleInstanceId, playerId));
                        return true;
                    }
                }

                return false;
            }

            public void NotifyPlayer(ulong playerId, string message)
            {
                Notifications.Add((playerId, message));
            }
        }
    }
}
