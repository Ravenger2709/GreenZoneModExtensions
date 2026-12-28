using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GreenZone.ModExtensions.Modules.GuidedOrdnance;
using GreenZone.ModExtensions.Modules.MortarArtillery;

namespace GreenZone.ModExtensions.Tests
{
    internal static class MortarArtilleryTests
    {
        private const ulong OperatorId = 76561198000030001UL;
        private static readonly Guid StrykerM1129Guid = Guid.Parse("915eb3e4ecbe42769b95a49816b647c5");

        public static void RunAll()
        {
            TestConfigRoundtripMigrationAndMapSizeRangeScaling();
            TestMigrationRefusesOverwriteWhenBackupFails();
            TestClosedMortarHatchBlocksOpeningAndFiring();
            TestArma2WorkflowClickGridFireBeyond500mWhistleAndImpact();
            TestMovingStrykerFireRechecksLiveRangeAndMultiShellSalvoTracker();
            TestAuditP04_ExitOrCloseHatchBetweenFixedUpdatesBlocksFireAndPreventsAmmoDupe();
            TestNativeGridMarkersImpactHoldCancelAndForceClose();
            TestPlaytest4TempGpsGrantRevokeAndFullInventoryNotification();
            TestPlaytest4NativeMapMarkerLiveLabelDirectFireLmbAndAudio();
            TestCarbonP01_CancelledLmbFireNoDupeAndNo16thShellBurn();
            TestCarbonP11_TempGpsStrippedOnPreSaveRestoredOnPostSaveAndPurgedOnShutdown();
            TestCarbonP22_TempGpsRetriesAfterFreeingSlotAndP23_EffectiveMortarKeyLabel();
            TestPlaytest4V35_DynamicEnRuLocalizationZeroTabletAndSilentSeat2Entry();
            TestPlaytest4V35_ShiftRemovedMultiRowSalvoUltraCompactMarkerAndZeroHardcodingCustomMortar();
            TestAstraFixes_A1SendFail_A8VehicleScopedSalvo_A9RefundOutcomeAndMag_A11SafeMarkerRestore_A12EtaThrottle();
            TestV38StrykerMortarZeroAmmoNeverReportsIncompatibleMag();
            TestV38StrykerMortar3sCooldownSchemaV7MigrationAndSyncedChat();
            TestStaticSourceContractNoHarmonyNoReflectionNoHttpServer();
        }

        private static void TestConfigRoundtripMigrationAndMapSizeRangeScaling()
        {
            using var temp = new TempDirectoryScope("mortar-cfg");
            var host = new RecordingHost(temp.DirectoryPath);
            var store = new MortarArtilleryConfigStore(temp.DirectoryPath);

            var cfg = store.LoadOrCreate(host);
            AssertEx.Require(File.Exists(store.ConfigFilePath), "mortar config auto-created");
            AssertEx.Equal(MortarArtilleryConfig.CurrentSchemaVersion, cfg.SchemaVersion, "mortar schema version v7");
            AssertEx.Equal(3.0f, cfg.Vehicles[0].ReloadCooldownSeconds, "Stryker M1129 ReloadCooldownSeconds defaults to 3.0f");
            AssertEx.Equal((ushort)53099, cfg.Vehicles[0].LaunchAudioEffectId, "Stryker M1129 dedicated LaunchAudioEffectId defaults to 53099");
            AssertEx.Equal("МИНОМЁТ M121 120ММ", cfg.Vehicles[0].DisplayNameRu, "Stryker M1129 default RU display name");
            AssertEx.Equal("M121 120MM MORTAR", cfg.Vehicles[0].DisplayNameEn, "Stryker M1129 default EN display name");
            AssertEx.Equal(24, cfg.GridCols, "native uGUI gridCols defaults to 24");
            AssertEx.Equal(24, cfg.GridRows, "native uGUI gridRows defaults to 24");
            AssertEx.Equal(0.25f, cfg.UiRefreshSeconds, "native UI refresh cadence defaults to 0.25s (4 Hz)");
            AssertEx.Equal(2.5f, cfg.ImpactDisplayHoldSeconds, "post-impact highlight defaults to 2.5s");
            AssertEx.Equal(1, cfg.Vehicles.Count, "default config includes Stryker M1129 MC");
            AssertEx.Equal((ushort)47728, cfg.Vehicles[0].VehicleId, "Stryker M1129 vehicle ID");
            AssertEx.Equal((ushort)49703, cfg.Vehicles[0].TurretWeaponItemId, "Stryker M1129 120mm mortar turret weapon ID");
            AssertEx.Equal((ushort)49567, cfg.Vehicles[0].TurretMagazineItemId, "Stryker M1129 120mm mortar magazine ID");
            AssertEx.Require(cfg.GrantTemporaryGps && cfg.TemporaryGpsItemId == 1176, "Temporary GPS (1176) enabled by default");
            AssertEx.Require(cfg.EnableNativeMapMarkerWorkflow && cfg.EnableNonModalHud && !cfg.DirectFireMarkerOnKey && !cfg.EnableOpenComputerHotkey,
                "Native map marker workflow + non-modal HUD enabled by default; SHIFT hotkeys disabled by default");
            AssertEx.Equal((ushort)53095, cfg.HudEffectId, "Non-modal HUD defaults to 53095");

            // v2 -> v4 migration preserves custom operator profiles, backfills 49703/49567, and updates 48x48 -> 24x24!
            using (var v2Temp = new TempDirectoryScope("mortar-v2-mig"))
            {
                var v2Store = new MortarArtilleryConfigStore(v2Temp.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(v2Store.ConfigFilePath)!);
                var legacyV2Json =
                    "{\n" +
                    "  \"schemaVersion\": 2,\n" +
                    "  \"enableOverlayHttpServer\": true,\n" +
                    "  \"listenPrefix\": \"http://+:27095/mortar/\",\n" +
                    "  \"gridCols\": 48,\n" +
                    "  \"gridRows\": 48,\n" +
                    "  \"vehicles\": [\n" +
                    "    {\"profileId\": \"stryker_m1129_120mm_mortar\", \"enabled\": true, \"vehicleId\": 47728, \"seatIndex\": 2, \"requireHatchOpen\": true},\n" +
                    "    {\"profileId\": \"stryker_guid_only\", \"enabled\": true, \"vehicleId\": 0, \"vehicleGuid\": \"915eb3e4ecbe42769b95a49816b647c5\", \"seatIndex\": 2, \"requireHatchOpen\": true},\n" +
                    "    {\"profileId\": \"custom_spg\", \"enabled\": true, \"vehicleId\": 61234, \"seatIndex\": 1, \"requireHatchOpen\": false}\n" +
                    "  ]\n" +
                    "}\n";
                File.WriteAllText(v2Store.ConfigFilePath, legacyV2Json);
                var mig = v2Store.LoadOrCreate(new RecordingHost(v2Temp.DirectoryPath));
                AssertEx.Equal(MortarArtilleryConfig.CurrentSchemaVersion, mig.SchemaVersion, "Migrated mortar config v2 -> v5");
                AssertEx.Equal((ushort)53099, mig.Vehicles[0].LaunchAudioEffectId, "v2 -> v5 backfills dedicated LaunchAudioEffectId=53099");
                AssertEx.Equal(24, mig.GridCols, "Legacy 48x48 gridCols migrated to native 24");
                AssertEx.Equal(24, mig.GridRows, "Legacy 48x48 gridRows migrated to native 24");
                AssertEx.Require(File.Exists(v2Store.ConfigFilePath + ".v2.bak"), "v2 backup saved");
                AssertEx.Equal(3, mig.Vehicles.Count, "Custom operator mortar profiles preserved across v2 -> v4 migration");
                AssertEx.Equal((ushort)49703, mig.Vehicles[0].TurretWeaponItemId, "Stryker M1129 turretWeaponItemId backfilled to 49703");
                AssertEx.Equal((ushort)49567, mig.Vehicles[0].TurretMagazineItemId, "Stryker M1129 turretMagazineItemId backfilled to 49567");
                AssertEx.Equal((ushort)49703, mig.Vehicles[1].TurretWeaponItemId, "GUID-only Stryker M1129 turretWeaponItemId backfilled to 49703");
                AssertEx.Equal((ushort)49567, mig.Vehicles[1].TurretMagazineItemId, "GUID-only Stryker M1129 turretMagazineItemId backfilled to 49567");
                AssertEx.Equal((ushort)61234, mig.Vehicles[2].VehicleId, "Custom SPG profile retained intact");

                var savedJson = File.ReadAllText(v2Store.ConfigFilePath);
                AssertEx.Require(!savedJson.Contains("enableOverlayHttpServer", StringComparison.OrdinalIgnoreCase),
                    "Migrated v4 config strips legacy HTTP overlay server keys");
            }

            // v3 -> v4 migration also updates 48x48 -> 24x24 while preserving custom profiles!
            using (var v3Temp = new TempDirectoryScope("mortar-v3-mig"))
            {
                var v3Store = new MortarArtilleryConfigStore(v3Temp.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(v3Store.ConfigFilePath)!);
                var legacyV3Json =
                    "{\n" +
                    "  \"schemaVersion\": 3,\n" +
                    "  \"gridCols\": 48,\n" +
                    "  \"gridRows\": 48,\n" +
                    "  \"etaTextRefreshSeconds\": 0.30,\n" +
                    "  \"vehicles\": [\n" +
                    "    {\"profileId\": \"stryker_m1129_120mm_mortar\", \"enabled\": true, \"vehicleId\": 47728, \"seatIndex\": 2, \"turretWeaponItemId\": 49703, \"turretMagazineItemId\": 49567, \"requireHatchOpen\": true}\n" +
                    "  ]\n" +
                    "}\n";
                File.WriteAllText(v3Store.ConfigFilePath, legacyV3Json);
                var mig3 = v3Store.LoadOrCreate(new RecordingHost(v3Temp.DirectoryPath));
                AssertEx.Equal(MortarArtilleryConfig.CurrentSchemaVersion, mig3.SchemaVersion, "Migrated mortar config v3 -> v5");
                AssertEx.Equal((ushort)53099, mig3.Vehicles[0].LaunchAudioEffectId, "v3 -> v5 backfills dedicated LaunchAudioEffectId=53099");
                AssertEx.Equal(24, mig3.GridCols, "v3 48x48 gridCols migrated to 24");
                AssertEx.Equal(24, mig3.GridRows, "v3 48x48 gridRows migrated to 24");
                AssertEx.Equal(0.30f, mig3.UiRefreshSeconds, "Legacy etaTextRefreshSeconds preserved as UiRefreshSeconds");
                AssertEx.Require(File.Exists(v3Store.ConfigFilePath + ".v3.bak"), "v3 backup saved");
            }

            var reloaded = store.LoadOrCreate(host);
            AssertEx.Equal(cfg.Vehicles[0].VehicleGuid, reloaded.Vehicles[0].VehicleGuid, "Stryker GUID survives roundtrip");
            AssertEx.Equal(145f, reloaded.Vehicles[0].PlayerDamage, "PlayerDamage survives roundtrip");
            AssertEx.Equal(450f, reloaded.Vehicles[0].VehicleDamage, "VehicleDamage survives roundtrip");
            AssertEx.Equal(0f, reloaded.Vehicles[0].StructureDamage, "StructureDamage defaults to 0 (non-plane vehicles do not raid base structures)");

            MortarBallisticsEngine.ComputeEffectiveRangeBounds(reloaded.Vehicles[0], 512f, out _, out var maxSmall);
            MortarBallisticsEngine.ComputeEffectiveRangeBounds(reloaded.Vehicles[0], 2048f, out _, out var maxLarge);
            MortarBallisticsEngine.ComputeEffectiveRangeBounds(reloaded.Vehicles[0], 4096f, out _, out var maxInsane);
            AssertEx.Require(maxSmall < maxLarge && maxLarge < maxInsane, "Max mortar range scales smoothly with map size");
            AssertEx.Require(maxLarge >= 1150f, "2048m map supports >1000m indirect fire (bypassing 500m bullet cap)");
        }

        private static void TestMigrationRefusesOverwriteWhenBackupFails()
        {
            using var temp = new TempDirectoryScope("mortar-mig-bak-fail");
            var host = new RecordingHost(temp.DirectoryPath);
            var store = new MortarArtilleryConfigStore(temp.DirectoryPath);
            Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);

            var legacyV3Json =
                "{\n" +
                "  \"schemaVersion\": 3,\n" +
                "  \"gridCols\": 48,\n" +
                "  \"gridRows\": 48,\n" +
                "  \"vehicles\": [\n" +
                "    {\"profileId\": \"custom_only\", \"enabled\": true, \"vehicleId\": 55555, \"seatIndex\": 2}\n" +
                "  ]\n" +
                "}\n";
            File.WriteAllText(store.ConfigFilePath, legacyV3Json);

            // Create a directory at the exact .v3.bak path so writing the backup file MUST fail!
            Directory.CreateDirectory(store.ConfigFilePath + ".v3.bak");

            var loaded = store.LoadOrCreate(host);
            AssertEx.Equal(3, loaded.SchemaVersion, "Backup failure keeps original schemaVersion without mutating");
            AssertEx.Equal(legacyV3Json, File.ReadAllText(store.ConfigFilePath), "Original config file NOT overwritten when backup fails");
            AssertEx.Require(host.Errors.Any(e => e.Message.Contains("Refusing to overwrite", StringComparison.Ordinal)),
                "Backup failure logged clearly");
        }

        private static void TestClosedMortarHatchBlocksOpeningAndFiring()
        {
            var adapter = new FakeMortarAdapter();
            var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);

            var op = adapter.AddOperator(OperatorId, isHatchOpen: false, shells: 16);
            coord.OnFixedTick(0.05f); // Seat 2 entry tick
            op.OpenComputerKeyDown = true;
            coord.OnFixedTick(0.1f);
            AssertEx.Require(!coord.IsComputerOpen(OperatorId), "Mortar computer must NOT open while Stryker M1129 hatch is closed");

            AssertEx.Require(!coord.TryToggleComputer(op), "Explicit toggle refused while hatch is closed");
            AssertEx.Require(adapter.Notifications.Any(n => n.Message.Contains("люк", StringComparison.OrdinalIgnoreCase)),
                "Russian player told to open hatch first");

            adapter.Notifications.Clear();
            op.Language = MortarUiLanguage.English;
            AssertEx.Require(!coord.TryToggleComputer(op), "Explicit toggle refused while hatch is closed (EN)");
            AssertEx.Require(adapter.Notifications.Any(n => n.Message.Contains("hatch", StringComparison.OrdinalIgnoreCase)),
                "English player told to open hatch first");
        }

        private static void TestArma2WorkflowClickGridFireBeyond500mWhistleAndImpact()
        {
            var adapter = new FakeMortarAdapter { MapSizeMeters = 2048f };
            var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);

            var op = adapter.AddOperator(OperatorId, isHatchOpen: true, shells: 8);
            AssertEx.Require(coord.TryToggleComputer(op), "Mortar computer opens via /mortar ui when hatch is open");

            // Click cell (4, 12) on the 24x24 grid (~842m north of Stryker, bypassing 500m bullet cap!)
            AssertEx.Require(coord.OnUiButtonClicked(OperatorId, "ArtCell_4_12"), "Clicking 24x24 grid cell handled");
            var sol = coord.GetSelectedSolution(OperatorId);
            AssertEx.Require(sol != null && sol.IsValid, "Cell inside firing ring produces valid firing solution");
            AssertEx.Require(sol.DistanceMeters > 650f && sol.DistanceMeters <= 1200f,
                $"Distance {sol.DistanceMeters:F0}m bypasses 500m bullet limit cleanly");
            AssertEx.Require(sol.DottedTrajectoryWorldPoints.Count >= 20, "Dotted trajectory waypoints generated");

            var selectUi = adapter.UiUpdates.Last();
            AssertEx.Require(selectUi.ActiveMarkers.Contains("Target_4_12"), "Native uGUI Target_4_12 crosshair active");
            AssertEx.Require(selectUi.ActiveMarkers.Any(m => m.StartsWith("Dot_", StringComparison.Ordinal)),
                "Native Bresenham Dot_r_c dotted trajectory markers active");
            AssertEx.Equal("1200m", selectUi.MaxRangeLabelText, "Dynamic MaxRangeLabel reflects 2048m map max range");

            AssertEx.Require(coord.OnUiButtonClicked(OperatorId, MortarArtilleryCoordinator.FireButtonName), "FIRE button handled");
            AssertEx.Equal(7, op.AvailableShells, "1 mortar shell consumed on FIRE");
            AssertEx.Equal(1, coord.ActiveShells.Count, "1 mortar shell in ballistic flight");
            AssertEx.Require(adapter.WorldEffects.Any(e => e.EffectId == 53012), "M121 launch muzzle VFX fired");

            var totalEta = coord.ActiveShells[0].TotalFlightSeconds;
            AssertEx.Require(totalEta >= 6.5f, "Realistic high-angle mortar flight ETA");

            var stepsBeforeWhistle = (int)((totalEta - 2.2f) / 0.1f);
            for (var i = 0; i < stepsBeforeWhistle; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(!adapter.WorldEffects.Any(e => e.EffectId == 53086), "Whistle does not play too early");

            // Verify shell icon stepped across cells during mid-flight!
            var distinctShellMarkers = adapter.UiUpdates
                .SelectMany(u => u.ActiveMarkers)
                .Where(m => m.StartsWith("Shell_", StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal)
                .ToList();
            AssertEx.Require(distinctShellMarkers.Count >= 3,
                $"Shell_r_c marker stepped across multiple radar cells in flight ({distinctShellMarkers.Count})");

            for (var i = 0; i < 10; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(adapter.WorldEffects.Any(e => e.EffectId == 53086), "Incoming mortar whistle plays ~1.65s before impact");
            AssertEx.Require(adapter.UiUpdates.Any(u => u.EtaText.Contains("В ПОЛЁТЕ", StringComparison.Ordinal)), "Live dynamic ETA updates sent (RU)");

            for (var i = 0; i < 30; i++) coord.OnFixedTick(0.1f);
            AssertEx.Equal(0, coord.ActiveShells.Count, "Shell completed flight");
            AssertEx.Equal(1, adapter.Explosions.Count, "Authoritative mortar explosion executed at target");
            AssertEx.Equal(OperatorId, adapter.Explosions[0].ShooterId, "Explosion credited to mortar gunner SteamID");

            var impactUi = adapter.UiUpdates.Last(u => u.EtaText == "ПОПАДАНИЕ!");
            AssertEx.Require(impactUi.ActiveMarkers.Contains("Impact_4_12"), "Native Impact_4_12 burst ring shown on detonation");
            AssertEx.Equal(MortarSalvoSlotMode.Impact, impactUi.SalvoSlots[0].Mode, "Salvo row 0 flips to ★ IMPACT! on detonation");
            AssertEx.Require(impactUi.SalvoSlots[0].DisplayText.Contains("IMPACT!", StringComparison.Ordinal),
                "Salvo row 0 text shows IMPACT!");
        }

        private static void TestMovingStrykerFireRechecksLiveRangeAndMultiShellSalvoTracker()
        {
            var adapter = new FakeMortarAdapter { MapSizeMeters = 2048f };
            var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);

            var op = adapter.AddOperator(OperatorId, isHatchOpen: true, shells: 10);
            AssertEx.Require(coord.TryToggleComputer(op), "Open mortar UI");
            AssertEx.Require(coord.OnUiButtonClicked(OperatorId, "ArtCell_4_12"), "Select ~842m north target");
            AssertEx.Require(coord.GetSelectedSolution(OperatorId).IsValid, "Initially in range");

            // P1-8: Drive Stryker 800m SOUTH so selected target is now ~1642m away (>1200m max range)!
            op.VehiclePosition = new Vec3(0f, 10f, -800f);
            coord.OnFixedTick(0.05f);
            AssertEx.Require(coord.OnUiButtonClicked(OperatorId, MortarArtilleryCoordinator.FireButtonName), "FIRE clicked after moving");
            AssertEx.Equal(0, coord.ActiveShells.Count, "P1-8: FIRE rejected when live Stryker position moved out of range");
            AssertEx.Equal(10, op.AvailableShells, "No shell consumed on out-of-range FIRE");

            // Drive back in range -> same target (~842m north) becomes valid again on FIRE, then fire 2 shells!
            op.VehiclePosition = new Vec3(0f, 10f, 0f);
            coord.OnFixedTick(0.2f);
            AssertEx.Require(coord.OnUiButtonClicked(OperatorId, MortarArtilleryCoordinator.FireButtonName), "Fire shell 1 after returning in range");
            AssertEx.Equal(1, coord.ActiveShells.Count, "Shell 1 launched");

            for (var i = 0; i < 48; i++) coord.OnFixedTick(0.1f); // 4.8s -> reload ready while shell 1 still flying!
            AssertEx.Require(coord.OnUiButtonClicked(OperatorId, MortarArtilleryCoordinator.FireButtonName), "Fire shell 2 while shell 1 still in flight");
            AssertEx.Equal(2, coord.ActiveShells.Count, "Both shells flying simultaneously");

            adapter.UiUpdates.Clear();
            // Run 20 ticks at 50 Hz (0.4s total) -> UI updates throttled to 4 Hz (1-2 updates, NOT 40 updates!)
            for (var i = 0; i < 20; i++) coord.OnFixedTick(0.02f);
            AssertEx.Require(adapter.UiUpdates.Count >= 1 && adapter.UiUpdates.Count <= 3,
                $"UI updates throttled to ~4 Hz ({adapter.UiUpdates.Count} over 20 50Hz ticks)");

            var multiUi = adapter.UiUpdates.Last();
            AssertEx.Require(multiUi.EtaText.Contains("В ПОЛЁТЕ (2)", StringComparison.Ordinal),
                "Multi-shell ETA text reports both in-flight shells cleanly");
            AssertEx.Equal("ЗАЛП В ВОЗДУХЕ (2/5)", multiUi.SalvoHeaderText, "Salvo header reports 2/5 in flight");
            AssertEx.Equal(MortarSalvoSlotMode.InFlight, multiUi.SalvoSlots[0].Mode, "Salvo slot 0 active for shell #1");
            AssertEx.Equal(MortarSalvoSlotMode.InFlight, multiUi.SalvoSlots[1].Mode, "Salvo slot 1 active for shell #2");
            AssertEx.Equal(MortarSalvoSlotMode.Empty, multiUi.SalvoSlots[2].Mode, "Salvo slot 2 empty");
            AssertEx.Require(multiUi.SalvoSlots[0].DisplayText.StartsWith("#1 ", StringComparison.Ordinal), "Slot 0 tracks shell #1");
            AssertEx.Require(multiUi.SalvoSlots[1].DisplayText.StartsWith("#2 ", StringComparison.Ordinal), "Slot 1 tracks shell #2");
            AssertEx.Require(multiUi.SalvoSlots[0].DisplayText.Contains('[') && multiUi.SalvoSlots[0].DisplayText.Contains(']'),
                "Slot 0 includes monospace flight progress bar");
        }

        private static void TestAuditP04_ExitOrCloseHatchBetweenFixedUpdatesBlocksFireAndPreventsAmmoDupe()
        {
            var adapter = new FakeMortarAdapter { MapSizeMeters = 2048f };
            var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);

            var op = adapter.AddOperator(OperatorId, isHatchOpen: true, shells: 6);
            AssertEx.Require(coord.TryToggleComputer(op), "Open mortar UI");
            AssertEx.Require(coord.OnUiButtonClicked(OperatorId, "ArtCell_4_12"), "Select valid target");

            // Case 1: Operator closes hatch BEFORE next FixedUpdate, then clicks ArtFire in Update()!
            op.IsHatchOpen = false;
            AssertEx.Require(coord.OnUiButtonClicked(OperatorId, MortarArtilleryCoordinator.FireButtonName), "ArtFire click processed");
            AssertEx.Equal(0, coord.ActiveShells.Count, "P0-4: Closed hatch in live snapshot blocks ArtFire even before next FixedUpdate");
            AssertEx.Equal(6, op.AvailableShells, "P0-4: No shell consumed when hatch closed");
            AssertEx.Require(!coord.IsComputerOpen(OperatorId), "P0-4: UI closed automatically");

            // Case 2: Wrong magazine or weapon ID in turret MUST block ArtFire and leave ammo untouched (P1-C)!
            op.IsHatchOpen = true;
            AssertEx.Require(coord.TryToggleComputer(op), "Re-open mortar UI for weapon/mag validation");
            AssertEx.Require(coord.OnUiButtonClicked(OperatorId, "ArtCell_4_12"), "Re-select target for weapon/mag validation");
            adapter.LoadedTurretMagazineId = 12346; // wrong magazine!
            AssertEx.Require(coord.OnUiButtonClicked(OperatorId, MortarArtilleryCoordinator.FireButtonName), "ArtFire clicked with wrong mag");
            AssertEx.Equal(0, coord.ActiveShells.Count, "P1-C: Wrong turret magazine ID blocks mortar fire");
            AssertEx.Equal(6, op.AvailableShells, "P1-C: Wrong magazine does not consume ammo");

            adapter.LoadedTurretMagazineId = 49567;
            adapter.EquippedTurretWeaponId = 15455; // wrong weapon!
            AssertEx.Require(coord.OnUiButtonClicked(OperatorId, MortarArtilleryCoordinator.FireButtonName), "ArtFire clicked with wrong weapon");
            AssertEx.Equal(0, coord.ActiveShells.Count, "P1-C: Wrong turret weapon ID blocks mortar fire");
            AssertEx.Equal(6, op.AvailableShells, "P1-C: Wrong weapon does not consume ammo");
            adapter.EquippedTurretWeaponId = 49703;

            // Case 3: Operator exits Stryker (no longer in Operators / not on mortar turret) BEFORE next FixedUpdate!
            adapter.Operators.Clear();
            AssertEx.Require(coord.OnUiButtonClicked(OperatorId, MortarArtilleryCoordinator.FireButtonName), "ArtFire click after exit");
            AssertEx.Equal(0, coord.ActiveShells.Count, "P0-4: Exiting vehicle mid-frame blocks ArtFire & prevents pistol ammo dupe");
            AssertEx.Require(!coord.IsComputerOpen(OperatorId), "P0-4: UI closed after exit");
        }

        private static void TestNativeGridMarkersImpactHoldCancelAndForceClose()
        {
            var adapter = new FakeMortarAdapter { MapSizeMeters = 2048f };
            var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);
            var op = adapter.AddOperator(OperatorId, isHatchOpen: true, shells: 5);

            AssertEx.Require(coord.TryToggleComputer(op), "Open mortar UI");
            var initUi = adapter.UiUpdates.Last();
            AssertEx.Equal(MortarUiRenderState.SalvoSlotCount, initUi.SalvoSlots.Length, "Initial UI has 5 salvo slots");
            AssertEx.Require(initUi.SalvoSlots.All(s => s.Mode == MortarSalvoSlotMode.Empty), "All 5 salvo slots start Empty");
            AssertEx.Equal(0, initUi.ActiveMarkers.Count, "No target/shell markers before clicking a cell");

            // Fire a shell and run until impact, then verify ★ IMPACT! holds for ~2.5s and then expires cleanly!
            AssertEx.Require(coord.OnUiButtonClicked(OperatorId, "ArtCell_4_12"), "Select target cell");
            AssertEx.Require(coord.OnUiButtonClicked(OperatorId, MortarArtilleryCoordinator.FireButtonName), "Fire shell");
            var eta = coord.ActiveShells[0].TotalFlightSeconds;
            var impactTicks = (int)Math.Ceiling(eta / 0.1f) + 1;
            for (var i = 0; i < impactTicks; i++) coord.OnFixedTick(0.1f);

            var rightAfterImpact = adapter.UiUpdates.Last();
            AssertEx.Require(rightAfterImpact.ActiveMarkers.Contains("Impact_4_12"), "Impact_4_12 shown immediately after detonation");
            AssertEx.Equal(MortarSalvoSlotMode.Impact, rightAfterImpact.SalvoSlots[0].Mode, "Slot 0 holds Impact state");

            // Advance 2.6s -> ImpactDisplayHoldSeconds (2.5s) expires!
            for (var i = 0; i < 26; i++) coord.OnFixedTick(0.1f);
            var afterExpiry = adapter.UiUpdates.Last();
            AssertEx.Require(!afterExpiry.ActiveMarkers.Contains("Impact_4_12"), "Impact_4_12 cleared after 2.5s hold");
            AssertEx.Equal(MortarSalvoSlotMode.Empty, afterExpiry.SalvoSlots[0].Mode, "Slot 0 returns to Empty after 2.5s hold");

            AssertEx.Require(coord.OnUiButtonClicked(OperatorId, MortarArtilleryCoordinator.CancelButtonName), "Cancel button handled");
            AssertEx.Require(!coord.IsComputerOpen(OperatorId), "Computer closed on Cancel");
            AssertEx.Equal(1, adapter.UiCloses.Count, "Modal UI closed cleanly");

            // P1-7: ForceCloseComputer works as emergency escape hatch even without clicking Cancel!
            AssertEx.Require(coord.TryToggleComputer(op), "Re-open mortar UI");
            AssertEx.Require(coord.ForceCloseComputer(OperatorId), "ForceCloseComputer returns true when closing open session");
            AssertEx.Require(!coord.IsComputerOpen(OperatorId), "Computer closed via ForceCloseComputer");
            AssertEx.Equal(2, adapter.UiCloses.Count, "Modal UI force-closed cleanly");
        }

        private static void TestPlaytest4TempGpsGrantRevokeAndFullInventoryNotification()
        {
            // 1. Grant temporary GPS (1176) on Seat 2 entry, revoke reliably on seat exit, death, disconnect (saveInventory=true), vehicle destroy, and Shutdown!
            {
                var adapter = new FakeMortarAdapter { SimulatedGpsGrantStatus = TempGpsGrantStatus.Granted };
                var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);
                var op = adapter.AddOperator(OperatorId, isHatchOpen: false, shells: 16);

                coord.OnFixedTick(0.1f);
                coord.OnFixedTick(0.1f);
                AssertEx.Equal(1, adapter.GpsGrantCalls.Count, "Temporary GPS granted ONCE on Seat 2 entry");
                AssertEx.Equal((ushort)1176, adapter.GpsGrantCalls[0].GpsItemId, "Granted item ID is vanilla GPS 1176");
                AssertEx.Require(coord.HasTemporaryGps(OperatorId), "Session tracks temporary GPS");

                // Exit seat (operator leaves seated list) -> revoked immediately!
                adapter.Operators.Clear();
                coord.OnFixedTick(0.1f);
                AssertEx.Equal(1, adapter.GpsRevokeCalls.Count, "Temporary GPS revoked on seat exit");
                AssertEx.Require(!coord.HasTemporaryGps(OperatorId), "Session cleared after exit");

                // Re-enter -> granted again; disconnect via OnPlayerRemoved(saveInventory: true) -> revoked WITH saveInventory=true!
                adapter.Operators.Add(op);
                coord.OnFixedTick(0.1f);
                AssertEx.Equal(2, adapter.GpsGrantCalls.Count, "Temporary GPS granted again on re-entry");
                coord.OnPlayerRemoved(OperatorId, saveInventory: true);
                AssertEx.Equal(2, adapter.GpsRevokeCalls.Count, "Temporary GPS revoked on disconnect");
                AssertEx.Require(adapter.GpsRevokeCalls[1].SaveInventory, "Disconnect revoke flushes inventory save");

                // Re-enter -> death (IsAlive=false) -> revoked immediately!
                coord.OnFixedTick(0.1f);
                op.IsAlive = false;
                coord.OnFixedTick(0.1f);
                AssertEx.Equal(3, adapter.GpsRevokeCalls.Count, "Temporary GPS revoked on death");
                op.IsAlive = true;

                // Re-enter -> vehicle destroyed -> revoked immediately!
                coord.OnFixedTick(0.1f);
                coord.OnVehicleDestroyed(op.VehicleInstanceId);
                AssertEx.Equal(4, adapter.GpsRevokeCalls.Count, "Temporary GPS revoked on vehicle destruction");

                // Re-enter -> plugin Shutdown() -> revoked immediately!
                coord.OnFixedTick(0.1f);
                coord.Shutdown();
                AssertEx.Equal(5, adapter.GpsRevokeCalls.Count, "Temporary GPS revoked on plugin Shutdown");
            }

            // 2. Player ALREADY owning an ItemMapAsset (GPS/Chart) -> NOT marked as temporary and NEVER revoked on exit!
            {
                var adapter = new FakeMortarAdapter { SimulatedGpsGrantStatus = TempGpsGrantStatus.AlreadyOwned };
                var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);
                adapter.AddOperator(OperatorId, isHatchOpen: true, shells: 16);

                coord.OnFixedTick(0.1f);
                AssertEx.Equal(1, adapter.GpsGrantCalls.Count, "Checked for existing ItemMapAsset");
                AssertEx.Require(!coord.HasTemporaryGps(OperatorId), "Already-owned map item is not marked as temporary");

                adapter.Operators.Clear();
                coord.OnFixedTick(0.1f);
                AssertEx.Equal(0, adapter.GpsRevokeCalls.Count, "Player's own GPS/Chart is NEVER revoked on exit");
            }

            // 3. Full inventory -> clean single notification (zero tick spam)!
            {
                var adapter = new FakeMortarAdapter { SimulatedGpsGrantStatus = TempGpsGrantStatus.InventoryFull };
                var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);
                adapter.AddOperator(OperatorId, isHatchOpen: true, shells: 16);

                for (var i = 0; i < 10; i++) coord.OnFixedTick(0.1f);
                AssertEx.Equal(1, adapter.Notifications.Count, "Full-inventory GPS notification sent cleanly ONCE");
                AssertEx.Require(adapter.Notifications[0].Message.Contains("GPS", StringComparison.OrdinalIgnoreCase),
                    "Notification explains freeing 1 slot for GPS");
            }
        }

        private static void TestPlaytest4NativeMapMarkerLiveLabelDirectFireLmbAndAudio()
        {
            var cfg = MortarArtilleryConfig.CreateDefault();
            cfg.Vehicles[0].LaunchAudioEffectId = 53099; // verify separate configurable LaunchAudioEffectId works alongside 53012!
            var adapter = new FakeMortarAdapter { MapSizeMeters = 2048f };
            var coord = new MortarArtilleryCoordinator(cfg, adapter);
            var op = adapter.AddOperator(OperatorId, isHatchOpen: false, shells: 8);

            // 1. Place native RMB map marker at ~540m, ~142° (dx = +332.4, dz = -425.5) while hatch is closed!
            op.HasMapMarker = true;
            op.MapMarkerWorld = new Vec2(332.4f, -425.5f);
            op.MapMarkerWorldY = 25f;
            op.MapMarkerText = "UserPin";
            coord.OnFixedTick(0.1f);

            AssertEx.Require(coord.IsNonModalHudOpen(OperatorId), "Compact non-modal HUD opens automatically without blocking modal UI");
            AssertEx.Require(!coord.IsComputerOpen(OperatorId), "Modal computer stays closed during native map workflow");
            AssertEx.Equal(1, adapter.MarkerLabelUpdates.Count, "Native map marker label updated via replicateSetMarker");
            AssertEx.Equal("540м · OK", adapter.MarkerLabelUpdates.Last().Label,
                "Ultra-compact RU in-range map marker label exact (540м · OK)");

            // 2. Open hatch -> non-modal HUD transitions to ready & shows dynamic ammo (БК: 8/16), range & azimuth!
            op.IsHatchOpen = true;
            coord.OnFixedTick(0.1f);
            AssertEx.Require(adapter.NonModalHudUpdates.Last().TopText.Contains("540м", StringComparison.Ordinal) &&
                             adapter.NonModalHudUpdates.Last().TopText.Contains("АЗ 142°", StringComparison.Ordinal) &&
                             adapter.NonModalHudUpdates.Last().TopText.Contains("БК: 8/16", StringComparison.Ordinal),
                "Non-modal HUD shows live Range, Azimuth, and dynamic cur/max Ammo");

            // Unchanged static ticks MUST NOT spam replicateSetMarker!
            var labelCountBeforeIdle = adapter.MarkerLabelUpdates.Count;
            for (var i = 0; i < 10; i++) coord.OnFixedTick(0.1f);
            AssertEx.Equal(labelCountBeforeIdle, adapter.MarkerLabelUpdates.Count, "Static marker emits ZERO redundant replicateSetMarker RPCs");

            // 3. Move marker out of range (1450m > 1200m) -> "1450м · ДАЛЕКО"!
            op.MapMarkerWorld = new Vec2(0f, 1450f);
            coord.OnFixedTick(0.1f);
            AssertEx.Equal("1450м · ДАЛЕКО", adapter.MarkerLabelUpdates.Last().Label, "Ultra-compact RU out-of-range marker label exact");

            // 4. Move marker too close (65m < 100m) -> "65м · БЛИЗКО"!
            op.MapMarkerWorld = new Vec2(0f, 65f);
            coord.OnFixedTick(0.1f);
            AssertEx.Equal("65м · БЛИЗКО", adapter.MarkerLabelUpdates.Last().Label, "Ultra-compact RU too-close marker label exact");

            // LMB while out-of-range -> intercepted AND calls TryRefundMortarShell with exact preFireAmmo (8, NOT 9)!
            adapter.RefundCalls.Clear();
            AssertEx.Require(coord.TryHandleTurretProjectileFired(op, (byte)op.AvailableShells, out var shouldRefundOutOfRange) && shouldRefundOutOfRange,
                "LMB fire with too-close RMB marker cancels shot and refunds shell");
            AssertEx.Equal(1, adapter.RefundCalls.Count, "TryRefundMortarShell invoked synchronously on cancelled LMB");
            AssertEx.Equal((byte)8, adapter.RefundCalls[0].PreFireAmmo, "Pre-fire ammo 8 passed without +1 increment");
            AssertEx.Equal(8, op.AvailableShells, "Ammo remains 8/16 after cancelled LMB (zero dupe, zero burn)");

            // 5. Move marker back to valid 540m target: pressing SHIFT MUST NOT fire or open modal computer (SHIFT removed!).
            op.MapMarkerWorld = new Vec2(332.4f, -425.5f);
            coord.OnFixedTick(0.1f);
            adapter.WorldEffects.Clear();
            op.OpenComputerKeyDown = true;
            coord.OnFixedTick(0.1f);
            op.OpenComputerKeyDown = false;
            AssertEx.Require(!coord.IsComputerOpen(OperatorId), "SHIFT does NOT pop open modal computer");
            AssertEx.Equal(0, coord.ActiveShells.Count, "SHIFT does NOT fire mortar shell");
            AssertEx.Equal(8, op.AvailableShells, "SHIFT consumes ZERO shells");

            // Fire 1st round via /mortar fire (TryFireAtActiveMarker) -> plays 53012 + dedicated LaunchAudioEffectId 53099!
            AssertEx.Require(coord.TryFireAtActiveMarker(OperatorId, out var cmdFeedback) && cmdFeedback.Contains("540м", StringComparison.Ordinal),
                "/mortar fire launches shell directly at active RMB marker");
            AssertEx.Equal(7, op.AvailableShells, "/mortar fire consumed 1 shell");
            AssertEx.Equal(1, coord.ActiveShells.Count, "1 shell launched directly to RMB map marker");
            AssertEx.Require(adapter.WorldEffects.Any(e => e.EffectId == 53012), "/mortar fire plays 53012 muzzle VFX");
            AssertEx.Require(adapter.WorldEffects.Any(e => e.EffectId == 53099), "/mortar fire plays dedicated LaunchAudioEffectId 53099");

            // Wait out 4.5s reload cooldown, then fire 2nd round via LMB interception (TryHandleTurretProjectileFired)!
            for (var i = 0; i < 48; i++) coord.OnFixedTick(0.1f);
            AssertEx.Require(coord.TryHandleTurretProjectileFired(op, out var shouldRefundValid) && !shouldRefundValid,
                "LMB fire with valid RMB marker launches indirect shell without refunding or double-consuming");
            AssertEx.Equal(2, coord.ActiveShells.Count, "LMB interception added 2nd in-flight mortar shell");
            AssertEx.Equal(7, op.AvailableShells, "LMB interception relies on vanilla shell decrement (no double consumption)");

            // 6. Exiting mortar seat restores original marker label ("UserPin") AND clears non-modal HUD!
            adapter.Operators.Clear();
            coord.OnFixedTick(0.1f);
            AssertEx.Equal(1, adapter.MarkerLabelClears.Count, "Exiting mortar seat restores native map marker label");
            AssertEx.Equal("UserPin", adapter.MarkerLabelClears[0].RestoreLabel, "Original player map marker label preserved on restore");
            AssertEx.Require(adapter.NonModalHudClears.Contains(OperatorId), "Exiting mortar seat clears non-modal HUD");
            AssertEx.Require(!coord.IsNonModalHudOpen(OperatorId), "Non-modal HUD closed after exit");
        }

        private static void TestCarbonP01_CancelledLmbFireNoDupeAndNo16thShellBurn()
        {
            // Pure helper boundary checks
            AssertEx.Require(!MortarArtilleryCoordinator.TryComputeRefundedPreFireAmmo(0, 16, out _), "preFireAmmo=0 returns false");
            AssertEx.Require(MortarArtilleryCoordinator.TryComputeRefundedPreFireAmmo(1, 16, out var r1) && r1 == 1, "1/16 restores to 1 (never 2)");
            AssertEx.Require(MortarArtilleryCoordinator.TryComputeRefundedPreFireAmmo(8, 16, out var r8) && r8 == 8, "8/16 restores to 8 (never 9)");
            AssertEx.Require(MortarArtilleryCoordinator.TryComputeRefundedPreFireAmmo(16, 16, out var r16) && r16 == 16, "16/16 restores to 16 (never skipped)");
            AssertEx.Require(MortarArtilleryCoordinator.TryComputeRefundedPreFireAmmo(25, 16, out var rCap) && rCap == 16, "clamped to magazine cap 16");

            // Simulate exact SDG.Unturned.UseableGun.fire() lifecycle:
            //   1. privateAmmo = stateAmmo - 1  (BEFORE onProjectileSpawned)
            //   2. onProjectileSpawned runs while eq.state[10] STILL == preFireAmmo (N)
            //   3. TryRefundMortarShell writes restored (N) + UNCONDITIONALLY calls sendUpdateState() -> privateAmmo = stateAmmo
            //   4. tail of UseableGun.fire() writes eq.state[10] = privateAmmo!
            var adapter = new FakeMortarAdapter { MapSizeMeters = 2048f, MagazineCapacity = 16 };
            var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);
            var op = adapter.AddOperator(OperatorId, isHatchOpen: true, shells: 1);
            op.HasMapMarker = true;
            op.MapMarkerWorld = new Vec2(0f, 50f); // too close (< 100m) -> LMB fire MUST cancel!

            void SimulateVanillaLmbShot()
            {
                byte preFireState10 = (byte)op.AvailableShells;
                adapter.SimulatedPrivateGunAmmo = (byte)(preFireState10 - 1); // Step 1: UseableGun decrements private ammo!
                adapter.SendUpdateStateCalls = 0;

                // Step 2 & 3: OnProjectileSpawned fires with eq.state[10] STILL == preFireState10!
                var intercepted = coord.TryHandleTurretProjectileFired(op, preFireState10, out var refunded);
                AssertEx.Require(intercepted && refunded, "Cancelled LMB shot intercepted and refunded");

                // Step 4: Tail of UseableGun.fire() commits eq.state[10] = privateAmmo!
                op.AvailableShells = adapter.SimulatedPrivateGunAmmo;
            }

            // Case A: 1/16 ammo — 15 cancelled clicks MUST stay 1/16 (ZERO dupe to 16/16, ZERO drop to 0/16)!
            for (var click = 0; click < 15; click++)
            {
                SimulateVanillaLmbShot();
                AssertEx.Equal(1, adapter.SendUpdateStateCalls, "sendUpdateState called unconditionally on 1/16 refund");
                AssertEx.Equal(1, op.AvailableShells, $"P0-1: 1/16 ammo unchanged after cancelled LMB click #{click + 1}");
            }

            // Case B: 8/16 ammo — 10 cancelled clicks MUST stay 8/16!
            op.AvailableShells = 8;
            for (var click = 0; click < 10; click++)
            {
                SimulateVanillaLmbShot();
                AssertEx.Equal(8, op.AvailableShells, $"P0-1: 8/16 ammo unchanged after cancelled LMB click #{click + 1}");
            }

            // Case C: 16/16 FULL magazine — cancelled click MUST call sendUpdateState() and stay 16/16 (NO 16 -> 15 shell burn)!
            op.AvailableShells = 16;
            SimulateVanillaLmbShot();
            AssertEx.Equal(1, adapter.SendUpdateStateCalls, "P0-1: sendUpdateState called unconditionally even when preFireAmmo == maxAmount (16/16)");
            AssertEx.Equal(16, op.AvailableShells, "P0-1: Full 16/16 magazine stays 16/16 on cancelled LMB (zero shell burn)");
        }

        private static void TestCarbonP11_TempGpsStrippedOnPreSaveRestoredOnPostSaveAndPurgedOnShutdown()
        {
            var adapter = new FakeMortarAdapter { SimulatedGpsGrantStatus = TempGpsGrantStatus.Granted };
            var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);
            var op = adapter.AddOperator(OperatorId, isHatchOpen: true, shells: 16);

            // 1. Enter Seat 2 -> temp GPS present in live inventory
            coord.OnFixedTick(0.1f);
            AssertEx.Require(coord.HasTemporaryGps(OperatorId) && adapter.LiveInventoryHasTempGps.Contains(OperatorId),
                "Temp GPS present in live inventory on Seat 2 entry");

            // 2. Autosave / `/save`: onPreSave strips GPS BEFORE Inventory.dat write; onPostSave restores while still seated!
            coord.OnPreWorldSave();
            AssertEx.Require(!adapter.LiveInventoryHasTempGps.Contains(OperatorId),
                "P1-1: onPreSave strips temp GPS from inventory BEFORE Inventory.dat serialization");
            AssertEx.Require(!coord.HasTemporaryGps(OperatorId), "Session reflects stripped state during save");

            coord.OnPostWorldSave();
            AssertEx.Require(adapter.LiveInventoryHasTempGps.Contains(OperatorId) && coord.HasTemporaryGps(OperatorId),
                "P1-1: onPostSave cleanly re-grants temp GPS while operator remains seated");

            // 3. Player exits between onPreSave and onPostSave -> onPostSave MUST NOT re-grant!
            coord.OnPreWorldSave();
            adapter.Operators.Clear();
            coord.OnPostWorldSave();
            AssertEx.Require(!adapter.LiveInventoryHasTempGps.Contains(OperatorId),
                "P1-1: onPostSave does NOT re-grant temp GPS if operator left seat during save");

            // 4. Re-enter, then simulate `/shutdown` (onServerShutdown -> SaveManager.save() -> onPostSave):
            //    GPS revoked with saveInventory=true and NEVER restored by onPostSave!
            adapter.Operators.Add(op);
            coord.OnFixedTick(0.1f);
            AssertEx.Require(adapter.LiveInventoryHasTempGps.Contains(OperatorId), "Re-granted before shutdown test");

            adapter.GpsRevokeCalls.Clear();
            coord.OnServerShutdown();
            AssertEx.Require(!adapter.LiveInventoryHasTempGps.Contains(OperatorId), "P1-1: onServerShutdown strips temp GPS");
            AssertEx.Require(adapter.GpsRevokeCalls.Any(r => r.PlayerId == OperatorId && r.SaveInventory),
                "P1-1: onServerShutdown revokes temp GPS with saveInventory=true");
            coord.OnPostWorldSave();
            AssertEx.Require(!adapter.LiveInventoryHasTempGps.Contains(OperatorId),
                "P1-1: onPostSave after onServerShutdown NEVER restores temp GPS");
        }

        private static void TestCarbonP22_TempGpsRetriesAfterFreeingSlotAndP23_EffectiveMortarKeyLabel()
        {
            var adapter = new FakeMortarAdapter { SimulatedGpsGrantStatus = TempGpsGrantStatus.InventoryFull };
            var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);
            var op = adapter.AddOperator(OperatorId, isHatchOpen: true, shells: 10);
            op.EffectiveMortarKeyLabel = "E"; // Simulated `/gzkey mortar e` player override!
            op.HasMapMarker = true;
            op.MapMarkerWorld = new Vec2(0f, 500f);

            // Enter with full inventory -> notified once, HUD shows LMB-only control hint (ZERO SHIFT)!
            coord.OnFixedTick(0.1f);
            AssertEx.Equal(1, adapter.GpsGrantCalls.Count, "Initial GPS grant attempted on entry");
            AssertEx.Require(!coord.HasTemporaryGps(OperatorId), "No temp GPS while inventory full");
            AssertEx.Require(adapter.NonModalHudUpdates.Last().BottomText.Contains("[ЛКМ]", StringComparison.Ordinal) &&
                             !adapter.NonModalHudUpdates.Last().BottomText.Contains("SHIFT", StringComparison.OrdinalIgnoreCase),
                $"Non-modal mortar HUD shows LMB-only hint with ZERO SHIFT (actual='{adapter.NonModalHudUpdates.Last().BottomText}')");

            // Advance 0.5s (< 1.0s retry interval) -> no retry yet
            for (var i = 0; i < 5; i++) coord.OnFixedTick(0.1f);
            AssertEx.Equal(1, adapter.GpsGrantCalls.Count, "No retry before 1.0s cadence");

            // Player drops an item to free 1x1 slot -> advance 0.6s (total 1.1s) -> auto-grants WITHOUT exiting Seat 2!
            adapter.SimulatedGpsGrantStatus = TempGpsGrantStatus.Granted;
            for (var i = 0; i < 6; i++) coord.OnFixedTick(0.1f);
            AssertEx.Equal(2, adapter.GpsGrantCalls.Count, "P2-2: Retried temp GPS grant after ~1.0s");
            AssertEx.Require(coord.HasTemporaryGps(OperatorId), "P2-2: Temp GPS granted seamlessly after freeing 1x1 slot");

            // Subsequent ticks do NOT keep retrying once granted!
            for (var i = 0; i < 20; i++) coord.OnFixedTick(0.1f);
            AssertEx.Equal(2, adapter.GpsGrantCalls.Count, "P2-2: Stops retrying once temp GPS is granted");
        }

        private static void TestPlaytest4V35_DynamicEnRuLocalizationZeroTabletAndSilentSeat2Entry()
        {
            // 1. Client locale resolver (SteamPlayer.language -> MortarUiLanguage)
            AssertEx.Equal(MortarUiLanguage.Russian, MortarArtilleryCoordinator.ResolveLanguageFromClientLocale("Russian"), "Russian locale -> Russian");
            AssertEx.Equal(MortarUiLanguage.Russian, MortarArtilleryCoordinator.ResolveLanguageFromClientLocale("russian_ru"), "russian_ru locale -> Russian");
            AssertEx.Equal(MortarUiLanguage.Russian, MortarArtilleryCoordinator.ResolveLanguageFromClientLocale("ru-RU"), "ru-RU locale -> Russian");
            AssertEx.Equal(MortarUiLanguage.English, MortarArtilleryCoordinator.ResolveLanguageFromClientLocale("English"), "English locale -> English");
            AssertEx.Equal(MortarUiLanguage.English, MortarArtilleryCoordinator.ResolveLanguageFromClientLocale("German"), "Non-Russian locale -> English");
            AssertEx.Equal(MortarUiLanguage.English, MortarArtilleryCoordinator.ResolveLanguageFromClientLocale(string.Empty), "Empty locale -> English");

            // 2. Entering Seat 2 MUST NEVER emit ANY muzzle (53012) or launch audio (53099) world effect —
            //    EVEN if operator enters while holding SHIFT (OpenComputerKeyDown == true) with a valid RMB marker!
            {
                var adapter = new FakeMortarAdapter { MapSizeMeters = 2048f };
                var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);
                var op = adapter.AddOperator(OperatorId, isHatchOpen: true, shells: 16);
                op.Language = MortarUiLanguage.Russian;
                op.OpenComputerKeyDown = true; // Held at exact instant of boarding Seat 2!
                op.HasMapMarker = true;
                op.MapMarkerWorld = new Vec2(0f, 540f);

                for (var i = 0; i < 10; i++) coord.OnFixedTick(0.1f);
                AssertEx.Equal(0, adapter.WorldEffects.Count,
                    "Entering mortar Seat 2 (even while holding Shift with active marker) triggers ZERO firing/muzzle audio effects");
                AssertEx.Equal(0, coord.ActiveShells.Count, "No accidental shot fired on Seat 2 entry");
                AssertEx.Equal(16, op.AvailableShells, "All 16 shells intact on Seat 2 entry");

                // Verify structured right-side RU HUD fields + ZERO "планшет" / "tablet" anywhere!
                var ruHud = adapter.NonModalHudUpdates.Last();
                AssertEx.Equal(MortarUiLanguage.Russian, ruHud.Language, "RU client receives RU mortar HUD");
                AssertEx.Require(ruHud.HeaderText.Contains("МИНОМЁТ", StringComparison.Ordinal), "RU header localized");
                AssertEx.Require(ruHud.AmmoText.Contains("БК: 16", StringComparison.Ordinal), "RU ammo badge localized");
                AssertEx.Require(ruHud.SolutionText.Contains("540м", StringComparison.Ordinal), "RU solution shows range");
                AssertEx.Require(ruHud.ControlsText.Contains("Карта [M]", StringComparison.Ordinal), "RU controls mention Map [M]");
                AssertNoTabletText(ruHud, adapter.MarkerLabelUpdates.Last().Label, adapter.Notifications);
            }

            // 3. English client receives full crisp English right-side HUD, English native map marker, English /mortar & hatch warnings, and ZERO "tablet"/"планшет"!
            {
                var adapter = new FakeMortarAdapter { MapSizeMeters = 2048f };
                var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);
                var op = adapter.AddOperator(OperatorId, isHatchOpen: false, shells: 12);
                op.Language = MortarUiLanguage.English;
                op.HasMapMarker = true;
                op.MapMarkerWorld = new Vec2(332.4f, -425.5f); // ~540m, 142°
                coord.OnFixedTick(0.1f);

                AssertEx.Equal("540m · OK", adapter.MarkerLabelUpdates.Last().Label,
                    "EN ultra-compact in-range marker label exact (540m · OK)");

                op.IsHatchOpen = true;
                coord.OnFixedTick(0.1f);
                var enMarker = adapter.MarkerLabelUpdates.Last().Label;
                AssertEx.Equal("540m · OK", enMarker, "EN open-hatch ultra-compact marker label exact");

                var enHud = adapter.NonModalHudUpdates.Last();
                AssertEx.Equal(MortarUiLanguage.English, enHud.Language, "EN client receives EN mortar HUD");
                AssertEx.Equal("M121 120MM MORTAR", enHud.HeaderText, "EN header dynamically resolved from profile");
                AssertEx.Equal("AMMO: 12/16", enHud.AmmoText, "EN ammo badge shows dynamic cur/max (AMMO: 12/16)");
                AssertEx.Require(enHud.StatusText.Contains("TARGET READY", StringComparison.Ordinal), "EN status localized");
                AssertEx.Require(enHud.SolutionText.Contains("Range: 540m", StringComparison.Ordinal), "EN solution localized");
                AssertEx.Equal("Map [M] → RMB mark (100–1200m)\n[LMB] Fire on marker", enHud.ControlsText, "EN controls strictly LMB-only (ZERO SHIFT)");
                AssertNoTabletText(enHud, enMarker, adapter.Notifications);

                // Verify out-of-range and too-close EN ultra-compact native markers too!
                op.MapMarkerWorld = new Vec2(0f, 1450f);
                coord.OnFixedTick(0.1f);
                AssertEx.Equal("1450m · TOO FAR", adapter.MarkerLabelUpdates.Last().Label, "EN ultra-compact out-of-range marker label");

                op.MapMarkerWorld = new Vec2(0f, 65f);
                coord.OnFixedTick(0.1f);
                AssertEx.Equal("65m · TOO CLOSE", adapter.MarkerLabelUpdates.Last().Label, "EN ultra-compact too-close marker label");

                // LMB fire MUST NOT double-play LaunchAudioEffectId (53099) because vanilla Shoot.ogg already plays!
                op.MapMarkerWorld = new Vec2(0f, 540f);
                coord.OnFixedTick(0.1f);
                adapter.WorldEffects.Clear();
                AssertEx.Require(coord.TryHandleTurretProjectileFired(op, 12, out var refunded) && !refunded, "LMB indirect mortar fire accepted");
                AssertEx.Require(!adapter.WorldEffects.Any(e => e.EffectId == 53099),
                    "LMB indirect mortar fire does NOT double-play LaunchAudioEffectId (53099) on top of vanilla Shoot.ogg");
            }

            // 4. v4 -> v5 migration backfills LaunchAudioEffectId = 53099 on Stryker M1129 while saving .v4.bak!
            using (var v4Temp = new TempDirectoryScope("mortar-v4-to-v5"))
            {
                var v4Store = new MortarArtilleryConfigStore(v4Temp.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(v4Store.ConfigFilePath)!);
                var legacyV4Json =
                    "{\n" +
                    "  \"schemaVersion\": 4,\n" +
                    "  \"vehicles\": [\n" +
                    "    {\"profileId\": \"stryker_m1129_120mm_mortar\", \"enabled\": true, \"vehicleId\": 47728, \"seatIndex\": 2, \"turretWeaponItemId\": 49703, \"turretMagazineItemId\": 49567, \"launchMuzzleEffectId\": 53012, \"launchAudioEffectId\": 0}\n" +
                    "  ]\n" +
                    "}\n";
                File.WriteAllText(v4Store.ConfigFilePath, legacyV4Json);
                var mig5 = v4Store.LoadOrCreate(new RecordingHost(v4Temp.DirectoryPath));
                AssertEx.Equal(MortarArtilleryConfig.CurrentSchemaVersion, mig5.SchemaVersion, "v4 -> v6 migration bumped schemaVersion to 6");
                AssertEx.Equal((ushort)53099, mig5.Vehicles[0].LaunchAudioEffectId, "v4 -> v6 migration backfilled LaunchAudioEffectId=53099");
                AssertEx.Require(!mig5.DirectFireMarkerOnKey && !mig5.EnableOpenComputerHotkey, "v4 -> v6 migration disabled SHIFT hotkeys");
                AssertEx.Equal("МИНОМЁТ M121 120ММ", mig5.Vehicles[0].DisplayNameRu, "v4 -> v6 backfilled DisplayNameRu");
                AssertEx.Equal("M121 120MM MORTAR", mig5.Vehicles[0].DisplayNameEn, "v4 -> v6 backfilled DisplayNameEn");
                AssertEx.Require(File.Exists(v4Store.ConfigFilePath + ".v4.bak"), "v4 -> v6 migration wrote .v4.bak");
            }

            // 5. Static check: ZERO "планшет" or "tablet" anywhere in MortarArtillery C# sources or CommandMortar.cs!
            var mortarDir = Path.GetFullPath(Path.Combine(
                AppContext.BaseDirectory, "..", "..", "..", "..", "..",
                "src", "GreenZoneModExtensions", "Modules", "MortarArtillery"));
            var cmdMortar = Path.GetFullPath(Path.Combine(
                AppContext.BaseDirectory, "..", "..", "..", "..", "..",
                "src", "GreenZoneModExtensions", "Core", "CommandMortar.cs"));
            foreach (var f in Directory.GetFiles(mortarDir, "*.cs", SearchOption.AllDirectories).Append(cmdMortar))
            {
                var txt = File.ReadAllText(f, Encoding.UTF8);
                var fn = Path.GetFileName(f);
                AssertEx.Require(!txt.Contains("планшет", StringComparison.OrdinalIgnoreCase), $"{fn} must contain ZERO 'планшет' text");
                AssertEx.Require(!txt.Contains("tablet", StringComparison.OrdinalIgnoreCase), $"{fn} must contain ZERO 'tablet' text");
            }
        }

        private static void AssertNoTabletText(MortarHudRenderState hud, string markerLabel, List<(ulong PlayerId, string Message)> notes)
        {
            var all = string.Join(" | ", new[]
            {
                hud.HeaderText, hud.AmmoText, hud.StatusText, hud.SolutionText, hud.SalvoText, hud.ControlsText,
                hud.TopText, hud.BottomText, markerLabel
            }.Concat(notes.Select(n => n.Message)));
            AssertEx.Require(!all.Contains("планшет", StringComparison.OrdinalIgnoreCase), $"No 'планшет' in mortar UI/chat: {all}");
            AssertEx.Require(!all.Contains("tablet", StringComparison.OrdinalIgnoreCase), $"No 'tablet' in mortar UI/chat: {all}");
            AssertEx.Require(!all.Contains("SHIFT", StringComparison.OrdinalIgnoreCase), $"No 'SHIFT' in mortar UI/chat: {all}");
        }

        private static void TestPlaytest4V35_ShiftRemovedMultiRowSalvoUltraCompactMarkerAndZeroHardcodingCustomMortar()
        {
            // 1. Live 4-row salvo stack (RU & EN), ZERO SHIFT firing/hint, and #1 РАЗРЫВ!/IMPACT! while #2 & #3 keep counting down!
            {
                var adapter = new FakeMortarAdapter { MapSizeMeters = 2048f };
                var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);
                var op = adapter.AddOperator(OperatorId, isHatchOpen: true, shells: 16);
                op.MaxShells = 16;
                op.Language = MortarUiLanguage.Russian;
                op.HasMapMarker = true;
                op.MapMarkerWorld = new Vec2(361.3f, 401.3f); // ~540m, AZ 042°
                coord.OnFixedTick(0.1f);

                var idleRu = adapter.NonModalHudUpdates.Last();
                AssertEx.Equal("БК: 16/16", idleRu.AmmoText, "Dynamic RU ammo shows БК: 16/16");
                AssertEx.Equal("ЗАЛП: НЕТ АКТИВНЫХ МИН", idleRu.SalvoText, "Idle RU salvo text exact");
                AssertEx.Equal("Карта [M] → ПКМ метка (100–1200м)\n[ЛКМ] Огонь по метке", idleRu.ControlsText, "RU controls strictly LMB-only (ZERO SHIFT)");
                AssertEx.Equal("540м · OK", adapter.MarkerLabelUpdates.Last().Label, "Ultra-compact RU marker label 540м · OK");

                // Pressing SHIFT MUST NOT fire or open modal UI!
                op.OpenComputerKeyDown = true;
                coord.OnFixedTick(0.1f);
                op.OpenComputerKeyDown = false;
                AssertEx.Equal(0, coord.ActiveShells.Count, "Pressing SHIFT fires ZERO mortar rounds");
                AssertEx.Require(!coord.IsComputerOpen(OperatorId), "Pressing SHIFT does NOT open modal UI");

                // Fire Shot #1 via LMB (simulate vanilla ammo decrement 16 -> 15)
                op.AvailableShells = 15;
                AssertEx.Require(coord.TryHandleTurretProjectileFired(op, 16, out var r1) && !r1, "Shot #1 fired via LMB");
                var after1 = adapter.NonModalHudUpdates.Last();
                AssertEx.Equal("БК: 15/16", after1.AmmoText, "Ammo updated to БК: 15/16");
                AssertEx.Require(after1.SalvoText.StartsWith("#1  540м АЗ 042°  ·  ETA ", StringComparison.Ordinal),
                    $"Row #1 formatted cleanly (actual='{after1.SalvoText}')");

                // Advance 4.6s (>4.5s reload) & fire Shot #2 via LMB at same 540m target -> 2 rows stacked!
                for (var i = 0; i < 46; i++) coord.OnFixedTick(0.1f);
                op.AvailableShells = 14;
                AssertEx.Require(coord.TryHandleTurretProjectileFired(op, 15, out var r2) && !r2, "Shot #2 fired via LMB");
                var after2Rows = adapter.NonModalHudUpdates.Last().SalvoText.Split('\n');
                AssertEx.Equal(2, after2Rows.Length, "2 shots stack cleanly on 2 rows");
                AssertEx.Require(after2Rows[0].StartsWith("#1  540м АЗ 042°", StringComparison.Ordinal) &&
                                 after2Rows[1].StartsWith("#2  540м АЗ 042°", StringComparison.Ordinal),
                    $"Both rows stacked in order (#1 then #2): '{adapter.NonModalHudUpdates.Last().SalvoText}'");

                // Move RMB marker to Target 2 (780m, AZ 068°), wait 4.6s, fire Shot #3 via LMB -> 3 rows stacked!
                op.MapMarkerWorld = new Vec2(723.2f, 292.2f);
                for (var i = 0; i < 46; i++) coord.OnFixedTick(0.1f);
                AssertEx.Equal("780м · OK", adapter.MarkerLabelUpdates.Last().Label, "Target 2 marker label 780м · OK");
                op.AvailableShells = 13;
                AssertEx.Require(coord.TryHandleTurretProjectileFired(op, 14, out var r3) && !r3, "Shot #3 fired via LMB");
                var after3Rows = adapter.NonModalHudUpdates.Last().SalvoText.Split('\n');
                AssertEx.Equal(3, after3Rows.Length, "3 shots stack cleanly on 3 rows");
                AssertEx.Require(after3Rows[2].StartsWith("#3  780м АЗ 068°", StringComparison.Ordinal),
                    $"Row #3 tracks Target 2 (780m AZ 068°): '{after3Rows[2]}'");

                // Advance until Shot #1 impacts while #2 and #3 remain in flight -> Row #1 flips to РАЗРЫВ! while #2 & #3 count down!
                var guard = 0;
                while (coord.ActiveShells.Any(s => s.ShellNumber == 1) && guard++ < 200)
                {
                    coord.OnFixedTick(0.1f);
                }

                AssertEx.Require(coord.ActiveShells.Count == 2, "Shots #2 and #3 still in flight when #1 impacts");
                var impactRows = adapter.NonModalHudUpdates.Last().SalvoText.Split('\n');
                AssertEx.Equal(3, impactRows.Length, "All 3 rows visible during #1 impact hold");
                AssertEx.Equal("#1  540м АЗ 042°  ·  РАЗРЫВ!", impactRows[0], "Row #1 flips to РАЗРЫВ! on impact");
                AssertEx.Require(impactRows[1].Contains("ETA ", StringComparison.Ordinal) &&
                                 impactRows[2].Contains("ETA ", StringComparison.Ordinal),
                    "Rows #2 and #3 continue live ETA countdown beneath #1 РАЗРЫВ!");

                // Switch operator locale to English -> row #1 shows IMPACT!, rows #2/#3 show EN ETA, zero SHIFT!
                op.Language = MortarUiLanguage.English;
                coord.OnFixedTick(0.3f);
                var enImpactHud = adapter.NonModalHudUpdates.Last();
                var enRows = enImpactHud.SalvoText.Split('\n');
                AssertEx.Equal("#1  540m AZ 042°  ·  IMPACT!", enRows[0], "EN row #1 flips to IMPACT!");
                AssertEx.Equal("AMMO: 13/16", enImpactHud.AmmoText, "EN dynamic ammo shows AMMO: 13/16");
                AssertEx.Equal("Map [M] → RMB mark (100–1200m)\n[LMB] Fire on marker", enImpactHud.ControlsText, "EN controls strictly LMB-only");
                AssertEx.Require(!enImpactHud.ControlsText.Contains("SHIFT", StringComparison.OrdinalIgnoreCase) &&
                                 !enImpactHud.BottomText.Contains("SHIFT", StringComparison.OrdinalIgnoreCase),
                    "ZERO SHIFT anywhere in EN mortar HUD");
            }

            // 2. ZERO HARDCODING: Custom 2nd mortar (2S9 Nona-S, 150–1800m, 7/25 ammo) + 3rd mortar falling back to live WeaponDisplayName!
            {
                var customCfg = MortarArtilleryConfig.CreateDefault();
                customCfg.Vehicles.Add(new MortarVehicleProfile
                {
                    ProfileId = "nona_2s9_120mm",
                    DisplayNameRu = "2С9 НОНА-С 120ММ",
                    DisplayNameEn = "2S9 NONA-S 120MM",
                    Enabled = true,
                    VehicleId = 59100,
                    SeatIndex = 1,
                    RequireHatchOpen = false,
                    MinRangeMeters = 150f,
                    MaxRangeMeters = 1800f,
                    AutoScaleToMapSize = false
                });
                customCfg.Vehicles.Add(new MortarVehicleProfile
                {
                    ProfileId = "fallback_2b11",
                    DisplayNameRu = string.Empty,
                    DisplayNameEn = string.Empty,
                    Enabled = true,
                    VehicleId = 59101,
                    SeatIndex = 1,
                    RequireHatchOpen = false,
                    MinRangeMeters = 120f,
                    MaxRangeMeters = 1500f,
                    AutoScaleToMapSize = false
                });

                var adapter = new FakeMortarAdapter { MapSizeMeters = 2048f };
                var coord = new MortarArtilleryCoordinator(customCfg, adapter);

                var nonaOp = new MortarOperatorSnapshot
                {
                    PlayerId = OperatorId, IsAlive = true,
                    VehicleInstanceId = 9001, VehicleAssetId = 59100, SeatIndex = 1, IsHatchOpen = true,
                    VehiclePosition = new Vec3(0f, 10f, 0f), MuzzlePosition = new Vec3(0f, 12f, 0f),
                    Language = MortarUiLanguage.Russian,
                    AvailableShells = 7, MaxShells = 25,
                    HasMapMarker = true, MapMarkerWorld = new Vec2(0f, 950f)
                };
                adapter.Operators.Add(nonaOp);
                coord.OnFixedTick(0.1f);

                var nonaRu = adapter.NonModalHudUpdates.Last();
                AssertEx.Equal("2С9 НОНА-С 120ММ", nonaRu.HeaderText, "Custom mortar RU name dynamically rendered (zero M121 hardcode)");
                AssertEx.Equal("БК: 7/25", nonaRu.AmmoText, "Custom mortar RU cur/max ammo dynamically rendered (7/25)");
                AssertEx.Require(nonaRu.SolutionText.Contains("(150–1800м)", StringComparison.Ordinal) &&
                                 nonaRu.ControlsText.Contains("(150–1800м)", StringComparison.Ordinal),
                    $"Custom mortar RU min–max range dynamically rendered: '{nonaRu.SolutionText}' | '{nonaRu.ControlsText}'");
                AssertEx.Equal("950м · OK", adapter.MarkerLabelUpdates.Last().Label, "Custom mortar marker label 950м · OK");

                nonaOp.Language = MortarUiLanguage.English;
                coord.OnFixedTick(0.1f);
                var nonaEn = adapter.NonModalHudUpdates.Last();
                AssertEx.Equal("2S9 NONA-S 120MM", nonaEn.HeaderText, "Custom mortar EN name dynamically rendered");
                AssertEx.Equal("AMMO: 7/25", nonaEn.AmmoText, "Custom mortar EN cur/max ammo dynamically rendered (7/25)");
                AssertEx.Require(nonaEn.SolutionText.Contains("(150–1800m)", StringComparison.Ordinal) &&
                                 nonaEn.ControlsText.Contains("(150–1800m)", StringComparison.Ordinal),
                    "Custom mortar EN min–max range dynamically rendered (150–1800m)");
                AssertEx.Equal("SALVO: NO ROUNDS IN FLIGHT", nonaEn.SalvoText, "Idle EN salvo text exact");

                // 3rd mortar with blank DisplayNameRu/En falls back cleanly to live ItemGunAsset.itemName!
                adapter.Operators.Clear();
                var fallbackOp = new MortarOperatorSnapshot
                {
                    PlayerId = OperatorId + 1, IsAlive = true,
                    VehicleInstanceId = 9002, VehicleAssetId = 59101, SeatIndex = 1, IsHatchOpen = true,
                    WeaponDisplayName = "2B11 120mm Mortar",
                    VehicleDisplayName = "Ural Mortar Carrier",
                    VehiclePosition = new Vec3(0f, 10f, 0f), MuzzlePosition = new Vec3(0f, 12f, 0f),
                    Language = MortarUiLanguage.English,
                    AvailableShells = 12, MaxShells = 20
                };
                adapter.Operators.Add(fallbackOp);
                coord.OnFixedTick(0.1f);
                var fbHud = adapter.NonModalHudUpdates.Last();
                AssertEx.Equal("2B11 120MM MORTAR", fbHud.HeaderText, "Blank profile display name falls back cleanly to live WeaponDisplayName");
                AssertEx.Equal("AMMO: 12/20", fbHud.AmmoText, "Fallback mortar renders dynamic AMMO: 12/20");
                AssertEx.Require(fbHud.ControlsText.Contains("(120–1500m)", StringComparison.Ordinal), "Fallback mortar renders dynamic (120–1500m)");
            }

            // 3. v5 -> v6 migration disables DirectFireMarkerOnKey & EnableOpenComputerHotkey and writes .v5.bak!
            using (var v5Temp = new TempDirectoryScope("mortar-v5-to-v6"))
            {
                var v5Store = new MortarArtilleryConfigStore(v5Temp.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(v5Store.ConfigFilePath)!);
                var legacyV5 =
                    "{\n" +
                    "  \"schemaVersion\": 5,\n" +
                    "  \"directFireMarkerOnKey\": true,\n" +
                    "  \"vehicles\": [\n" +
                    "    {\"profileId\": \"stryker_m1129_120mm_mortar\", \"enabled\": true, \"vehicleId\": 47728, \"seatIndex\": 2, \"turretWeaponItemId\": 49703, \"turretMagazineItemId\": 49567, \"launchAudioEffectId\": 53099}\n" +
                    "  ]\n" +
                    "}\n";
                File.WriteAllText(v5Store.ConfigFilePath, legacyV5);
                var mig6 = v5Store.LoadOrCreate(new RecordingHost(v5Temp.DirectoryPath));
                AssertEx.Equal(MortarArtilleryConfig.CurrentSchemaVersion, mig6.SchemaVersion, "v5 -> v7 migrated to current schemaVersion (7)");
                AssertEx.Equal(3.0f, mig6.Vehicles[0].ReloadCooldownSeconds, "v5 -> v7 sets default 3.0s reload cooldown");
                AssertEx.Require(!mig6.DirectFireMarkerOnKey && !mig6.EnableOpenComputerHotkey, "v5 -> v6 disabled SHIFT mortar hotkeys");
                AssertEx.Equal("МИНОМЁТ M121 120ММ", mig6.Vehicles[0].DisplayNameRu, "v5 -> v6 backfilled DisplayNameRu");
                AssertEx.Equal("M121 120MM MORTAR", mig6.Vehicles[0].DisplayNameEn, "v5 -> v6 backfilled DisplayNameEn");
                AssertEx.Require(File.Exists(v5Store.ConfigFilePath + ".v5.bak"), "v5 -> v6 wrote .v5.bak");
            }
        }

        private static void TestAstraFixes_A1SendFail_A8VehicleScopedSalvo_A9RefundOutcomeAndMag_A11SafeMarkerRestore_A12EtaThrottle()
        {
            // A1: Failed non-modal HUD send must not mark IsNonModalHudOpen=true; next tick retries cleanly.
            {
                var adapter = new FakeMortarAdapter { SimulateNonModalHudSendSuccess = false };
                var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);
                adapter.AddOperator(OperatorId, isHatchOpen: true, shells: 16);

                coord.OnFixedTick(0.1f);
                AssertEx.Require(!coord.IsNonModalHudOpen(OperatorId), "A1: Failed UpdateNonModalHud leaves IsNonModalHudOpen=false");

                adapter.SimulateNonModalHudSendSuccess = true;
                coord.OnFixedTick(0.1f);
                AssertEx.Require(coord.IsNonModalHudOpen(OperatorId) && adapter.NonModalHudUpdates.Count == 1,
                    "A1: Non-modal HUD retries immediately once transport succeeds");
            }

            // A8: Salvo stack & recent impacts scoped strictly to (VehicleInstanceId, ProfileId) + monotonic ShellId without duplicate #1 on re-entry!
            {
                var adapter = new FakeMortarAdapter();
                var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);
                var opA = adapter.AddOperator(OperatorId, isHatchOpen: true, shells: 16);
                opA.VehicleInstanceId = 7001;
                opA.HasMapMarker = true;
                opA.MapMarkerWorld = new Vec2(0f, 540f);
                opA.Language = MortarUiLanguage.Russian;

                coord.OnFixedTick(0.1f);
                AssertEx.Equal(MortarProjectileHandleOutcome.Accepted,
                    coord.HandleTurretProjectileFired(opA, 16, out _), "A8: Shot #1 fired from Vehicle A (7001)");
                AssertEx.Equal(1, coord.ActiveShells[0].ShellNumber, "Shot #1 display number == 1");

                // Player switches into a SECOND mortar Stryker (Vehicle B = 7002) while Shot #1 from Vehicle A is in flight!
                adapter.Operators.Clear();
                var opB = adapter.AddOperator(OperatorId, isHatchOpen: true, shells: 16);
                opB.VehicleInstanceId = 7002;
                opB.HasMapMarker = true;
                opB.MapMarkerWorld = new Vec2(0f, 600f);
                opB.Language = MortarUiLanguage.Russian;
                adapter.NonModalHudUpdates.Clear();

                coord.OnFixedTick(0.1f);
                AssertEx.Equal("ЗАЛП: НЕТ АКТИВНЫХ МИН", adapter.NonModalHudUpdates.Last().SalvoText,
                    "A8 CRITICAL: In-flight shell from Vehicle A MUST NOT bleed into Vehicle B HUD");

                // Advance until Vehicle A's Shot #1 impacts -> MUST NOT pollute Vehicle B's RecentImpacts!
                for (var t = 0; t < 180 && coord.ActiveShells.Count > 0; t++) coord.OnFixedTick(0.1f);
                AssertEx.Equal("ЗАЛП: НЕТ АКТИВНЫХ МИН", adapter.NonModalHudUpdates.Last().SalvoText,
                    "A8 CRITICAL: Impact from Vehicle A MUST NOT appear on Vehicle B HUD");

                // Now fire #1 on Vehicle B, exit completely, re-enter Vehicle B mid-flight, and fire again -> MUST be #2 (ZERO duplicate #1)!
                AssertEx.Equal(MortarProjectileHandleOutcome.Accepted,
                    coord.HandleTurretProjectileFired(opB, 16, out _), "Shot #1 on Vehicle B");
                adapter.Operators.Clear();
                coord.OnFixedTick(0.1f); // Pruned / exited
                adapter.Operators.Add(opB);
                coord.OnFixedTick(0.1f); // Re-entered Vehicle B while #1 is still in flight
                for (var t = 0; t < 45; t++) coord.OnFixedTick(0.1f); // Clear 4s reload cooldown while shell still flying
                AssertEx.Equal(MortarProjectileHandleOutcome.Accepted,
                    coord.HandleTurretProjectileFired(opB, 15, out _), "Second shot after re-entering Vehicle B");
                var rows = adapter.NonModalHudUpdates.Last().SalvoText.Split('\n');
                AssertEx.Equal(2, rows.Length, "A8: Both shots shown after re-entry");
                AssertEx.Require(rows[0].StartsWith("#1 ", StringComparison.Ordinal) && rows[1].StartsWith("#2 ", StringComparison.Ordinal),
                    $"A8 CRITICAL: Monotonic numbering prevents duplicate #1 rows after re-entry (got '{adapter.NonModalHudUpdates.Last().SalvoText}')");
            }

            // A9: HandleTurretProjectileFired checks refund result (RejectedRefunded vs RejectedRefundFailed + warning) AND enforces magazine compatibility!
            {
                var host = new RecordingHost(".");
                var adapter = new FakeMortarAdapter();
                var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter, host);
                var op = adapter.AddOperator(OperatorId, isHatchOpen: false, shells: 10);
                op.HasMapMarker = true;
                op.MapMarkerWorld = new Vec2(0f, 500f);

                // Hatch closed + refund succeeds -> RejectedRefunded
                var o1 = coord.HandleTurretProjectileFired(op, 10, out _);
                AssertEx.Equal(MortarProjectileHandleOutcome.RejectedRefunded, o1, "A9: Hatch closed + refund OK -> RejectedRefunded");
                AssertEx.Equal(0, host.Warnings.Count, "No warning when refund succeeds");

                // Hatch closed + refund fails -> RejectedRefundFailed + warning logged!
                adapter.SimulateRefundSuccess = false;
                var o2 = coord.HandleTurretProjectileFired(op, 10, out _);
                AssertEx.Equal(MortarProjectileHandleOutcome.RejectedRefundFailed, o2, "A9: Failed refund returns RejectedRefundFailed");
                AssertEx.Require(host.Warnings.Count >= 1, "A9: Failed refund logs diagnostic warning");

                // Incompatible magazine on LMB rejected cleanly even when hatch open & marker valid!
                adapter.SimulateRefundSuccess = true;
                op.IsHatchOpen = true;
                op.IsLoadedMagazineCompatible = false;
                op.LoadedMagazineItemId = 9999;
                var o3 = coord.HandleTurretProjectileFired(op, 10, out var reason);
                AssertEx.Equal(MortarProjectileHandleOutcome.RejectedRefunded, o3, "A9: Incompatible magazine rejected on LMB");
                AssertEx.Require(!string.IsNullOrWhiteSpace(reason), "A9: Incompatible magazine supplies rejection reason");
                AssertEx.Equal(0, coord.ActiveShells.Count, "A9: No shell spawned for incompatible magazine");
            }

            // A11: Safe map marker restore — moving from custom marker A ("Base") to marker B ("Ambush" or "") NEVER pastes "Base" onto B!
            {
                var adapter = new FakeMortarAdapter();
                var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);
                var op = adapter.AddOperator(OperatorId, isHatchOpen: true, shells: 16);
                op.HasMapMarker = true;
                op.MapMarkerWorld = new Vec2(0f, 500f);
                op.MapMarkerText = "Base";

                coord.OnFixedTick(0.1f);
                AssertEx.Equal("500м · OK", adapter.MarkerLabelUpdates.Last().Label, "Managed tooltip applied to Marker A");

                // Player moves marker to B (300, 600) with custom text "Ambush" while seated!
                op.MapMarkerWorld = new Vec2(300f, 600f);
                op.MapMarkerText = "Ambush";
                coord.OnFixedTick(0.1f);

                // Player exits mortar -> MUST restore "Ambush" at B (NOT "Base" from A)!
                coord.OnPlayerRemoved(OperatorId);
                var clearB = adapter.MarkerLabelClears.Last();
                AssertEx.Equal("Ambush", clearB.RestoreLabel, "A11 CRITICAL: Exiting after moving marker A -> B restores B's own text 'Ambush', NEVER 'Base'");
                AssertEx.Equal(new Vec2(300f, 600f), clearB.ExpectedPos, "A11: ClearMapMarkerLabel passes Marker B's position");

                // Case 2: Player places blank marker C (Unturned carried managed tooltip over) -> exit restores "", NEVER stale text!
                op.MapMarkerWorld = new Vec2(0f, 500f);
                op.MapMarkerText = "OldHome";
                coord.OnFixedTick(0.1f);
                op.MapMarkerWorld = new Vec2(-400f, 400f);
                op.MapMarkerText = "500м · OK"; // Managed text carried over by Unturned
                coord.OnFixedTick(0.1f);
                coord.OnPlayerRemoved(OperatorId);
                AssertEx.Equal(string.Empty, adapter.MarkerLabelClears.Last().RestoreLabel,
                    "A11: Blank new marker with carried managed text restores empty string, NEVER 'OldHome'");
            }

            // A12: Pure ETA countdown throttled (0.5s quantization + rate-limit, zero >10 Hz spam) while new shots stay instant!
            {
                var adapter = new FakeMortarAdapter();
                var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);
                var op = adapter.AddOperator(OperatorId, isHatchOpen: true, shells: 16);
                op.HasMapMarker = true;
                op.MapMarkerWorld = new Vec2(0f, 540f);
                coord.OnFixedTick(0.02f);

                // Fire shot -> pushed immediately!
                var updatesBeforeFire = adapter.NonModalHudUpdates.Count;
                AssertEx.Equal(MortarProjectileHandleOutcome.Accepted,
                    coord.HandleTurretProjectileFired(op, 16, out _), "Shot fired");
                AssertEx.Equal(updatesBeforeFire + 1, adapter.NonModalHudUpdates.Count, "A12: New shot pushes HUD immediately");

                // Simulate 1.0 second of 50 Hz FixedUpdate ticks (50 ticks * 0.02s) -> pure ETA updates MUST be <= 3 (NOT 10+ Hz)!
                var countStart = adapter.NonModalHudUpdates.Count;
                for (var i = 0; i < 50; i++) coord.OnFixedTick(0.02f);
                var etaUpdatesInOneSecond = adapter.NonModalHudUpdates.Count - countStart;
                AssertEx.Require(etaUpdatesInOneSecond <= 3,
                    $"A12 CRITICAL: Pure ETA HUD refreshes must stay <= 3/sec (0.5s quantization + rate-limit); got {etaUpdatesInOneSecond}");
            }
        }

        private static void TestV38StrykerMortarZeroAmmoNeverReportsIncompatibleMag()
        {
            // Case 1: 0 shells + LoadedMagazineItemId == 0 (even with IsLoadedMagazineCompatible == false)
            // MUST ALWAYS report out-of-ammo (NEVER incompatible/wrong ammo type!) across LMB, /mortar fire, ArtFire, and HUD!
            foreach (var lang in new[] { MortarUiLanguage.Russian, MortarUiLanguage.English })
            {
                var adapter = new FakeMortarAdapter { MapSizeMeters = 2048f, LoadedTurretMagazineId = 0 };
                var host = new RecordingHost(".");
                var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter, host);
                var op = adapter.AddOperator(OperatorId, isHatchOpen: true, shells: 0);
                op.Language = lang;
                op.HasMapMarker = true;
                op.MapMarkerWorld = new Vec2(0f, 540f);
                op.LoadedMagazineItemId = 0;
                op.IsLoadedMagazineCompatible = false; // Simulate worst-case snapshot from emptied magazine!

                var expectedEmpty = lang == MortarUiLanguage.Russian
                    ? "Миномёт пуст (0 мин) — перезаряди (R)."
                    : "Mortar empty (0 shells) — reload (R).";

                // 1a. HUD telemetry at 0 ammo + unloaded mag -> OUT OF AMMO (never wrong magazine)
                coord.OnFixedTick(0.1f);
                var hud = adapter.NonModalHudUpdates.Last();
                AssertEx.Equal(lang == MortarUiLanguage.Russian ? "НЕТ БОЕПРИПАСОВ" : "OUT OF AMMO", hud.StatusText,
                    $"[{lang}] HUD shows out-of-ammo at 0 shells + mag=0");
                AssertEx.Require(!hud.StatusText.Contains("МАГАЗИН", StringComparison.OrdinalIgnoreCase) &&
                                 !hud.StatusText.Contains("MAGAZINE", StringComparison.OrdinalIgnoreCase),
                    $"[{lang}] HUD must never show incompatible magazine at 0 shells");

                // 1b. LMB fire at 0 ammo + mag=0
                adapter.Notifications.Clear();
                var lmbOutcome = coord.HandleTurretProjectileFired(op, preFireAmmo: 0, out var lmbReason);
                AssertEx.Equal(MortarProjectileHandleOutcome.RejectedRefunded, lmbOutcome,
                    $"[{lang}] LMB at 0 shells + mag=0 rejected cleanly without refund warning");
                AssertEx.Equal(expectedEmpty, lmbReason, $"[{lang}] LMB at 0 shells + mag=0 returns exact out-of-ammo message");
                AssertEx.Equal(expectedEmpty, adapter.Notifications.Last().Message, $"[{lang}] LMB chat notifies out-of-ammo");
                AssertEx.Equal(0, host.Warnings.Count, $"[{lang}] No spurious refund warning when preFireAmmo == 0");

                // 1c. /mortar fire at 0 ammo + mag=0
                adapter.Notifications.Clear();
                AssertEx.Require(!coord.TryFireAtActiveMarker(OperatorId, out var cmdReason),
                    $"[{lang}] /mortar fire blocked at 0 shells + mag=0");
                AssertEx.Equal(expectedEmpty, cmdReason, $"[{lang}] /mortar fire returns out-of-ammo, NEVER incompatible magazine");

                // 1d. Artillery Computer UI ArtFire at 0 ammo + mag=0
                AssertEx.Require(coord.TryToggleComputer(op), $"[{lang}] Open UI for ArtFire test");
                AssertEx.Require(coord.OnUiButtonClicked(OperatorId, "ArtCell_4_12"), $"[{lang}] Select valid cell");
                adapter.Notifications.Clear();
                AssertEx.Require(coord.OnUiButtonClicked(OperatorId, MortarArtilleryCoordinator.FireButtonName), $"[{lang}] Click ArtFire");
                AssertEx.Equal(0, coord.ActiveShells.Count, $"[{lang}] ArtFire spawns no shell at 0 ammo");
                AssertEx.Equal(expectedEmpty, adapter.Notifications.Last().Message,
                    $"[{lang}] UI ArtFire at 0 shells + mag=0 reports out-of-ammo, NEVER incompatible magazine");
                coord.ForceCloseComputer(OperatorId);
            }

            // Case 2: 0 shells + valid 49567 magazine -> out-of-ammo across LMB, /mortar fire, and UI ArtFire!
            {
                var adapter = new FakeMortarAdapter { MapSizeMeters = 2048f, LoadedTurretMagazineId = 49567 };
                var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);
                var op = adapter.AddOperator(OperatorId, isHatchOpen: true, shells: 0);
                op.Language = MortarUiLanguage.Russian;
                op.HasMapMarker = true;
                op.MapMarkerWorld = new Vec2(0f, 540f);
                op.LoadedMagazineItemId = 49567;
                op.IsLoadedMagazineCompatible = true;

                coord.OnFixedTick(0.1f);
                AssertEx.Equal(MortarProjectileHandleOutcome.RejectedRefunded,
                    coord.HandleTurretProjectileFired(op, preFireAmmo: 0, out var lmbReason), "LMB at 0 shells + 49567 rejected");
                AssertEx.Equal("Миномёт пуст (0 мин) — перезаряди (R).", lmbReason, "LMB at 0 shells + 49567 returns out-of-ammo");

                AssertEx.Require(!coord.TryFireAtActiveMarker(OperatorId, out var cmdReason), "/mortar fire at 0 shells + 49567 rejected");
                AssertEx.Equal("Миномёт пуст (0 мин) — перезаряди (R).", cmdReason, "/mortar fire at 0 shells + 49567 returns out-of-ammo");

                AssertEx.Require(coord.TryToggleComputer(op), "Open UI");
                AssertEx.Require(coord.OnUiButtonClicked(OperatorId, "ArtCell_4_12"), "Select cell");
                adapter.Notifications.Clear();
                AssertEx.Require(coord.OnUiButtonClicked(OperatorId, MortarArtilleryCoordinator.FireButtonName), "ArtFire clicked");
                AssertEx.Equal("Миномёт пуст (0 мин) — перезаряди (R).", adapter.Notifications.Last().Message,
                    "ArtFire at 0 shells + 49567 returns out-of-ammo");
            }

            // Case 3: Non-zero wrong magazine ID (12345) with shells > 0 -> incompatible magazine message across LMB, /mortar fire, ArtFire, and HUD!
            foreach (var lang in new[] { MortarUiLanguage.Russian, MortarUiLanguage.English })
            {
                var adapter = new FakeMortarAdapter { MapSizeMeters = 2048f, LoadedTurretMagazineId = 12345 };
                var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);
                var op = adapter.AddOperator(OperatorId, isHatchOpen: true, shells: 8);
                op.Language = lang;
                op.HasMapMarker = true;
                op.MapMarkerWorld = new Vec2(0f, 540f);
                op.LoadedMagazineItemId = 12345;
                op.IsLoadedMagazineCompatible = false;

                var expectedBadMag = lang == MortarUiLanguage.Russian
                    ? "Заряжен несовместимый магазин миномёта."
                    : "Incompatible mortar magazine loaded.";

                coord.OnFixedTick(0.1f);
                AssertEx.Equal(lang == MortarUiLanguage.Russian ? "НЕСОВМЕСТИМЫЙ МАГАЗИН" : "WRONG MAGAZINE",
                    adapter.NonModalHudUpdates.Last().StatusText, $"[{lang}] HUD flags non-zero wrong magazine");

                var lmbOut = coord.HandleTurretProjectileFired(op, preFireAmmo: 8, out var lmbReason);
                AssertEx.Equal(MortarProjectileHandleOutcome.RejectedRefunded, lmbOut, $"[{lang}] LMB rejects non-zero wrong mag");
                AssertEx.Equal(expectedBadMag, lmbReason, $"[{lang}] LMB returns incompatible magazine message");

                AssertEx.Require(!coord.TryFireAtActiveMarker(OperatorId, out var cmdReason), $"[{lang}] /mortar fire rejects non-zero wrong mag");
                AssertEx.Equal(expectedBadMag, cmdReason, $"[{lang}] /mortar fire returns incompatible magazine message");

                AssertEx.Require(coord.TryToggleComputer(op), $"[{lang}] Open UI");
                AssertEx.Require(coord.OnUiButtonClicked(OperatorId, "ArtCell_4_12"), $"[{lang}] Select cell");
                adapter.Notifications.Clear();
                AssertEx.Require(coord.OnUiButtonClicked(OperatorId, MortarArtilleryCoordinator.FireButtonName), $"[{lang}] ArtFire click");
                AssertEx.Equal(expectedBadMag, adapter.Notifications.Last().Message, $"[{lang}] ArtFire returns incompatible magazine message");
                AssertEx.Equal(0, coord.ActiveShells.Count, $"[{lang}] No shells fired with incompatible mag");
            }
        }

        private static void TestV38StrykerMortar3sCooldownSchemaV7MigrationAndSyncedChat()
        {
            // 1. Default ReloadCooldownSeconds == 3.0f and SchemaVersion == 7 + v6 -> v7 atomic migration!
            {
                var defCfg = MortarArtilleryConfig.CreateDefault();
                AssertEx.Equal(7, MortarArtilleryConfig.CurrentSchemaVersion, "MortarArtilleryConfig.CurrentSchemaVersion == 7");
                AssertEx.Equal(3.0f, defCfg.Vehicles[0].ReloadCooldownSeconds, "Default Stryker ReloadCooldownSeconds == 3.0f");
                AssertEx.Equal(3.0f, new MortarVehicleProfile().ReloadCooldownSeconds, "MortarVehicleProfile.ReloadCooldownSeconds defaults to 3.0f");

                using var v6Temp = new TempDirectoryScope("mortar-v6-to-v7");
                var store = new MortarArtilleryConfigStore(v6Temp.DirectoryPath);
                Directory.CreateDirectory(Path.GetDirectoryName(store.ConfigFilePath)!);
                var legacyV6 =
                    "{\n" +
                    "  \"schemaVersion\": 6,\n" +
                    "  \"vehicles\": [\n" +
                    "    {\"profileId\": \"stryker_m1129_120mm_mortar\", \"enabled\": true, \"vehicleId\": 47728, \"seatIndex\": 2, \"turretWeaponItemId\": 49703, \"turretMagazineItemId\": 49567, \"reloadCooldownSeconds\": 4.5},\n" +
                    "    {\"profileId\": \"custom_heavy_mortar\", \"enabled\": true, \"vehicleId\": 61999, \"seatIndex\": 2, \"reloadCooldownSeconds\": 6.0}\n" +
                    "  ]\n" +
                    "}\n";
                File.WriteAllText(store.ConfigFilePath, legacyV6);

                var host = new RecordingHost(v6Temp.DirectoryPath);
                var migrated = store.LoadOrCreate(host);
                AssertEx.Equal(7, migrated.SchemaVersion, "v6 -> v7 bumped schemaVersion to 7");
                AssertEx.Require(File.Exists(store.ConfigFilePath + ".v6.bak"), "v6 -> v7 wrote atomic .v6.bak backup");
                AssertEx.Equal(3.0f, migrated.Vehicles[0].ReloadCooldownSeconds, "v6 -> v7 migrated legacy default 4.5f -> 3.0f");
                AssertEx.Equal(6.0f, migrated.Vehicles[1].ReloadCooldownSeconds, "v6 -> v7 preserved custom admin override 6.0f");

                // Reloading v7 does NOT re-run migration or create .v7.bak
                var reloaded = store.LoadOrCreate(host);
                AssertEx.Equal(7, reloaded.SchemaVersion, "v7 reload remains v7");
                AssertEx.Require(!File.Exists(store.ConfigFilePath + ".v7.bak"), "v7 reload creates no .v7.bak");
            }

            // 2. Exact 3.0s cooldown enforcement (at 50Hz: 150 ticks * 0.02s), synchronized remaining-time chat message,
            //    HUD flip, and SINGLE synchronized "ready to fire" chat notification at t = 3.0s (RU & EN)!
            foreach (var lang in new[] { MortarUiLanguage.Russian, MortarUiLanguage.English })
            {
                var adapter = new FakeMortarAdapter { MapSizeMeters = 2048f };
                var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);
                var op = adapter.AddOperator(OperatorId, isHatchOpen: true, shells: 10);
                op.Language = lang;
                op.HasMapMarker = true;
                op.MapMarkerWorld = new Vec2(0f, 540f);
                op.LoadedMagazineItemId = 49567;
                op.IsLoadedMagazineCompatible = true;
                coord.OnFixedTick(0.02f);

                // Fire shot #1 via LMB -> accepted, starts 3.0s cooldown, notifies launch!
                adapter.Notifications.Clear();
                op.AvailableShells = 9;
                AssertEx.Equal(MortarProjectileHandleOutcome.Accepted,
                    coord.HandleTurretProjectileFired(op, preFireAmmo: 10, out _), $"[{lang}] Shot #1 accepted");
                AssertEx.Equal(1, adapter.Notifications.Count, $"[{lang}] Shot #1 emitted 1 launch chat message");
                AssertEx.Require(adapter.Notifications[0].Message.Contains("3.0", StringComparison.Ordinal),
                    $"[{lang}] Launch chat mentions 3.0s cooldown: '{adapter.Notifications[0].Message}'");
                AssertEx.Require(adapter.NonModalHudUpdates.Last().StatusText.Contains(
                        lang == MortarUiLanguage.Russian ? "ПЕРЕЗАРЯДКА" : "RELOADING", StringComparison.Ordinal),
                    $"[{lang}] HUD immediately enters RELOADING state");

                // Advance 1.0s (50 ticks @ 50Hz) -> remaining ~2.0s; blocked click returns exact remaining-time chat message!
                adapter.Notifications.Clear();
                for (var i = 0; i < 50; i++) coord.OnFixedTick(0.02f);
                AssertEx.Equal(0, adapter.Notifications.Count, $"[{lang}] No ready notification at t=1.0s");

                var blocked = coord.HandleTurretProjectileFired(op, preFireAmmo: 9, out var cdReason);
                AssertEx.Equal(MortarProjectileHandleOutcome.RejectedRefunded, blocked, $"[{lang}] Shot blocked at t=1.0s during 3.0s cooldown");
                AssertEx.Require(cdReason.Contains(lang == MortarUiLanguage.Russian ? "Перезарядка миномёта: осталось 2.0с." : "Mortar reloading: 2.0s left.", StringComparison.Ordinal),
                    $"[{lang}] Remaining-time chat synced to timer (got '{cdReason}')");
                AssertEx.Equal(1, adapter.Notifications.Count, $"[{lang}] First blocked click notified immediately");

                // Immediate spam click 0.02s later -> still rejected, chat politely throttled!
                coord.OnFixedTick(0.02f);
                var spamBlocked = coord.HandleTurretProjectileFired(op, preFireAmmo: 9, out _);
                AssertEx.Equal(MortarProjectileHandleOutcome.RejectedRefunded, spamBlocked, $"[{lang}] Spam click still rejected");
                AssertEx.Equal(1, adapter.Notifications.Count, $"[{lang}] Rapid spam click throttled (no chat flood)");

                // Advance to t=2.98s (98 more ticks @ 50Hz -> total 149 ticks = 2.98s): STILL reloading!
                adapter.Notifications.Clear();
                for (var i = 0; i < 98; i++) coord.OnFixedTick(0.02f);
                AssertEx.Equal(0, adapter.Notifications.Count, $"[{lang}] No ready message before t=3.0s (at t=2.98s)");
                AssertEx.Require(adapter.NonModalHudUpdates.Last().StatusText.Contains(
                        lang == MortarUiLanguage.Russian ? "ПЕРЕЗАРЯДКА" : "RELOADING", StringComparison.Ordinal),
                    $"[{lang}] HUD still shows RELOADING at t=2.98s");

                // 150th tick -> EXACT t=3.00s! Chat prints ONCE AND HUD flips to READY on the exact same tick!
                coord.OnFixedTick(0.02f);
                var expectedReady = lang == MortarUiLanguage.Russian
                    ? "Миномёт перезаряжен (3.0с) — готов к выстрелу."
                    : "Mortar reloaded (3.0s) — ready to fire.";
                AssertEx.Equal(1, adapter.Notifications.Count, $"[{lang}] Exact 1 ready notification at t=3.0s");
                AssertEx.Equal(expectedReady, adapter.Notifications[0].Message, $"[{lang}] Exact synced ready message at t=3.0s");
                AssertEx.Equal(lang == MortarUiLanguage.Russian ? "ЦЕЛЬ В ЗОНЕ · ГОТОВ" : "TARGET READY",
                    adapter.NonModalHudUpdates.Last().StatusText, $"[{lang}] HUD flips to READY on exact same tick as chat");

                // Extra ticks after t=3.0s -> ZERO duplicate ready notifications!
                for (var i = 0; i < 25; i++) coord.OnFixedTick(0.02f);
                AssertEx.Equal(1, adapter.Notifications.Count, $"[{lang}] Zero duplicate ready notifications after t=3.0s");

                // Shot #2 accepted immediately at t >= 3.0s!
                op.AvailableShells = 8;
                AssertEx.Equal(MortarProjectileHandleOutcome.Accepted,
                    coord.HandleTurretProjectileFired(op, preFireAmmo: 9, out _), $"[{lang}] Shot #2 accepted right after 3.0s cooldown");
            }

            // 3. Last shell fired (1 -> 0): at t = 3.0s sends out-of-ammo notice instead of "ready to fire"!
            {
                var adapter = new FakeMortarAdapter { MapSizeMeters = 2048f };
                var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);
                var op = adapter.AddOperator(OperatorId, isHatchOpen: true, shells: 1);
                op.Language = MortarUiLanguage.Russian;
                op.HasMapMarker = true;
                op.MapMarkerWorld = new Vec2(0f, 540f);
                op.LoadedMagazineItemId = 49567;
                op.IsLoadedMagazineCompatible = true;
                coord.OnFixedTick(0.1f);

                // Fire last shell via /mortar fire (1 -> 0)
                AssertEx.Require(coord.TryFireAtActiveMarker(OperatorId, out _), "Last shell fired via /mortar fire");
                AssertEx.Equal(0, op.AvailableShells, "0 shells remaining");
                adapter.Notifications.Clear();

                for (var i = 0; i < 30; i++) coord.OnFixedTick(0.1f); // 3.0s
                AssertEx.Equal(1, adapter.Notifications.Count, "Single notification at t=3.0s after last shell");
                AssertEx.Equal("Миномёт пуст (0 мин) — перезаряди (R).", adapter.Notifications[0].Message,
                    "After last shell, t=3.0s emits out-of-ammo notice instead of ready-to-fire");
            }

            // 4. Operator exits seat BEFORE t = 3.0s -> ZERO ready notification!
            {
                var adapter = new FakeMortarAdapter { MapSizeMeters = 2048f };
                var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);
                var op = adapter.AddOperator(OperatorId, isHatchOpen: true, shells: 8);
                op.Language = MortarUiLanguage.Russian;
                op.HasMapMarker = true;
                op.MapMarkerWorld = new Vec2(0f, 540f);
                coord.OnFixedTick(0.1f);

                AssertEx.Require(coord.TryFireAtActiveMarker(OperatorId, out _), "Shot fired");
                adapter.Notifications.Clear();

                for (var i = 0; i < 10; i++) coord.OnFixedTick(0.1f); // 1.0s
                adapter.Operators.Clear(); // Operator exited seat!
                for (var i = 0; i < 30; i++) coord.OnFixedTick(0.1f); // Past 3.0s
                AssertEx.Equal(0, adapter.Notifications.Count, "Zero ready notification when operator exited seat before 3.0s");
            }

            // 5. Direct-fire (no map marker): returns Ignored (vanilla projectile untouched) AND still drives synchronized 3.0s cooldown + ready chat!
            {
                var adapter = new FakeMortarAdapter { MapSizeMeters = 2048f };
                var coord = new MortarArtilleryCoordinator(MortarArtilleryConfig.CreateDefault(), adapter);
                var op = adapter.AddOperator(OperatorId, isHatchOpen: true, shells: 10);
                op.Language = MortarUiLanguage.Russian;
                op.HasMapMarker = false;
                coord.OnFixedTick(0.1f);
                adapter.Notifications.Clear();

                op.AvailableShells = 9;
                AssertEx.Equal(MortarProjectileHandleOutcome.Ignored,
                    coord.HandleTurretProjectileFired(op, preFireAmmo: 10, out _),
                    "Direct-fire without map marker returns Ignored (vanilla projectile proceeds)");
                AssertEx.Equal(0, coord.ActiveShells.Count, "Direct-fire does not spawn indirect mortar shell");

                // Placing marker at t=0.5s and trying /mortar fire is still gated by the 3.0s cooldown!
                for (var i = 0; i < 5; i++) coord.OnFixedTick(0.1f);
                op.HasMapMarker = true;
                op.MapMarkerWorld = new Vec2(0f, 540f);
                AssertEx.Require(!coord.TryFireAtActiveMarker(OperatorId, out var directCdErr) &&
                                 directCdErr.Contains("Перезарядка миномёта: осталось 2.5с.", StringComparison.Ordinal),
                    $"Direct-fire cooldown prevents bypass via /mortar fire (got '{directCdErr}')");

                adapter.Notifications.Clear();
                for (var i = 0; i < 25; i++) coord.OnFixedTick(0.1f); // reach t=3.0s
                AssertEx.Equal(1, adapter.Notifications.Count, "Direct-fire emits synchronized ready notification at t=3.0s");
                AssertEx.Equal("Миномёт перезаряжен (3.0с) — готов к выстрелу.", adapter.Notifications[0].Message,
                    "Direct-fire ready chat matches 3.0s cooldown");
            }
        }

        private static void TestStaticSourceContractNoHarmonyNoReflectionNoHttpServer()
        {
            var srcDir = Path.GetFullPath(Path.Combine(
                AppContext.BaseDirectory, "..", "..", "..", "..", "..",
                "src", "GreenZoneModExtensions", "Modules", "MortarArtillery"));
            AssertEx.Require(Directory.Exists(srcDir), $"MortarArtillery source dir exists: {srcDir}");
            foreach (var file in Directory.GetFiles(srcDir, "*.cs", SearchOption.AllDirectories))
            {
                var txt = File.ReadAllText(file, Encoding.UTF8);
                var name = Path.GetFileName(file);
                AssertEx.Require(!txt.Contains("HarmonyLib", StringComparison.Ordinal), $"{name} must not use HarmonyLib");
                AssertEx.Require(!txt.Contains("System.Reflection", StringComparison.Ordinal), $"{name} must not use System.Reflection");
                AssertEx.Require(!txt.Contains("BindingFlags", StringComparison.Ordinal), $"{name} must not use BindingFlags");
                AssertEx.Require(!txt.Contains("HttpListener", StringComparison.Ordinal), $"{name} must NOT open an HttpListener (zero-port native uGUI)");
                AssertEx.Require(!txt.Contains("System.Net", StringComparison.Ordinal), $"{name} must NOT depend on System.Net");
            }
        }

        private sealed class FakeMortarAdapter : IMortarArtilleryAdapter
        {
            public bool IsWorldLoaded { get; set; } = true;
            public float MapSizeMeters { get; set; } = 2048f;
            public ushort EquippedTurretWeaponId { get; set; } = 49703;
            public ushort LoadedTurretMagazineId { get; set; } = 49567;
            public byte MagazineCapacity { get; set; } = 16;
            public byte SimulatedPrivateGunAmmo { get; set; }
            public int SendUpdateStateCalls { get; set; }
            public bool SimulateNonModalHudSendSuccess { get; set; } = true;
            public bool SimulateRefundSuccess { get; set; } = true;
            public TempGpsGrantStatus SimulatedGpsGrantStatus { get; set; } = TempGpsGrantStatus.Granted;
            public HashSet<ulong> LiveInventoryHasTempGps { get; } = new();
            public List<MortarOperatorSnapshot> Operators { get; } = new();
            public List<MortarUiRenderState> UiUpdates { get; } = new();
            public List<ulong> UiCloses { get; } = new();
            public List<MortarHudRenderState> NonModalHudUpdates { get; } = new();
            public List<ulong> NonModalHudClears { get; } = new();
            public List<(ulong PlayerId, ushort GpsItemId)> GpsGrantCalls { get; } = new();
            public List<(ulong PlayerId, bool SaveInventory)> GpsRevokeCalls { get; } = new();
            public List<(ulong PlayerId, Vec3 Pos, string Label)> MarkerLabelUpdates { get; } = new();
            public List<(ulong PlayerId, string RestoreLabel, Vec2 ExpectedPos, string LastManagedLabel)> MarkerLabelClears { get; } = new();
            public List<(ulong PlayerId, byte PreFireAmmo)> RefundCalls { get; } = new();
            public List<(ushort EffectId, Vec3 Pos)> WorldEffects { get; } = new();
            public List<(Vec3 Pos, ulong ShooterId, ushort EffectId)> Explosions { get; } = new();
            public List<(ulong PlayerId, string Message)> Notifications { get; } = new();

            public MortarOperatorSnapshot AddOperator(ulong playerId, bool isHatchOpen, int shells)
            {
                var op = new MortarOperatorSnapshot
                {
                    PlayerId = playerId, IsAlive = true,
                    VehicleInstanceId = 777, VehicleAssetId = 47728, VehicleAssetGuid = StrykerM1129Guid,
                    SeatIndex = 2, IsHatchOpen = isHatchOpen,
                    VehiclePosition = new Vec3(0f, 10f, 0f), MuzzlePosition = new Vec3(0f, 12.5f, 0f),
                    AvailableShells = shells, MaxShells = MagazineCapacity
                };
                Operators.Add(op);
                return op;
            }

            public float GetMapSizeMeters() => MapSizeMeters;
            public IReadOnlyList<MortarOperatorSnapshot> GetSeatedOperators() => Operators;
            public bool TryGetLiveOperatorSnapshot(ulong playerId, out MortarOperatorSnapshot snapshot)
            {
                snapshot = Operators.FirstOrDefault(o => o.PlayerId == playerId);
                return snapshot != null;
            }
            public void OpenArtilleryUi(ulong playerId, MortarUiRenderState initialState) => UiUpdates.Add(initialState);
            public void UpdateArtilleryUi(ulong playerId, MortarUiRenderState state) => UiUpdates.Add(state);
            public void CloseArtilleryUi(ulong playerId) => UiCloses.Add(playerId);
            public bool UpdateNonModalHud(ulong playerId, MortarHudRenderState state)
            {
                if (!SimulateNonModalHudSendSuccess) return false;
                NonModalHudUpdates.Add(state);
                return true;
            }
            public void ClearNonModalHud(ulong playerId) => NonModalHudClears.Add(playerId);
            public TempGpsGrantStatus TryGrantTemporaryGps(ulong playerId, ushort gpsItemId)
            {
                GpsGrantCalls.Add((playerId, gpsItemId));
                if (SimulatedGpsGrantStatus == TempGpsGrantStatus.Granted)
                {
                    LiveInventoryHasTempGps.Add(playerId);
                }

                return SimulatedGpsGrantStatus;
            }
            public void RevokeTemporaryGps(ulong playerId, bool saveInventory = false)
            {
                LiveInventoryHasTempGps.Remove(playerId);
                GpsRevokeCalls.Add((playerId, saveInventory));
            }
            public IReadOnlyList<ulong> SuspendTemporaryGpsForSave()
            {
                var stripped = LiveInventoryHasTempGps.ToList();
                LiveInventoryHasTempGps.Clear();
                return stripped;
            }
            public void DiscardSuspendedTempGps()
            {
            }
            public void UpdateMapMarkerLabel(ulong playerId, Vec3 markerWorldPos, string label) => MarkerLabelUpdates.Add((playerId, markerWorldPos, label));
            public void ClearMapMarkerLabel(ulong playerId, string restoreLabel, Vec2 expectedMarkerPos, string lastManagedLabel) =>
                MarkerLabelClears.Add((playerId, restoreLabel, expectedMarkerPos, lastManagedLabel));
            public bool TryRefundMortarShell(
                ulong playerId,
                uint vehicleInstanceId,
                byte expectedSeatIndex,
                ushort expectedTurretWeaponItemId,
                ushort expectedTurretMagazineItemId,
                byte preFireAmmo)
            {
                RefundCalls.Add((playerId, preFireAmmo));
                if (!SimulateRefundSuccess) return false;
                var op = Operators.FirstOrDefault(o => o.PlayerId == playerId && o.VehicleInstanceId == vehicleInstanceId && o.SeatIndex == expectedSeatIndex);
                if (op == null) return false;
                if (!MortarArtilleryCoordinator.TryComputeRefundedPreFireAmmo(preFireAmmo, MagazineCapacity, out var restored))
                {
                    return false;
                }

                op.AvailableShells = restored;
                // Simulate PlayerEquipment.sendUpdateState() -> UseableGun.updateState(eq.state) syncing private ammo!
                SimulatedPrivateGunAmmo = restored;
                SendUpdateStateCalls++;
                return true;
            }
            public bool TryConsumeMortarShell(
                ulong playerId,
                uint vehicleInstanceId,
                byte expectedSeatIndex,
                bool requireHatchOpen,
                ushort expectedTurretWeaponItemId,
                ushort expectedTurretMagazineItemId)
            {
                var op = Operators.FirstOrDefault(o =>
                    o.PlayerId == playerId &&
                    o.VehicleInstanceId == vehicleInstanceId &&
                    o.SeatIndex == expectedSeatIndex &&
                    (!requireHatchOpen || o.IsHatchOpen));
                if (op == null || op.AvailableShells <= 0) return false;
                if (expectedTurretWeaponItemId != 0 && EquippedTurretWeaponId != expectedTurretWeaponItemId) return false;
                if (expectedTurretMagazineItemId != 0 && LoadedTurretMagazineId != expectedTurretMagazineItemId) return false;
                op.AvailableShells--;
                return true;
            }
            public float ResolveSurfaceHeight(float worldX, float worldZ) => 12.5f;
            public void TriggerWorldEffect(ushort effectId, Vec3 position, Vec3 direction, float relevantDistance, bool reliable) => WorldEffects.Add((effectId, position));
            public void TriggerMortarExplosion(Vec3 pos, float r, ulong shooterId, ushort fxId, float pd, float zd, float vd, float bd, float sd) => Explosions.Add((pos, shooterId, fxId));
            public void NotifyPlayer(ulong playerId, string message) => Notifications.Add((playerId, message));
            public float NextRandom01() => 0.5f;
        }
    }
}
