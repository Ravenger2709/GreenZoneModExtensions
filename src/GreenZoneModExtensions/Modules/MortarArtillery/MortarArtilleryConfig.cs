using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GreenZone.ModExtensions.Contracts;
using GreenZone.ModExtensions.Core;
using GreenZone.ModExtensions.Modules.GuidedOrdnance;

namespace GreenZone.ModExtensions.Modules.MortarArtillery
{
    /// <summary>Declarative configuration for one indirect-fire mortar vehicle seat (e.g. Stryker M1129 MC).</summary>
    public sealed class MortarVehicleProfile
    {
        private string vehicleGuid = string.Empty;

        public string ProfileId { get; set; } = string.Empty;
        public string DisplayNameRu { get; set; } = string.Empty;
        public string DisplayNameEn { get; set; } = string.Empty;
        public bool Enabled { get; set; } = true;
        public ushort VehicleId { get; set; }
        public string VehicleGuid
        {
            get => vehicleGuid;
            set
            {
                vehicleGuid = value?.Trim() ?? string.Empty;
                ParsedVehicleGuid = Guid.TryParse(vehicleGuid, out var parsed) ? parsed : Guid.Empty;
            }
        }
        public Guid ParsedVehicleGuid { get; private set; }
        public byte SeatIndex { get; set; }

        /// <summary>Expected mortar turret weapon item ID (e.g. <c>49703</c> for Stryker M1129 MC 120mm mortar; <c>0</c> = any turret weapon).</summary>
        public ushort TurretWeaponItemId { get; set; }

        /// <summary>Expected mortar turret magazine item ID (e.g. <c>49567</c> for 120mm M934 HE mortar shells; <c>0</c> = any magazine).</summary>
        public ushort TurretMagazineItemId { get; set; }

        /// <summary>Requires the mortar bay roof doors (<c>sirensOn</c>) to be open (Stryker M1129 MC).</summary>
        public bool RequireHatchOpen { get; set; } = true;

        /// <summary>Base minimum firing range in meters (scaled with map size when <see cref="AutoScaleToMapSize"/> is true).</summary>
        public float MinRangeMeters { get; set; } = 100f;

        /// <summary>Base maximum firing range in meters on a 2048m reference map (bypasses Unturned 500m bullet cap!).</summary>
        public float MaxRangeMeters { get; set; } = 1200f;

        /// <summary>Scales effective firing rings proportionally to <c>Level.size</c> (512/1024/2048/4096m maps).</summary>
        public bool AutoScaleToMapSize { get; set; } = true;

        public float CepRadiusMeters { get; set; } = 16f;
        public float MinFlightTimeSeconds { get; set; } = 6.5f;
        public float MaxFlightTimeSeconds { get; set; } = 22.0f;
        public float WhistleLeadSeconds { get; set; } = 1.65f;
        public float ReloadCooldownSeconds { get; set; } = 3.0f;

        public ushort LaunchMuzzleEffectId { get; set; } = 53012;
        public ushort LaunchAudioEffectId { get; set; } = 53099;
        public ushort WhistleEffectId { get; set; } = 53086;
        public ushort ExplosionEffectId { get; set; } = 53032;

        public float BlastRadiusMeters { get; set; } = 11.5f;
        public float PlayerDamage { get; set; } = 145f;
        public float ZombieDamage { get; set; } = 320f;
        public float VehicleDamage { get; set; } = 450f;
        public float BarricadeDamage { get; set; } = 320f;
        public float StructureDamage { get; set; } = 0f;
    }

    /// <summary>Root JSON configuration for the Arma 2-style zero-port native uGUI <c>mortar-artillery</c> module.</summary>
    public sealed class MortarArtilleryConfig
    {
        public const int CurrentSchemaVersion = 7;
        public const short DefaultUiEffectKey = 24820;
        public const ushort DefaultUiEffectId = 53098;
        public const short DefaultHudEffectKey = 24821;
        public const ushort DefaultHudEffectId = 53095;
        public const ushort DefaultTemporaryGpsItemId = 1176;
        public const int DefaultGridSize = 24;

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;

        /// <summary>Optional admin opt-in key for legacy modal Artillery Computer (disabled by default; use LMB + Map M or <c>/mortar</c>).</summary>
        public OrdnanceKeyBinding OpenComputerKey { get; set; } = new OrdnanceKeyBinding
        {
            Source = OrdnanceKeySource.Sprint,
            ToggleMode = false
        };

        /// <summary>When <see langword="false"/> (default), <see cref="OpenComputerKey"/> (Shift) does NOT open the legacy modal UI.</summary>
        public bool EnableOpenComputerHotkey { get; set; } = false;

        public short UiEffectKey { get; set; } = DefaultUiEffectKey;
        public ushort UiEffectId { get; set; } = DefaultUiEffectId;

        /// <summary>Effect key for compact non-modal mortar telemetry HUD (default 24821, uses 53095 TargetLabel/StatusLabel).</summary>
        public short HudEffectKey { get; set; } = DefaultHudEffectKey;

        /// <summary>Effect ID for compact non-modal mortar telemetry HUD (default 53095).</summary>
        public ushort HudEffectId { get; set; } = DefaultHudEffectId;

        /// <summary>Displays compact non-modal Range/Azimuth/Ammo/ETA HUD while seated in a mortar (without locking cursor).</summary>
        public bool EnableNonModalHud { get; set; } = true;

        /// <summary>Watches native <c>M</c> map RMB marker and updates its live label via <c>replicateSetMarker</c>.</summary>
        public bool EnableNativeMapMarkerWorkflow { get; set; } = true;

        /// <summary>When <see langword="false"/> (default), pressing Shift/<see cref="OpenComputerKey"/> NEVER fires a mortar round; ONLY LMB and <c>/mortar fire</c> fire.</summary>
        public bool DirectFireMarkerOnKey { get; set; } = false;

        /// <summary>When <see langword="true"/>, grants a temporary guarded GPS (<see cref="TemporaryGpsItemId"/>) on seat entry if the player lacks any <c>ItemMapAsset</c>.</summary>
        public bool GrantTemporaryGps { get; set; } = true;

        /// <summary>Vanilla Unturned GPS item ID (1176, 1x1 slot) granted temporarily while seated in a mortar.</summary>
        public ushort TemporaryGpsItemId { get; set; } = DefaultTemporaryGpsItemId;

        public int GridCols { get; set; } = DefaultGridSize;
        public int GridRows { get; set; } = DefaultGridSize;

        /// <summary>Throttle interval for native 24×24 moving shell marker &amp; salvo ETA updates (default 0.25s = 4 Hz).</summary>
        public float UiRefreshSeconds { get; set; } = 0.25f;

        /// <summary>How long a detonated shell remains highlighted as <c>★ IMPACT!</c> in the salvo tracker &amp; map (default 2.5s).</summary>
        public float ImpactDisplayHoldSeconds { get; set; } = 2.5f;

        /// <summary>Minimum interval between rapid grid cell clicks per operator.</summary>
        public float ClickRateLimitSeconds { get; set; } = 0.10f;

        public List<MortarVehicleProfile> Vehicles { get; set; } = new List<MortarVehicleProfile>();

        public static MortarArtilleryConfig CreateDefault()
        {
            return new MortarArtilleryConfig
            {
                SchemaVersion = CurrentSchemaVersion,
                OpenComputerKey = new OrdnanceKeyBinding { Source = OrdnanceKeySource.Sprint, ToggleMode = false },
                UiEffectKey = DefaultUiEffectKey,
                UiEffectId = DefaultUiEffectId,
                HudEffectKey = DefaultHudEffectKey,
                HudEffectId = DefaultHudEffectId,
                EnableNonModalHud = true,
                EnableNativeMapMarkerWorkflow = true,
                EnableOpenComputerHotkey = false,
                DirectFireMarkerOnKey = false,
                GrantTemporaryGps = true,
                TemporaryGpsItemId = DefaultTemporaryGpsItemId,
                GridCols = DefaultGridSize,
                GridRows = DefaultGridSize,
                UiRefreshSeconds = 0.25f,
                ImpactDisplayHoldSeconds = 2.5f,
                ClickRateLimitSeconds = 0.10f,
                Vehicles = new List<MortarVehicleProfile>
                {
                    new MortarVehicleProfile
                    {
                        ProfileId = "stryker_m1129_120mm_mortar",
                        DisplayNameRu = "МИНОМЁТ M121 120ММ",
                        DisplayNameEn = "M121 120MM MORTAR",
                        Enabled = true,
                        VehicleId = 47728,
                        VehicleGuid = "915eb3e4ecbe42769b95a49816b647c5",
                        SeatIndex = 2,
                        TurretWeaponItemId = 49703,
                        TurretMagazineItemId = 49567,
                        RequireHatchOpen = true,
                        MinRangeMeters = 100f,
                        MaxRangeMeters = 1200f,
                        AutoScaleToMapSize = true,
                        CepRadiusMeters = 16f,
                        MinFlightTimeSeconds = 6.5f,
                        MaxFlightTimeSeconds = 22.0f,
                        WhistleLeadSeconds = 1.65f,
                        ReloadCooldownSeconds = 3.0f,
                        LaunchMuzzleEffectId = 53012,
                        LaunchAudioEffectId = 53099,
                        WhistleEffectId = 53086,
                        ExplosionEffectId = 53032,
                        BlastRadiusMeters = 11.5f,
                        PlayerDamage = 145f,
                        ZombieDamage = 320f,
                        VehicleDamage = 450f,
                        BarricadeDamage = 320f,
                        StructureDamage = 0f
                    }
                }
            };
        }

        public MortarVehicleProfile FindMatchingProfile(Guid vehicleGuid, ushort vehicleId, byte seatIndex)
        {
            if (Vehicles == null || Vehicles.Count == 0)
            {
                return null;
            }

            MortarVehicleProfile idFallback = null;
            for (var i = 0; i < Vehicles.Count; i++)
            {
                var p = Vehicles[i];
                if (p == null || !p.Enabled || p.SeatIndex != seatIndex)
                {
                    continue;
                }

                if (vehicleGuid != Guid.Empty && p.ParsedVehicleGuid != Guid.Empty && p.ParsedVehicleGuid == vehicleGuid)
                {
                    return p;
                }

                if (vehicleId != 0 && p.VehicleId == vehicleId && idFallback == null)
                {
                    idFallback = p;
                }
            }

            return idFallback;
        }
    }

    /// <summary>Disk JSON config loader/writer for <see cref="MortarArtilleryConfig"/> with schema migration.</summary>
    public sealed class MortarArtilleryConfigStore
    {
        public string ConfigFilePath { get; }

        public MortarArtilleryConfigStore(string pluginDirectory, string moduleId = "mortar-artillery")
        {
            var baseDir = string.IsNullOrWhiteSpace(pluginDirectory) ? "." : pluginDirectory;
            var safeId = string.IsNullOrWhiteSpace(moduleId) ? "mortar-artillery" : moduleId.Trim();
            ConfigFilePath = Path.Combine(baseDir, "Modules", $"{safeId}.config.json");
        }

        public MortarArtilleryConfig LoadOrCreate(IModExtensionsHost host = null)
        {
            if (!File.Exists(ConfigFilePath))
            {
                var created = MortarArtilleryConfig.CreateDefault();
                Save(created, host);
                return created;
            }

            try
            {
                var raw = File.ReadAllText(ConfigFilePath, Encoding.UTF8);
                var parsed = Parse(raw);
                if (parsed.SchemaVersion < MortarArtilleryConfig.CurrentSchemaVersion)
                {
                    var migrated = MigrateToCurrentSchema(parsed, raw, host, out var shouldSave);
                    if (shouldSave)
                    {
                        Save(migrated, host);
                    }

                    return migrated;
                }

                return parsed;
            }
            catch (Exception ex)
            {
                host?.LogError("mortar-artillery", $"Failed parsing '{ConfigFilePath}'; fail-closed.", ex);
                return new MortarArtilleryConfig { Vehicles = new List<MortarVehicleProfile>() };
            }
        }

        public void Save(MortarArtilleryConfig cfg, IModExtensionsHost host = null)
        {
            try
            {
                MinimalJson.AtomicWriteUtf8(ConfigFilePath, Serialize(cfg ?? MortarArtilleryConfig.CreateDefault()));
            }
            catch (Exception ex)
            {
                host?.LogError("mortar-artillery", $"Failed writing '{ConfigFilePath}'.", ex);
            }
        }

        private MortarArtilleryConfig MigrateToCurrentSchema(
            MortarArtilleryConfig oldCfg,
            string oldRawJson,
            IModExtensionsHost host,
            out bool shouldSave)
        {
            shouldSave = false;
            var backupPath = $"{ConfigFilePath}.v{oldCfg.SchemaVersion}.bak";
            try
            {
                MinimalJson.AtomicWriteUtf8(backupPath, oldRawJson);
            }
            catch (Exception ex)
            {
                host?.LogError(
                    "mortar-artillery",
                    $"Refusing to overwrite '{ConfigFilePath}' during v{oldCfg.SchemaVersion} -> v{MortarArtilleryConfig.CurrentSchemaVersion} migration because backup '{backupPath}' could not be written.",
                    ex);
                return oldCfg;
            }

            if (oldCfg.SchemaVersion >= 2)
            {
                var strykerGuid = Guid.Parse("915eb3e4ecbe42769b95a49816b647c5");
                // Preserve ALL custom operator profiles and global settings from v2/v3, backfill Stryker M1129 IDs,
                // and migrate legacy 48×48 grid default to native 24×24 uGUI prefab grid (removing legacy HTTP server).
                if (oldCfg.Vehicles != null)
                {
                    for (var i = 0; i < oldCfg.Vehicles.Count; i++)
                    {
                        var v = oldCfg.Vehicles[i];
                        if (v != null && v.SeatIndex == 2 && (v.VehicleId == 47728 || v.ParsedVehicleGuid == strykerGuid))
                        {
                            if (v.TurretWeaponItemId == 0)
                            {
                                v.TurretWeaponItemId = 49703;
                            }

                            if (v.TurretMagazineItemId == 0)
                            {
                                v.TurretMagazineItemId = 49567;
                            }

                            // v4 -> v5: Dedicated 3D launch-audio cue 53099 (since 53012 muzzle is silent so seat-entry equip never booms!).
                            if (oldCfg.SchemaVersion < 5 && v.LaunchAudioEffectId == 0)
                            {
                                v.LaunchAudioEffectId = 53099;
                            }

                            // v5 -> v6: Backfill localized display names when blank on built-in Stryker M1129 profile.
                            if (oldCfg.SchemaVersion < 6)
                            {
                                if (string.IsNullOrWhiteSpace(v.DisplayNameRu))
                                {
                                    v.DisplayNameRu = "МИНОМЁТ M121 120ММ";
                                }

                                if (string.IsNullOrWhiteSpace(v.DisplayNameEn))
                                {
                                    v.DisplayNameEn = "M121 120MM MORTAR";
                                }
                            }
                        }

                        // v6 -> v7: Synchronize legacy 4.5s default reload cooldown to 3.0s (matching Firerate=150 @ 50Hz),
                        // preserving any custom admin override.
                        if (v != null && oldCfg.SchemaVersion < 7 && Math.Abs(v.ReloadCooldownSeconds - 4.5f) < 0.01f)
                        {
                            v.ReloadCooldownSeconds = 3.0f;
                        }
                    }
                }

                if (oldCfg.GridCols == 48 && oldCfg.GridRows == 48)
                {
                    oldCfg.GridCols = MortarArtilleryConfig.DefaultGridSize;
                    oldCfg.GridRows = MortarArtilleryConfig.DefaultGridSize;
                }

                // v5 -> v6: Remove SHIFT mortar hotkey completely (LMB & /mortar fire only!).
                if (oldCfg.SchemaVersion < 6)
                {
                    oldCfg.DirectFireMarkerOnKey = false;
                    oldCfg.EnableOpenComputerHotkey = false;
                }

                var previousSchemaVersion = oldCfg.SchemaVersion;
                oldCfg.SchemaVersion = MortarArtilleryConfig.CurrentSchemaVersion;
                shouldSave = true;
                host?.LogInfo(
                    "mortar-artillery",
                    $"Migrated mortar-artillery config v{previousSchemaVersion} -> v{oldCfg.SchemaVersion} in-place (backup saved to {Path.GetFileName(backupPath)}; native zero-port 24x24 uGUI enabled; all profiles preserved).");
                return oldCfg;
            }

            var fresh = MortarArtilleryConfig.CreateDefault();
            if (oldCfg.OpenComputerKey != null)
            {
                fresh.OpenComputerKey = oldCfg.OpenComputerKey.Clone();
            }

            fresh.SchemaVersion = MortarArtilleryConfig.CurrentSchemaVersion;
            shouldSave = true;
            host?.LogInfo("mortar-artillery", $"Migrated mortar-artillery config v{oldCfg.SchemaVersion} -> v{fresh.SchemaVersion} (backup saved to {Path.GetFileName(backupPath)}).");
            return fresh;
        }

        public static string Serialize(MortarArtilleryConfig cfg)
        {
            var root = new JsonObject();
            root.Set("schemaVersion", JsonValue.FromInteger(cfg.SchemaVersion));

            var keyObj = new JsonObject();
            keyObj.Set("source", JsonValue.FromString((cfg.OpenComputerKey?.Source ?? OrdnanceKeySource.Crouch).ToString()));
            keyObj.Set("pluginKeyIndex", JsonValue.FromInteger(cfg.OpenComputerKey?.PluginKeyIndex ?? (byte)0));
            keyObj.Set("toggleMode", JsonValue.FromBoolean(cfg.OpenComputerKey?.ToggleMode ?? false));
            root.Set("openComputerKey", JsonValue.FromObject(keyObj));

            root.Set("uiEffectKey", JsonValue.FromInteger(cfg.UiEffectKey));
            root.Set("uiEffectId", JsonValue.FromInteger(cfg.UiEffectId));
            root.Set("hudEffectKey", JsonValue.FromInteger(cfg.HudEffectKey));
            root.Set("hudEffectId", JsonValue.FromInteger(cfg.HudEffectId));
            root.Set("enableNonModalHud", JsonValue.FromBoolean(cfg.EnableNonModalHud));
            root.Set("enableNativeMapMarkerWorkflow", JsonValue.FromBoolean(cfg.EnableNativeMapMarkerWorkflow));
            root.Set("enableOpenComputerHotkey", JsonValue.FromBoolean(cfg.EnableOpenComputerHotkey));
            root.Set("directFireMarkerOnKey", JsonValue.FromBoolean(cfg.DirectFireMarkerOnKey));
            root.Set("grantTemporaryGps", JsonValue.FromBoolean(cfg.GrantTemporaryGps));
            root.Set("temporaryGpsItemId", JsonValue.FromInteger(cfg.TemporaryGpsItemId));
            root.Set("gridCols", JsonValue.FromInteger(cfg.GridCols));
            root.Set("gridRows", JsonValue.FromInteger(cfg.GridRows));
            root.Set("uiRefreshSeconds", SafeDouble(cfg.UiRefreshSeconds));
            root.Set("impactDisplayHoldSeconds", SafeDouble(cfg.ImpactDisplayHoldSeconds));
            root.Set("clickRateLimitSeconds", SafeDouble(cfg.ClickRateLimitSeconds));

            var vehs = new JsonArray();
            if (cfg.Vehicles != null)
            {
                for (var i = 0; i < cfg.Vehicles.Count; i++)
                {
                    var v = cfg.Vehicles[i];
                    var vo = new JsonObject();
                    vo.Set("profileId", JsonValue.FromString(v.ProfileId ?? string.Empty));
                    vo.Set("displayNameRu", JsonValue.FromString(v.DisplayNameRu ?? string.Empty));
                    vo.Set("displayNameEn", JsonValue.FromString(v.DisplayNameEn ?? string.Empty));
                    vo.Set("enabled", JsonValue.FromBoolean(v.Enabled));
                    vo.Set("vehicleId", JsonValue.FromInteger(v.VehicleId));
                    vo.Set("vehicleGuid", JsonValue.FromString(v.VehicleGuid ?? string.Empty));
                    vo.Set("seatIndex", JsonValue.FromInteger(v.SeatIndex));
                    vo.Set("turretWeaponItemId", JsonValue.FromInteger(v.TurretWeaponItemId));
                    vo.Set("turretMagazineItemId", JsonValue.FromInteger(v.TurretMagazineItemId));
                    vo.Set("requireHatchOpen", JsonValue.FromBoolean(v.RequireHatchOpen));
                    vo.Set("minRangeMeters", SafeDouble(v.MinRangeMeters));
                    vo.Set("maxRangeMeters", SafeDouble(v.MaxRangeMeters));
                    vo.Set("autoScaleToMapSize", JsonValue.FromBoolean(v.AutoScaleToMapSize));
                    vo.Set("cepRadiusMeters", SafeDouble(v.CepRadiusMeters));
                    vo.Set("minFlightTimeSeconds", SafeDouble(v.MinFlightTimeSeconds));
                    vo.Set("maxFlightTimeSeconds", SafeDouble(v.MaxFlightTimeSeconds));
                    vo.Set("whistleLeadSeconds", SafeDouble(v.WhistleLeadSeconds));
                    vo.Set("reloadCooldownSeconds", SafeDouble(v.ReloadCooldownSeconds));
                    vo.Set("launchMuzzleEffectId", JsonValue.FromInteger(v.LaunchMuzzleEffectId));
                    vo.Set("launchAudioEffectId", JsonValue.FromInteger(v.LaunchAudioEffectId));
                    vo.Set("whistleEffectId", JsonValue.FromInteger(v.WhistleEffectId));
                    vo.Set("explosionEffectId", JsonValue.FromInteger(v.ExplosionEffectId));
                    vo.Set("blastRadiusMeters", SafeDouble(v.BlastRadiusMeters));
                    vo.Set("playerDamage", SafeDouble(v.PlayerDamage));
                    vo.Set("zombieDamage", SafeDouble(v.ZombieDamage));
                    vo.Set("vehicleDamage", SafeDouble(v.VehicleDamage));
                    vo.Set("barricadeDamage", SafeDouble(v.BarricadeDamage));
                    vo.Set("structureDamage", SafeDouble(v.StructureDamage));
                    vehs.Add(JsonValue.FromObject(vo));
                }
            }
            root.Set("vehicles", JsonValue.FromArray(vehs));

            return MinimalJson.Serialize(JsonValue.FromObject(root), indented: true);
        }

        public static MortarArtilleryConfig Parse(string rawJson)
        {
            var root = MinimalJson.Parse(rawJson).AsObject()
                ?? throw new FormatException("Root JSON must be an object.");

            var cfg = new MortarArtilleryConfig
            {
                SchemaVersion = GetInt(root, "schemaVersion", 1),
                UiEffectKey = GetInt16(root, "uiEffectKey", MortarArtilleryConfig.DefaultUiEffectKey),
                UiEffectId = GetUInt16(root, "uiEffectId", MortarArtilleryConfig.DefaultUiEffectId),
                HudEffectKey = GetInt16(root, "hudEffectKey", MortarArtilleryConfig.DefaultHudEffectKey),
                HudEffectId = GetUInt16(root, "hudEffectId", MortarArtilleryConfig.DefaultHudEffectId),
                EnableNonModalHud = GetBool(root, "enableNonModalHud", true),
                EnableNativeMapMarkerWorkflow = GetBool(root, "enableNativeMapMarkerWorkflow", true),
                EnableOpenComputerHotkey = GetBool(root, "enableOpenComputerHotkey", false),
                DirectFireMarkerOnKey = GetBool(root, "directFireMarkerOnKey", false),
                GrantTemporaryGps = GetBool(root, "grantTemporaryGps", true),
                TemporaryGpsItemId = GetUInt16(root, "temporaryGpsItemId", MortarArtilleryConfig.DefaultTemporaryGpsItemId),
                GridCols = Math.Max(8, Math.Min(64, GetInt(root, "gridCols", MortarArtilleryConfig.DefaultGridSize))),
                GridRows = Math.Max(8, Math.Min(64, GetInt(root, "gridRows", MortarArtilleryConfig.DefaultGridSize))),
                UiRefreshSeconds = Math.Max(0.1f, GetFloat(root, "uiRefreshSeconds", GetFloat(root, "etaTextRefreshSeconds", 0.25f))),
                ImpactDisplayHoldSeconds = Math.Max(0.5f, GetFloat(root, "impactDisplayHoldSeconds", 2.5f)),
                ClickRateLimitSeconds = Math.Max(0f, GetFloat(root, "clickRateLimitSeconds", 0.10f))
            };

            if (root.TryGetValue("openComputerKey", out var kVal) && kVal.AsObject() is JsonObject km)
            {
                var srcStr = GetString(km, "source", "Crouch");
                cfg.OpenComputerKey = new OrdnanceKeyBinding
                {
                    Source = Enum.TryParse<OrdnanceKeySource>(srcStr, true, out var parsedSrc) ? parsedSrc : OrdnanceKeySource.Crouch,
                    PluginKeyIndex = (byte)Math.Max(0, Math.Min(4, GetInt(km, "pluginKeyIndex", 0))),
                    ToggleMode = GetBool(km, "toggleMode", false)
                };
            }

            if (root.TryGetValue("vehicles", out var vVal) && vVal.AsArray() is JsonArray vl)
            {
                for (var i = 0; i < vl.Count; i++)
                {
                    if (vl[i].AsObject() is JsonObject vm)
                    {
                        cfg.Vehicles.Add(new MortarVehicleProfile
                        {
                            ProfileId = GetString(vm, "profileId", $"mortar_{i}"),
                            DisplayNameRu = GetString(vm, "displayNameRu", string.Empty),
                            DisplayNameEn = GetString(vm, "displayNameEn", string.Empty),
                            Enabled = GetBool(vm, "enabled", true),
                            VehicleId = GetUInt16(vm, "vehicleId", 0),
                            VehicleGuid = GetString(vm, "vehicleGuid", string.Empty),
                            SeatIndex = GetByte(vm, "seatIndex", 2),
                            TurretWeaponItemId = GetUInt16(vm, "turretWeaponItemId", 0),
                            TurretMagazineItemId = GetUInt16(vm, "turretMagazineItemId", 0),
                            RequireHatchOpen = GetBool(vm, "requireHatchOpen", true),
                            MinRangeMeters = GetFloat(vm, "minRangeMeters", 100f),
                            MaxRangeMeters = GetFloat(vm, "maxRangeMeters", 1200f),
                            AutoScaleToMapSize = GetBool(vm, "autoScaleToMapSize", true),
                            CepRadiusMeters = GetFloat(vm, "cepRadiusMeters", 16f),
                            MinFlightTimeSeconds = GetFloat(vm, "minFlightTimeSeconds", 6.5f),
                            MaxFlightTimeSeconds = GetFloat(vm, "maxFlightTimeSeconds", 22.0f),
                            WhistleLeadSeconds = GetFloat(vm, "whistleLeadSeconds", 1.65f),
                            ReloadCooldownSeconds = GetFloat(vm, "reloadCooldownSeconds", 3.0f),
                            LaunchMuzzleEffectId = GetUInt16(vm, "launchMuzzleEffectId", 53012),
                            LaunchAudioEffectId = GetUInt16(vm, "launchAudioEffectId", 0),
                            WhistleEffectId = GetUInt16(vm, "whistleEffectId", 53086),
                            ExplosionEffectId = GetUInt16(vm, "explosionEffectId", 53032),
                            BlastRadiusMeters = GetFloat(vm, "blastRadiusMeters", 11.5f),
                            PlayerDamage = GetFloat(vm, "playerDamage", 145f),
                            ZombieDamage = GetFloat(vm, "zombieDamage", 320f),
                            VehicleDamage = GetFloat(vm, "vehicleDamage", 450f),
                            BarricadeDamage = GetFloat(vm, "barricadeDamage", 320f),
                            StructureDamage = GetFloat(vm, "structureDamage", 0f)
                        });
                    }
                }
            }

            return cfg;
        }

        private static JsonValue SafeDouble(float v) =>
            JsonValue.FromDouble(float.IsNaN(v) || float.IsInfinity(v) ? 0.0 : (double)v);

        private static string GetString(JsonObject obj, string key, string fallback) =>
            obj.TryGetValue(key, out var v) && v.AsString() is string s ? s : fallback;

        private static bool GetBool(JsonObject obj, string key, bool fallback) =>
            obj.TryGetValue(key, out var v) && v.TryGetBoolean(out var b) ? b : fallback;

        private static int GetInt(JsonObject obj, string key, int fallback) =>
            obj.TryGetValue(key, out var v) && v.TryGetInt32(out var i) ? i : fallback;

        private static short GetInt16(JsonObject obj, string key, short fallback) =>
            obj.TryGetValue(key, out var v) && v.TryGetInt32(out var i) && i >= short.MinValue && i <= short.MaxValue
                ? (short)i
                : fallback;

        private static ushort GetUInt16(JsonObject obj, string key, ushort fallback) =>
            obj.TryGetValue(key, out var v) && v.TryGetUInt16(out var u) ? u : fallback;

        private static byte GetByte(JsonObject obj, string key, byte fallback) =>
            obj.TryGetValue(key, out var v) && v.TryGetByte(out var b) ? b : fallback;

        private static float GetFloat(JsonObject obj, string key, float fallback) =>
            obj.TryGetValue(key, out var v) && v.TryGetDouble(out var d) && !double.IsNaN(d) && !double.IsInfinity(d)
                ? (float)d
                : fallback;
    }
}
