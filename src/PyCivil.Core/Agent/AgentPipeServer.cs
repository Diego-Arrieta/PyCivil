using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Win32.SafeHandles;

namespace PyCivil.Core.Agent;

/// <summary>
/// Newline-delimited JSON-RPC 2.0 server over a Windows named pipe restricted to the current
/// Windows user with <c>PIPE_REJECT_REMOTE_CLIENTS</c> enabled.
/// Accepts up to <see cref="DefaultMaxConnections"/> concurrent client connections and watches
/// for client disconnects during request execution.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class AgentPipeServer : IDisposable
{
    /// <summary>Default maximum number of concurrent connected pipe clients.</summary>
    public const int DefaultMaxConnections = 4;

    private const int DefaultMaxQueuedLines = 16;
    private const int MaxQueuedChars = 32 * 1024 * 1024;
    private const int MaxCreateFailures = 10;
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan FirstCreateRetryDelay = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan MaxCreateRetryDelay = TimeSpan.FromSeconds(30);
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly string _pipeName;
    private readonly Func<string, CancellationToken, string> _handleLine;
    private readonly Action<AgentPipeServer>? _stoppedListening;
    private readonly Action<string>? _logWarn;
    private readonly int _maxConnections;
    private readonly int _maxLineChars;
    private readonly SemaphoreSlim _connectionSlots;
    private readonly CancellationTokenSource _stopping = new();
    private readonly object _pipeLock = new();
    private readonly HashSet<NamedPipeServerStream> _openPipes = [];
    private Thread? _thread;
    private volatile bool _listening = true;
    private volatile bool _disposed;

    /// <summary>
    /// Initializes a new instance of <see cref="AgentPipeServer"/>.
    /// </summary>
    public AgentPipeServer(
        string pipeName,
        Func<string, CancellationToken, string> handleLine,
        Action<AgentPipeServer>? stoppedListening = null,
        Action<string>? logWarn = null,
        int maxConnections = DefaultMaxConnections,
        int maxLineChars = BoundedLineReader.DefaultMaxLineChars)
    {
        if (string.IsNullOrWhiteSpace(pipeName))
            throw new ArgumentException("Pipe name cannot be empty.", nameof(pipeName));
        _pipeName = pipeName;
        _handleLine = handleLine ?? throw new ArgumentNullException(nameof(handleLine));
        _stoppedListening = stoppedListening;
        _logWarn = logWarn;
        _maxConnections = Math.Max(1, maxConnections);
        _maxLineChars = Math.Max(64, maxLineChars);
        _connectionSlots = new SemaphoreSlim(_maxConnections, _maxConnections);
    }

    /// <summary>Pipe name served by this instance.</summary>
    public string PipeName => _pipeName;

    /// <summary>Whether the accept loop is still active.</summary>
    public bool IsListening => _listening;

    /// <summary>Starts listening on a background thread.</summary>
    public void Start()
    {
        if (_thread is not null)
            return;

        _thread = new Thread(Listen)
        {
            IsBackground = true,
            Name = "pyCivil Agent Pipe",
        };
        _thread.Start();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _listening = false;
        _stopping.Cancel();

        lock (_pipeLock)
        {
            foreach (NamedPipeServerStream pipe in _openPipes.ToArray())
            {
                try
                {
                    pipe.Dispose();
                }
                catch
                {
                    // Ignore teardown errors.
                }
            }
            _openPipes.Clear();
        }
    }

    private void Listen()
    {
        int createFailures = 0;
        while (!_stopping.IsCancellationRequested)
        {
            try
            {
                _connectionSlots.Wait(_stopping.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            NamedPipeServerStream created;
            try
            {
                created = CreateInstance();
                createFailures = 0;
            }
            catch (Exception ex)
            {
                _connectionSlots.Release();
                if (_stopping.IsCancellationRequested)
                    return;

                createFailures++;
                _logWarn?.Invoke($"Could not create agent pipe '{_pipeName}': {ex.Message}");
                if (createFailures >= MaxCreateFailures)
                {
                    _listening = false;
                    ReportStopped();
                    return;
                }

                TimeSpan delay = ComputeRetryDelay(createFailures);
                if (_stopping.Token.WaitHandle.WaitOne(delay))
                    return;
                continue;
            }

            if (!Track(created))
            {
                Close(created);
                return;
            }

            try
            {
                created.WaitForConnectionAsync(_stopping.Token).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                Close(created);
                if (_stopping.IsCancellationRequested)
                    return;
                _logWarn?.Invoke($"Agent pipe accept error: {ex.Message}");
                if (_stopping.Token.WaitHandle.WaitOne(500))
                    return;
                continue;
            }

            StartServing(created);
        }
    }

    private void StartServing(NamedPipeServerStream pipe)
    {
        new Thread(() => ServeAndClose(pipe))
        {
            IsBackground = true,
            Name = "pyCivil Agent Pipe Connection",
        }.Start();
    }

    private void ServeAndClose(NamedPipeServerStream pipe)
    {
        try
        {
            Serve(pipe);
        }
        catch (Exception ex)
        {
            if (!_stopping.IsCancellationRequested)
                _logWarn?.Invoke($"Agent pipe connection error: {ex.Message}");
        }
        finally
        {
            Close(pipe);
        }
    }

    private void Serve(NamedPipeServerStream pipe)
    {
        var reader = new BoundedLineReader(new StreamReader(pipe, Utf8NoBom, detectEncodingFromByteOrderMarks: false, leaveOpen: true), _maxLineChars);
        var writer = new StreamWriter(pipe, Utf8NoBom, bufferSize: 1024, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
        var lookahead = new LineLookahead(reader, DefaultMaxQueuedLines, MaxQueuedChars, _logWarn);

        while (!_stopping.IsCancellationRequested)
        {
            string? line;
            try
            {
                line = ReadLineUnlessIdle(lookahead.Take());
            }
            catch (InvalidDataException ex)
            {
                _logWarn?.Invoke($"Refusing oversized agent pipe request: {ex.Message}");
                writer.WriteLine(RefuseOversized(ex.Message));
                lookahead.Resume();
                continue;
            }

            if (line is null)
                return;

            lookahead.Resume();
            if (string.IsNullOrWhiteSpace(line))
                continue;

            string response = HandleWhileWatching(line, lookahead);
            writer.WriteLine(response);
        }
    }

    private string HandleWhileWatching(string line, LineLookahead lookahead)
    {
        using var callerGone = new CancellationTokenSource();
        lookahead.Watch(callerGone);
        try
        {
            return _handleLine(line, callerGone.Token);
        }
        finally
        {
            lookahead.Unwatch();
        }
    }

    private string? ReadLineUnlessIdle(Task<string?> read)
    {
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(_stopping.Token);
        Task finished = Task.WhenAny(read, Task.Delay(IdleTimeout, idle.Token)).GetAwaiter().GetResult();
        idle.Cancel();

        if (finished == read)
            return read.GetAwaiter().GetResult();

        _ = read.ContinueWith(abandoned => abandoned.Exception, TaskContinuationOptions.OnlyOnFaulted);
        return null;
    }

    private bool Track(NamedPipeServerStream pipe)
    {
        lock (_pipeLock)
        {
            if (_stopping.IsCancellationRequested)
                return false;
            _openPipes.Add(pipe);
            return true;
        }
    }

    private void Close(NamedPipeServerStream pipe)
    {
        lock (_pipeLock)
        {
            _openPipes.Remove(pipe);
            try
            {
                pipe.Dispose();
            }
            catch
            {
                // Ignore disposal errors.
            }
        }

        _connectionSlots.Release();
    }

    private void ReportStopped()
    {
        try
        {
            _stoppedListening?.Invoke(this);
        }
        catch
        {
            // Never throw from listener exit path.
        }
    }

    private NamedPipeServerStream CreateInstance()
    {
        lock (_pipeLock)
            return CreatePipeNative(BuildPipeSecurity(), firstInstance: _openPipes.Count == 0);
    }

    private static TimeSpan ComputeRetryDelay(int failures)
    {
        double doubled = FirstCreateRetryDelay.TotalMilliseconds * Math.Pow(2, failures - 1);
        return TimeSpan.FromMilliseconds(Math.Min(doubled, MaxCreateRetryDelay.TotalMilliseconds));
    }

    private static string RefuseOversized(string message)
    {
        var error = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = null,
            ["error"] = new JsonObject
            {
                ["code"] = -32600,
                ["message"] = $"Request refused before execution: {message}",
                ["data"] = new JsonObject
                {
                    ["type"] = AgentErrorCodes.RequestTooLarge,
                    ["outcome"] = AgentOutcome.NotRun,
                },
            },
        };
        return error.ToJsonString();
    }

    private static PipeSecurity BuildPipeSecurity()
    {
        var security = new PipeSecurity();
        SecurityIdentifier? currentUser = WindowsIdentity.GetCurrent().User;
        if (currentUser is not null)
        {
            security.AddAccessRule(
                new PipeAccessRule(currentUser, PipeAccessRights.FullControl, AccessControlType.Allow));
        }

        security.AddAccessRule(
            new PipeAccessRule(
                new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
                PipeAccessRights.FullControl,
                AccessControlType.Deny));
        return security;
    }

    private NamedPipeServerStream CreatePipeNative(PipeSecurity security, bool firstInstance)
    {
        byte[] sd = security.GetSecurityDescriptorBinaryForm();
        GCHandle descriptor = GCHandle.Alloc(sd, GCHandleType.Pinned);
        try
        {
            var attributes = new SecurityAttributes
            {
                Length = Marshal.SizeOf<SecurityAttributes>(),
                SecurityDescriptor = descriptor.AddrOfPinnedObject(),
            };
            uint openMode = PipeAccessDuplex | FileFlagOverlapped | (firstInstance ? FileFlagFirstPipeInstance : 0u);
            SafePipeHandle handle = CreateNamedPipe(
                @"\\.\pipe\" + _pipeName,
                openMode,
                PipeRejectRemoteClients,
                (uint)_maxConnections,
                0,
                0,
                0,
                ref attributes);
            if (handle.IsInvalid)
            {
                int err = Marshal.GetLastWin32Error();
                handle.Dispose();
                throw new Win32Exception(err);
            }

            return new NamedPipeServerStream(PipeDirection.InOut, isAsync: true, isConnected: false, handle);
        }
        finally
        {
            descriptor.Free();
        }
    }

    private const uint PipeAccessDuplex = 0x3;
    private const uint FileFlagFirstPipeInstance = 0x80000;
    private const uint FileFlagOverlapped = 0x40000000;
    private const uint PipeRejectRemoteClients = 0x8;

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        public int Length;
        public IntPtr SecurityDescriptor;
        public int InheritHandle;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafePipeHandle CreateNamedPipe(
        string name,
        uint openMode,
        uint pipeMode,
        uint maxInstances,
        uint outBufferSize,
        uint inBufferSize,
        uint defaultTimeout,
        ref SecurityAttributes securityAttributes);

    private sealed class LineLookahead
    {
        private readonly BoundedLineReader _reader;
        private readonly Queue<Task<string?>> _arrived = new();
        private readonly object _gate = new();
        private readonly int _maxQueuedLines;
        private readonly int _maxQueuedChars;
        private readonly Action<string>? _logWarn;
        private Task<string?>? _outstanding;
        private CancellationTokenSource? _callerGone;
        private int _queuedChars;
        private bool _overflowed;

        public LineLookahead(BoundedLineReader reader, int maxQueuedLines, int maxQueuedChars, Action<string>? logWarn)
        {
            _reader = reader;
            _maxQueuedLines = maxQueuedLines;
            _maxQueuedChars = maxQueuedChars;
            _logWarn = logWarn;
            _outstanding = reader.ReadLineAsync();
        }

        public Task<string?> Take()
        {
            lock (_gate)
            {
                if (_overflowed)
                    return Task.FromResult<string?>(null);
                if (_arrived.Count > 0)
                {
                    Task<string?> queued = _arrived.Dequeue();
                    _queuedChars -= CharsOf(queued);
                    return queued;
                }

                Task<string?> next = _outstanding ?? _reader.ReadLineAsync();
                _outstanding = null;
                return next;
            }
        }

        public void Resume()
        {
            lock (_gate)
            {
                if (_outstanding is null && !_overflowed)
                    _outstanding = _reader.ReadLineAsync();
            }
        }

        public void Watch(CancellationTokenSource gone)
        {
            lock (_gate)
            {
                _callerGone = gone;
                if (_outstanding is not null)
                    Observe(_outstanding);
            }
        }

        public void Unwatch()
        {
            lock (_gate)
                _callerGone = null;
        }

        private void Observe(Task<string?> read)
        {
            _ = read.ContinueWith(Arrived, TaskContinuationOptions.ExecuteSynchronously);
        }

        private void Arrived(Task<string?> read)
        {
            CancellationTokenSource? gone = null;
            lock (_gate)
            {
                if (_callerGone is null || !ReferenceEquals(read, _outstanding))
                    return;

                _arrived.Enqueue(read);
                _queuedChars += CharsOf(read);
                bool ended = read.IsCanceled
                    || (read.IsFaulted && read.Exception?.InnerException is not InvalidDataException)
                    || (read.Status == TaskStatus.RanToCompletion && read.Result is null);

                if (ended)
                {
                    _outstanding = null;
                    gone = _callerGone;
                }
                else if (_arrived.Count > _maxQueuedLines || _queuedChars > _maxQueuedChars)
                {
                    _logWarn?.Invoke("Closing an agent pipe connection that exceeded its lookahead backlog.");
                    _arrived.Clear();
                    _queuedChars = 0;
                    _outstanding = null;
                    _overflowed = true;
                    gone = _callerGone;
                }
                else
                {
                    _outstanding = _reader.ReadLineAsync();
                    Observe(_outstanding);
                }
            }

            if (gone is not null)
            {
                try
                {
                    gone.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }

        private static int CharsOf(Task<string?> read) =>
            read.Status == TaskStatus.RanToCompletion && read.Result is not null ? read.Result.Length : 0;
    }
}
