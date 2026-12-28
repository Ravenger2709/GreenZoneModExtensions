using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GreenZone.ModExtensions.Contracts;
using GreenZone.ModExtensions.Core;

namespace GreenZone.ModExtensions.Modules.VehicleMultiWeapon
{
    /// <summary>
    /// Reads, validates, and auto-provisions <c>&lt;PluginDirectory&gt;/Modules/vehicle-multi-weapon.json</c>.
    /// </summary>
    public sealed class VehicleMultiWeaponConfigStore
    {
        /// <summary>Relative subdirectory containing module configs.</summary>
        public const string ModulesDirectoryName = "Modules";

        /// <summary>Config file name owned by <see cref="VehicleMultiWeaponModule"/>.</summary>
        public const string ConfigFileName = "vehicle-multi-weapon.json";

        private readonly string configFilePath;
        private readonly string moduleId;

        /// <summary>Creates a store targeting <paramref name="pluginDirectory"/>.</summary>
        public VehicleMultiWeaponConfigStore(string pluginDirectory, string moduleId = "vehicle-multi-weapon")
        {
            if (string.IsNullOrWhiteSpace(pluginDirectory))
            {
                throw new ArgumentException("Plugin directory must not be empty.", nameof(pluginDirectory));
            }

            configFilePath = GetConfigPath(pluginDirectory);
            this.moduleId = string.IsNullOrWhiteSpace(moduleId) ? "vehicle-multi-weapon" : moduleId.Trim();
        }

        /// <summary>Resolved absolute path to <c>vehicle-multi-weapon.json</c>.</summary>
        public string ConfigFilePath => configFilePath;

        /// <summary>Computes the canonical path for <c>vehicle-multi-weapon.json</c>.</summary>
        public static string GetConfigPath(string pluginDirectory) =>
            Path.Combine(pluginDirectory, ModulesDirectoryName, ConfigFileName);

        /// <summary>
        /// Loads the JSON configuration from disk, automatically creating the GreenZone default file if missing.
        /// Fails closed with an empty profile set if an existing operator file contains malformed JSON.
        /// </summary>
        public VehicleMultiWeaponConfig LoadOrCreate(IModExtensionsHost host = null)
        {
            if (!File.Exists(configFilePath))
            {
                var defaultConfig = VehicleMultiWeaponConfig.CreateDefault();
                Save(defaultConfig);
                host?.LogInfo(
                    moduleId,
                    $"Created default configuration with {defaultConfig.Profiles.Count} profiles at '{configFilePath}'.");
                return defaultConfig;
            }

            try
            {
                var raw = File.ReadAllText(configFilePath, Encoding.UTF8);
                var config = Deserialize(raw, host, moduleId);
                if (config.SchemaVersion < VehicleMultiWeaponConfig.CurrentSchemaVersion)
                {
                    config = MigrateToCurrentSchema(config, raw, host, out var shouldSave);
                    if (shouldSave)
                    {
                        Save(config);
                    }
                }

                host?.LogInfo(
                    moduleId,
                    $"Loaded {config.Profiles.Count} valid vehicle multi-weapon profile(s) from '{configFilePath}'.");
                return config;
            }
            catch (Exception ex)
            {
                host?.LogError(
                    moduleId,
                    $"Failed to parse configuration '{configFilePath}'; running with zero active profiles until fixed.",
                    ex);
                return new VehicleMultiWeaponConfig
                {
                    Profiles = new List<VehicleWeaponProfileConfig>()
                };
            }
        }

        /// <summary>Serializes and atomically writes <paramref name="config"/> to disk.</summary>
        public void Save(VehicleMultiWeaponConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            var json = Serialize(config);
            MinimalJson.AtomicWriteUtf8(configFilePath, json);
        }

        private VehicleMultiWeaponConfig MigrateToCurrentSchema(
            VehicleMultiWeaponConfig oldCfg,
            string oldRawJson,
            IModExtensionsHost host,
            out bool shouldSave)
        {
            shouldSave = false;
            var prevVersion = oldCfg.SchemaVersion;
            var backupPath = $"{configFilePath}.v{prevVersion}.bak";
            try
            {
                MinimalJson.AtomicWriteUtf8(backupPath, oldRawJson);
            }
            catch (Exception ex)
            {
                host?.LogError(
                    moduleId,
                    $"Refusing to overwrite '{configFilePath}' during v{prevVersion} -> v{VehicleMultiWeaponConfig.CurrentSchemaVersion} migration because backup '{backupPath}' could not be written.",
                    ex);
                return oldCfg;
            }

            oldCfg.Profiles ??= new List<VehicleWeaponProfileConfig>();
            var existingIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < oldCfg.Profiles.Count; i++)
            {
                var p = oldCfg.Profiles[i];
                if (p != null && !string.IsNullOrWhiteSpace(p.ProfileId))
                {
                    existingIds.Add(p.ProfileId);
                }
            }

            var defaults = VehicleMultiWeaponConfig.CreateDefault();
            var addedCount = 0;
            var updatedSlotCount = 0;
            if (defaults.Profiles != null)
            {
                for (var i = 0; i < defaults.Profiles.Count; i++)
                {
                    var def = defaults.Profiles[i];
                    if (def != null && !string.IsNullOrWhiteSpace(def.ProfileId) && existingIds.Add(def.ProfileId))
                    {
                        oldCfg.Profiles.Add(def);
                        addedCount++;
                    }
                }
            }

            // A6: v2 -> v3 strictly auto-inserts coaxial M240C (49708) ONLY when built-in Bradley/Linebacker profiles
            // still have their EXACT unmodified legacy 2-slot weapon IDs ([13940, 24304] / [13940, 31014]),
            // never mutating admin-customized profiles!
            if (prevVersion < 3)
            {
                for (var i = 0; i < oldCfg.Profiles.Count; i++)
                {
                    var p = oldCfg.Profiles[i];
                    if (p == null || p.Weapons == null || p.Weapons.Count != 2)
                    {
                        continue;
                    }

                    var isExactLegacyBradley =
                        string.Equals(p.ProfileId, "m2a3_bradley_gunner", StringComparison.OrdinalIgnoreCase) &&
                        p.Weapons[0]?.ItemId == 13940 &&
                        p.Weapons[1]?.ItemId == 24304;

                    var isExactLegacyLinebacker =
                        string.Equals(p.ProfileId, "m6_linebacker_gunner", StringComparison.OrdinalIgnoreCase) &&
                        p.Weapons[0]?.ItemId == 13940 &&
                        p.Weapons[1]?.ItemId == 31014;

                    if (!isExactLegacyBradley && !isExactLegacyLinebacker)
                    {
                        continue;
                    }

                    p.Weapons.Insert(1, new WeaponSlotConfig
                    {
                        SlotKey = "coax_m240c",
                        ItemId = 49708,
                        ItemGuid = string.Empty,
                        DefaultFiremode = WeaponSlotConfig.DefaultAutoFiremode,
                        SwitchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs
                    });
                    updatedSlotCount++;
                }
            }

            // v38 weapon-zoom split: v4 -> v5 upgrades untouched built-in slot weapon IDs ONLY:
            //   - Bradley/Linebacker S1 coax_m240c: 49708 (open 1x) -> 49713 (digital IBAS coax 3.5x)
            //   - M1117 S1 m2hb_50cal: 34703 (CROWS 3.5x) -> 49712 (M1117 optical M36E3 coax 2.5x)
            //   - Removes untouched legacy ah1z_viper_pilot (12006 S0) so Sidewinder (49706) lives ONLY on ah1z_viper_gunner (S1)
            var removedProfileCount = 0;
            if (prevVersion < 5)
            {
                for (var i = oldCfg.Profiles.Count - 1; i >= 0; i--)
                {
                    var p = oldCfg.Profiles[i];
                    if (p?.Weapons == null || string.IsNullOrWhiteSpace(p.ProfileId))
                    {
                        continue;
                    }

                    if (string.Equals(p.ProfileId, "ah1z_viper_pilot", StringComparison.OrdinalIgnoreCase) &&
                        p.VehicleId == 12006 &&
                        p.SeatIndex == 0 &&
                        p.Weapons.Count == 2 &&
                        p.Weapons[0]?.ItemId == 34700 &&
                        string.IsNullOrEmpty(p.Weapons[0]?.ItemGuid) &&
                        p.Weapons[1]?.ItemId == 49706 &&
                        string.IsNullOrEmpty(p.Weapons[1]?.ItemGuid))
                    {
                        oldCfg.Profiles.RemoveAt(i);
                        removedProfileCount++;
                        continue;
                    }

                    ushort fromId = 0;
                    ushort toId = 0;
                    string targetSlotKey = null;

                    if (string.Equals(p.ProfileId, "m2a3_bradley_gunner", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(p.ProfileId, "m6_linebacker_gunner", StringComparison.OrdinalIgnoreCase))
                    {
                        targetSlotKey = "coax_m240c";
                        fromId = 49708;
                        toId = 49713;
                    }
                    else if (string.Equals(p.ProfileId, "m1117_asv_gunner", StringComparison.OrdinalIgnoreCase))
                    {
                        targetSlotKey = "m2hb_50cal";
                        fromId = 34703;
                        toId = 49712;
                    }

                    if (targetSlotKey == null)
                    {
                        continue;
                    }

                    for (var j = 0; j < p.Weapons.Count; j++)
                    {
                        var slot = p.Weapons[j];
                        if (slot != null &&
                            string.Equals(slot.SlotKey, targetSlotKey, StringComparison.OrdinalIgnoreCase) &&
                            slot.ItemId == fromId &&
                            string.IsNullOrEmpty(slot.ItemGuid))
                        {
                            slot.ItemId = toId;
                            updatedSlotCount++;
                        }
                    }
                }
            }

            // v39 CROWS restoration + LAV-25 coax/smoke: v5 -> v6 restores untouched Stryker M1128 MGS S2 m2hb_50cal
            // back to digital CROWS II (34703, 3.5x + LRF) while preserving any admin-customized itemId/itemGuid.
            // (Missing built-in profile lav25_gunner [5802 S1: 13940/49713/31019] is appended above.)
            if (prevVersion < 6)
            {
                for (var i = 0; i < oldCfg.Profiles.Count; i++)
                {
                    var p = oldCfg.Profiles[i];
                    if (p?.Weapons == null ||
                        !string.Equals(p.ProfileId, "stryker_m1128_mgs_commander", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    for (var j = 0; j < p.Weapons.Count; j++)
                    {
                        var slot = p.Weapons[j];
                        if (slot != null &&
                            string.Equals(slot.SlotKey, "m2hb_50cal", StringComparison.OrdinalIgnoreCase) &&
                            slot.ItemId == 49712 &&
                            string.IsNullOrEmpty(slot.ItemGuid))
                        {
                            slot.ItemId = 34703;
                            updatedSlotCount++;
                        }
                    }
                }
            }

            oldCfg.SchemaVersion = VehicleMultiWeaponConfig.CurrentSchemaVersion;
            shouldSave = true;
            host?.LogInfo(
                moduleId,
                $"Migrated vehicle-multi-weapon config v{prevVersion} -> v{oldCfg.SchemaVersion} in-place (backup saved to .v{prevVersion}.bak; appended {addedCount} missing built-in profile(s), updated/inserted {updatedSlotCount} slot(s), removed {removedProfileCount} legacy profile(s); preserved all custom profiles).");
            return oldCfg;
        }

        /// <summary>Serializes <paramref name="config"/> to pretty-printed UTF-8 JSON.</summary>
        public static string Serialize(VehicleMultiWeaponConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            var root = new JsonObject();
            root.Set("schemaVersion", JsonValue.FromInteger(config.SchemaVersion > 0 ? config.SchemaVersion : VehicleMultiWeaponConfig.CurrentSchemaVersion));
            root.Set("persistDebounceSeconds", JsonValue.FromDouble(config.PersistDebounceSeconds > 0f ? config.PersistDebounceSeconds : VehicleMultiWeaponConfig.DefaultPersistDebounceSeconds));
            root.Set("orphanCleanupIntervalSeconds", JsonValue.FromDouble(config.OrphanCleanupIntervalSeconds > 0f ? config.OrphanCleanupIntervalSeconds : VehicleMultiWeaponConfig.DefaultOrphanCleanupIntervalSeconds));

            var profilesArray = new JsonArray();
            if (config.Profiles != null)
            {
                for (var i = 0; i < config.Profiles.Count; i++)
                {
                    var profile = config.Profiles[i];
                    if (profile == null)
                    {
                        continue;
                    }

                    var profileObj = new JsonObject();
                    profileObj.Set("profileId", JsonValue.FromString(profile.ProfileId ?? string.Empty));
                    profileObj.Set("enabled", JsonValue.FromBoolean(profile.Enabled));
                    profileObj.Set("vehicleId", JsonValue.FromInteger(profile.VehicleId));
                    profileObj.Set("vehicleGuid", JsonValue.FromString(profile.VehicleGuid ?? string.Empty));
                    profileObj.Set("seatIndex", JsonValue.FromInteger(profile.SeatIndex));

                    var weaponsArray = new JsonArray();
                    if (profile.Weapons != null)
                    {
                        for (var j = 0; j < profile.Weapons.Count; j++)
                        {
                            var weapon = profile.Weapons[j];
                            if (weapon == null)
                            {
                                continue;
                            }

                            var weaponObj = new JsonObject();
                            weaponObj.Set("slotKey", JsonValue.FromString(weapon.SlotKey ?? string.Empty));
                            weaponObj.Set("itemId", JsonValue.FromInteger(weapon.ItemId));
                            weaponObj.Set("itemGuid", JsonValue.FromString(weapon.ItemGuid ?? string.Empty));
                            weaponObj.Set("defaultFiremode", JsonValue.FromInteger(weapon.DefaultFiremode));
                            weaponObj.Set("switchCooldownMs", JsonValue.FromInteger(weapon.SwitchCooldownMs));
                            weaponsArray.Add(JsonValue.FromObject(weaponObj));
                        }
                    }

                    profileObj.Set("weapons", JsonValue.FromArray(weaponsArray));
                    profilesArray.Add(JsonValue.FromObject(profileObj));
                }
            }

            root.Set("profiles", JsonValue.FromArray(profilesArray));
            return MinimalJson.Serialize(JsonValue.FromObject(root), indented: true);
        }

        /// <summary>Parses and validates a JSON configuration string.</summary>
        public static VehicleMultiWeaponConfig Deserialize(
            string json,
            IModExtensionsHost host = null,
            string moduleId = "vehicle-multi-weapon")
        {
            var rootVal = MinimalJson.Parse(json);
            var rootObj = rootVal.AsObject();
            if (rootObj == null)
            {
                throw new FormatException("Configuration root must be a JSON object.");
            }

            var config = new VehicleMultiWeaponConfig
            {
                SchemaVersion = 1,
                PersistDebounceSeconds = VehicleMultiWeaponConfig.DefaultPersistDebounceSeconds,
                OrphanCleanupIntervalSeconds = VehicleMultiWeaponConfig.DefaultOrphanCleanupIntervalSeconds,
                Profiles = new List<VehicleWeaponProfileConfig>()
            };

            if (rootObj.TryGetValue("schemaVersion", out var schemaVal) && schemaVal.TryGetInt32(out var schemaVer) && schemaVer > 0)
            {
                config.SchemaVersion = schemaVer;
            }

            if (rootObj.TryGetValue("persistDebounceSeconds", out var persistVal) && persistVal.TryGetDouble(out var persistSec))
            {
                config.PersistDebounceSeconds = ClampFloat(persistSec, 0.25f, 300f, VehicleMultiWeaponConfig.DefaultPersistDebounceSeconds);
            }

            if (rootObj.TryGetValue("orphanCleanupIntervalSeconds", out var cleanupVal) && cleanupVal.TryGetDouble(out var cleanupSec))
            {
                config.OrphanCleanupIntervalSeconds = ClampFloat(cleanupSec, 1f, 3600f, VehicleMultiWeaponConfig.DefaultOrphanCleanupIntervalSeconds);
            }

            if (!rootObj.TryGetValue("profiles", out var profilesVal) || profilesVal.Kind == JsonValueKind.Null)
            {
                return config;
            }

            var profilesArr = profilesVal.AsArray();
            if (profilesArr == null)
            {
                throw new FormatException("'profiles' property must be a JSON array.");
            }

            var seenProfileIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < profilesArr.Count; i++)
            {
                var profileObj = profilesArr[i].AsObject();
                if (profileObj == null)
                {
                    host?.LogWarning(moduleId, $"Skipping profile entry #{i}: expected JSON object.");
                    continue;
                }

                var profile = ParseProfile(profileObj, i, host, moduleId);
                if (profile == null)
                {
                    continue;
                }

                if (!seenProfileIds.Add(profile.ProfileId))
                {
                    host?.LogWarning(moduleId, $"Skipping duplicate profileId '{profile.ProfileId}'.");
                    continue;
                }

                config.Profiles.Add(profile);
            }

            return config;
        }

        private static VehicleWeaponProfileConfig ParseProfile(
            JsonObject obj,
            int index,
            IModExtensionsHost host,
            string moduleId)
        {
            var profileId = ReadString(obj, "profileId");
            if (string.IsNullOrWhiteSpace(profileId))
            {
                host?.LogWarning(moduleId, $"Skipping profile entry #{index}: 'profileId' is required.");
                return null;
            }

            var enabled = true;
            if (obj.TryGetValue("enabled", out var enabledVal) && enabledVal.TryGetBoolean(out var parsedEnabled))
            {
                enabled = parsedEnabled;
            }

            ushort vehicleId = 0;
            if (obj.TryGetValue("vehicleId", out var vehicleIdVal) && vehicleIdVal.Kind != JsonValueKind.Null)
            {
                if (!vehicleIdVal.TryGetUInt16(out vehicleId))
                {
                    host?.LogWarning(moduleId, $"Skipping profile '{profileId}': invalid 'vehicleId'.");
                    return null;
                }
            }

            var vehicleGuid = ReadString(obj, "vehicleGuid");
            if (!string.IsNullOrEmpty(vehicleGuid) && !Guid.TryParse(vehicleGuid, out _))
            {
                host?.LogWarning(
                    moduleId,
                    $"Profile '{profileId}' has malformed 'vehicleGuid' ('{vehicleGuid}'); falling back to vehicleId {vehicleId}.");
                vehicleGuid = string.Empty;
            }

            if (vehicleId == 0 && string.IsNullOrEmpty(vehicleGuid))
            {
                host?.LogWarning(moduleId, $"Skipping profile '{profileId}': either 'vehicleId' or 'vehicleGuid' must be specified.");
                return null;
            }

            byte seatIndex = 0;
            if (obj.TryGetValue("seatIndex", out var seatVal) && !seatVal.TryGetByte(out seatIndex))
            {
                host?.LogWarning(moduleId, $"Skipping profile '{profileId}': invalid 'seatIndex'.");
                return null;
            }

            if (!obj.TryGetValue("weapons", out var weaponsVal) || weaponsVal.AsArray() == null)
            {
                host?.LogWarning(moduleId, $"Skipping profile '{profileId}': 'weapons' array is required.");
                return null;
            }

            var weaponsArr = weaponsVal.AsArray();
            var weapons = new List<WeaponSlotConfig>(weaponsArr.Count);
            var seenSlotKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (var j = 0; j < weaponsArr.Count; j++)
            {
                var slotObj = weaponsArr[j].AsObject();
                if (slotObj == null)
                {
                    if (j == 0)
                    {
                        host?.LogWarning(moduleId, $"Skipping profile '{profileId}': primary weapon slot #0 is malformed (refusing to promote secondary slot to Slot 0).");
                        return null;
                    }
                    host?.LogWarning(moduleId, $"Profile '{profileId}' weapon #{j} is not a JSON object; skipping slot.");
                    continue;
                }

                var slotKey = ReadString(slotObj, "slotKey");
                if (string.IsNullOrWhiteSpace(slotKey))
                {
                    if (j == 0)
                    {
                        host?.LogWarning(moduleId, $"Skipping profile '{profileId}': primary weapon slot #0 has empty 'slotKey' (refusing to promote secondary slot to Slot 0).");
                        return null;
                    }
                    host?.LogWarning(moduleId, $"Profile '{profileId}' weapon #{j} has empty 'slotKey'; skipping slot.");
                    continue;
                }

                if (!seenSlotKeys.Add(slotKey))
                {
                    host?.LogWarning(moduleId, $"Profile '{profileId}' has duplicate slotKey '{slotKey}'; skipping duplicate.");
                    continue;
                }

                ushort itemId = 0;
                if (slotObj.TryGetValue("itemId", out var itemIdVal) && itemIdVal.Kind != JsonValueKind.Null)
                {
                    if (!itemIdVal.TryGetUInt16(out itemId))
                    {
                        if (j == 0)
                        {
                            host?.LogWarning(moduleId, $"Skipping profile '{profileId}': primary weapon slot #0 '{slotKey}' has invalid 'itemId' (refusing to promote secondary slot to Slot 0).");
                            return null;
                        }
                        host?.LogWarning(moduleId, $"Profile '{profileId}' slot '{slotKey}' has invalid 'itemId'; skipping slot.");
                        continue;
                    }
                }

                var itemGuid = ReadString(slotObj, "itemGuid");
                if (!string.IsNullOrEmpty(itemGuid) && !Guid.TryParse(itemGuid, out _))
                {
                    host?.LogWarning(
                        moduleId,
                        $"Profile '{profileId}' slot '{slotKey}' has malformed 'itemGuid' ('{itemGuid}'); falling back to itemId {itemId}.");
                    itemGuid = string.Empty;
                }

                if (itemId == 0 && string.IsNullOrEmpty(itemGuid))
                {
                    if (j == 0)
                    {
                        host?.LogWarning(moduleId, $"Skipping profile '{profileId}': primary weapon slot #0 '{slotKey}' missing itemId/itemGuid (refusing to promote secondary slot to Slot 0).");
                        return null;
                    }
                    host?.LogWarning(
                        moduleId,
                        $"Profile '{profileId}' slot '{slotKey}' must specify 'itemId' or 'itemGuid'; skipping slot.");
                    continue;
                }

                var defaultFiremode = WeaponSlotConfig.DefaultAutoFiremode;
                if (slotObj.TryGetValue("defaultFiremode", out var fmVal) && fmVal.TryGetByte(out var parsedFm) &&
                    parsedFm <= WeaponSlotConfig.MaxValidFiremode)
                {
                    defaultFiremode = parsedFm;
                }

                var switchCooldownMs = WeaponSlotConfig.DefaultSwitchCooldownMs;
                if (slotObj.TryGetValue("switchCooldownMs", out var cdVal) && cdVal.TryGetInt32(out var parsedCd))
                {
                    switchCooldownMs = parsedCd >= 0 ? parsedCd : WeaponSlotConfig.DefaultSwitchCooldownMs;
                }

                weapons.Add(new WeaponSlotConfig
                {
                    SlotKey = slotKey,
                    ItemId = itemId,
                    ItemGuid = itemGuid,
                    DefaultFiremode = defaultFiremode,
                    SwitchCooldownMs = switchCooldownMs
                });
            }

            if (weapons.Count < 2)
            {
                host?.LogWarning(
                    moduleId,
                    $"Skipping profile '{profileId}': at least 2 valid weapon slots are required (found {weapons.Count}).");
                return null;
            }

            return new VehicleWeaponProfileConfig
            {
                ProfileId = profileId,
                Enabled = enabled,
                VehicleId = vehicleId,
                VehicleGuid = vehicleGuid,
                SeatIndex = seatIndex,
                Weapons = weapons
            };
        }

        private static string ReadString(JsonObject obj, string key)
        {
            if (obj.TryGetValue(key, out var value) && value.Kind == JsonValueKind.String)
            {
                return value.AsString()?.Trim() ?? string.Empty;
            }

            return string.Empty;
        }

        private static float ClampFloat(double value, float min, float max, float fallback)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                return fallback;
            }

            if (value < min)
            {
                return min;
            }

            if (value > max)
            {
                return max;
            }

            return (float)value;
        }
    }
}
