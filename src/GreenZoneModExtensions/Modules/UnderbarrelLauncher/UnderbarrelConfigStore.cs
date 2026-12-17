using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GreenZone.ModExtensions.Modules.UnderbarrelLauncher
{
    /// <summary>
    /// Loads and auto-creates <c>&lt;PluginDirectory&gt;/Modules/underbarrel-launcher.json</c>.
    /// </summary>
    public sealed class UnderbarrelConfigStore
    {
        public const string RelativeConfigPath = "Modules/underbarrel-launcher.json";

        private readonly string _configPath;

        public UnderbarrelConfigStore(string pluginDirectory)
        {
            if (string.IsNullOrWhiteSpace(pluginDirectory))
            {
                throw new ArgumentException("Plugin directory is required.", nameof(pluginDirectory));
            }

            _configPath = Path.Combine(pluginDirectory, "Modules", "underbarrel-launcher.json");
        }

        public string ConfigPath => _configPath;

        /// <summary>
        /// Loads configuration from disk, creating the default GreenZone configuration file when absent.
        /// </summary>
        public UnderbarrelLauncherConfig LoadOrCreateDefault(Action<string> logWarning = null)
        {
            if (!File.Exists(_configPath))
            {
                UnderbarrelLauncherConfig defaults = UnderbarrelLauncherConfig.CreateDefault();
                Save(defaults);
                return defaults;
            }

            string raw = File.ReadAllText(_configPath, Encoding.UTF8);
            object parsed = UnderbarrelJsonCodec.Parse(raw);
            Dictionary<string, object> root = UnderbarrelJsonCodec.ExpectObject(parsed, "underbarrel-launcher.json");

            var cfg = new UnderbarrelLauncherConfig
            {
                Enabled = UnderbarrelJsonCodec.GetBool(root, "enabled", true),
                Pairs = new List<UnderbarrelWeaponPairConfig>()
            };

            if (UnderbarrelJsonCodec.TryGetCaseInsensitive(root, "pairs", out object pairsObj) && pairsObj != null)
            {
                List<object> pairList = UnderbarrelJsonCodec.ExpectArray(pairsObj, "pairs");
                for (int i = 0; i < pairList.Count; i++)
                {
                    Dictionary<string, object> entry = UnderbarrelJsonCodec.ExpectObject(pairList[i], $"pairs[{i}]");
                    var pair = new UnderbarrelWeaponPairConfig
                    {
                        Name = UnderbarrelJsonCodec.GetString(entry, "name", $"Pair-{i}"),
                        RifleItemId = UnderbarrelJsonCodec.GetUInt16(entry, "rifleItemId", 0),
                        LauncherItemId = UnderbarrelJsonCodec.GetUInt16(entry, "launcherItemId", 0),
                        GrenadeCaliber = UnderbarrelJsonCodec.GetUInt16(entry, "grenadeCaliber", 0),
                        DefaultGrenadeMagId = UnderbarrelJsonCodec.GetUInt16(entry, "defaultGrenadeMagId", 0),
                        TriggerFiremode = UnderbarrelJsonCodec.GetByte(entry, "triggerFiremode", 3),
                        SwitchCooldownMs = UnderbarrelJsonCodec.GetInt32(entry, "switchCooldownMs", 450)
                    };

                    if (pair.IsValid(out string reason))
                    {
                        cfg.Pairs.Add(pair);
                    }
                    else
                    {
                        logWarning?.Invoke($"Ignoring invalid weapon pair '{pair.Name}' at pairs[{i}]: {reason}");
                    }
                }
            }

            return cfg;
        }

        /// <summary>Persists configuration atomically to disk as formatted JSON.</summary>
        public void Save(UnderbarrelLauncherConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            string dir = Path.GetDirectoryName(_configPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var pairsOut = new List<object>(config.Pairs?.Count ?? 0);
            if (config.Pairs != null)
            {
                foreach (UnderbarrelWeaponPairConfig pair in config.Pairs)
                {
                    if (pair == null)
                    {
                        continue;
                    }

                    pairsOut.Add(new Dictionary<string, object>
                    {
                        ["name"] = pair.Name ?? string.Empty,
                        ["rifleItemId"] = pair.RifleItemId,
                        ["launcherItemId"] = pair.LauncherItemId,
                        ["grenadeCaliber"] = pair.GrenadeCaliber,
                        ["defaultGrenadeMagId"] = pair.DefaultGrenadeMagId,
                        ["triggerFiremode"] = pair.TriggerFiremode,
                        ["switchCooldownMs"] = pair.SwitchCooldownMs
                    });
                }
            }

            var root = new Dictionary<string, object>
            {
                ["enabled"] = config.Enabled,
                ["pairs"] = pairsOut
            };

            string json = UnderbarrelJsonCodec.Serialize(root);
            string tmpPath = _configPath + ".tmp";
            File.WriteAllText(tmpPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            if (File.Exists(_configPath))
            {
                File.Delete(_configPath);
            }

            File.Move(tmpPath, _configPath);
        }
    }
}
