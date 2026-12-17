using System;

namespace GreenZone.ModExtensions.Contracts
{
    // Test-only compile-time shim matching worker 1's canonical host contract 1-for-1.
    // Never duplicated under src/.
    public interface IModFeatureModule
    {
        string ModuleId { get; }
        bool IsEnabled { get; }
        void Initialize(IModExtensionsHost host);
        void Shutdown();
        void OnFixedTick(float deltaTime);
    }

    public interface IModExtensionsHost
    {
        string PluginDirectory { get; }
        void LogInfo(string moduleId, string message);
        void LogWarning(string moduleId, string message);
        void LogError(string moduleId, string message, Exception ex = null);
    }
}

namespace GreenZone.ModExtensions.Modules.UnderbarrelLauncher
{
    // Portable test shim so UnderbarrelLauncherModule.cs compiles cleanly on net8.0 without Unity/Unturned DLLs.
    internal static class UnturnedPlayerWeaponInventoryAdapter
    {
        public static IPlayerWeaponInventoryAdapter CreateDefault()
        {
            throw new NotSupportedException("Production Unturned adapter is not available in portable unit tests.");
        }
    }
}
