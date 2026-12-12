using System.Collections.Concurrent;
using System.Reflection;

namespace LegionMarshal.App.Resources;

/// <summary>Embedded images. Section/button icons are Icons8 images taken from G-Helper (see NOTICE).</summary>
internal static class AppResources
{
    private static readonly Assembly Assembly = typeof(AppResources).Assembly;
    private static readonly ConcurrentDictionary<string, Bitmap> Cache = new();

    public static Bitmap Image(string name) => Cache.GetOrAdd(name, n =>
    {
        using var stream = Assembly.GetManifestResourceStream($"Icons.{n}.png")
                           ?? throw new InvalidOperationException($"Missing embedded icon {n}");
        return new Bitmap(stream);
    });

    public static Icon AppIcon(int size = 32)
    {
        using var stream = Assembly.GetManifestResourceStream("app.ico")
                           ?? throw new InvalidOperationException("Missing app.ico");
        return new Icon(stream, size, size);
    }

    // Main window
    public static Bitmap Silent => Image("silent-48");
    public static Bitmap Balanced => Image("balanced-48");
    public static Bitmap Turbo => Image("turbo-48");
    public static Bitmap Fans => Image("fans-48");
    public static Bitmap Eco => Image("eco-48");
    public static Bitmap Standard => Image("standard-48");
    public static Bitmap Optimized => Image("optimized-48");
    public static Bitmap Ultimate => Image("ultimate-48");
    public static Bitmap Gauge => Image("gauge-32");
    public static Bitmap Gpu => Image("gpu-32");
    public static Bitmap Screen => Image("screen-32");
    public static Bitmap Keyboard => Image("keyboard-32");
    public static Bitmap Battery => Image("battery-32");
    public static Bitmap Settings => Image("settings-32");
    public static Bitmap Quit => Image("quit-32");
    public static Bitmap Help => Image("help-32");
    public static Bitmap Log => Image("log-32");
    public static Bitmap Search => Image("search-32");

    // Fans + Power window
    public static Bitmap Fan => Image("fan-32");
    public static Bitmap Cpu => Image("cpu-32");
    public static Bitmap Temperature => Image("temp-32");
    public static Bitmap Voltage => Image("voltage-32");
}
