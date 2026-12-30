using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json.Nodes;

namespace PyCivil.Core.Agent;

/// <summary>
/// Discovers live Civil 3D agent hosts and sends newline-delimited JSON-RPC 2.0 requests over
/// their per-user Windows named pipes with owner SID verification and explicit outcome semantics.
/// </summary>
public static class AgentPipeClient
{
    private const string PipeRoot = @"\\.\pipe\";
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Process names recognized as valid Civil 3D / AutoCAD hosts.</summary>
    public static HashSet<string> AllowedProcessNames { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        "acad",
        "accoreconsole",
    };

    /// <summary>Default timeout when connecting to a host pipe.</summary>
    public static int ConnectTimeoutMs { get; set; } = 10_000;

    /// <summary>Default timeout when connecting to a host pipe for a <c>ping</c>.</summary>
    public static int PingConnectTimeoutMs { get; set; } = 1_500;

    /// <summary>Default timeout when waiting for a <c>ping</c> reply.</summary>
    public static int PingTimeoutMs { get; set; } = 5_000;

    /// <summary>Injectable delegate reading a process name (overridden by unit tests).</summary>
    public static Func<Process, string> ProcessNameReader { get; set; } = process => process.ProcessName;

    /// <summary>Injectable delegate reading a process start time (overridden by unit tests).</summary>
    public static Func<Process, DateTime> ProcessStartTimeReader { get; set; } = process => process.StartTime;

    /// <summary>Injectable delegate reading a process owner SID (overridden by unit tests).</summary>
    public static Func<int, SecurityIdentifier?> ProcessOwnerReader { get; set; } = ReadProcessOwner;

    /// <summary>
    /// Checks whether a named pipe exists by enumerating <c>\\.\pipe\</c>.
    /// Never opens the pipe directly so it cannot consume one of the host's server slots.
    /// </summary>
    public static Func<string, bool> PipeExists { get; set; } = pipeName =>
        Directory.EnumerateFiles(PipeRoot)
            .Any(path => string.Equals(path, PipeRoot + pipeName, StringComparison.OrdinalIgnoreCase));

    /// <summary>Delay hook used between uncertain discovery pipe checks (overridden by tests).</summary>
    public static Action<int> DiscoveryDelay { get; set; } = Thread.Sleep;

    private enum InstanceLiveness
    {
        Live,
        Stale,
        Uncertain,
    }

    /// <summary>
    /// Generates a new client request identifier (<c>req-</c> followed by 12 lowercase hex characters).
    /// </summary>
    public static string NewRequestId() =>
        "req-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();

    /// <summary>
    /// Discovers live registered Civil 3D hosts under <paramref name="instancesDir"/>, newest first.
    /// Certainly stale registration files are removed best-effort.
    /// </summary>
    public static List<AgentInstance> GetInstances(string instancesDir)
    {
        var instances = new List<AgentInstance>();
        if (string.IsNullOrWhiteSpace(instancesDir) || !Directory.Exists(instancesDir))
            return instances;

        foreach (string file in Directory.GetFiles(instancesDir, "*.json"))
        {
            try
            {
                if (JsonNode.Parse(File.ReadAllText(file, Utf8NoBom)) is not JsonObject data)
                    continue;

                string? pipe = data["pipe"]?.GetValue<string>();
                if (!AgentPipeName.IsValid(pipe))
                    continue;

                AgentInstance instance = AgentInstance.FromJson(data);
                if (instance.ProcessId <= 0)
                    continue;

                InstanceLiveness liveness = CheckLiveness(instance);
                if (liveness == InstanceLiveness.Stale)
                {
                    TryDeleteFile(file);
                    continue;
                }

                if (liveness == InstanceLiveness.Uncertain && !PipeAppearsSoon(instance.Pipe))
                    continue;

                instances.Add(instance);
            }
            catch
            {
                // Ignore malformed or concurrently removed registration files.
            }
        }

        return instances
            .OrderByDescending(i => i.Started, StringComparer.Ordinal)
            .ThenByDescending(i => i.ProcessId)
            .ToList();
    }

    /// <summary>
    /// Resolves a single target Civil 3D host using an optional selector (PID, release year, or series).
    /// </summary>
    public static AgentInstance Resolve(string? selector, string instancesDir)
    {
        List<AgentInstance> instances = GetInstances(instancesDir);
        if (instances.Count == 0)
        {
            throw new AgentException(
                AgentErrorCodes.NoCivilInstance,
                "No running Civil 3D instance with an active pyCivil agent host was found. Open Civil 3D with pyCivil loaded and try again.",
                AgentOutcome.NotSent);
        }

        if (string.IsNullOrWhiteSpace(selector))
        {
            if (instances.Count == 1)
                return instances[0];

            throw Ambiguous(selector: null, instances);
        }

        string needle = selector.Trim();
        List<AgentInstance> matches = instances
            .Where(i =>
                string.Equals(i.ProcessId.ToString(CultureInfo.InvariantCulture), needle, StringComparison.Ordinal)
                || string.Equals(i.CivilVersion, needle, StringComparison.OrdinalIgnoreCase)
                || string.Equals(i.Series, needle, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (matches.Count == 1)
            return matches[0];

        if (matches.Count == 0)
        {
            string available = string.Join(", ", instances.Select(i => i.Describe()));
            throw new AgentException(
                AgentErrorCodes.NoCivilInstance,
                $"No running Civil 3D instance matched selector '{needle}'. Available: {available}.",
                AgentOutcome.NotSent);
        }

        throw Ambiguous(needle, matches);
    }

    /// <summary>
    /// Sends a fast <c>ping</c> request to <paramref name="instance"/>.
    /// </summary>
    public static JsonObject Ping(AgentInstance instance, JsonObject? parameters = null)
    {
        JsonNode? result = Call(
            instance,
            "ping",
            parameters ?? new JsonObject(),
            CancellationToken.None,
            requestId: NewRequestId(),
            connectTimeoutMs: PingConnectTimeoutMs,
            readTimeoutMs: PingTimeoutMs);
        return result as JsonObject ?? new JsonObject();
    }

    /// <summary>
    /// Sends a single JSON-RPC 2.0 request to <paramref name="instance"/> over its named pipe.
    /// </summary>
    public static JsonNode? Call(
        AgentInstance instance,
        string method,
        JsonObject? parameters = null,
        CancellationToken cancellationToken = default,
        string? requestId = null,
        int? connectTimeoutMs = null,
        int? readTimeoutMs = null)
    {
        ArgumentNullException.ThrowIfNull(instance);
        if (string.IsNullOrWhiteSpace(method))
            throw new ArgumentException("Method name cannot be empty.", nameof(method));

        string reqId = string.IsNullOrWhiteSpace(requestId) ? NewRequestId() : requestId;
        VerifyPipeTarget(instance);

        if (cancellationToken.IsCancellationRequested)
        {
            throw new AgentException(
                AgentErrorCodes.Cancelled,
                "The call was cancelled before it was sent. Safe to send again.",
                AgentOutcome.NotSent);
        }

        int connectMs = connectTimeoutMs ?? ConnectTimeoutMs;
        bool sent = false;

        try
        {
            using var pipe = new NamedPipeClientStream(".", instance.Pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                pipe.ConnectAsync(connectMs, cancellationToken).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                throw new AgentException(
                    AgentErrorCodes.Cancelled,
                    "The call was cancelled before reaching Civil 3D. Safe to send again.",
                    AgentOutcome.NotSent);
            }
            catch (TimeoutException)
            {
                throw new AgentException(
                    AgentErrorCodes.CivilBusy,
                    $"Could not connect to {instance.Describe()} within {connectMs} ms; all pipe slots may be busy.",
                    AgentOutcome.NotSent);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new AgentException(
                    AgentErrorCodes.CivilBusy,
                    $"Could not connect to {instance.Describe()}: {ex.Message}",
                    AgentOutcome.NotSent);
            }

            var request = new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = reqId,
                ["method"] = method,
                ["params"] = parameters?.DeepClone() ?? new JsonObject(),
            };

            string lineToSend = request.ToJsonString() + "\n";
            byte[] payload = Utf8NoBom.GetBytes(lineToSend);
            pipe.Write(payload, 0, payload.Length);
            pipe.Flush();
            sent = true;

            var reader = new BoundedLineReader(new StreamReader(pipe, Utf8NoBom, detectEncodingFromByteOrderMarks: false, leaveOpen: true));
            Task<string?> readTask = readTimeoutMs is > 0
                ? ReadWithTimeoutAsync(reader, readTimeoutMs.Value, cancellationToken)
                : reader.ReadLineAsync(cancellationToken);

            string? responseLine;
            try
            {
                responseLine = readTask.GetAwaiter().GetResult();
            }
            catch (TimeoutException)
            {
                throw new AgentException(
                    AgentErrorCodes.CivilBusy,
                    $"No answer from {instance.Describe()} within {readTimeoutMs} ms.",
                    AgentOutcome.Unknown,
                    reqId);
            }
            catch (OperationCanceledException)
            {
                throw new AgentException(
                    AgentErrorCodes.Cancelled,
                    "The client stopped waiting after sending the request; Civil 3D may still finish it.",
                    AgentOutcome.Unknown,
                    reqId);
            }
            catch (InvalidDataException ex)
            {
                throw new AgentException(
                    AgentErrorCodes.ServerError,
                    $"Response from Civil 3D exceeded size limit: {ex.Message}",
                    AgentOutcome.Unknown,
                    reqId);
            }

            if (responseLine is null)
            {
                throw new AgentException(
                    AgentErrorCodes.ServerError,
                    "Civil 3D closed the pipe before sending a response.",
                    AgentOutcome.Unknown,
                    reqId);
            }

            return ParseResponse(responseLine, reqId);
        }
        catch (AgentException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new AgentException(
                AgentErrorCodes.ServerError,
                $"Pipe communication failed: {ex.Message}",
                sent ? AgentOutcome.Unknown : AgentOutcome.NotSent,
                sent ? reqId : null);
        }
    }

    /// <summary>
    /// Verifies that the target pipe name is valid and that the recorded PID is owned by the current Windows user.
    /// </summary>
    public static void VerifyPipeTarget(AgentInstance instance)
    {
        if (!AgentPipeName.IsValid(instance.Pipe))
        {
            throw new AgentException(
                AgentErrorCodes.InvalidParams,
                $"Refusing to connect to invalid pipe name '{instance.Pipe}'.",
                AgentOutcome.NotSent);
        }

        if (!OperatingSystem.IsWindows())
            return;

        VerifyPipeOwnerWindows(instance);
    }

    [SupportedOSPlatform("windows")]
    private static void VerifyPipeOwnerWindows(AgentInstance instance)
    {
        SecurityIdentifier? expectedOwner = WindowsIdentity.GetCurrent().User;
        SecurityIdentifier? actualOwner = ProcessOwnerReader(instance.ProcessId);
        if (actualOwner is null)
        {
            throw new AgentException(
                AgentErrorCodes.CivilBusy,
                $"Cannot verify the owner of process {instance.ProcessId}; refusing to connect.",
                AgentOutcome.NotSent);
        }

        if (expectedOwner is not null && !expectedOwner.Equals(actualOwner))
        {
            throw new AgentException(
                AgentErrorCodes.CivilBusy,
                $"Process {instance.ProcessId} does not run as the current Windows user; refusing to connect.",
                AgentOutcome.NotSent);
        }
    }

    private static async Task<string?> ReadWithTimeoutAsync(
        BoundedLineReader reader,
        int timeoutMs,
        CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeoutMs);
        try
        {
            return await reader.ReadLineAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException();
        }
    }

    private static JsonNode? ParseResponse(string line, string requestId)
    {
        JsonObject? response;
        try
        {
            response = JsonNode.Parse(line) as JsonObject;
        }
        catch (Exception ex)
        {
            throw new AgentException(
                AgentErrorCodes.ServerError,
                $"Invalid JSON response from Civil 3D: {ex.Message}",
                AgentOutcome.Unknown,
                requestId);
        }

        if (response is null)
        {
            throw new AgentException(
                AgentErrorCodes.ServerError,
                "Civil 3D returned an empty JSON response.",
                AgentOutcome.Unknown,
                requestId);
        }

        if (response["error"] is JsonObject errObj)
        {
            string message = errObj["message"]?.GetValue<string>() ?? "Host returned an error.";
            JsonObject? data = errObj["data"] as JsonObject;
            string code = data?["type"]?.GetValue<string>() ?? AgentErrorCodes.InternalError;
            string outcome = data?["outcome"]?.GetValue<string>() ?? AgentOutcome.Unknown;
            string? runId = data?["run_id"]?.GetValue<string>();

            JsonObject? extra = null;
            if (data is not null)
            {
                extra = new JsonObject();
                foreach (KeyValuePair<string, JsonNode?> kvp in data)
                {
                    if (kvp.Key is not ("type" or "outcome" or "run_id" or "request_id"))
                        extra[kvp.Key] = kvp.Value?.DeepClone();
                }

                if (extra.Count == 0)
                    extra = null;
            }

            throw new AgentException(code, message, outcome, requestId, runId, extra);
        }

        return response["result"]?.DeepClone();
    }

    private static InstanceLiveness CheckLiveness(AgentInstance instance)
    {
        try
        {
            using Process process = Process.GetProcessById(instance.ProcessId);
            string name = ProcessNameReader(process);
            if (!AllowedProcessNames.Contains(name))
                return InstanceLiveness.Stale;

            if (DateTimeOffset.TryParse(instance.Started, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset startedAt))
            {
                try
                {
                    DateTime procStartUtc = ProcessStartTimeReader(process).ToUniversalTime();
                    if (procStartUtc > startedAt.UtcDateTime.AddSeconds(2))
                        return InstanceLiveness.Stale;
                }
                catch
                {
                    return InstanceLiveness.Uncertain;
                }
            }
            else
            {
                return InstanceLiveness.Uncertain;
            }

            return InstanceLiveness.Live;
        }
        catch (ArgumentException)
        {
            return InstanceLiveness.Stale;
        }
        catch
        {
            return InstanceLiveness.Uncertain;
        }
    }

    private static bool PipeAppearsSoon(string pipeName)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                if (PipeExists(pipeName))
                    return true;
            }
            catch
            {
                // Retry next attempt.
            }

            if (attempt < 2)
                DiscoveryDelay(300);
        }

        return false;
    }

    private static AgentException Ambiguous(string? selector, List<AgentInstance> candidates)
    {
        var list = new JsonArray();
        foreach (AgentInstance c in candidates)
            list.Add(c.ToJson(includePipe: false));

        string prefix = selector is null
            ? "Multiple Civil 3D instances are running."
            : $"Multiple Civil 3D instances matched '{selector}'.";
        string names = string.Join(", ", candidates.Select(c => c.Describe()));
        return new AgentException(
            AgentErrorCodes.AmbiguousCivil,
            $"{prefix} Pass 'civil' (year, series, or pid): {names}.",
            AgentOutcome.NotSent,
            details: new JsonObject { ["instances"] = list });
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch
        {
            // Best-effort stale registration cleanup.
        }
    }

    private static SecurityIdentifier? ReadProcessOwner(int processId)
    {
        if (!OperatingSystem.IsWindows())
            return null;

        return ReadProcessOwnerWindows(processId);
    }

    [SupportedOSPlatform("windows")]
    private static SecurityIdentifier? ReadProcessOwnerWindows(int processId)
    {
        IntPtr processHandle = IntPtr.Zero;
        IntPtr tokenHandle = IntPtr.Zero;
        IntPtr buffer = IntPtr.Zero;
        try
        {
            processHandle = OpenProcess(ProcessQueryLimitedInformation, inheritHandle: false, processId);
            if (processHandle == IntPtr.Zero)
                return null;

            if (!OpenProcessToken(processHandle, TokenQuery, out tokenHandle))
                return null;

            _ = GetTokenInformation(tokenHandle, TokenUserClass, IntPtr.Zero, 0, out int needed);
            if (needed <= 0)
                return null;

            buffer = Marshal.AllocHGlobal(needed);
            if (!GetTokenInformation(tokenHandle, TokenUserClass, buffer, needed, out _))
                return null;

            var tokenUser = Marshal.PtrToStructure<TokenUser>(buffer);
            return new SecurityIdentifier(tokenUser.User.Sid);
        }
        catch
        {
            return null;
        }
        finally
        {
            if (buffer != IntPtr.Zero)
                Marshal.FreeHGlobal(buffer);
            if (tokenHandle != IntPtr.Zero)
                CloseHandle(tokenHandle);
            if (processHandle != IntPtr.Zero)
                CloseHandle(processHandle);
        }
    }

    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const uint TokenQuery = 0x0008;
    private const int TokenUserClass = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct SidAndAttributes
    {
        public IntPtr Sid;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TokenUser
    {
        public SidAndAttributes User;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint desiredAccess, bool inheritHandle, int processId);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr tokenHandle);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(
        IntPtr tokenHandle,
        int tokenInformationClass,
        IntPtr tokenInformation,
        int tokenInformationLength,
        out int returnLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);
}
