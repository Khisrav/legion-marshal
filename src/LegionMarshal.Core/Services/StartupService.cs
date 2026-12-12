// Adapted from G-Helper (https://github.com/seerge/g-helper, app/Helpers/Startup.cs), GPL-3.0.
using System.Security.Principal;
using LegionMarshal.Core.Logging;
using Microsoft.Win32.TaskScheduler;

namespace LegionMarshal.Core.Services;

/// <summary>Autostart through Task Scheduler: elevated, at logon, like G-Helper. No UAC prompt at logon.</summary>
public sealed class StartupService
{
    public const string AutostartArgument = "--autostart";

    private const string TaskNamePrefix = "LegionMarshal";

    private static string UserTaskName => $"{TaskNamePrefix}_{WindowsIdentity.GetCurrent().User?.Value}";

    private static string ExePath => AppInfo.ExecutablePath.Trim();

    public bool IsScheduled()
    {
        try
        {
            using var ts = new TaskService();
            return ts.GetTask(UserTaskName) is not null;
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Can't read startup task: " + ex.Message);
            return false;
        }
    }

    /// <summary>Points an existing task at this exe if the app was moved. Does nothing if autostart is off.</summary>
    public void StartupCheck()
    {
        try
        {
            using var ts = new TaskService();
            var task = ts.GetTask(UserTaskName);
            if (task is null) return;

            var action = task.Definition.Actions.OfType<ExecAction>().FirstOrDefault();
            if (action is null || !string.Equals(action.Path?.Trim('"'), ExePath, StringComparison.OrdinalIgnoreCase))
            {
                Logger.WriteLine($"Startup task points to '{action?.Path}', rescheduling to '{ExePath}'");
                Unschedule();
                Schedule();
            }
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Startup check failed: " + ex.Message);
        }
    }

    public bool Schedule()
    {
        try
        {
            var user = WindowsIdentity.GetCurrent().Name;
            using var td = TaskService.Instance.NewTask();
            td.RegistrationInfo.Description = "Legion Marshal autostart";
            td.Triggers.Add(new LogonTrigger { UserId = user, Delay = TimeSpan.FromSeconds(1) });
            td.Triggers.Add(new SessionStateChangeTrigger
            {
                StateChange = TaskSessionStateChangeType.ConsoleConnect,
                UserId = user,
                Delay = TimeSpan.FromSeconds(1),
            });
            td.Actions.Add(new ExecAction(ExePath, AutostartArgument, Path.GetDirectoryName(ExePath)));
            td.Principal.UserId = user;
            td.Principal.LogonType = TaskLogonType.InteractiveToken;
            td.Principal.RunLevel = TaskRunLevel.Highest;
            td.Settings.StopIfGoingOnBatteries = false;
            td.Settings.DisallowStartIfOnBatteries = false;
            td.Settings.ExecutionTimeLimit = TimeSpan.Zero;
            td.Settings.MultipleInstances = TaskInstancesPolicy.IgnoreNew;

            TaskService.Instance.RootFolder.RegisterTaskDefinition(UserTaskName, td);
            Logger.WriteLine($"Startup task scheduled: {UserTaskName} -> {ExePath}");
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error("Can't create startup task", ex);
            return false;
        }
    }

    public bool Unschedule()
    {
        try
        {
            using var ts = new TaskService();
            if (ts.GetTask(UserTaskName) is not null)
                ts.RootFolder.DeleteTask(UserTaskName);
            Logger.WriteLine($"Startup task removed: {UserTaskName}");
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error("Can't remove startup task", ex);
            return false;
        }
    }

    /// <summary>Other autostart tasks that would launch competing tools (for diagnostics).</summary>
    public IReadOnlyList<string> FindOtherLegionTasks()
    {
        try
        {
            using var ts = new TaskService();
            return ts.RootFolder.AllTasks
                .Where(t => t.Name.Contains("Legion", StringComparison.OrdinalIgnoreCase) && !t.Name.StartsWith(TaskNamePrefix, StringComparison.Ordinal))
                .Select(t => $"{t.Path} (enabled={t.Enabled})")
                .ToList();
        }
        catch (Exception ex)
        {
            return [$"<error: {ex.Message}>"];
        }
    }
}
