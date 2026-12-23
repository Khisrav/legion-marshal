using System.Reflection;

namespace LegionMarshal.Core;

public static class AppInfo
{
    public const string Name = "Legion Marshal";

    public const string RepositoryUrl = "https://github.com/Khisrav/legion-marshal";

    public const string Disclaimer =
        "Legion Marshal is an independent, community project. It is not affiliated with, endorsed by, " +
        "or supported by Lenovo. \"Lenovo\" and \"Legion\" are trademarks of Lenovo.";

    public static Version Version { get; } =
        Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0, 0);

    public static string VersionString => $"v{Version.Major}.{Version.Minor}.{Version.Build}";

    public static string ExecutablePath => Environment.ProcessPath ?? string.Empty;
}
