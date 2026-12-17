using System;

namespace GreenZone.ModExtensions.Contracts
{
    /// <summary>
    /// Host services exposed by the plugin core to registered feature modules.
    /// </summary>
    public interface IModExtensionsHost
    {
        /// <summary>Absolute filesystem directory owned by the plugin for module configs and data.</summary>
        string PluginDirectory { get; }

        /// <summary>Writes an informational log entry scoped to <paramref name="moduleId"/>.</summary>
        void LogInfo(string moduleId, string message);

        /// <summary>Writes a warning log entry scoped to <paramref name="moduleId"/>.</summary>
        void LogWarning(string moduleId, string message);

        /// <summary>Writes an error log entry scoped to <paramref name="moduleId"/> with an optional exception.</summary>
        void LogError(string moduleId, string message, Exception ex = null);
    }
}
