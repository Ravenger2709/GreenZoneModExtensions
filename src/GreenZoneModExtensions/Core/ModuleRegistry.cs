using System.Collections.Generic;
using GreenZone.ModExtensions.Configuration;
using GreenZone.ModExtensions.Contracts;
using GreenZone.ModExtensions.Modules.ExplosionZombieAlert;
using GreenZone.ModExtensions.Modules.GuidedOrdnance;
using GreenZone.ModExtensions.Modules.MortarArtillery;
using GreenZone.ModExtensions.Modules.RetractableTurretHatch;
using GreenZone.ModExtensions.Modules.UnderbarrelLauncher;
using GreenZone.ModExtensions.Modules.VehicleBallistics;
using GreenZone.ModExtensions.Modules.VehicleMultiWeapon;
using GreenZone.ModExtensions.Modules.VehicleRaidProtection;

namespace GreenZone.ModExtensions.Core
{
    /// <summary>
    /// Composition registry that constructs all feature modules hosted by <c>GreenZoneModExtensions</c>.
    /// </summary>
    public static class ModuleRegistry
    {
        /// <summary>
        /// Creates the ordered list of feature modules using <paramref name="config"/>.
        /// Add new modules here as a single registration line.
        /// </summary>
        public static IReadOnlyList<IModFeatureModule> CreateModules(
            GreenZoneModExtensionsConfiguration config)
        {
            var effectiveConfig = config ?? CreateDefaultConfig();
            effectiveConfig.Normalize();

            var modules = new List<IModFeatureModule>
            {
                new VehicleMultiWeaponModule(
                    effectiveConfig.IsModuleEnabled(VehicleMultiWeaponModule.DefaultModuleId)),
                new UnderbarrelLauncherModule(
                    effectiveConfig.IsModuleEnabled(UnderbarrelLauncherModule.Id)),
                new RetractableTurretHatchModule(
                    effectiveConfig.IsModuleEnabled(RetractableTurretHatchModule.DefaultModuleId)),
                new ExplosionZombieAlertModule(
                    effectiveConfig.IsModuleEnabled(ExplosionZombieAlertModule.DefaultModuleId)),
                new GuidedOrdnanceModule(
                    effectiveConfig.IsModuleEnabled(GuidedOrdnanceModule.DefaultModuleId)),
                new MortarArtilleryModule(
                    effectiveConfig.IsModuleEnabled(MortarArtilleryModule.DefaultModuleId)),
                new VehicleRaidProtectionModule(
                    effectiveConfig.IsModuleEnabled(VehicleRaidProtectionModule.DefaultModuleId)),
                new VehicleBallisticsModule(
                    effectiveConfig.IsModuleEnabled(VehicleBallisticsModule.DefaultModuleId)),
            };

            return modules;
        }

        private static GreenZoneModExtensionsConfiguration CreateDefaultConfig()
        {
            var config = new GreenZoneModExtensionsConfiguration();
            config.LoadDefaults();
            return config;
        }
    }
}
