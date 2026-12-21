namespace LegionMarshal.Core.Services;

/// <summary>A keyboard shortcut such as Ctrl+Shift+F12, stored in config.json as that text.</summary>
public sealed record Hotkey(bool Ctrl, bool Alt, bool Shift, bool Win, Keys Key)
{
    /// <summary>G-Helper's shortcut.</summary>
    public static readonly Hotkey Default = new(true, false, true, false, Keys.F12);

    public static bool IsModifier(Keys key) => key is Keys.ControlKey or Keys.LControlKey or Keys.RControlKey
        or Keys.ShiftKey or Keys.LShiftKey or Keys.RShiftKey or Keys.Menu or Keys.LMenu or Keys.RMenu or Keys.LWin or Keys.RWin;

    /// <summary>
    /// A global shortcut takes the key away from every other program, so it needs Ctrl, Alt or Win. Shift alone is
    /// typing, and plain F1-F12 are in use everywhere; F13-F24 exist only on special keys.
    /// </summary>
    public bool IsValid => Key != Keys.None && !IsModifier(Key) && Enum.IsDefined(Key) && (Ctrl || Alt || Win || Key is >= Keys.F13 and <= Keys.F24);

    public override string ToString() =>
        (Ctrl ? "Ctrl+" : "") + (Alt ? "Alt+" : "") + (Shift ? "Shift+" : "") + (Win ? "Win+" : "") + KeyName(Key);

    /// <summary>Null if the text is no valid shortcut.</summary>
    public static Hotkey? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        bool Has(string name) => parts[..^1].Contains(name, StringComparer.OrdinalIgnoreCase);
        if (parts[..^1].Any(p => !new[] { "Ctrl", "Alt", "Shift", "Win" }.Contains(p, StringComparer.OrdinalIgnoreCase))) return null;

        var name = parts[^1];
        if (name.Length == 1 && char.IsAsciiDigit(name[0])) name = "D" + name;
        if (!Enum.TryParse<Keys>(name, ignoreCase: true, out var key)) return null;
        var hotkey = new Hotkey(Has("Ctrl"), Has("Alt"), Has("Shift"), Has("Win"), key);
        return hotkey.IsValid ? hotkey : null;
    }

    private static string KeyName(Keys key) => key is >= Keys.D0 and <= Keys.D9 ? ((char)('0' + (key - Keys.D0))).ToString() : key.ToString();
}
