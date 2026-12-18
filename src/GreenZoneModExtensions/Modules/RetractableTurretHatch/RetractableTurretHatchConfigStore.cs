using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GreenZone.ModExtensions.Contracts;
using GreenZone.ModExtensions.Core;

namespace GreenZone.ModExtensions.Modules.RetractableTurretHatch
{
    /// <summary>
    /// Reads, validates, and auto-provisions <c>&lt;PluginDirectory&gt;/Modules/retractable-turret-hatch.config.json</c>
    /// using atomic UTF-8 writes.
    /// </summary>
    public sealed class RetractableTurretHatchConfigStore
    {
        /// <summary>Relative subdirectory containing module configs.</summary>
        public const string ModulesDirectoryName = "Modules";

        /// <summary>Config file name owned by <see cref="RetractableTurretHatchModule"/>.</summary>
        public const string ConfigFileName = "retractable-turret-hatch.config.json";

        private readonly string configFilePath;
        private readonly string moduleId;

        /// <summary>Creates a store targeting <paramref name="pluginDirectory"/>.</summary>
        public RetractableTurretHatchConfigStore(
            string pluginDirectory,
            string moduleId = "retractable-turret-hatch")
        {
            if (string.IsNullOrWhiteSpace(pluginDirectory))
            {
                throw new ArgumentException("Plugin directory must not be empty.", nameof(pluginDirectory));
            }

            configFilePath = GetConfigPath(pluginDirectory);
            this.moduleId = string.IsNullOrWhiteSpace(moduleId) ? "retractable-turret-hatch" : moduleId.Trim();
        }

        /// <summary>Resolved absolute path to <c>retractable-turret-hatch.config.json</c>.</summary>
        public string ConfigFilePath => configFilePath;

        /// <summary>Computes the canonical path for <c>retractable-turret-hatch.config.json</c>.</summary>
        public static string GetConfigPath(string pluginDirectory) =>
            Path.Combine(pluginDirectory, ModulesDirectoryName, ConfigFileName);

        /// <summary>
        /// Loads the JSON configuration from disk, automatically creating the GreenZone default file if absent.
        /// Fails closed with an empty rule set if an existing operator file contains malformed JSON (without overwriting it).
        /// </summary>
        public RetractableTurretHatchConfig LoadOrCreate(IModExtensionsHost host = null)
        {
            if (!File.Exists(configFilePath))
            {
                var defaultConfig = RetractableTurretHatchConfig.CreateDefault();
                Save(defaultConfig);
                host?.LogInfo(
                    moduleId,
                    $"Created default configuration with {defaultConfig.Rules.Count} rule(s) at '{configFilePath}'.");
                return defaultConfig;
            }

            try
            {
                var raw = File.ReadAllText(configFilePath, Encoding.UTF8);
                var config = RetractableTurretHatchJsonCodec.Deserialize(raw, host, moduleId);
                host?.LogInfo(
                    moduleId,
                    $"Loaded {config.Rules.Count} valid retractable turret hatch rule(s) from '{configFilePath}'.");
                return config;
            }
            catch (Exception ex)
            {
                host?.LogError(
                    moduleId,
                    $"Failed to parse configuration '{configFilePath}'; running with zero active rules until fixed.",
                    ex);
                return new RetractableTurretHatchConfig
                {
                    Rules = new List<RetractableTurretHatchRule>()
                };
            }
        }

        /// <summary>Serializes and atomically writes <paramref name="config"/> to disk.</summary>
        public void Save(RetractableTurretHatchConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            var json = RetractableTurretHatchJsonCodec.Serialize(config);
            MinimalJson.AtomicWriteUtf8(configFilePath, json);
        }
    }
}
