using System.Runtime.InteropServices;
using LegionMarshal.Core.Config;
using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Services;

namespace LegionMarshal.App;

/// <summary>
/// The shortcut that opens the window from anywhere (config open_hotkey, default Ctrl+Shift+F12 like G-Helper).
/// Changed in the Extra window; no firmware support needed. UI thread only.
/// </summary>
internal sealed class GlobalHotkey : NativeWindow, IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint ModAlt = 0x0001, ModControl = 0x0002, ModShift = 0x0004, ModWin = 0x0008, ModNoRepeat = 0x4000;
    private const int Id = 1;

    private readonly Action _onPressed;
    private bool _registered;

    public Hotkey Current { get; private set; }

    public GlobalHotkey(Action onPressed)
    {
        _onPressed = onPressed;
        CreateHandle(new CreateParams());
        Current = Hotkey.Parse(AppConfig.GetString(ConfigKeys.OpenHotkey)) ?? Hotkey.Default;
        Register(Current);
    }

    /// <summary>Switches to another shortcut and saves it. False if another program owns it: the old one stays.</summary>
    public bool TryChange(Hotkey hotkey)
    {
        Suspend();
        if (!Register(hotkey))
        {
            Register(Current);
            return false;
        }
        Current = hotkey;
        AppConfig.Set(ConfigKeys.OpenHotkey, hotkey.ToString());
        Logger.WriteLine($"Open shortcut set: {hotkey}");
        return true;
    }

    /// <summary>While a new shortcut is being typed: pressing the current one must reach the Extra window, not hide it.</summary>
    public void Suspend()
    {
        if (_registered) UnregisterHotKey(Handle, Id);
        _registered = false;
    }

    public void Resume()
    {
        if (!_registered) Register(Current);
    }

    private bool Register(Hotkey h)
    {
        var modifiers = ModNoRepeat | (h.Ctrl ? ModControl : 0) | (h.Alt ? ModAlt : 0) | (h.Shift ? ModShift : 0) | (h.Win ? ModWin : 0);
        _registered = RegisterHotKey(Handle, Id, modifiers, (uint)h.Key);
        if (!_registered) Logger.WriteLine($"{h} is taken by Windows or another program (error {Marshal.GetLastWin32Error()})");
        return _registered;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && m.WParam == Id) _onPressed();
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (Handle == IntPtr.Zero) return;
        Suspend();
        DestroyHandle();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
