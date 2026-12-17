using System;

namespace GreenZone.ModExtensions.Modules.UnderbarrelLauncher
{
    /// <summary>
    /// Declarative mapping between a base rifle item and its integral underbarrel grenade launcher counterpart.
    /// </summary>
    public sealed class UnderbarrelWeaponPairConfig
    {
        /// <summary>Human-readable pair identifier for logs and config inspection.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Base rifle Unturned legacy item ID (for example 49600 for M16A3+M203).</summary>
        public ushort RifleItemId { get; set; }

        /// <summary>Integral launcher mode Unturned legacy item ID (for example 49601 for M16A3+M203 GL).</summary>
        public ushort LauncherItemId { get; set; }

        /// <summary>40mm grenade magazine caliber ID accepted by the launcher.</summary>
        public ushort GrenadeCaliber { get; set; }

        /// <summary>Default 40mm grenade magazine item ID associated with this launcher.</summary>
        public ushort DefaultGrenadeMagId { get; set; }

        /// <summary>
        /// Unturned <c>EFiremode</c> byte value on the rifle that triggers switching into underbarrel mode (default 3 = BURST).
        /// </summary>
        public byte TriggerFiremode { get; set; } = 3;

        /// <summary>Minimum cooldown in milliseconds between consecutive mode switches for the same player.</summary>
        public int SwitchCooldownMs { get; set; } = 450;

        /// <summary>
        /// Validates that this pair defines distinct, non-zero item IDs and sensible switch parameters.
        /// </summary>
        public bool IsValid(out string reason)
        {
            if (RifleItemId == 0)
            {
                reason = "rifleItemId must be > 0.";
                return false;
            }

            if (LauncherItemId == 0)
            {
                reason = "launcherItemId must be > 0.";
                return false;
            }

            if (RifleItemId == LauncherItemId)
            {
                reason = "rifleItemId and launcherItemId must be distinct.";
                return false;
            }

            if (TriggerFiremode > 3)
            {
                reason = "triggerFiremode must be a valid Unturned EFiremode byte (0..3).";
                return false;
            }

            if (SwitchCooldownMs < 0)
            {
                reason = "switchCooldownMs cannot be negative.";
                return false;
            }

            reason = string.Empty;
            return true;
        }
    }
}
