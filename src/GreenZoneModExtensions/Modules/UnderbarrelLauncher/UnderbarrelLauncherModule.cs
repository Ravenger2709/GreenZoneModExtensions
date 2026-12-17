using System;
using GreenZone.ModExtensions.Contracts;

namespace GreenZone.ModExtensions.Modules.UnderbarrelLauncher
{
    /// <summary>
    /// Integral underbarrel grenade launcher feature module (<c>ModuleId = "underbarrel-launcher"</c>)
    /// for <c>GreenZoneModExtensions</c>. Implements firemode-key (<c>V</c>) switching between rifle and
    /// integral UBGL modes with full attachment/grenade preservation, anti-dupe guards, and disk crash-recovery.
    /// </summary>
    public sealed class UnderbarrelLauncherModule : IModFeatureModule
    {
        public const string Id = "underbarrel-launcher";

        private readonly bool _hostEnabled;
        private readonly Func<IPlayerWeaponInventoryAdapter> _adapterFactory;
        private readonly IClock _clock;

        private IModExtensionsHost _host;
        private UnderbarrelLauncherConfig _config;
        private RecoveryJournalStore _journalStore;
        private UnderbarrelLauncherCoordinator _coordinator;

        /// <summary>Production constructor used by <c>GreenZoneModExtensions</c> host discovery.</summary>
        public UnderbarrelLauncherModule(bool hostEnabled = true)
            : this(UnturnedPlayerWeaponInventoryAdapter.CreateDefault, new SystemClock(), hostEnabled)
        {
        }

        /// <summary>Testable constructor allowing deterministic adapter and clock injection.</summary>
        public UnderbarrelLauncherModule(
            Func<IPlayerWeaponInventoryAdapter> adapterFactory,
            IClock clock,
            bool hostEnabled = true)
        {
            _adapterFactory = adapterFactory ?? throw new ArgumentNullException(nameof(adapterFactory));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _hostEnabled = hostEnabled;
        }

        /// <inheritdoc />
        public string ModuleId => Id;

        /// <inheritdoc />
        public bool IsEnabled => _hostEnabled && (_config == null || _config.Enabled);

        /// <inheritdoc />
        public void Initialize(IModExtensionsHost host)
        {
            _host = host ?? throw new ArgumentNullException(nameof(host));

            try
            {
                var configStore = new UnderbarrelConfigStore(host.PluginDirectory);
                _config = configStore.LoadOrCreateDefault(msg => _host.LogWarning(ModuleId, msg));

                _journalStore = new RecoveryJournalStore(host.PluginDirectory);
                int pendingEntries = _journalStore.LoadFromDisk(msg => _host.LogWarning(ModuleId, msg));

                if (!_config.Enabled)
                {
                    _host.LogInfo(ModuleId, $"Module disabled in '{configStore.ConfigPath}'.");
                    return;
                }

                IPlayerWeaponInventoryAdapter adapter = _adapterFactory();
                _coordinator = new UnderbarrelLauncherCoordinator(
                    _config,
                    adapter,
                    _journalStore,
                    _clock,
                    msg => _host.LogInfo(ModuleId, msg),
                    msg => _host.LogWarning(ModuleId, msg),
                    (msg, ex) => _host.LogError(ModuleId, msg, ex));

                _coordinator.Start();
                _host.LogInfo(
                    ModuleId,
                    $"Initialized with {_coordinator.RegisteredPairCount} pair(s) from '{configStore.ConfigPath}' " +
                    $"(pendingRecoveryEntries={pendingEntries}).");
            }
            catch (Exception ex)
            {
                _host.LogError(ModuleId, "Failed to initialize UnderbarrelLauncherModule.", ex);
                throw;
            }
        }

        /// <inheritdoc />
        public void Shutdown()
        {
            if (_coordinator != null)
            {
                try
                {
                    _coordinator.Shutdown();
                }
                catch (Exception ex)
                {
                    _host?.LogError(ModuleId, "Error while shutting down UnderbarrelLauncherCoordinator.", ex);
                }
                finally
                {
                    _coordinator = null;
                }
            }
        }

        /// <inheritdoc />
        public void OnFixedTick(float deltaTime)
        {
            if (_coordinator == null || !IsEnabled)
            {
                return;
            }

            try
            {
                _coordinator.Tick();
            }
            catch (Exception ex)
            {
                _host?.LogError(ModuleId, "Unhandled exception during UnderbarrelLauncher OnFixedTick.", ex);
            }
        }
    }
}
