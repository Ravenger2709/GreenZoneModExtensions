using System;
using GreenZone.ModExtensions.Tests;

CoreLifecycleTests.RunAll();
CombatHud53095Tests.RunAll();
JsonAndConfigStoreTests.RunAll();
StateRepositoryTests.RunAll();
VehicleMultiWeaponCoordinatorTests.RunAll();
VehicleStateExtensionTests.RunAll();
Mi24VAtgmSwitchTests.RunAll();
Bmp3MultiWeaponTests.RunAll();
Btr90AndBtr60MultiWeaponTests.RunAll();
TanksMultiWeaponTests.RunAll();
RetractableTurretHatchTests.RunAll();
ExplosionZombieAlertTests.RunAll();
SyntheticPlayerExclusionTests.RunAll();
GuidedOrdnanceTests.RunAll();
GuidedOrdnanceBotBridgeTests.RunAll();
MortarArtilleryTests.RunAll();
CombatCoverageValidatorTests.RunAll();
VehicleRaidProtectionTests.RunAll();
VehicleBallisticsTests.RunAll();

Console.WriteLine($"PASS GreenZoneModExtensions.Tests ({AssertEx.CheckCount} checks)");
