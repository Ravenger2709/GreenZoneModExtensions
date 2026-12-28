using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using GreenZone.ModExtensions.Modules.RetractableTurretHatch;
using GreenZone.ModExtensions.Modules.VehicleMultiWeapon;
using GreenZone.PlayerSessions;

namespace GreenZone.ModExtensions.Tests
{
    internal static class SyntheticPlayerExclusionTests
    {
        private const ulong RealHumanId = 76561197980515532UL;
        private const ulong LegacyAcceptBotId = 76561198000000001UL;
        private const ulong AnonBotId1 = 117093594606600326UL;
        private const ulong AnonBotId2 = 117093594606600332UL;

        private static readonly Guid BrdmGuid = Guid.Parse("78eff58bc0de4a43b80a5d974c8f74dc");
        private static readonly Guid ArmoredSuvGuid = Guid.Parse("4f8a2d19c6b34e7a91d5b8e3a7c24f10");

        public static void RunAll()
        {
            TestSharedSyntheticPlayerPolicy();
            TestVehicleMultiWeaponIgnoresSyntheticBots();
            TestRetractableTurretHatchIgnoresSyntheticBots();
            TestStaticRuntimeContractsForAllModules();
        }

        private static void TestSharedSyntheticPlayerPolicy()
        {
            AssertEx.Require(SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(RealHumanId),
                "real individual Steam64 account must be accepted");
            AssertEx.Require(!SyntheticPlayerFilterPolicy.ShouldExcludePlayer(RealHumanId, true, true, RealHumanId, true, 27005, false),
                "real remote Steam player must not be excluded");
            AssertEx.Require(!SyntheticPlayerFilterPolicy.ShouldExcludePlayer(RealHumanId, true, true, RealHumanId, true, 27015, true),
                "real localhost playtest player on non-zero port must not be excluded");
            AssertEx.Require(!SyntheticPlayerFilterPolicy.ShouldExcludePlayer(RealHumanId, false, false, 0UL, false, 0, false),
                "real individual Steam account without transport must not be excluded purely on missing transport");

            // Native server-owned PvE bots (k_EAccountTypeAnonUser + OwnedLocalTransport 127.0.0.1:0)
            AssertEx.Require(!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(AnonBotId1),
                "anonymous PvE bot SteamID #1 must be rejected");
            AssertEx.Require(!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(AnonBotId2),
                "anonymous PvE bot SteamID #2 must be rejected");
            AssertEx.Require(SyntheticPlayerFilterPolicy.ShouldExcludePlayer(AnonBotId1, true, false, 0UL, true, 0, true),
                "server-owned PvE bot with OwnedLocalTransport must be excluded");
            AssertEx.Require(SyntheticPlayerFilterPolicy.ShouldExcludePlayer(AnonBotId1, false, false, 0UL, false, 0, false),
                "server-owned PvE bot must remain excluded even without transport");
            AssertEx.Require(SyntheticPlayerFilterPolicy.ShouldExcludePlayer(RealHumanId, true, false, 0UL, true, 0, true),
                "OwnedLocalTransport shape (loopback port 0 without transport SteamID) must be excluded");

            // Legacy accept PvE bots (BotTransportConnection 127.0.0.1:0 reporting matching SteamID)
            AssertEx.Require(SyntheticPlayerFilterPolicy.ShouldExcludePlayer(LegacyAcceptBotId, true, true, LegacyAcceptBotId, true, 0, true),
                "legacy accept PvE bot with BotTransportConnection must be excluded");

            // Invalid / zero / non-individual account types
            AssertEx.Require(SyntheticPlayerFilterPolicy.ShouldExcludePlayer(0UL, false, false, 0UL, false, 0, false),
                "zero SteamID must be excluded");
            const ulong zeroAccountIndividual = (1UL << 56) | (1UL << 52) | (1UL << 32);
            AssertEx.Require(!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(zeroAccountIndividual),
                "zero account ID must be rejected");
            const ulong gameServerSteamId = (1UL << 56) | (3UL << 52) | 42UL;
            AssertEx.Require(!SyntheticPlayerFilterPolicy.IsIndividualSteamAccount(gameServerSteamId),
                "non-individual Steam account type must be rejected");
        }

        private static void TestVehicleMultiWeaponIgnoresSyntheticBots()
        {
            using var temp = new TempDirectoryScope("pvebot-vmw");
            var host = new RecordingHost(temp.DirectoryPath);
            var config = VehicleMultiWeaponConfig.CreateDefault();
            var repo = new VehicleWeaponStateRepository(temp.DirectoryPath);
            repo.Load(host);

            var adapter = new FakeTurretEquipmentAdapter();
            adapter.RegisterAsset(new FakeWeaponAsset(12345, Guid.Empty, defaultMagazineId: 12346, defaultAmmo: 50, defaultFiremode: 2));
            adapter.RegisterAsset(new FakeWeaponAsset(49410, Guid.Empty, defaultMagazineId: 49420, defaultAmmo: 250, defaultFiremode: 2));

            var vehicle = new FakeVehicle(500, 4401, BrdmGuid);
            vehicle.Seats[0] = new FakeVehicleSeat(0, stockTurretItemId: 0, passengerState: null);
            vehicle.Seats[1] = new FakeVehicleSeat(1, stockTurretItemId: 12345, FakeWeaponAsset.CreateWeaponState(12346, 50, 2));
            adapter.AddVehicle(vehicle);

            var coordinator = new VehicleMultiWeaponCoordinator(config, repo, adapter, host);

            // Simulate 10 anonymous PvE bots entering, pressing V, swapping seats, dying, and disconnecting
            for (ulong i = 0; i < 10; i++)
            {
                var botId = AnonBotId1 + i;
                adapter.AddPlayer(botId);
                adapter.SimulateVanillaEnterSeat(botId, 500, 1);
                coordinator.OnPassengerEntered(botId, 500, 4401, BrdmGuid, 1);
                coordinator.ReconcileSeatedPassengers();
                adapter.SimulatePressV(botId, newFiremode: 1);
                coordinator.OnFixedTick(0.05f);
                coordinator.OnBeforePassengerLeaveOrSwap(botId);
                coordinator.OnPassengerChangedSeats(botId, 500, 4401, BrdmGuid, 1, 0);
                coordinator.OnPlayerDied(botId);
                coordinator.OnPlayerDisconnected(botId);
                adapter.SimulateVanillaExitSeat(botId, 500, 1);
                adapter.RemovePlayer(botId);
            }

            AssertEx.Equal(0, coordinator.ActiveGunnerCount, "synthetic PvE bots must never create multi-weapon gunner sessions");
            AssertEx.Equal(0, adapter.EquipCalls.Count, "synthetic PvE bots must never trigger turretEquipServer calls");
            AssertEx.Require(!repo.IsDirty, "synthetic PvE bots must never dirty turret weapon persistence");

            // Confirm real human still attaches & switches cleanly right afterward
            adapter.AddPlayer(RealHumanId);
            adapter.SimulateVanillaEnterSeat(RealHumanId, 500, 1);
            coordinator.OnPassengerEntered(RealHumanId, 500, 4401, BrdmGuid, 1);
            AssertEx.Equal(1, coordinator.ActiveGunnerCount, "real player must attach after bots are ignored");
            adapter.SimulatePressV(RealHumanId, newFiremode: 1);
            coordinator.OnFixedTick(0.02f);
            AssertEx.Equal(1, adapter.EquipCalls.Count, "real player must switch to secondary PKT on V");
        }

        private static void TestRetractableTurretHatchIgnoresSyntheticBots()
        {
            using var temp = new TempDirectoryScope("pvebot-hatch");
            var host = new RecordingHost(temp.DirectoryPath);
            var config = RetractableTurretHatchConfig.CreateDefault();
            var adapter = new BotTestHatchAdapter();
            var coordinator = new RetractableTurretHatchCoordinator(config, adapter, host);

            // Closed Armored SUV with anonymous PvE bot occupying gunner seat 4
            var suv = adapter.AddSuv(instanceId: 700, roofOpen: false, seats: new ulong[] { AnonBotId1, 0UL, 0UL, 0UL, AnonBotId2 });

            AssertEx.Require(coordinator.OnEnterVehicleRequested(AnonBotId2, 700, predictedSeatIndex: 4),
                "synthetic PvE bot entry must never be blocked by RetractableTurretHatch");
            AssertEx.Require(coordinator.OnSwapSeatRequested(AnonBotId2, 700, fromSeatIndex: 1, toSeatIndex: 4),
                "synthetic PvE bot seat swap must never be blocked by RetractableTurretHatch");

            coordinator.OnPassengerAdded(700, seatIndex: 4, playerId: AnonBotId2);
            coordinator.OnPassengerChangedSeats(700, fromSeatIndex: 1, toSeatIndex: 4, playerId: AnonBotId2);
            coordinator.OnVehicleSirensUpdated(700);
            coordinator.ReconcileLiveVehicles();

            AssertEx.Equal(0, adapter.SwapCount, "synthetic PvE bot must never be relocated on closed hatch");
            AssertEx.Equal(0, adapter.ForceRemoveCount, "synthetic PvE bot must never be ejected on closed hatch");
            AssertEx.Equal(0, adapter.SetSirensCount, "synthetic PvE bot in gunner seat must never reopen hatch");
            AssertEx.Equal(0, adapter.NotifyCount, "synthetic PvE bot must never receive hatch notifications");
            AssertEx.Equal(AnonBotId2, suv.Seats[4], "synthetic PvE bot remains untouched");

            // When a real human enters closed seat 4 while bot drives seat 0 and cabin is full, real human is guarded & notified (not bot)
            var suvMixed = adapter.AddSuv(instanceId: 701, roofOpen: true, seats: new ulong[] { AnonBotId1, RealHumanId + 1, RealHumanId + 2, RealHumanId + 3, RealHumanId });
            suvMixed.RoofOpen = false;
            coordinator.OnVehicleSirensUpdated(701);

            AssertEx.Equal(1, adapter.SetSirensCount, "mixed vehicle with real gunner and full cabin must reopen hatch");
            AssertEx.Equal(1, adapter.NotifyCount, "notification must be sent once");
            AssertEx.Equal(RealHumanId, adapter.LastNotifiedPlayerId, "notification must target real gunner rather than synthetic bot driver");
        }

        private static void TestStaticRuntimeContractsForAllModules()
        {
            var pluginRoot = ResolvePluginRoot();
            var srcRoot = Path.Combine(pluginRoot, "src", "GreenZoneModExtensions");
            AssertEx.Require(Directory.Exists(srcRoot), $"Expected plugin source root: {srcRoot}");

            var allSourceFiles = Directory.GetFiles(srcRoot, "*.cs", SearchOption.AllDirectories)
                .Where(path =>
                {
                    var rel = Path.GetRelativePath(srcRoot, path);
                    var parts = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    return !parts.Contains("obj", StringComparer.OrdinalIgnoreCase) &&
                           !parts.Contains("bin", StringComparer.OrdinalIgnoreCase);
                })
                .ToArray();

            AssertEx.Require(allSourceFiles.Length >= 15, "Expected full GreenZoneModExtensions source tree");

            // 1. SyntheticPlayerGuard must delegate to shared SyntheticPlayerFilterPolicy
            var guardPath = Path.Combine(srcRoot, "Core", "SyntheticPlayerGuard.cs");
            AssertEx.Require(File.Exists(guardPath), "Core/SyntheticPlayerGuard.cs must exist");
            var guardSource = File.ReadAllText(guardPath);
            AssertEx.Require(guardSource.Contains("SyntheticPlayerFilterPolicy", StringComparison.Ordinal),
                "SyntheticPlayerGuard must reuse shared SyntheticPlayerFilterPolicy");

            // 2. Dynamically scan EVERY player-facing *Module.cs, Unturned*Adapter.cs, and CommandGzKey.cs to enforce SyntheticPlayerGuard (P1-1)
            var modulesRoot = Path.Combine(srcRoot, "Modules");
            var playerApiPattern = new Regex(@"\b(SteamPlayer|PlayerTool|UnturnedPlayer|CSteamID|Provider\.clients|PlayerLife|DamagePlayerParameters)\b", RegexOptions.CultureInvariant);
            var requiredGuardFiles = Directory.GetFiles(modulesRoot, "*.cs", SearchOption.AllDirectories)
                .Where(f =>
                {
                    var fn = Path.GetFileName(f);
                    return (fn.EndsWith("Module.cs", StringComparison.Ordinal) ||
                            (fn.StartsWith("Unturned", StringComparison.Ordinal) && fn.EndsWith("Adapter.cs", StringComparison.Ordinal))) &&
                           playerApiPattern.IsMatch(File.ReadAllText(f));
                })
                .Append(Path.Combine(srcRoot, "Core", "CommandGzKey.cs"))
                .Append(Path.Combine(srcRoot, "Core", "CommandGzModExt.cs"))
                .ToArray();

            AssertEx.Require(requiredGuardFiles.Length >= 10, $"Expected >= 10 player-facing module/adapter files scanned (actual={requiredGuardFiles.Length})");

            foreach (var file in requiredGuardFiles)
            {
                AssertEx.Require(File.Exists(file), $"Expected module/adapter source file: {file}");
                var text = File.ReadAllText(file);
                AssertEx.Require(text.Contains("SyntheticPlayerGuard.", StringComparison.Ordinal),
                    $"{Path.GetFileName(file)} must filter synthetic PvE bots via SyntheticPlayerGuard");
            }

            // 3. Zero Harmony, zero System.Reflection, zero UnturnedPlayerComponent, zero UnturnedPlayer.FromCSteamID, zero unsafe SteamPlayerID == null
            var unsafeSteamPlayerIdNullOp = new Regex(@"\b(?:playerId|playerID)\s*[!=]=\s*null\b", RegexOptions.CultureInvariant);
            foreach (var file in allSourceFiles)
            {
                var name = Path.GetFileName(file);
                var text = File.ReadAllText(file);
                AssertEx.Require(!text.Contains("HarmonyLib", StringComparison.Ordinal), $"{name} must not reference HarmonyLib");
                AssertEx.Require(!text.Contains("System.Reflection", StringComparison.Ordinal), $"{name} must not use System.Reflection");
                AssertEx.Require(!text.Contains("UnturnedPlayerComponent", StringComparison.Ordinal), $"{name} must not attach UnturnedPlayerComponent to every PvE bot");
                AssertEx.Require(!text.Contains("UnturnedPlayer.FromCSteamID(", StringComparison.Ordinal), $"{name} must not call UnturnedPlayer.FromCSteamID");
                AssertEx.Require(!unsafeSteamPlayerIdNullOp.IsMatch(text),
                    $"{name} must not compare SteamPlayerID to null with == or != (use ReferenceEquals)");
            }
        }

        private static string ResolvePluginRoot([CallerFilePath] string sourceFile = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourceFile)!, "..", ".."));

        private sealed class BotTestHatchVehicle
        {
            public uint InstanceId;
            public bool RoofOpen;
            public ulong[] Seats;
        }

        private sealed class BotTestHatchAdapter : IRetractableHatchVehicleAdapter
        {
            private readonly Dictionary<uint, BotTestHatchVehicle> vehicles = new Dictionary<uint, BotTestHatchVehicle>();

            public int SwapCount { get; private set; }
            public int SetSirensCount { get; private set; }
            public int ForceRemoveCount { get; private set; }
            public int NotifyCount { get; private set; }
            public ulong LastNotifiedPlayerId { get; private set; }

            public bool IsWorldLoaded => true;

            public BotTestHatchVehicle AddSuv(uint instanceId, bool roofOpen, ulong[] seats)
            {
                var v = new BotTestHatchVehicle { InstanceId = instanceId, RoofOpen = roofOpen, Seats = seats };
                vehicles[instanceId] = v;
                return v;
            }

            public VehicleHatchSnapshot GetVehicleSnapshot(uint vehicleInstanceId)
            {
                if (!vehicles.TryGetValue(vehicleInstanceId, out var v))
                {
                    return null;
                }

                return new VehicleHatchSnapshot(v.InstanceId, 47712, ArmoredSuvGuid, v.RoofOpen, true, (ulong[])v.Seats.Clone());
            }

            public IReadOnlyList<VehicleHatchSnapshot> GetLiveVehicles()
            {
                var list = new List<VehicleHatchSnapshot>(vehicles.Count);
                foreach (var id in vehicles.Keys)
                {
                    list.Add(GetVehicleSnapshot(id));
                }

                return list;
            }

            public bool TrySwapPlayerSeat(uint vehicleInstanceId, byte fromSeatIndex, byte toSeatIndex)
            {
                SwapCount++;
                return false;
            }

            public bool TrySetVehicleSirens(uint vehicleInstanceId, bool sirensOn)
            {
                if (!vehicles.TryGetValue(vehicleInstanceId, out var v))
                {
                    return false;
                }

                v.RoofOpen = sirensOn;
                SetSirensCount++;
                return true;
            }

            public bool TryForceRemovePlayer(uint vehicleInstanceId, ulong playerId)
            {
                ForceRemoveCount++;
                return true;
            }

            public void NotifyPlayer(ulong playerId, string message)
            {
                NotifyCount++;
                LastNotifiedPlayerId = playerId;
            }
        }
    }
}
