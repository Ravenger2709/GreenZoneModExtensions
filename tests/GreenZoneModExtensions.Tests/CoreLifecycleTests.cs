using System;
using System.Collections.Generic;
using GreenZone.ModExtensions.Configuration;
using GreenZone.ModExtensions.Contracts;
using GreenZone.ModExtensions.Core;

namespace GreenZone.ModExtensions.Tests
{
    internal static class CoreLifecycleTests
    {
        public static void RunAll()
        {
            TestConfigurationDefaultsAndModuleToggle();
            TestExactContractSignaturesCompileAndDefaultErrorParam();
            TestInitializeIsolatesExceptionsAndSkipsDisabledAndDuplicates();
            TestTickIsolatesExceptionsAndQuarantinesRepeatedlyFailingModule();
            TestShutdownRunsInReverseOrderAndIsolatesExceptions();
            TestReloadRebuildsModulesAndHandlesFactoryFailure();
        }

        private static void TestConfigurationDefaultsAndModuleToggle()
        {
            var cfg = new GreenZoneModExtensionsConfiguration();
            cfg.LoadDefaults();

            AssertEx.Require(cfg.EnableVehicleMultiWeapon, "EnableVehicleMultiWeapon must default to true");
            AssertEx.Require(cfg.EnableUnderbarrelLauncher, "EnableUnderbarrelLauncher must default to true");
            AssertEx.Require(cfg.EnableRetractableTurretHatch, "EnableRetractableTurretHatch must default to true");
            AssertEx.Require(!cfg.DebugLogging, "DebugLogging must default to false");
            AssertEx.Equal(0, cfg.DisabledModules.Count, "DisabledModules must default to empty");
            AssertEx.Require(cfg.IsModuleEnabled("vehicle-multi-weapon"), "vehicle-multi-weapon enabled by default");
            AssertEx.Require(cfg.IsModuleEnabled("underbarrel-launcher"), "underbarrel-launcher enabled by default");
            AssertEx.Require(cfg.IsModuleEnabled("retractable-turret-hatch"), "retractable-turret-hatch enabled by default");
            AssertEx.Require(!cfg.IsModuleEnabled("  "), "blank moduleId must not be enabled");

            var upgradedXmlCfg = new GreenZoneModExtensionsConfiguration();
            AssertEx.Require(
                upgradedXmlCfg.EnableRetractableTurretHatch,
                "EnableRetractableTurretHatch must default to true on fresh ctor for backward-compatible XML upgrades");

            cfg.EnableVehicleMultiWeapon = false;
            AssertEx.Require(!cfg.IsModuleEnabled("vehicle-multi-weapon"), "explicit false flag must disable vehicle-multi-weapon");
            cfg.EnableRetractableTurretHatch = false;
            AssertEx.Require(!cfg.IsModuleEnabled("retractable-turret-hatch"), "explicit false flag must disable retractable-turret-hatch");

            cfg.EnableVehicleMultiWeapon = true;
            cfg.EnableRetractableTurretHatch = true;
            cfg.DisabledModules = new List<string> { "  Vehicle-Multi-Weapon ", "", null, "vehicle-multi-weapon", "Retractable-Turret-Hatch" };
            cfg.Normalize();
            AssertEx.Equal(2, cfg.DisabledModules.Count, "Normalize must trim and deduplicate DisabledModules");
            AssertEx.Require(!cfg.IsModuleEnabled("vehicle-multi-weapon"), "DisabledModules must disable matching module case-insensitively");
            AssertEx.Require(!cfg.IsModuleEnabled("retractable-turret-hatch"), "DisabledModules must disable retractable-turret-hatch case-insensitively");
            AssertEx.Require(cfg.IsModuleEnabled("underbarrel-launcher"), "other modules must remain enabled");
        }

        private static void TestExactContractSignaturesCompileAndDefaultErrorParam()
        {
            IModExtensionsHost host = new RecordingHost("/tmp/contract-check");
            AssertEx.Equal("/tmp/contract-check", host.PluginDirectory, "IModExtensionsHost.PluginDirectory");
            host.LogInfo("m", "info");
            host.LogWarning("m", "warn");
            host.LogError("m", "err-default-null");
            host.LogError("m", "err-with-ex", new InvalidOperationException("boom"));

            var recording = (RecordingHost)host;
            AssertEx.Equal(1, recording.Infos.Count, "LogInfo recorded");
            AssertEx.Equal(1, recording.Warnings.Count, "LogWarning recorded");
            AssertEx.Equal(2, recording.Errors.Count, "LogError recorded both 2-arg and 3-arg calls");
            AssertEx.Require(recording.Errors[0].Exception == null, "default Exception parameter must be null");
            AssertEx.Require(recording.Errors[1].Exception != null, "explicit Exception parameter preserved");
        }

        private static void TestInitializeIsolatesExceptionsAndSkipsDisabledAndDuplicates()
        {
            var host = new RecordingHost("/tmp/fake");
            var manager = new ModuleLifecycleManager(host, maxConsecutiveTickErrors: 3);

            var failing = new TestModule("broken-init", enabled: true) { ThrowOnInit = true };
            var disabled = new TestModule("disabled-mod", enabled: false);
            var healthy = new TestModule("healthy-mod", enabled: true);
            var duplicate = new TestModule("HEALTHY-MOD", enabled: true);

            var result = manager.InitializeAll(new IModFeatureModule[] { null, failing, disabled, healthy, duplicate });

            AssertEx.Equal(1, result.ActiveCount, "exactly one healthy module must remain active");
            AssertEx.Equal("healthy-mod", result.ActiveModuleIds[0], "healthy module must be active");
            AssertEx.Equal(1, result.DisabledCount, "disabled module must be recorded");
            AssertEx.Equal("disabled-mod", result.DisabledModuleIds[0], "disabled module ID must match");
            AssertEx.Equal(2, result.FailedCount, "failing and duplicate modules must be counted as failed");
            AssertEx.Equal(1, failing.ShutdownCalls, "failed init must still attempt isolated cleanup Shutdown");
            AssertEx.Equal(0, disabled.InitCalls, "disabled module must never be initialized");
            AssertEx.Equal(1, healthy.InitCalls, "healthy module must be initialized despite prior failure");
            AssertEx.Equal(0, duplicate.InitCalls, "duplicate module ID must not be initialized");
            AssertEx.Require(host.Errors.Count >= 1, "init failure must be logged as error");
        }

        private static void TestTickIsolatesExceptionsAndQuarantinesRepeatedlyFailingModule()
        {
            var host = new RecordingHost("/tmp/fake");
            var manager = new ModuleLifecycleManager(host, maxConsecutiveTickErrors: 3);

            var flaky = new TestModule("flaky-mod", enabled: true) { RemainingTickFailures = 1 };
            var doomed = new TestModule("doomed-mod", enabled: true) { RemainingTickFailures = 10 };
            var steady = new TestModule("steady-mod", enabled: true);

            var tickOrder = new List<string>();
            flaky.OnTickCallback = () => tickOrder.Add("flaky");
            doomed.OnTickCallback = () => tickOrder.Add("doomed");
            steady.OnTickCallback = () => tickOrder.Add("steady");

            manager.InitializeAll(new IModFeatureModule[] { flaky, doomed, steady });

            // Tick 1: flaky fails once, doomed fails 1/3, steady runs cleanly.
            manager.TickAll(0.02f);
            AssertEx.Equal(1, steady.TickCalls, "steady module must tick even when earlier modules throw");
            AssertEx.Equal(3, manager.ActiveModuleIds.Count, "no module quarantined after single failure");

            // Tick 2: flaky recovers (resets streak), doomed fails 2/3, steady runs cleanly.
            manager.TickAll(0.02f);
            AssertEx.Equal(2, steady.TickCalls, "steady module must tick on tick 2");
            AssertEx.Equal(1, flaky.SuccessfulTicks, "flaky module must recover after transient error");

            // Tick 3: doomed hits 3/3 consecutive errors -> quarantined and shut down!
            manager.TickAll(0.02f);
            AssertEx.Equal(3, steady.TickCalls, "steady module must tick on tick 3");
            AssertEx.Equal(1, doomed.ShutdownCalls, "quarantined module must be shut down");
            AssertEx.Equal(2, manager.ActiveModuleIds.Count, "quarantined module must be removed from active list");

            // Tick 4: doomed no longer ticked; flaky and steady keep running in registration order!
            tickOrder.Clear();
            manager.TickAll(0.02f);
            AssertEx.Equal(2, tickOrder.Count, "only active modules should tick after quarantine");
            AssertEx.Equal("flaky", tickOrder[0], "modules must tick in registration order");
            AssertEx.Equal("steady", tickOrder[1], "modules must tick in registration order");
        }

        private static void TestShutdownRunsInReverseOrderAndIsolatesExceptions()
        {
            var host = new RecordingHost("/tmp/fake");
            var manager = new ModuleLifecycleManager(host);
            var order = new List<string>();

            var first = new TestModule("first", enabled: true) { OnShutdownCallback = () => order.Add("first") };
            var second = new TestModule("second", enabled: true)
            {
                ThrowOnShutdown = true,
                OnShutdownCallback = () => order.Add("second")
            };
            var third = new TestModule("third", enabled: true) { OnShutdownCallback = () => order.Add("third") };

            manager.InitializeAll(new IModFeatureModule[] { first, second, third });
            manager.ShutdownAll();

            AssertEx.Equal(3, order.Count, "all three modules must receive Shutdown despite middle exception");
            AssertEx.Equal("third", order[0], "shutdown must proceed in reverse registration order");
            AssertEx.Equal("second", order[1], "shutdown must proceed in reverse registration order");
            AssertEx.Equal("first", order[2], "shutdown must proceed in reverse registration order");
            AssertEx.Equal(0, manager.ActiveModuleIds.Count, "active modules must be cleared after ShutdownAll");
        }

        private static void TestReloadRebuildsModulesAndHandlesFactoryFailure()
        {
            var host = new RecordingHost("/tmp/fake");
            var manager = new ModuleLifecycleManager(host);

            var v1 = new TestModule("vehicle-multi-weapon", enabled: true);
            manager.InitializeAll(new IModFeatureModule[] { v1 });
            AssertEx.Equal(1, v1.InitCalls, "v1 initialized");

            var v2 = new TestModule("vehicle-multi-weapon", enabled: true);
            var v2Extra = new TestModule("underbarrel-launcher", enabled: true);
            var reloadResult = manager.Reload(() => new IModFeatureModule[] { v2, v2Extra });

            AssertEx.Equal(1, v1.ShutdownCalls, "v1 must be shut down on reload");
            AssertEx.Equal(2, reloadResult.ActiveCount, "reloaded modules must both be active");
            AssertEx.Equal(1, v2.InitCalls, "v2 initialized");
            AssertEx.Equal(1, v2Extra.InitCalls, "v2Extra initialized");

            var failedReload = manager.Reload(() => throw new InvalidOperationException("boom"));
            AssertEx.Equal(0, failedReload.ActiveCount, "failed factory must leave zero active modules");
            AssertEx.Equal(1, failedReload.FailedCount, "failed factory must be reported");
            AssertEx.Equal(1, v2.ShutdownCalls, "previous modules must be shut down before factory call");
            AssertEx.Equal(1, v2Extra.ShutdownCalls, "previous modules must be shut down before factory call");
        }

        private sealed class TestModule : IModFeatureModule
        {
            public TestModule(string moduleId, bool enabled)
            {
                ModuleId = moduleId;
                IsEnabled = enabled;
            }

            public string ModuleId { get; }

            public bool IsEnabled { get; }

            public bool ThrowOnInit { get; set; }

            public bool ThrowOnShutdown { get; set; }

            public int RemainingTickFailures { get; set; }

            public int InitCalls { get; private set; }

            public int ShutdownCalls { get; private set; }

            public int TickCalls { get; private set; }

            public int SuccessfulTicks { get; private set; }

            public Action OnTickCallback { get; set; }

            public Action OnShutdownCallback { get; set; }

            public void Initialize(IModExtensionsHost host)
            {
                InitCalls++;
                if (ThrowOnInit)
                {
                    throw new InvalidOperationException("init failure");
                }
            }

            public void Shutdown()
            {
                ShutdownCalls++;
                OnShutdownCallback?.Invoke();
                if (ThrowOnShutdown)
                {
                    throw new InvalidOperationException("shutdown failure");
                }
            }

            public void OnFixedTick(float deltaTime)
            {
                TickCalls++;
                OnTickCallback?.Invoke();
                if (RemainingTickFailures > 0)
                {
                    RemainingTickFailures--;
                    throw new InvalidOperationException("tick failure");
                }

                SuccessfulTicks++;
            }
        }
    }
}
