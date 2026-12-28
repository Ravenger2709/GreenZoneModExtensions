using System;
using System.Collections.Generic;

namespace GreenZone.ModExtensions.Modules.RetractableTurretHatch
{
    /// <summary>
    /// Root declarative JSON configuration document for the <c>retractable-turret-hatch</c> module.
    /// </summary>
    public sealed class RetractableTurretHatchConfig
    {
        /// <summary>Current JSON schema version.</summary>
        public const int CurrentSchemaVersion = 1;

        /// <summary>Default Armored SUV legacy Unturned vehicle ID.</summary>
        public const ushort DefaultArmoredSuvVehicleId = 47712;

        /// <summary>Default Armored SUV Unturned vehicle asset GUID.</summary>
        public const string DefaultArmoredSuvVehicleGuid = "4f8a2d19c6b34e7a91d5b8e3a7c24f10";

        /// <summary>Default Armored SUV roof M134 gunner seat index (5th seat, 0-based).</summary>
        public const byte DefaultArmoredSuvGunnerSeatIndex = 4;

        /// <summary>Default Stryker M1129 MC legacy Unturned vehicle ID.</summary>
        public const ushort DefaultStrykerM1129VehicleId = 47728;

        /// <summary>Default Stryker M1129 MC Unturned vehicle asset GUID.</summary>
        public const string DefaultStrykerM1129VehicleGuid = "915eb3e4ecbe42769b95a49816b647c5";

        /// <summary>Default Stryker M1129 MC 120mm mortar gunner seat index (3rd seat, 0-based).</summary>
        public const byte DefaultStrykerM1129MortarSeatIndex = 2;

        /// <summary>Default interval in seconds for lightweight subscription and occupancy reconciliation.</summary>
        public const float DefaultReconcileIntervalSeconds = 0.25f;

        /// <summary>Default chat notification shown when a player attempts to use a closed roof turret.</summary>
        public const string DefaultBlockedEntryMessage =
            "Open the roof hatch first (Left Ctrl) to use the turret.";

        /// <summary>Default chat notification shown when closing the roof hatch is refused because cabin seats are full.</summary>
        public const string DefaultCabinFullReopenMessage =
            "Cannot close the roof hatch: cabin seats are full.";

        /// <summary>Default chat notification shown to the gunner after being moved back into the cabin.</summary>
        public const string DefaultGunnerRelocatedMessage =
            "Roof hatch closed — moved back into the cabin.";

        /// <summary>Default chat notification shown if a gunner had to be ejected because cabin was full and hatch could not reopen.</summary>
        public const string DefaultGunnerEjectedMessage =
            "Roof hatch closed while cabin was full — exited the vehicle.";

        /// <summary>Schema version of the JSON document.</summary>
        public int SchemaVersion { get; set; } = CurrentSchemaVersion;

        /// <summary>Lightweight reconciliation sweep interval in seconds.</summary>
        public float ReconcileIntervalSeconds { get; set; } = DefaultReconcileIntervalSeconds;

        /// <summary>Chat message sent when a player tries to enter or swap into a closed roof turret.</summary>
        public string BlockedEntryMessage { get; set; } = DefaultBlockedEntryMessage;

        /// <summary>Chat message sent when the roof hatch re-opens because all cabin fallback seats are full.</summary>
        public string CabinFullReopenMessage { get; set; } = DefaultCabinFullReopenMessage;

        /// <summary>Chat message sent when the gunner is automatically moved to a cabin seat on hatch close.</summary>
        public string GunnerRelocatedMessage { get; set; } = DefaultGunnerRelocatedMessage;

        /// <summary>Chat message sent when the gunner is ejected because cabin is full and hatch cannot be re-opened.</summary>
        public string GunnerEjectedMessage { get; set; } = DefaultGunnerEjectedMessage;

        /// <summary>Configured retractable-turret vehicle rules.</summary>
        public List<RetractableTurretHatchRule> Rules { get; set; } = new List<RetractableTurretHatchRule>();

        /// <summary>
        /// Creates the built-in GreenZone default configuration including the Armored SUV (<c>ID 47712</c>)
        /// and Stryker M1129 MC mortar bay (<c>ID 47728</c>).
        /// </summary>
        public static RetractableTurretHatchConfig CreateDefault()
        {
            return new RetractableTurretHatchConfig
            {
                SchemaVersion = CurrentSchemaVersion,
                ReconcileIntervalSeconds = DefaultReconcileIntervalSeconds,
                BlockedEntryMessage = DefaultBlockedEntryMessage,
                CabinFullReopenMessage = DefaultCabinFullReopenMessage,
                GunnerRelocatedMessage = DefaultGunnerRelocatedMessage,
                GunnerEjectedMessage = DefaultGunnerEjectedMessage,
                Rules = new List<RetractableTurretHatchRule>
                {
                    new RetractableTurretHatchRule
                    {
                        RuleId = "armored_suv_roof_turret",
                        Enabled = true,
                        VehicleId = DefaultArmoredSuvVehicleId,
                        VehicleGuid = DefaultArmoredSuvVehicleGuid,
                        GunnerSeatIndex = DefaultArmoredSuvGunnerSeatIndex,
                        FallbackCabinSeatIndices = new List<byte> { 1, 2, 3 },
                        RequireRoofOpenForGunner = true,
                        AutoSwapGunnerOnClose = true,
                        ReopenIfCabinFull = true
                    },
                    new RetractableTurretHatchRule
                    {
                        RuleId = "stryker_m1129_mortar_bay",
                        Enabled = true,
                        VehicleId = DefaultStrykerM1129VehicleId,
                        VehicleGuid = DefaultStrykerM1129VehicleGuid,
                        GunnerSeatIndex = DefaultStrykerM1129MortarSeatIndex,
                        FallbackCabinSeatIndices = new List<byte> { 1, 3, 4 },
                        RequireRoofOpenForGunner = true,
                        AutoSwapGunnerOnClose = true,
                        ReopenIfCabinFull = true
                    }
                }
            };
        }

        /// <summary>
        /// Resolves the best matching enabled rule for a vehicle.
        /// Exact <paramref name="vehicleGuid"/> match takes highest priority, falling back to <paramref name="vehicleId"/>.
        /// </summary>
        public RetractableTurretHatchRule FindMatchingRule(Guid vehicleGuid, ushort vehicleId)
        {
            if (Rules == null || Rules.Count == 0)
            {
                return null;
            }

            RetractableTurretHatchRule idMatchWithoutGuid = null;
            RetractableTurretHatchRule idMatchFallback = null;

            for (var i = 0; i < Rules.Count; i++)
            {
                var rule = Rules[i];
                if (rule == null || !rule.Enabled)
                {
                    continue;
                }

                if (vehicleGuid != Guid.Empty &&
                    rule.ParsedVehicleGuid != Guid.Empty &&
                    rule.ParsedVehicleGuid == vehicleGuid)
                {
                    return rule;
                }

                if (vehicleId != 0 && rule.VehicleId == vehicleId)
                {
                    if (rule.ParsedVehicleGuid == Guid.Empty && idMatchWithoutGuid == null)
                    {
                        idMatchWithoutGuid = rule;
                    }
                    else if (idMatchFallback == null)
                    {
                        idMatchFallback = rule;
                    }
                }
            }

            return idMatchWithoutGuid ?? idMatchFallback;
        }
    }
}
