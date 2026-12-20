using System;
using GreenZone.ModExtensions.Tests;

CoreLifecycleTests.RunAll();
JsonAndConfigStoreTests.RunAll();
StateRepositoryTests.RunAll();
VehicleMultiWeaponCoordinatorTests.RunAll();
VehicleStateExtensionTests.RunAll();
Mi24VAtgmSwitchTests.RunAll();
Bmp3MultiWeaponTests.RunAll();
Btr90AndBtr60MultiWeaponTests.RunAll();
TanksMultiWeaponTests.RunAll();
RetractableTurretHatchTests.RunAll();
SyntheticPlayerExclusionTests.RunAll();

Console.WriteLine($"PASS GreenZoneModExtensions.Tests ({AssertEx.CheckCount} checks)");
