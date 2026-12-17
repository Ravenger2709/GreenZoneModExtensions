using System;
using System.Collections.Generic;
using GreenZone.ModExtensions.Contracts;

namespace GreenZone.ModExtensions.Core
{
    /// <summary>
    /// Manages module initialization, fixed-timestep ticking, reload, and shutdown with
    /// strict per-module exception isolation so one faulty module cannot disrupt sibling modules or the server.
    /// </summary>
    public sealed class ModuleLifecycleManager
    {
        private const string CoreModuleId = "core";
        private readonly IModExtensionsHost host;
        private readonly int maxConsecutiveTickErrors;
        private readonly List<ActiveModuleSlot> activeModules = new List<ActiveModuleSlot>();
        private readonly List<string> disabledModuleIds = new List<string>();
        private readonly List<string> failedModuleIds = new List<string>();

        /// <summary>
        /// Creates a new lifecycle manager bound to <paramref name="host"/>.
        /// </summary>
        /// <param name="host">Host service exposed to modules.</param>
        /// <param name="maxConsecutiveTickErrors">
        /// Number of consecutive <see cref="IModFeatureModule.OnFixedTick"/> exceptions before
        /// a module is quarantined and shut down until the next reload.
        /// </param>
        public ModuleLifecycleManager(IModExtensionsHost host, int maxConsecutiveTickErrors = 5)
        {
            this.host = host ?? throw new ArgumentNullException(nameof(host));
            this.maxConsecutiveTickErrors = Math.Max(1, maxConsecutiveTickErrors);
        }

        /// <summary>Returns a snapshot of currently active module IDs.</summary>
        public IReadOnlyList<string> ActiveModuleIds
        {
            get
            {
                var ids = new List<string>(activeModules.Count);
                for (var i = 0; i < activeModules.Count; i++)
                {
                    ids.Add(activeModules[i].ModuleId);
                }

                return ids;
            }
        }

        /// <summary>Returns the current module status snapshot.</summary>
        public ModuleReloadResult GetStatusSnapshot()
        {
            return new ModuleReloadResult(
                ActiveModuleIds,
                new List<string>(disabledModuleIds),
                new List<string>(failedModuleIds));
        }

        /// <summary>
        /// Initializes all enabled modules in registration order, isolating any exception per module.
        /// </summary>
        public ModuleReloadResult InitializeAll(IEnumerable<IModFeatureModule> modules)
        {
            ShutdownAll();
            disabledModuleIds.Clear();
            failedModuleIds.Clear();

            if (modules == null)
            {
                host.LogWarning(CoreModuleId, "Module collection was null; no modules initialized.");
                return GetStatusSnapshot();
            }

            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var module in modules)
            {
                if (module == null)
                {
                    host.LogWarning(CoreModuleId, "Skipped null module entry returned by registry.");
                    continue;
                }

                var moduleId = SafeGetModuleId(module);
                if (string.IsNullOrWhiteSpace(moduleId))
                {
                    host.LogError(CoreModuleId, $"Module '{module.GetType().Name}' returned an empty ModuleId; skipped.");
                    failedModuleIds.Add(module.GetType().Name);
                    continue;
                }

                if (!seenIds.Add(moduleId))
                {
                    host.LogWarning(CoreModuleId, $"Duplicate module ID '{moduleId}' skipped.");
                    failedModuleIds.Add(moduleId);
                    continue;
                }

                bool isEnabled;
                try
                {
                    isEnabled = module.IsEnabled;
                }
                catch (Exception ex)
                {
                    host.LogError(moduleId, "Failed to read IsEnabled; module skipped.", ex);
                    failedModuleIds.Add(moduleId);
                    continue;
                }

                if (!isEnabled)
                {
                    disabledModuleIds.Add(moduleId);
                    host.LogInfo(moduleId, "Disabled by configuration; skipped.");
                    continue;
                }

                try
                {
                    module.Initialize(host);
                    activeModules.Add(new ActiveModuleSlot(moduleId, module));
                    host.LogInfo(moduleId, "Initialized.");
                }
                catch (Exception ex)
                {
                    failedModuleIds.Add(moduleId);
                    host.LogError(moduleId, "Initialization failed; isolating module.", ex);
                    TrySafeShutdown(moduleId, module);
                }
            }

            return GetStatusSnapshot();
        }

        /// <summary>
        /// Dispatches <see cref="IModFeatureModule.OnFixedTick"/> to each active module in registration order with exception isolation.
        /// </summary>
        public void TickAll(float deltaTime)
        {
            if (activeModules.Count == 0)
            {
                return;
            }

            List<ActiveModuleSlot> quarantined = null;
            for (var i = 0; i < activeModules.Count; i++)
            {
                var slot = activeModules[i];
                try
                {
                    slot.Module.OnFixedTick(deltaTime);
                    slot.ConsecutiveTickErrors = 0;
                }
                catch (Exception ex)
                {
                    slot.ConsecutiveTickErrors++;
                    host.LogError(
                        slot.ModuleId,
                        $"OnFixedTick threw an unhandled exception ({slot.ConsecutiveTickErrors}/{maxConsecutiveTickErrors}).",
                        ex);

                    if (slot.ConsecutiveTickErrors >= maxConsecutiveTickErrors)
                    {
                        host.LogError(
                            slot.ModuleId,
                            "Reached consecutive tick error limit; quarantining and shutting down module until reload.");
                        if (quarantined == null)
                        {
                            quarantined = new List<ActiveModuleSlot>();
                        }

                        quarantined.Add(slot);
                    }
                }
            }

            if (quarantined != null)
            {
                for (var i = 0; i < quarantined.Count; i++)
                {
                    var slot = quarantined[i];
                    activeModules.Remove(slot);
                    if (!failedModuleIds.Contains(slot.ModuleId))
                    {
                        failedModuleIds.Add(slot.ModuleId);
                    }

                    TrySafeShutdown(slot.ModuleId, slot.Module);
                }
            }
        }

        /// <summary>
        /// Shuts down all currently active modules in reverse order, isolating exceptions.
        /// </summary>
        public void ShutdownAll()
        {
            for (var i = activeModules.Count - 1; i >= 0; i--)
            {
                var slot = activeModules[i];
                TrySafeShutdown(slot.ModuleId, slot.Module);
            }

            activeModules.Clear();
        }

        /// <summary>
        /// Shuts down current modules, invokes <paramref name="moduleFactory"/>, and initializes the recreated modules.
        /// </summary>
        public ModuleReloadResult Reload(Func<IReadOnlyList<IModFeatureModule>> moduleFactory)
        {
            if (moduleFactory == null)
            {
                throw new ArgumentNullException(nameof(moduleFactory));
            }

            ShutdownAll();
            disabledModuleIds.Clear();
            failedModuleIds.Clear();

            IReadOnlyList<IModFeatureModule> nextModules;
            try
            {
                nextModules = moduleFactory();
            }
            catch (Exception ex)
            {
                host.LogError(CoreModuleId, "Module registry factory failed during reload.", ex);
                failedModuleIds.Add(CoreModuleId);
                return GetStatusSnapshot();
            }

            return InitializeAll(nextModules);
        }

        private void TrySafeShutdown(string moduleId, IModFeatureModule module)
        {
            try
            {
                module.Shutdown();
            }
            catch (Exception ex)
            {
                host.LogError(moduleId, "Shutdown threw an unhandled exception.", ex);
            }
        }

        private string SafeGetModuleId(IModFeatureModule module)
        {
            try
            {
                return module.ModuleId?.Trim();
            }
            catch (Exception ex)
            {
                host.LogError(CoreModuleId, $"Failed to read ModuleId from '{module.GetType().Name}'.", ex);
                return null;
            }
        }

        private sealed class ActiveModuleSlot
        {
            public ActiveModuleSlot(string moduleId, IModFeatureModule module)
            {
                ModuleId = moduleId;
                Module = module;
            }

            public string ModuleId { get; }

            public IModFeatureModule Module { get; }

            public int ConsecutiveTickErrors { get; set; }
        }
    }
}
