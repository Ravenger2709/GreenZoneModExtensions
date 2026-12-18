using System;
using System.Collections.Generic;

namespace GreenZone.ModExtensions.Modules.RetractableTurretHatch
{
    /// <summary>
    /// Declarative rule binding a vehicle's roof-turret gunner seat to its siren/hatch state
    /// (<c>InteractableVehicle.sirensOn</c>).
    /// </summary>
    public sealed class RetractableTurretHatchRule
    {
        private string vehicleGuid = string.Empty;

        /// <summary>Human-readable unique rule identifier (e.g. <c>armored_suv_roof_turret</c>).</summary>
        public string RuleId { get; set; } = string.Empty;

        /// <summary>Enables or disables this rule without removing it from JSON.</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>Legacy Unturned <c>VehicleAsset</c> ID (fallback when GUID is empty or unmatched).</summary>
        public ushort VehicleId { get; set; }

        /// <summary>Optional Unturned <c>VehicleAsset</c> GUID (takes precedence over <see cref="VehicleId"/>).</summary>
        public string VehicleGuid
        {
            get => vehicleGuid;
            set
            {
                vehicleGuid = value?.Trim() ?? string.Empty;
                ParsedVehicleGuid = Guid.TryParse(vehicleGuid, out var parsed) ? parsed : Guid.Empty;
            }
        }

        /// <summary>Parsed <see cref="VehicleGuid"/>, or <see cref="Guid.Empty"/> if omitted or invalid.</summary>
        public Guid ParsedVehicleGuid { get; private set; }

        /// <summary>Zero-based seat index of the retractable roof turret gunner (e.g. <c>4</c> for Armored SUV).</summary>
        public byte GunnerSeatIndex { get; set; }

        /// <summary>Ordered zero-based cabin seat indices used to relocate the gunner when the roof hatch closes.</summary>
        public List<byte> FallbackCabinSeatIndices { get; set; } = new List<byte>();

        /// <summary>When <c>true</c>, entering or swapping into <see cref="GunnerSeatIndex"/> requires the roof hatch to be open.</summary>
        public bool RequireRoofOpenForGunner { get; set; } = true;

        /// <summary>When <c>true</c>, closing the roof hatch automatically swaps an active gunner into the first free cabin seat.</summary>
        public bool AutoSwapGunnerOnClose { get; set; } = true;

        /// <summary>
        /// When <c>true</c>, if all <see cref="FallbackCabinSeatIndices"/> are occupied when the roof closes while a gunner
        /// sits in <see cref="GunnerSeatIndex"/>, the roof hatch is immediately re-opened so the gunner is never trapped.
        /// </summary>
        public bool ReopenIfCabinFull { get; set; } = true;
    }
}
