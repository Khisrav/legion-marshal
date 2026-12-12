using LenovoLegionToolkit.Lib.Utils;

namespace LegionMarshal.Core.Boot;

/// <summary>
/// WinForms replacement for the WPF dispatcher LLT's app registers. LLT listeners create
/// message-only windows and keyboard hooks through it, so they must run on the UI thread.
/// Must be constructed on the UI thread after a WindowsFormsSynchronizationContext exists.
/// </summary>
internal sealed class MainThreadDispatcher : IMainThreadDispatcher
{
    private readonly SynchronizationContext _context;
    private readonly int _uiThreadId;

    public MainThreadDispatcher(SynchronizationContext context)
    {
        _context = context;
        _uiThreadId = Environment.CurrentManagedThreadId;
    }

    private bool OnUiThread => Environment.CurrentManagedThreadId == _uiThreadId;

    public void Dispatch(Action callback)
    {
        if (OnUiThread) callback();
        else _context.Send(_ => callback(), null);
    }

    public Task DispatchAsync(Func<Task> callback)
    {
        if (OnUiThread) return callback();

        Task? result = null;
        _context.Send(_ => result = callback(), null);
        return result ?? Task.CompletedTask;
    }
}
