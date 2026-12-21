using Autofac;
using LegionMarshal.Core.Config;
using LegionMarshal.Core.Diagnostics;
using LegionMarshal.Core.Hardware;
using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Services;
using LenovoLegionToolkit.Lib;
using LenovoLegionToolkit.Lib.Utils;

namespace LegionMarshal.Core.Boot;

/// <summary>
/// Boots the LLT library the way LLT's own app does (Autofac IoCContainer + Lib.IoCModule),
/// plus our services, and is the UI's only entry point into Core.
/// </summary>
public static class CoreHost
{
    // LLT command-line flags we pass through to the library (see LLT's AppFlags).
    private static readonly string[] LltFlags =
    [
        "--trace", "--debug", "--skip-compat-check", "--force-disable-rgbkb", "--force-disable-spectrumkb",
        "--force-disable-lenovolighting", "--experimental-gpu-working-mode",
    ];

    public static bool IsInitialized { get; private set; }

    public static CapabilityService Capabilities => Resolve<CapabilityService>();
    public static ConflictService Conflicts => Resolve<ConflictService>();
    public static StartupService Startup => Resolve<StartupService>();
    public static DiagnosticsService Diagnostics => Resolve<DiagnosticsService>();
    public static PowerSourceService PowerSource => Resolve<PowerSourceService>();
    public static PowerModeService PowerModes => Resolve<PowerModeService>();
    public static GpuModeService GpuModes => Resolve<GpuModeService>();
    public static ScreenService Screen => Resolve<ScreenService>();
    public static BatteryService Battery => Resolve<BatteryService>();
    public static SensorService Sensors => Resolve<SensorService>();
    public static TogglesService Toggles => Resolve<TogglesService>();
    public static Fans.FanControlService Fans => Resolve<Fans.FanControlService>();
    public static Fans.FanProbeService Probes => Resolve<Fans.FanProbeService>();
    public static Tuning.UndervoltService Undervolt => Resolve<Tuning.UndervoltService>();
    public static Tuning.GpuTuningService GpuTuning => Resolve<Tuning.GpuTuningService>();
    public static OpenKeyService OpenKey => Resolve<OpenKeyService>();

    public static Automation.AutomationService Automations => Resolve<Automation.AutomationService>();
    public static Lighting.LightingService Lighting => Resolve<Lighting.LightingService>();

    /// <summary>
    /// Must be called on the UI thread, after a WindowsFormsSynchronizationContext exists:
    /// LLT listeners start during container build and create windows/hooks on the calling thread.
    /// Touches no hardware settings; the auto-started LLT listeners only subscribe to events.
    /// </summary>
    public static void Initialize(string[] args)
    {
        if (IsInitialized) return;

        var context = SynchronizationContext.Current
                      ?? throw new InvalidOperationException("CoreHost.Initialize needs the UI SynchronizationContext.");

        Paths.EnsureCreated();

        // PATCH-001: keep LLT's settings/logs out of an installed LLT's folder. Must happen first.
        Folders.AppDataOverride = Paths.LltDataDir;

        var lltArgs = args.Where(a => LltFlags.Contains(a, StringComparer.OrdinalIgnoreCase)).ToList();
        if (AppConfig.Is("llt_trace") && !lltArgs.Contains("--trace")) lltArgs.Add("--trace");
        AppFlags.Initialize(lltArgs);
        Log.Instance.IsTraceEnabled = AppFlags.Instance.IsTraceEnabled;

        Logger.WriteLine($"LLT library data: {Folders.AppData}, trace={Log.Instance.IsTraceEnabled}");

        IoCContainer.Initialize(
            new LenovoLegionToolkit.Lib.IoCModule(),
            new CoreModule(new MainThreadDispatcher(context)));

        IsInitialized = true;
        Logger.WriteLine("LLT container initialised");
    }

    private static T Resolve<T>() where T : notnull => IoCContainer.Resolve<T>();

    private sealed class CoreModule(MainThreadDispatcher dispatcher) : Module
    {
        protected override void Load(ContainerBuilder builder)
        {
            // Services LLT's WPF app normally provides.
            builder.RegisterInstance(dispatcher).As<IMainThreadDispatcher>().SingleInstance();
            builder.RegisterType<NullScreenCapture>().As<LenovoLegionToolkit.Lib.Controllers.SpectrumKeyboardBacklightController.IScreenCapture>().SingleInstance();

            builder.RegisterType<CapabilityService>().AsSelf().SingleInstance();
            builder.RegisterType<ConflictService>().AsSelf().SingleInstance();
            builder.RegisterType<StartupService>().AsSelf().SingleInstance();
            builder.RegisterType<DiagnosticsService>().AsSelf().SingleInstance();

            // Phase 1. PowerModeService and ScreenService subscribe to LLT listeners when first resolved.
            builder.RegisterType<PowerSourceService>().AsSelf().SingleInstance();
            builder.RegisterType<PowerModeService>().AsSelf().SingleInstance();
            builder.RegisterType<GpuModeService>().AsSelf().SingleInstance();
            builder.RegisterType<ScreenService>().AsSelf().SingleInstance();
            builder.RegisterType<BatteryService>().AsSelf().SingleInstance();
            builder.RegisterType<SensorService>().AsSelf().SingleInstance();
            builder.RegisterType<TogglesService>().AsSelf().SingleInstance();
            builder.RegisterType<OpenKeyService>().AsSelf().SingleInstance();

            // Phase 2.
            builder.RegisterType<Fans.FanControlService>().AsSelf().SingleInstance();
            builder.RegisterType<Fans.FanProbeService>().AsSelf().SingleInstance();

            // Phase 3. Both subscribe to mode changes, resume and AC changes when first resolved; they write nothing
            // before StartupAsync and nothing at all until the user ticks an Apply box.
            builder.RegisterType<Tuning.UndervoltService>().AsSelf().SingleInstance();
            builder.RegisterType<Tuning.GpuTuningService>().AsSelf().SingleInstance();

            // Phase 4. Reacts to nothing before StartAsync; listens for games only while a game rule is set.
            builder.RegisterType<Automation.GameDetectionService>().AsSelf().SingleInstance();
            builder.RegisterType<Automation.AutomationService>().AsSelf().SingleInstance();

            // Phase 5. Reads when asked; writes on a user change or while an "off on battery / asleep" option is on.
            builder.RegisterType<Lighting.LightingService>().AsSelf().SingleInstance();
        }
    }
}
