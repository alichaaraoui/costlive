using System.Collections.Concurrent;
using Autodesk.Revit.UI;
using CostLive.Connector.Revit.Logging;

namespace CostLive.Connector.Revit.Live;

/// <summary>
/// Runs actions on Revit's thread through one <see cref="ExternalEvent"/> (skill revit-api-patterns §1).
/// Create it in an API context (OnStartup). <see cref="Run"/> may be called from any thread.
/// </summary>
public sealed class RevitDispatcher : IExternalEventHandler
{
    private readonly ConcurrentQueue<Action<UIApplication>> _queue = new();
    private readonly ExternalEvent _event;

    public RevitDispatcher() => _event = ExternalEvent.Create(this);

    public void Run(Action<UIApplication> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        _queue.Enqueue(action);
        var request = _event.Raise();
        if (request != ExternalEventRequest.Accepted && request != ExternalEventRequest.Pending)
            FileLog.Warn($"ExternalEvent.Raise returned {request}");
    }

    /// <summary>Runs <paramref name="func"/> on Revit's thread and completes the task with its result.</summary>
    public Task<T> RunAsync<T>(Func<UIApplication, T> func)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Run(app =>
        {
            try { tcs.TrySetResult(func(app)); }
            catch (Exception ex) { tcs.TrySetException(ex); }
        });
        return tcs.Task;
    }

    public void Execute(UIApplication app)
    {
        while (_queue.TryDequeue(out var action))
        {
            try { action(app); }
            catch (Exception ex) { FileLog.Error(ex, "Dispatcher action failed"); }
        }
    }

    public string GetName() => "CostLive dispatcher";
}
