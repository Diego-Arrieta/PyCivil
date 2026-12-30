using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Windows.Threading;
using Autodesk.AutoCAD.ApplicationServices;
using PyCivil.Core.Agent;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace PyCivil.Civil3D.Agent;

/// <summary>
/// Queues agent work from pipe threads and executes it sequentially on Civil 3D's main thread
/// via WPF <see cref="Dispatcher"/> and <see cref="DocumentCollection.ExecuteInApplicationContext"/>.
/// </summary>
internal sealed class AgentDispatcher
{
    private static readonly TimeSpan DefaultHungGrace = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan HungPollInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan DefaultModalGrace = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan StartPollInterval = TimeSpan.FromMilliseconds(200);

    private readonly Dispatcher _dispatcher;
    private readonly Func<IntPtr> _mainWindowHandleProvider;
    private readonly object _queueLock = new();
    private readonly Queue<WorkItem> _queue = new();
    private bool _drainScheduled;
    private bool _idleHooked;
    private long _runningSinceTicks;
    private ScriptDeadline? _currentScript;

    public AgentDispatcher(Dispatcher dispatcher, Func<IntPtr> mainWindowHandleProvider)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _mainWindowHandleProvider = mainWindowHandleProvider ?? throw new ArgumentNullException(nameof(mainWindowHandleProvider));
    }

    public JsonNode? Invoke(Func<JsonNode?> work, TimeSpan startTimeout, bool failFastOnModalDialog = false)
    {
        ArgumentNullException.ThrowIfNull(work);

        var item = new WorkItem(work);
        lock (_queueLock)
        {
            _queue.Enqueue(item);
            ScheduleDrainLocked();
        }

        if (!WaitForStart(item, startTimeout, failFastOnModalDialog, out TimeSpan waited, out bool blockedByModal)
            && TryRemove(item))
        {
            throw AgentException.NotRun(BuildBusyMessage(waited, blockedByModal));
        }

        Task[] waitTasks = [item.Completion.Task];
        while (Task.WaitAny(waitTasks, HungPollInterval) < 0)
        {
            ScriptDeadline? stuck = GetOverdueScript();
            if (stuck is not null)
                throw BuildRunHung(stuck);
        }

        return item.Completion.Task.GetAwaiter().GetResult();
    }

    public bool Post(Action work)
    {
        ArgumentNullException.ThrowIfNull(work);

        var item = new WorkItem(() =>
        {
            work();
            return null;
        });
        lock (_queueLock)
        {
            _queue.Enqueue(item);
            ScheduleDrainLocked();
        }

        return true;
    }

    public IDisposable BeginScript(TimeSpan timeLimit, string runId, string? requestId)
    {
        var script = new ScriptDeadline(this, timeLimit, runId, requestId);
        script.Previous = Interlocked.Exchange(ref _currentScript, script);
        return script;
    }

    public void Shutdown()
    {
        lock (_queueLock)
        {
            UnhookIdleLocked();
            while (_queue.Count > 0)
            {
                WorkItem item = _queue.Dequeue();
                item.Completion.TrySetException(AgentException.NotRun("Civil 3D agent host is shutting down."));
            }
        }
    }

    private void ScheduleDrainLocked()
    {
        if (_drainScheduled)
            return;

        _drainScheduled = true;
        _ = _dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(DrainOnMainThread));
    }

    private void DrainOnMainThread()
    {
        lock (_queueLock)
        {
            _drainScheduled = false;
            if (_queue.Count == 0)
                return;
        }

        if (IsCommandActive())
        {
            HookIdle();
            return;
        }

        try
        {
            DocumentCollection? docs = TryGetDocumentManager();
            if (docs is not null)
            {
                docs.ExecuteInApplicationContext(_ => ExecuteQueue(), null);
                return;
            }
        }
        catch
        {
            // Fall through to direct execution on main thread.
        }

        ExecuteQueue();
    }

    private void ExecuteQueue()
    {
        while (TryDequeue(out WorkItem? item) && item is not null)
        {
            item.Started.Set();
            Interlocked.Exchange(ref _runningSinceTicks, DateTime.UtcNow.Ticks);
            try
            {
                item.Completion.TrySetResult(item.Work());
            }
            catch (Exception ex)
            {
                item.Completion.TrySetException(ex);
            }
            finally
            {
                Interlocked.Exchange(ref _runningSinceTicks, 0);
            }

            if (IsCommandActive())
            {
                HookIdle();
                return;
            }
        }
    }

    private void HookIdle()
    {
        lock (_queueLock)
        {
            if (_idleHooked)
                return;
            _idleHooked = true;
        }

        try
        {
            AcadApp.Idle += OnHostIdle;
        }
        catch
        {
            lock (_queueLock)
            {
                _idleHooked = false;
                if (_queue.Count > 0)
                    ScheduleDrainLocked();
            }
        }
    }

    private void UnhookIdleLocked()
    {
        if (!_idleHooked)
            return;
        _idleHooked = false;
        try
        {
            AcadApp.Idle -= OnHostIdle;
        }
        catch
        {
            // Ignore shutdown errors.
        }
    }

    private void OnHostIdle(object? sender, EventArgs e)
    {
        if (IsCommandActive())
            return;

        lock (_queueLock)
        {
            UnhookIdleLocked();
            if (_queue.Count > 0)
                ScheduleDrainLocked();
        }
    }

    private bool WaitForStart(
        WorkItem item,
        TimeSpan startTimeout,
        bool failFastOnModalDialog,
        out TimeSpan waited,
        out bool blockedByModalDialog)
    {
        var clock = Stopwatch.StartNew();
        TimeSpan? blockedSince = null;
        blockedByModalDialog = false;

        while (true)
        {
            waited = clock.Elapsed;
            TimeSpan remaining = startTimeout - waited;
            if (remaining <= TimeSpan.Zero)
                return false;

            TimeSpan slice = remaining < StartPollInterval ? remaining : StartPollInterval;
            if (item.Started.Wait(slice))
                return true;

            if (!failFastOnModalDialog)
                continue;

            if (!AgentUser32.IsModalDialogOpen(_mainWindowHandleProvider()))
            {
                blockedSince = null;
                continue;
            }

            blockedSince ??= clock.Elapsed;
            waited = clock.Elapsed;
            if (waited - blockedSince.Value >= DefaultModalGrace)
            {
                blockedByModalDialog = true;
                return false;
            }
        }
    }

    private bool TryDequeue(out WorkItem? item)
    {
        lock (_queueLock)
        {
            if (_queue.Count == 0)
            {
                item = null;
                return false;
            }

            item = _queue.Dequeue();
            return true;
        }
    }

    private bool TryRemove(WorkItem target)
    {
        lock (_queueLock)
        {
            if (_queue.Count == 0)
                return false;

            var retained = new Queue<WorkItem>(_queue.Count);
            bool removed = false;
            while (_queue.Count > 0)
            {
                WorkItem current = _queue.Dequeue();
                if (!removed && ReferenceEquals(current, target))
                    removed = true;
                else
                    retained.Enqueue(current);
            }

            while (retained.Count > 0)
                _queue.Enqueue(retained.Dequeue());

            return removed;
        }
    }

    private ScriptDeadline? GetOverdueScript()
    {
        ScriptDeadline? script = Volatile.Read(ref _currentScript);
        return script is not null && script.Overdue > DefaultHungGrace ? script : null;
    }

    private string BuildBusyMessage(TimeSpan waited, bool blockedByModalDialog)
    {
        long startedTicks = Interlocked.Read(ref _runningSinceTicks);
        IReadOnlyList<string> windows = AgentUser32.GetOpenWindowTitles(_mainWindowHandleProvider());
        string windowInfo = windows.Count > 0 ? $" Open windows: {string.Join("; ", windows)}." : string.Empty;

        if (blockedByModalDialog)
            return $"Civil 3D is blocked by a modal dialog after waiting {waited.TotalSeconds:0.0}s.{windowInfo} Ask the user to dismiss it and retry.";

        if (startedTicks > 0)
        {
            double runningSeconds = (DateTime.UtcNow - new DateTime(startedTicks, DateTimeKind.Utc)).TotalSeconds;
            return $"Civil 3D is busy running an earlier agent request ({runningSeconds:0.0}s elapsed). Waited {waited.TotalSeconds:0.0}s.{windowInfo}";
        }

        return $"Civil 3D did not become idle within {waited.TotalSeconds:0.0}s (a command or dialog may be active).{windowInfo}";
    }

    private static AgentException BuildRunHung(ScriptDeadline script)
    {
        var details = new JsonObject
        {
            ["run_id"] = script.RunId,
        };
        if (script.RequestId is not null)
            details["request_id"] = script.RequestId;

        return new AgentException(
            AgentErrorCodes.RunHung,
            $"The script is still running {script.Overdue.TotalSeconds:0}s past its time limit inside an uninterruptible call. "
            + "Civil 3D stays busy until that call returns. Check the run record before retrying.",
            AgentOutcome.Unknown,
            script.RequestId,
            script.RunId,
            details);
    }

    private static DocumentCollection? TryGetDocumentManager()
    {
        try
        {
            return AcadApp.DocumentManager;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsCommandActive()
    {
        try
        {
            Document? active = AcadApp.DocumentManager.MdiActiveDocument;
            return active is not null && !string.IsNullOrWhiteSpace(active.CommandInProgress);
        }
        catch
        {
            return false;
        }
    }

    private sealed class WorkItem(Func<JsonNode?> work)
    {
        public Func<JsonNode?> Work { get; } = work;
        public ManualResetEventSlim Started { get; } = new(false);
        public TaskCompletionSource<JsonNode?> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class ScriptDeadline : IDisposable
    {
        private readonly AgentDispatcher _owner;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly TimeSpan _limit;

        public ScriptDeadline(AgentDispatcher owner, TimeSpan limit, string runId, string? requestId)
        {
            _owner = owner;
            _limit = limit;
            RunId = runId;
            RequestId = requestId;
        }

        public string RunId { get; }
        public string? RequestId { get; }
        public ScriptDeadline? Previous { get; set; }
        public TimeSpan Overdue => _clock.Elapsed - _limit;

        public void Dispose()
        {
            Interlocked.Exchange(ref _owner._currentScript, Previous);
        }
    }
}
