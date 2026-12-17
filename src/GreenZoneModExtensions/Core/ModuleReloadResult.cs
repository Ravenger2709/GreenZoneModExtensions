using System;
using System.Collections.Generic;

namespace GreenZone.ModExtensions.Core
{
    /// <summary>
    /// Summary of a module initialization or reload pass produced by <see cref="ModuleLifecycleManager"/>.
    /// </summary>
    public sealed class ModuleReloadResult
    {
        /// <summary>Creates a new immutable reload/initialization summary.</summary>
        public ModuleReloadResult(
            IReadOnlyList<string> activeModuleIds,
            IReadOnlyList<string> disabledModuleIds,
            IReadOnlyList<string> failedModuleIds)
        {
            ActiveModuleIds = activeModuleIds ?? Array.Empty<string>();
            DisabledModuleIds = disabledModuleIds ?? Array.Empty<string>();
            FailedModuleIds = failedModuleIds ?? Array.Empty<string>();
        }

        /// <summary>IDs of modules currently initialized and ticking.</summary>
        public IReadOnlyList<string> ActiveModuleIds { get; }

        /// <summary>IDs of modules skipped because <c>IsEnabled</c> is false.</summary>
        public IReadOnlyList<string> DisabledModuleIds { get; }

        /// <summary>IDs of modules that threw during initialization or failed registration.</summary>
        public IReadOnlyList<string> FailedModuleIds { get; }

        /// <summary>Total number of active modules.</summary>
        public int ActiveCount => ActiveModuleIds.Count;

        /// <summary>Total number of disabled modules.</summary>
        public int DisabledCount => DisabledModuleIds.Count;

        /// <summary>Total number of failed modules.</summary>
        public int FailedCount => FailedModuleIds.Count;
    }
}
