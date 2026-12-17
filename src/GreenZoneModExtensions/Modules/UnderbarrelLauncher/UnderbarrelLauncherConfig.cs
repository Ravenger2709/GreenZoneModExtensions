using System.Collections.Generic;

namespace GreenZone.ModExtensions.Modules.UnderbarrelLauncher
{
    /// <summary>
    /// Root JSON configuration persisted at <c>&lt;PluginDirectory&gt;/Modules/underbarrel-launcher.json</c>.
    /// </summary>
    public sealed class UnderbarrelLauncherConfig
    {
        /// <summary>Enables or disables the underbarrel launcher module.</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>Registered rifle &lt;-&gt; underbarrel launcher pairs.</summary>
        public List<UnderbarrelWeaponPairConfig> Pairs { get; set; } = new List<UnderbarrelWeaponPairConfig>();

        /// <summary>
        /// Creates the default GreenZone configuration containing M16A3+M203 and AK-74+GP-25 Koster.
        /// </summary>
        public static UnderbarrelLauncherConfig CreateDefault()
        {
            return new UnderbarrelLauncherConfig
            {
                Enabled = true,
                Pairs = new List<UnderbarrelWeaponPairConfig>
                {
                    new UnderbarrelWeaponPairConfig
                    {
                        Name = "M16A3 + M203",
                        RifleItemId = 49600,
                        LauncherItemId = 49601,
                        GrenadeCaliber = 4960,
                        DefaultGrenadeMagId = 49602,
                        TriggerFiremode = 3,
                        SwitchCooldownMs = 450
                    },
                    new UnderbarrelWeaponPairConfig
                    {
                        Name = "AK-74 + GP-25 Koster",
                        RifleItemId = 49610,
                        LauncherItemId = 49611,
                        GrenadeCaliber = 4961,
                        DefaultGrenadeMagId = 49612,
                        TriggerFiremode = 3,
                        SwitchCooldownMs = 450
                    }
                }
            };
        }
    }
}
