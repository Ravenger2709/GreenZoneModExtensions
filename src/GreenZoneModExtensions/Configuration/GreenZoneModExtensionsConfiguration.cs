using System;
using System.Collections.Generic;
using System.Xml.Serialization;
using Rocket.API;

namespace GreenZone.ModExtensions.Configuration
{
    /// <summary>
    /// Root RocketMod XML configuration for <c>GreenZoneModExtensions</c>.
    /// Individual modules store their own declarative JSON configs under <c>Modules/</c>.
    /// </summary>
    [XmlRoot("GreenZoneModExtensionsConfiguration")]
    public sealed class GreenZoneModExtensionsConfiguration : IRocketPluginConfiguration
    {
        /// <summary>Enables or disables the <c>vehicle-multi-weapon</c> module.</summary>
        public bool EnableVehicleMultiWeapon { get; set; }

        /// <summary>Enables or disables the <c>underbarrel-launcher</c> module once registered.</summary>
        public bool EnableUnderbarrelLauncher { get; set; }

        /// <summary>Enables or disables the <c>retractable-turret-hatch</c> module.</summary>
        public bool EnableRetractableTurretHatch { get; set; } = true;

        /// <summary>Optional list of module IDs explicitly disabled by the server operator.</summary>
        [XmlArray("DisabledModules")]
        [XmlArrayItem("ModuleId")]
        public List<string> DisabledModules { get; set; }

        /// <summary>Enables verbose diagnostic logging in the plugin core.</summary>
        public bool DebugLogging { get; set; }

        /// <summary>Populates safe defaults for a fresh installation.</summary>
        public void LoadDefaults()
        {
            EnableVehicleMultiWeapon = true;
            EnableUnderbarrelLauncher = true;
            EnableRetractableTurretHatch = true;
            DisabledModules = new List<string>();
            DebugLogging = false;
        }

        /// <summary>Normalizes nullable collections and trims entries after XML deserialization.</summary>
        public void Normalize()
        {
            if (DisabledModules == null)
            {
                DisabledModules = new List<string>();
                return;
            }

            var cleaned = new List<string>(DisabledModules.Count);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < DisabledModules.Count; i++)
            {
                var entry = DisabledModules[i]?.Trim();
                if (!string.IsNullOrEmpty(entry) && seen.Add(entry))
                {
                    cleaned.Add(entry);
                }
            }

            DisabledModules = cleaned;
        }

        /// <summary>
        /// Determines whether a module with <paramref name="moduleId"/> is enabled by configuration.
        /// </summary>
        public bool IsModuleEnabled(string moduleId)
        {
            if (string.IsNullOrWhiteSpace(moduleId))
            {
                return false;
            }

            var normalizedId = moduleId.Trim();
            if (string.Equals(normalizedId, "vehicle-multi-weapon", StringComparison.OrdinalIgnoreCase) &&
                !EnableVehicleMultiWeapon)
            {
                return false;
            }

            if (string.Equals(normalizedId, "underbarrel-launcher", StringComparison.OrdinalIgnoreCase) &&
                !EnableUnderbarrelLauncher)
            {
                return false;
            }

            if (string.Equals(normalizedId, "retractable-turret-hatch", StringComparison.OrdinalIgnoreCase) &&
                !EnableRetractableTurretHatch)
            {
                return false;
            }

            if (DisabledModules != null)
            {
                for (var i = 0; i < DisabledModules.Count; i++)
                {
                    if (string.Equals(DisabledModules[i]?.Trim(), normalizedId, StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }
            }

            return true;
        }
    }
}
