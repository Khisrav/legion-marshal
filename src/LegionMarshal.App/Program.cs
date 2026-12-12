using System.Runtime.InteropServices;
using System.Security.Principal;
using LegionMarshal.App.Forms;
using LegionMarshal.Core;
using LegionMarshal.Core.Boot;
using LegionMarshal.Core.Config;
using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Services;

namespace LegionMarshal.App;

internal static class Program
{
    private const string MutexName = @"Local\LegionMarshal.SingleInstance";
    private const string ShowEventName = @"Local\LegionMarshal.Show";

    [STAThread]
    private static int Main(string[] args)
    {
        var diag = args.Any(a => a.Equals("--diag", StringComparison.OrdinalIgnoreCase));

        Logger.WriteLine($"----- {AppInfo.Name} {AppInfo.VersionString} starting (args: {string.Join(' ', args)}, elevated: {IsElevated()}) -----");
        AppConfig.Load();
        InstallCrashHandlers();
        ApplicationConfiguration.Initialize();

        var renderIndex = Array.FindIndex(args, a => a.Equals("--render-ui", StringComparison.OrdinalIgnoreCase));
        if (renderIndex >= 0 && renderIndex + 1 < args.Length)
            return RunHeadless(args, () => RenderUiAsync(args[renderIndex + 1], args.Contains("--render-all")));

        return diag ? RunHeadless(args, DiagnosticsAsync) : RunTray(args);
    }

    private static int RunTray(string[] args)
    {
        using var mutex = new Mutex(true, MutexName, out var createdNew);
        if (!createdNew)
        {
            Logger.WriteLine("Already running: asking the first instance to show its window");
            try
            {
                using var show = EventWaitHandle.OpenExisting(ShowEventName);
                show.Set();
            }
            catch (Exception ex)
            {
                Logger.WriteLine("Couldn't signal the running instance: " + ex.Message);
            }
            return 0;
        }

        // Creating the first control installs the WinForms SynchronizationContext LLT's listeners need.
        var form = new MainForm();

        try
        {
            CoreHost.Initialize(args);
        }
        catch (Exception ex)
        {
            Logger.Error("Fatal: LLT library failed to start", ex);
            MessageBox.Show($"{AppInfo.Name} couldn't start its hardware layer:\n\n{ex.Message}\n\nDetails are in {Paths.LogFile}",
                AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }

        using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        var wait = ThreadPool.RegisterWaitForSingleObject(showEvent, (_, _) =>
        {
            if (!form.IsDisposed) form.BeginInvoke(form.ShowDocked);
        }, null, Timeout.Infinite, executeOnlyOnce: false);

        var autostart = args.Any(a => a.Equals(StartupService.AutostartArgument, StringComparison.OrdinalIgnoreCase));
        Application.Run(new TrayContext(form, autostart));

        wait.Unregister(null);
        Logger.WriteLine("Exited normally");
        return 0;
    }

    /// <summary>
    /// Command-line modes (--diag, --render-ui): boot the library, run one job, print the result and exit.
    /// Runs inside a message loop because LLT's listeners create windows and hooks on this thread.
    /// </summary>
    private static int RunHeadless(string[] args, Func<Task<string>> job)
    {
        AttachConsole(-1);
        using var marshal = new Control();
        marshal.CreateControl();

        var exitCode = 0;
        var ctx = new ApplicationContext();

        marshal.BeginInvoke(async () =>
        {
            try
            {
                CoreHost.Initialize(args);
                await CoreHost.Capabilities.RefreshAsync();
                var result = await job();
                Console.WriteLine();
                Console.WriteLine($"{AppInfo.Name}: {result}");
            }
            catch (Exception ex)
            {
                exitCode = 1;
                Logger.Error("Command-line mode", ex);
                Console.WriteLine($"{AppInfo.Name}: failed: {ex.Message}");
            }
            finally
            {
                ctx.ExitThread();
            }
        });

        Application.Run(ctx);
        return exitCode;
    }

    private static async Task<string> DiagnosticsAsync() =>
        "diagnostics written to " + await CoreHost.Diagnostics.WriteReportAsync();

    /// <summary>
    /// Developer aid: draws the main window into a PNG without it ever being visible (opacity 0),
    /// so layout can be checked without a screen. --render-all shows every section regardless of support.
    /// </summary>
    private static async Task<string> RenderUiAsync(string path, bool allSections)
    {
        var snap = CoreHost.Capabilities.Current;
        if (allSections)
        {
            snap = new Core.Hardware.CapabilitySnapshot
            {
                IsLenovoGamingDevice = true,
                Device = snap.Device,
                Supported = Enum.GetValues<Core.Hardware.Capability>().ToDictionary(c => c, _ => true),
                Errors = new Dictionary<Core.Hardware.Capability, string>(),
            };
        }

        using var form = new MainForm { Opacity = 0, PreviewMode = allSections };
        form.ApplyCapabilities(snap);
        if (allSections) form.ApplyPreviewState();
        else await form.InitializeStateAsync();
        form.Show();
        await Task.Delay(allSections ? 300 : 1500);

        Save(form, path);
        var result = $"main window ({form.Width}x{form.Height}) rendered to {path}";

        if (allSections)
        {
            var extra = form.CreateExtraForRender();
            extra.Opacity = 0;
            extra.ApplyPreviewState();
            extra.Show();
            await Task.Delay(300);
            var extraPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,
                Path.GetFileNameWithoutExtension(path) + "-extra" + Path.GetExtension(path));
            Save(extra, extraPath);
            result += $", Extra window ({extra.Width}x{extra.Height}) to {extraPath}";
            extra.Hide();

            var fans = form.CreateFansForRender();
            fans.Opacity = 0;
            fans.ApplyPreviewState(Core.Fans.PowerLimits.Parse(Core.Fans.SampleData.Legion16Iax10Capabilities), Core.Fans.SampleData.Legion16Iax10Fans);
            fans.Show();
            await Task.Delay(500);
            var fansPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,
                Path.GetFileNameWithoutExtension(path) + "-fans" + Path.GetExtension(path));
            Save(fans, fansPath);
            result += $", Fans window ({fans.Width}x{fans.Height}) to {fansPath}";

            // Phase 3 tabs of the same window.
            foreach (var (tab, suffix) in new[] { (1, "-fans-gpu"), (2, "-fans-uv") })
            {
                fans.ShowTab(tab);
                await Task.Delay(300);
                var tabPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,
                    Path.GetFileNameWithoutExtension(path) + suffix + Path.GetExtension(path));
                Save(fans, tabPath);
                result += $", {suffix.TrimStart('-')} tab to {tabPath}";
            }
        }

        return result;

        static void Save(Form f, string file)
        {
            using var bitmap = new Bitmap(f.Width, f.Height);
            f.DrawToBitmap(bitmap, new Rectangle(Point.Empty, f.Size));
            bitmap.Save(file, System.Drawing.Imaging.ImageFormat.Png);
        }
    }

    private static void InstallCrashHandlers()
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Logger.Error("Unhandled UI exception", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Logger.WriteLine($"FATAL unhandled exception (terminating={e.IsTerminating}): {e.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Logger.Error("Unobserved task exception", e.Exception);
            e.SetObserved();
        };
    }

    private static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);
}
