using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GreenZone.ModExtensions.Contracts;
using GreenZone.ModExtensions.Core;

namespace GreenZone.ModExtensions.Modules.VehicleRaidProtection
{
    /// <summary>
    /// Declarative JSON configuration for the <c>vehicle-raid-protection</c> module
    /// (<c>Modules/vehicle-raid-protection.json</c>).
    /// Controls which vehicle engine types (and optional explicit vehicle IDs) are permitted to damage
    /// player base structures and non-vulnerable barricades (such as Metal Doors, Vault Doors, Safes, Lockers),
    /// while still permitting heavy ground vehicles to destroy vulnerable field cover like Large Metal Plate (1091).
    /// </summary>
    public sealed class VehicleRaidProtectionConfig
    {
        public const int CurrentSchemaVersion = 1;

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;

        /// <summary>
        /// Unturned <c>EEngine</c> names allowed to raid structures and non-vulnerable barricades.
        /// Defaults to <c>["PLANE"]</c>. Server operators may add <c>"HELICOPTER"</c>, <c>"CAR"</c>,
        /// <c>"BOAT"</c>, <c>"BLIMP"</c>, or <c>"TRAIN"</c> at any time. Note that this module acts as
        /// the raid-permission gatekeeper: ground/helicopter weapon assets default to <c>Structure_Damage 0</c>
        /// in <c>.dat</c> / <c>guided-ordnance.json</c> / <c>mortar-artillery.json</c>, so adding non-plane
        /// engines immediately permits raiding non-vulnerable barricades (Metal Doors, Safes, Lockers) and
        /// permits structures for any weapon configured with non-zero <c>Structure_Damage</c>.
        /// </summary>
        public List<string> AllowedRaidVehicleEngines { get; set; } = new List<string> { "PLANE" };

        /// <summary>
        /// Optional allowlist of specific vehicle asset IDs permitted to raid even if their engine type
        /// is not in <see cref="AllowedRaidVehicleEngines"/>.
        /// </summary>
        public List<ushort> AllowedRaidVehicleIds { get; set; } = new List<ushort>();

        /// <summary>
        /// When <see langword="true"/> (default), disallowed vehicles can still damage barricades marked
        /// <c>Vulnerable</c> in Unturned (e.g., Large Metal Plate <c>1091</c>, wooden plates/cover),
        /// while non-vulnerable base defenses (Metal Door <c>378</c>, Garage, Vault, Locker, Safe) are blocked.
        /// </summary>
        public bool AllowDamageToVulnerableBarricades { get; set; } = true;

        /// <summary>
        /// When <see langword="false"/> (default), disallowed vehicles cannot damage ANY player structure
        /// (neither metal nor wooden walls/floors/roofs/doorways).
        /// </summary>
        public bool AllowDamageToVulnerableStructures { get; set; } = false;

        /// <summary>
        /// When <see langword="true"/>, also blocks <c>Vehicle_Bumper</c> damage from disallowed vehicles
        /// against protected structures and barricades.
        /// </summary>
        public bool BlockVehicleBumperBaseDamage { get; set; } = false;

        /// <summary>
        /// When <see langword="true"/>, also blocks <c>Vehicle_Explosion</c> damage (e.g., blowing up a parked
        /// car next to a base) against protected structures and non-vulnerable barricades.
        /// </summary>
        public bool BlockVehicleExplosionBaseDamage { get; set; } = false;

        /// <summary>
        /// Seconds to remember a player's most recent vehicle turret shot so jumping out of a vehicle
        /// while a shell/rocket is mid-flight cannot bypass raid protection.
        /// </summary>
        public float RecentTurretShotWindowSeconds { get; set; } = 20f;

        /// <summary>Enables verbose logging when vehicle raid damage is blocked.</summary>
        public bool LogBlockedHits { get; set; } = false;

        public static VehicleRaidProtectionConfig CreateDefault()
        {
            return new VehicleRaidProtectionConfig
            {
                SchemaVersion = CurrentSchemaVersion,
                AllowedRaidVehicleEngines = new List<string> { "PLANE" },
                AllowedRaidVehicleIds = new List<ushort>(),
                AllowDamageToVulnerableBarricades = true,
                AllowDamageToVulnerableStructures = false,
                BlockVehicleBumperBaseDamage = false,
                BlockVehicleExplosionBaseDamage = false,
                RecentTurretShotWindowSeconds = 20f,
                LogBlockedHits = false
            };
        }

        public static VehicleRaidProtectionConfig CreateFailClosed()
        {
            return new VehicleRaidProtectionConfig
            {
                SchemaVersion = CurrentSchemaVersion,
                AllowedRaidVehicleEngines = new List<string>(),
                AllowedRaidVehicleIds = new List<ushort>(),
                AllowDamageToVulnerableBarricades = true,
                AllowDamageToVulnerableStructures = false,
                BlockVehicleBumperBaseDamage = false,
                BlockVehicleExplosionBaseDamage = false,
                RecentTurretShotWindowSeconds = 20f,
                LogBlockedHits = false
            };
        }

        public void Normalize()
        {
            if (AllowedRaidVehicleEngines == null)
            {
                AllowedRaidVehicleEngines = new List<string>();
            }
            else
            {
                var cleaned = new List<string>(AllowedRaidVehicleEngines.Count);
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < AllowedRaidVehicleEngines.Count; i++)
                {
                    var entry = NormalizeEngineName(AllowedRaidVehicleEngines[i]);
                    if (!string.IsNullOrEmpty(entry) && seen.Add(entry))
                    {
                        cleaned.Add(entry);
                    }
                }

                AllowedRaidVehicleEngines = cleaned;
            }

            if (AllowedRaidVehicleIds == null)
            {
                AllowedRaidVehicleIds = new List<ushort>();
            }
            else
            {
                var cleanedIds = new List<ushort>(AllowedRaidVehicleIds.Count);
                var seenIds = new HashSet<ushort>();
                for (var i = 0; i < AllowedRaidVehicleIds.Count; i++)
                {
                    var id = AllowedRaidVehicleIds[i];
                    if (id != 0 && seenIds.Add(id))
                    {
                        cleanedIds.Add(id);
                    }
                }

                AllowedRaidVehicleIds = cleanedIds;
            }

            if (float.IsNaN(RecentTurretShotWindowSeconds) || float.IsInfinity(RecentTurretShotWindowSeconds))
            {
                RecentTurretShotWindowSeconds = 20f;
            }
            else if (RecentTurretShotWindowSeconds < 0f)
            {
                RecentTurretShotWindowSeconds = 0f;
            }
            else if (RecentTurretShotWindowSeconds > 120f)
            {
                RecentTurretShotWindowSeconds = 120f;
            }
        }

        public bool IsVehicleAllowedToRaid(string engineName, ushort vehicleAssetId)
        {
            if (vehicleAssetId != 0 && AllowedRaidVehicleIds != null && AllowedRaidVehicleIds.Contains(vehicleAssetId))
            {
                return true;
            }

            var norm = NormalizeEngineName(engineName);
            if (string.IsNullOrEmpty(norm) || AllowedRaidVehicleEngines == null)
            {
                return false;
            }

            for (var i = 0; i < AllowedRaidVehicleEngines.Count; i++)
            {
                if (string.Equals(AllowedRaidVehicleEngines[i], norm, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        public static string NormalizeEngineName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            var s = raw.Trim().ToUpperInvariant();
            return s switch
            {
                "AIRPLANE" => "PLANE",
                "AIRCRAFT" => "PLANE",
                "JET" => "PLANE",
                "HELI" => "HELICOPTER",
                "CHOPPER" => "HELICOPTER",
                "GROUND" => "CAR",
                "TANK" => "CAR",
                "APC" => "CAR",
                _ => s
            };
        }
    }

    /// <summary>Loads, migrates, and persists <c>Modules/vehicle-raid-protection.json</c>.</summary>
    public sealed class VehicleRaidProtectionConfigStore
    {
        public string ConfigFilePath { get; }

        public VehicleRaidProtectionConfigStore(string pluginDirectory, string moduleId)
        {
            var baseDir = string.IsNullOrWhiteSpace(pluginDirectory) ? "." : pluginDirectory;
            var fileName = string.IsNullOrWhiteSpace(moduleId) ? "vehicle-raid-protection.json" : $"{moduleId}.json";
            ConfigFilePath = Path.Combine(baseDir, "Modules", fileName);
        }

        public VehicleRaidProtectionConfig LoadOrCreate(IModExtensionsHost host)
        {
            if (!File.Exists(ConfigFilePath))
            {
                var def = VehicleRaidProtectionConfig.CreateDefault();
                def.Normalize();
                Save(def, host);
                return def;
            }

            try
            {
                var raw = File.ReadAllText(ConfigFilePath, Encoding.UTF8);
                var cfg = Parse(raw);
                cfg.Normalize();
                if (cfg.SchemaVersion < VehicleRaidProtectionConfig.CurrentSchemaVersion)
                {
                    cfg.SchemaVersion = VehicleRaidProtectionConfig.CurrentSchemaVersion;
                    Save(cfg, host);
                }

                return cfg;
            }
            catch (Exception ex)
            {
                host?.LogError("vehicle-raid-protection", $"Failed parsing '{ConfigFilePath}'; falling back to fail-closed raid protection (no vehicles allowed to raid).", ex);
                var fallback = VehicleRaidProtectionConfig.CreateFailClosed();
                fallback.Normalize();
                return fallback;
            }
        }

        public void Save(VehicleRaidProtectionConfig cfg, IModExtensionsHost host)
        {
            try
            {
                MinimalJson.AtomicWriteUtf8(ConfigFilePath, Serialize(cfg ?? VehicleRaidProtectionConfig.CreateDefault()));
            }
            catch (Exception ex)
            {
                host?.LogError("vehicle-raid-protection", $"Failed writing '{ConfigFilePath}'.", ex);
            }
        }

        public static string Serialize(VehicleRaidProtectionConfig cfg)
        {
            cfg.Normalize();
            var root = new JsonObject();
            root.Set("schemaVersion", JsonValue.FromInteger(cfg.SchemaVersion));

            var engines = new JsonArray();
            for (var i = 0; i < cfg.AllowedRaidVehicleEngines.Count; i++)
            {
                engines.Add(JsonValue.FromString(cfg.AllowedRaidVehicleEngines[i]));
            }
            root.Set("allowedRaidVehicleEngines", JsonValue.FromArray(engines));

            var ids = new JsonArray();
            for (var i = 0; i < cfg.AllowedRaidVehicleIds.Count; i++)
            {
                ids.Add(JsonValue.FromInteger(cfg.AllowedRaidVehicleIds[i]));
            }
            root.Set("allowedRaidVehicleIds", JsonValue.FromArray(ids));

            root.Set("allowDamageToVulnerableBarricades", JsonValue.FromBoolean(cfg.AllowDamageToVulnerableBarricades));
            root.Set("allowDamageToVulnerableStructures", JsonValue.FromBoolean(cfg.AllowDamageToVulnerableStructures));
            root.Set("blockVehicleBumperBaseDamage", JsonValue.FromBoolean(cfg.BlockVehicleBumperBaseDamage));
            root.Set("blockVehicleExplosionBaseDamage", JsonValue.FromBoolean(cfg.BlockVehicleExplosionBaseDamage));
            root.Set("recentTurretShotWindowSeconds", SafeDouble(cfg.RecentTurretShotWindowSeconds));
            root.Set("logBlockedHits", JsonValue.FromBoolean(cfg.LogBlockedHits));

            return MinimalJson.Serialize(JsonValue.FromObject(root), indented: true);
        }

        public static VehicleRaidProtectionConfig Parse(string rawJson)
        {
            var root = MinimalJson.Parse(rawJson).AsObject()
                ?? throw new FormatException("Root JSON must be an object.");

            var cfg = VehicleRaidProtectionConfig.CreateDefault();
            cfg.SchemaVersion = GetInt(root, "schemaVersion", VehicleRaidProtectionConfig.CurrentSchemaVersion);

            // P1-G: Strict schema validation on existing config files (missing/null/non-array allowlist -> fail-closed!).
            if (!root.TryGetValue("allowedRaidVehicleEngines", out var engVal) || engVal.Kind != JsonValueKind.Array)
            {
                throw new FormatException("'allowedRaidVehicleEngines' must be a JSON array of engine names.");
            }

            var engList = new List<string>();
            var engArr = engVal.AsArray();
            for (var i = 0; i < engArr.Count; i++)
            {
                if (engArr[i].Kind != JsonValueKind.String)
                {
                    throw new FormatException("'allowedRaidVehicleEngines' entries must be strings.");
                }

                engList.Add(engArr[i].AsString());
            }
            cfg.AllowedRaidVehicleEngines = engList;

            if (root.TryGetValue("allowedRaidVehicleIds", out var idVal))
            {
                if (idVal.Kind != JsonValueKind.Array)
                {
                    throw new FormatException("'allowedRaidVehicleIds' must be a JSON array of unsigned integers.");
                }

                var idList = new List<ushort>();
                var idArr = idVal.AsArray();
                for (var i = 0; i < idArr.Count; i++)
                {
                    if (!idArr[i].TryGetUInt16(out var id))
                    {
                        throw new FormatException("'allowedRaidVehicleIds' entries must be valid UInt16 IDs.");
                    }

                    if (id != 0)
                    {
                        idList.Add(id);
                    }
                }
                cfg.AllowedRaidVehicleIds = idList;
            }

            if (root.TryGetValue("recentTurretShotWindowSeconds", out var winVal))
            {
                if (!winVal.TryGetDouble(out var winD) || double.IsNaN(winD) || double.IsInfinity(winD) || winD <= 0.0)
                {
                    throw new FormatException("'recentTurretShotWindowSeconds' must be a strictly positive finite number.");
                }

                cfg.RecentTurretShotWindowSeconds = (float)winD;
            }

            cfg.AllowDamageToVulnerableBarricades = GetBool(root, "allowDamageToVulnerableBarricades", true);
            cfg.AllowDamageToVulnerableStructures = GetBool(root, "allowDamageToVulnerableStructures", false);
            cfg.BlockVehicleBumperBaseDamage = GetBool(root, "blockVehicleBumperBaseDamage", false);
            cfg.BlockVehicleExplosionBaseDamage = GetBool(root, "blockVehicleExplosionBaseDamage", false);
            cfg.LogBlockedHits = GetBool(root, "logBlockedHits", false);

            cfg.Normalize();
            return cfg;
        }

        private static JsonValue SafeDouble(float v) =>
            JsonValue.FromDouble(float.IsNaN(v) || float.IsInfinity(v) ? 0.0 : (double)v);

        private static int GetInt(JsonObject o, string k, int fallback) =>
            o.TryGetValue(k, out var v) && v.TryGetInt32(out var i) ? i : fallback;

        private static float GetFloat(JsonObject o, string k, float fallback) =>
            o.TryGetValue(k, out var v) && v.TryGetDouble(out var d) && !double.IsNaN(d) && !double.IsInfinity(d)
                ? (float)d
                : fallback;

        private static bool GetBool(JsonObject o, string k, bool fallback) =>
            o.TryGetValue(k, out var v) && v.TryGetBoolean(out var b) ? b : fallback;
    }
}
