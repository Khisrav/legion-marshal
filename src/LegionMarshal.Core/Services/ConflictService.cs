using System.Diagnostics;
using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Util;
using LenovoLegionToolkit.Lib;
using LenovoLegionToolkit.Lib.SoftwareDisabler;

namespace LegionMarshal.Core.Services;

public enum ConflictingApp
{
    LenovoVantage,
    LegionSpace,
    LegionZone,
    LenovoHotkeys,
    LegionToolkit,
}

public enum ConflictState
{
    NotInstalled,
    Disabled,
    Running,
}

public sealed record ConflictStatus(ConflictingApp App, string Name, ConflictState State, bool CanDisable);

/// <summary>
/// Lenovo Vantage, Legion Space, Legion Zone and Lenovo Hotkeys drive the same WMI interface
/// and fight with us over power modes and fan tables. LLT's SoftwareDisabler stops their services,
/// scheduled tasks and processes (reversible with <see cref="EnableAsync"/>).
/// Lenovo Legion Toolkit itself can't be disabled from here: the user quits it.
/// </summary>
public sealed class ConflictService
{
    private static readonly string[] LltProcessNames = ["Lenovo Legion Toolkit", "LenovoLegionToolkit"];

    public static string DisplayName(ConflictingApp app) => app switch
    {
        ConflictingApp.LenovoVantage => "Lenovo Vantage",
        ConflictingApp.LegionSpace => "Legion Space",
        ConflictingApp.LegionZone => "Legion Zone",
        ConflictingApp.LenovoHotkeys => "Lenovo Hotkeys",
        ConflictingApp.LegionToolkit => "Lenovo Legion Toolkit",
        _ => app.ToString(),
    };

    public async Task<IReadOnlyList<ConflictStatus>> GetStatusAsync()
    {
        var list = new List<ConflictStatus>();

        foreach (var app in Enum.GetValues<ConflictingApp>())
        {
            ConflictState state;
            if (app == ConflictingApp.LegionToolkit)
            {
                state = IsLltRunning() ? ConflictState.Running : ConflictState.NotInstalled;
            }
            else
            {
                var disabler = GetDisabler(app);
                var status = await AsyncHelpers.TryAsync($"SoftwareStatus {app}", disabler.GetStatusAsync, SoftwareStatus.NotFound,
                    TimeSpan.FromSeconds(10)).ConfigureAwait(false);
                state = status switch
                {
                    SoftwareStatus.Enabled => ConflictState.Running,
                    SoftwareStatus.Disabled => ConflictState.Disabled,
                    _ => ConflictState.NotInstalled,
                };
            }

            list.Add(new ConflictStatus(app, DisplayName(app), state, app != ConflictingApp.LegionToolkit));
        }

        Logger.WriteLine("Conflicting software: " + string.Join(", ", list.Select(c => $"{c.Name}={c.State}")));
        return list;
    }

    public async Task DisableAsync(ConflictingApp app)
    {
        if (app == ConflictingApp.LegionToolkit) throw new InvalidOperationException("Quit Lenovo Legion Toolkit manually.");
        Logger.WriteLine($"Disabling {DisplayName(app)} (services, scheduled tasks, processes)...");
        await GetDisabler(app).DisableAsync().ConfigureAwait(false);
        Logger.WriteLine($"Disabled {DisplayName(app)}");
    }

    public async Task EnableAsync(ConflictingApp app)
    {
        if (app == ConflictingApp.LegionToolkit) return;
        Logger.WriteLine($"Re-enabling {DisplayName(app)}...");
        await GetDisabler(app).EnableAsync().ConfigureAwait(false);
        Logger.WriteLine($"Re-enabled {DisplayName(app)}");
    }

    private static AbstractSoftwareDisabler GetDisabler(ConflictingApp app) => app switch
    {
        ConflictingApp.LenovoVantage => IoCContainer.Resolve<VantageDisabler>(),
        ConflictingApp.LegionSpace => IoCContainer.Resolve<LegionSpaceDisabler>(),
        ConflictingApp.LegionZone => IoCContainer.Resolve<LegionZoneDisabler>(),
        ConflictingApp.LenovoHotkeys => IoCContainer.Resolve<FnKeysDisabler>(),
        _ => throw new ArgumentOutOfRangeException(nameof(app)),
    };

    private static bool IsLltRunning()
    {
        foreach (var name in LltProcessNames)
        {
            var processes = Process.GetProcessesByName(name);
            var found = processes.Length > 0;
            foreach (var p in processes) p.Dispose();
            if (found) return true;
        }
        return false;
    }
}
