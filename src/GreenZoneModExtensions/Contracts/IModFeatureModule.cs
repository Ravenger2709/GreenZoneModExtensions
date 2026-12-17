namespace GreenZone.ModExtensions.Contracts
{
    /// <summary>
    /// Contract implemented by every feature module hosted by <c>GreenZoneModExtensions</c>.
    /// </summary>
    public interface IModFeatureModule
    {
        /// <summary>Stable unique identifier of the module (e.g. <c>vehicle-multi-weapon</c>).</summary>
        string ModuleId { get; }

        /// <summary>Indicates whether the module is enabled for the current runtime session.</summary>
        bool IsEnabled { get; }

        /// <summary>Initializes the module, loads its configuration/state, and subscribes to events.</summary>
        void Initialize(IModExtensionsHost host);

        /// <summary>Flushes state, unsubscribes all events, and releases module resources.</summary>
        void Shutdown();

        /// <summary>Executes fixed-timestep module logic isolated from other modules.</summary>
        void OnFixedTick(float deltaTime);
    }
}
