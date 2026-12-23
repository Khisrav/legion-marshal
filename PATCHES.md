# Patches to the LLT submodule

`external/LenovoLegionToolkit` tracks [XKaguya/LenovoLegionToolkit](https://github.com/XKaguya/LenovoLegionToolkit).
We change it only when an adapter in `LegionMarshal.Core` can't do the job. Each patch is kept small
so it can be re-applied after rebasing onto upstream.

Base commit: `6f19ef48095a32afe439474a65e5b95cf8fa1b24` (2026-06-02)

The patches are files in [`patches`](patches). After `git submodule update --init`, apply them with
`powershell -ExecutionPolicy Bypass -File tools\apply-patches.ps1` (safe to repeat).

To see all local changes: `git -C external/LenovoLegionToolkit diff`. `.gitmodules` has `ignore = dirty`, so `git status`
in this repo doesn't list them. After changing the library, save the change as a patch file.

---

## PATCH-001: redirectable library data folder

- **File:** `LenovoLegionToolkit.Lib/Utils/Folders.cs`
- **Change:** new `public static string? AppDataOverride { get; set; }`; `Folders.AppData` uses it when set.
- **Why:** `Folders.AppData` is hardcoded to `%LocalAppData%\LenovoLegionToolkit`. The library's settings
  classes (`GodModeSettings`, `GPUOverclockSettings`, `ApplicationSettings`, ...) and its trace log all
  write there. With LLT installed, both apps would read and overwrite the same `godmode.json` etc.
  A static hardcoded path can't be redirected from outside the library.
- **Our side:** `CoreHost.Initialize` sets it to `%AppData%\LegionMarshal\llt` before anything else touches LLT.
- **Upstream-able:** yes, harmless default.

```diff
+    // PATCH-001 (Legion Marshal): lets a host application keep the library's settings and
+    // logs out of an installed LLT's folder. Must be set before anything reads AppData.
+    public static string? AppDataOverride { get; set; }
+
     public static string AppData
     {
         get
         {
             var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
-            var folderPath = Path.Combine(appData, "LenovoLegionToolkit");
+            var folderPath = AppDataOverride ?? Path.Combine(appData, "LenovoLegionToolkit");
```

---

## Not patched (handled in our code)

| Library behaviour | How we handle it |
|---|---|
| `NVAPI` helper is `internal` | Own adapter `Core/Hardware/NvidiaGpu.cs` on the same NvAPIWrapper package |
| `GPUOverclockController` clamps core offset to 0..+500 MHz | `Core/Tuning/GpuTuningService.cs` writes P0 offsets through NvAPIWrapper itself (ranges from DeltaRange). LLT's controller is never resolved, so its display-arrival listener never re-applies LLT's own (disabled) overclock store |
| No MSR write path in the library (LibreHardwareMonitor's bundled IntelMSR module is read-only) | `Core/Tuning/PawnIoMsr.cs` loads the signed IntelMSR module with `ioctl_write_msr` (bundled, from G-Helper) |
| `SpectrumKeyboardBacklightController` needs an `IScreenCapture` from the WPF app | `Core/Boot/NullScreenCapture.cs` (black frame) |
| Listeners need `IMainThreadDispatcher` from the WPF app | `Core/Boot/MainThreadDispatcher.cs` (WinForms) |
| `GetMinimumFanTableAsync` / `IsValidFanTableAsync` block 0% | Phase 2 writes fan tables through the public `WMI.LenovoFanMethod` wrapper |
