using System;
using GreenZone.ModExtensions.Configuration;
using GreenZone.ModExtensions.Contracts;
using Rocket.Core.Plugins;
using UnityEngine;

namespace GreenZone.ModExtensions.Core
{
    /// <summary>
    /// RocketMod composition root and lifecycle facade for <c>GreenZoneModExtensions</c>.
    /// </summary>
    public sealed class GreenZoneModExtensionsPlugin
        : RocketPlugin<GreenZoneModExtensionsConfiguration>, IModExtensionsHost
    {
        private const string CoreLogTag = "core";
        private ModuleLifecycleManager lifecycleManager;

        /// <summary>Currently loaded plugin instance, or <c>null</c> when unloaded.</summary>
        public static GreenZoneModExtensionsPlugin Instance { get; private set; }

        /// <inheritdoc />
        public string PluginDirectory => Directory;

        /// <inheritdoc />
        public void LogInfo(string moduleId, string message)
        {
            var tag = string.IsNullOrWhiteSpace(moduleId) ? CoreLogTag : moduleId.Trim();
            Rocket.Core.Logging.Logger.Log($"[GreenZoneModExtensions/{tag}] {message}");
        }

        /// <inheritdoc />
        public void LogWarning(string moduleId, string message)
        {
            var tag = string.IsNullOrWhiteSpace(moduleId) ? CoreLogTag : moduleId.Trim();
            Rocket.Core.Logging.Logger.LogWarning($"[GreenZoneModExtensions/{tag}] {message}");
        }

        /// <inheritdoc />
        public void LogError(string moduleId, string message, Exception ex = null)
        {
            var tag = string.IsNullOrWhiteSpace(moduleId) ? CoreLogTag : moduleId.Trim();
            if (ex != null)
            {
                Rocket.Core.Logging.Logger.LogError(
                    $"[GreenZoneModExtensions/{tag}] {message} ({ex.GetType().Name}: {ex.Message})");
                Rocket.Core.Logging.Logger.LogException(ex);
            }
            else
            {
                Rocket.Core.Logging.Logger.LogError($"[GreenZoneModExtensions/{tag}] {message}");
            }
        }

        /// <summary>Returns the current module status snapshot.</summary>
        public ModuleReloadResult GetModuleStatus()
        {
            return lifecycleManager != null
                ? lifecycleManager.GetStatusSnapshot()
                : new ModuleReloadResult(Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>());
        }

        /// <summary>
        /// Reloads root plugin XML configuration and re-initializes all registered modules
        /// (reloading each module's own JSON configuration while preserving persisted state).
        /// </summary>
        public ModuleReloadResult ReloadModules()
        {
            if (lifecycleManager == null)
            {
                lifecycleManager = new ModuleLifecycleManager(this);
            }

            try
            {
                Configuration.Load();
                Configuration.Instance.Normalize();
                Configuration.Save();
            }
            catch (Exception ex)
            {
                LogError(CoreLogTag, "Failed to reload root plugin XML configuration; retaining in-memory configuration.", ex);
            }

            var result = lifecycleManager.Reload(() => ModuleRegistry.CreateModules(Configuration.Instance));
            LogInfo(
                CoreLogTag,
                $"Reload complete: active={result.ActiveCount}, disabled={result.DisabledCount}, failed={result.FailedCount}.");
            return result;
        }

        protected override void Load()
        {
            Instance = this;
            Configuration.Instance.Normalize();
            Configuration.Save();

            lifecycleManager = new ModuleLifecycleManager(this);
            var result = lifecycleManager.InitializeAll(ModuleRegistry.CreateModules(Configuration.Instance));
            LogInfo(
                CoreLogTag,
                $"Loaded (active={result.ActiveCount}, disabled={result.DisabledCount}, failed={result.FailedCount}).");
        }

        protected override void Unload()
        {
            try
            {
                lifecycleManager?.ShutdownAll();
            }
            finally
            {
                lifecycleManager = null;
                if (ReferenceEquals(Instance, this))
                {
                    Instance = null;
                }
            }

            LogInfo(CoreLogTag, "Unloaded.");
        }

        private void FixedUpdate()
        {
            lifecycleManager?.TickAll(Time.fixedDeltaTime);
        }
    }
}
