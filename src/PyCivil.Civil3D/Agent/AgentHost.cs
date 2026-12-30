using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Threading;
using Autodesk.AutoCAD.ApplicationServices;
using PyCivil.Core;
using PyCivil.Core.Agent;
using PyCivil.Core.Config;
using PyCivil.Core.Diagnostics;

namespace PyCivil.Civil3D.Agent;

/// <summary>
/// In-process MCP agent host running inside Civil 3D.
/// Advertises its per-user Windows named pipe in <c>%APPDATA%\PyCivil\agent\instances\&lt;pid&gt;.json</c>
/// and dispatches requests onto Civil 3D's main thread through <see cref="AgentDispatcher"/>.
/// </summary>
internal sealed class AgentHost : IDisposable
{
    private static readonly TimeSpan DefaultStartTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan RequestSessionCooldown = TimeSpan.FromMinutes(1);
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly PyCivilPaths _paths;
    private readonly Func<IntPtr> _mainWindowHandleProvider;
    private readonly AgentUserGrant _userGrant = AgentUserGrant.CreateForUserAction();
    private readonly AgentSessionState _session;
    private readonly AgentDocumentRegistry _docs;
    private readonly AgentDispatcher _dispatcher;
    private readonly AgentPresenter _presenter = new();
    private readonly AgentRunRecordStore _runs;
    private readonly AgentRunGuard _runGuard;
    private readonly string _pipeName;
    private readonly string _instanceFilePath;
    private readonly AgentPipeServer _pipeServer;
    private int _warmUpQueued;
    private bool _disposed;

    public AgentHost(PyCivilPaths paths, Dispatcher uiDispatcher, Func<IntPtr> mainWindowHandleProvider)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _mainWindowHandleProvider = mainWindowHandleProvider ?? throw new ArgumentNullException(nameof(mainWindowHandleProvider));

        AgentConfig cfg = PyCivilApp.Config.Agent ?? new AgentConfig();
        _session = new AgentSessionState(cfg.SessionStart);
        _docs = new AgentDocumentRegistry(_session);
        _dispatcher = new AgentDispatcher(uiDispatcher, mainWindowHandleProvider);
        _runs = new AgentRunRecordStore(paths.AgentRunsDirectory);
        _runGuard = new AgentRunGuard(_dispatcher, _docs, _presenter, _runs, mainWindowHandleProvider);

        _pipeName = AgentPipeName.Create(Environment.ProcessId);
        _instanceFilePath = Path.Combine(paths.AgentInstancesDirectory, $"{Environment.ProcessId}.json");
        _pipeServer = new AgentPipeServer(
            _pipeName,
            HandlePipeLine,
            stoppedListening: _ => RemoveInstanceFile(),
            logWarn: msg => PyCivilLog.Warn("Agent", msg));
    }

    public AgentSessionState Session => _session;
    public AgentDocumentRegistry Documents => _docs;
    public string PipeName => _pipeName;

    public void Start()
    {
        _docs.Attach();
        _pipeServer.Start();
        WriteInstanceFile();
        PyCivilLog.Info("Agent", $"Agent host listening on named pipe '{_pipeName}'.");
    }

    public void RefreshConfig(AgentConfig config)
    {
        _session.StartMode = config.SessionStart;
    }

    public void StartSessionFromUserCommand()
    {
        IReadOnlyList<string> openKeys = _docs.GetOpenDocumentKeys();
        if (openKeys.Count == 0)
        {
            PyCivilApp.WriteToEditor("Open at least one drawing before starting an agent session.");
            return;
        }

        _session.StartByUser(_userGrant, openKeys);
        PyCivilApp.WriteToEditor($"Agent session started ({_session.SessionId}) covering {openKeys.Count} open drawing(s).");
    }

    public void ResumeSessionFromUserCommand()
    {
        _session.ResumeByUser(_userGrant);
        PyCivilApp.WriteToEditor($"Agent session resumed ({_session.SessionId}).");
    }

    public void PauseSessionFromUserCommand()
    {
        _session.PauseByUser();
        PyCivilApp.WriteToEditor("Agent session paused.");
    }

    public void EndSessionFromUserCommand()
    {
        _session.EndByUser();
        PyCivilApp.WriteToEditor("Agent session ended.");
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        RemoveInstanceFile();
        _pipeServer.Dispose();
        _dispatcher.Shutdown();
        _docs.Dispose();
        PyCivilLog.Info("Agent", "Agent host stopped.");
    }

    private string HandlePipeLine(string line, CancellationToken callerGone)
    {
        JsonObject? request;
        try
        {
            request = JsonNode.Parse(line) as JsonObject;
        }
        catch (JsonException ex)
        {
            return FormatError(null, -32700, $"Parse error: {ex.Message}", "parse_error", AgentOutcome.NotRun);
        }

        if (request is null)
            return FormatError(null, -32600, "Invalid JSON-RPC request.", AgentErrorCodes.InvalidParams, AgentOutcome.NotRun);

        JsonNode? id = request["id"]?.DeepClone();
        string? method = request["method"]?.GetValue<string>();
        JsonObject parameters = request["params"] as JsonObject ?? new JsonObject();
        string? requestId = id is JsonValue idVal && idVal.TryGetValue(out string? s) ? s : null;

        if (string.IsNullOrWhiteSpace(method))
            return FormatError(id, -32600, "Missing method.", AgentErrorCodes.InvalidParams, AgentOutcome.NotRun);

        try
        {
            JsonNode? result = DispatchMethod(method, parameters, requestId, callerGone);
            var reply = new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = id,
                ["result"] = result,
            };
            return reply.ToJsonString();
        }
        catch (AgentException ex)
        {
            var data = new JsonObject
            {
                ["type"] = ex.Code,
                ["outcome"] = ex.Outcome ?? AgentOutcome.Unknown,
            };
            if (ex.RunId is not null)
                data["run_id"] = ex.RunId;
            if (ex.RequestId is not null)
                data["request_id"] = ex.RequestId;
            if (ex.Details is not null)
            {
                foreach (KeyValuePair<string, JsonNode?> kvp in ex.Details)
                {
                    if (!data.ContainsKey(kvp.Key))
                        data[kvp.Key] = kvp.Value?.DeepClone();
                }
            }

            return FormatError(id, -32000, ex.HostMessage, data);
        }
        catch (Exception ex)
        {
            PyCivilLog.Error("Agent", $"Unhandled error handling pipe method '{method}'.", ex);
            return FormatError(id, -32603, $"Internal error: {ex.Message}", AgentErrorCodes.InternalError, AgentOutcome.Unknown);
        }
    }

    private JsonNode? DispatchMethod(string method, JsonObject parameters, string? requestId, CancellationToken callerGone)
    {
        switch (method)
        {
            case "ping":
                QueueWarmUpOnce();
                return new JsonObject
                {
                    ["ok"] = true,
                    ["pid"] = Environment.ProcessId,
                    ["civil_version"] = PyCivilApp.HostYear.ToString(CultureInfo.InvariantCulture),
                    ["series"] = HostVersionInfo.ResolveSeriesFromYear(PyCivilApp.HostYear),
                    ["session"] = _session.ToJson(),
                };

            case "lookup_api":
                return AgentApiLookup.Lookup(parameters["name"]?.GetValue<string>());

            case "session_status":
                return _session.ToJson();

            case "pause_session":
                _session.PauseByAgent();
                return _session.ToJson();

            case "end_session":
                _session.EndByAgent();
                return _session.ToJson();

            case "request_session":
                return HandleRequestSession(parameters);

            case "get_context":
                QueueWarmUpOnce();
                return _dispatcher.Invoke(
                    () => AgentContextBuilder.Build(_session, _docs, includeDelta: true),
                    DefaultStartTimeout,
                    failFastOnModalDialog: true);

            case "inspect_elements":
                return _dispatcher.Invoke(
                    () => HandleInspectElements(parameters),
                    DefaultStartTimeout,
                    failFastOnModalDialog: false);

            case "show":
                return _dispatcher.Invoke(
                    () => HandleShow(parameters),
                    DefaultStartTimeout,
                    failFastOnModalDialog: false);

            case "run":
                return _dispatcher.Invoke(
                    () => HandleRun(parameters, requestId, callerGone),
                    DefaultStartTimeout,
                    failFastOnModalDialog: false);

            default:
                throw new AgentException(AgentErrorCodes.InvalidParams, $"Unknown pipe method '{method}'.", AgentOutcome.NotRun);
        }
    }

    private JsonObject HandleRequestSession(JsonObject parameters)
    {
        string? reason = parameters["reason"]?.GetValue<string>()?.Trim();
        string? client = parameters["client"]?.GetValue<string>()?.Trim();

        if (!_session.TryRecordSessionRequest(DateTime.UtcNow, RequestSessionCooldown))
        {
            throw new AgentException(
                AgentErrorCodes.CivilBusy,
                "A session request prompt was already shown within the last minute. Wait before asking again.",
                AgentOutcome.NotRun);
        }

        return (JsonObject)_dispatcher.Invoke(() =>
        {
            IReadOnlyList<string> openKeys = _docs.GetOpenDocumentKeys();
            if (openKeys.Count == 0)
            {
                return new JsonObject
                {
                    ["approved"] = false,
                    ["message"] = "No drawing is open in Civil 3D.",
                    ["session"] = _session.ToJson(),
                };
            }

            AgentUser32.FlashWindow(_mainWindowHandleProvider());
            string caller = string.IsNullOrWhiteSpace(client) ? "An MCP client" : $"MCP client '{client}'";
            string body = $"{caller} requests permission to access the {openKeys.Count} open drawing(s) in Civil 3D.\n\n"
                + (string.IsNullOrWhiteSpace(reason) ? string.Empty : $"Reason: {reason}\n\n")
                + "Start agent session?";

            System.Windows.Forms.DialogResult answer = System.Windows.Forms.MessageBox.Show(
                body,
                "PyCivil Agent — Session Request",
                System.Windows.Forms.MessageBoxButtons.YesNo,
                System.Windows.Forms.MessageBoxIcon.Question,
                System.Windows.Forms.MessageBoxDefaultButton.Button2);

            if (answer == System.Windows.Forms.DialogResult.Yes)
            {
                _session.StartByUser(_userGrant, openKeys);
                return new JsonObject
                {
                    ["approved"] = true,
                    ["session"] = _session.ToJson(),
                };
            }

            return new JsonObject
            {
                ["approved"] = false,
                ["session"] = _session.ToJson(),
            };
        }, DefaultStartTimeout, failFastOnModalDialog: false)!;
    }

    private JsonObject HandleInspectElements(JsonObject parameters)
    {
        string? docKey = parameters["document"]?.GetValue<string>();
        _session.EnsureDocumentAllowed(docKey, allowNoDocument: false, _docs.GetOpenDocumentKeys());
        (Document doc, string resolvedKey) = _docs.ResolveDocument(docKey, requireActive: false);

        List<string> handles = ReadStringArray(parameters["handles"]);
        bool includeParams = parameters["parameters"]?.GetValue<bool>() ?? true;

        JsonObject result = AgentInspector.Inspect(doc, handles, includeParams);
        result["document"] = resolvedKey;
        JsonObject? delta = _docs.DrainSinceLastCall();
        if (delta is not null)
            result["since_last_call"] = delta;
        return result;
    }

    private JsonObject HandleShow(JsonObject parameters)
    {
        string? docKey = parameters["document"]?.GetValue<string>();
        _session.EnsureDocumentAllowed(docKey, allowNoDocument: false, _docs.GetOpenDocumentKeys());
        (Document doc, string resolvedKey) = _docs.ResolveDocument(docKey, requireActive: true);

        string action = parameters["action"]?.GetValue<string>() ?? "select";
        List<string> handles = ReadStringArray(parameters["handles"]);
        List<string> layers = ReadStringArray(parameters["layers"]);
        bool zoom = parameters["zoom"]?.GetValue<bool>() ?? false;

        JsonObject result = _presenter.Show(doc, action, handles, layers, zoom);
        result["document"] = resolvedKey;
        JsonObject? delta = _docs.DrainSinceLastCall();
        if (delta is not null)
            result["since_last_call"] = delta;
        return result;
    }

    private JsonObject HandleRun(JsonObject parameters, string? requestId, CancellationToken callerGone)
    {
        string? docKey = parameters["document"]?.GetValue<string>();
        _session.EnsureDocumentAllowed(docKey, allowNoDocument: false, _docs.GetOpenDocumentKeys());
        (Document doc, string resolvedKey) = _docs.ResolveDocument(docKey, requireActive: false);

        string mode = parameters["mode"]?.GetValue<string>() ?? "query";
        string title = parameters["title"]?.GetValue<string>()?.Trim() ?? "Agent Run";
        string? reason = parameters["reason"]?.GetValue<string>()?.Trim();
        string script = parameters["script"]?.GetValue<string>() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(script))
            throw new AgentException(AgentErrorCodes.InvalidParams, "'script' is required.", AgentOutcome.NotRun);

        string inputsJson = parameters["inputs"]?.ToJsonString() ?? "{}";
        double timeoutSeconds = parameters["timeout_s"]?.GetValue<double>() ?? 300.0;
        timeoutSeconds = Math.Clamp(timeoutSeconds, 0.001, 3600.0);
        string? workspace = parameters["workspace"]?.GetValue<string>();
        JsonObject? sinceLastCall = _docs.DrainSinceLastCall();

        return _runGuard.ExecuteRun(
            doc,
            resolvedKey,
            mode,
            title,
            reason,
            script,
            inputsJson,
            timeoutSeconds,
            workspace,
            requestId,
            callerGone,
            sinceLastCall);
    }

    private void QueueWarmUpOnce()
    {
        if (Interlocked.Exchange(ref _warmUpQueued, 1) != 0)
            return;

        _dispatcher.Post(AgentScriptRunner.WarmUp);
    }

    private void WriteInstanceFile()
    {
        try
        {
            Directory.CreateDirectory(_paths.AgentInstancesDirectory);
            var instance = new AgentInstance
            {
                ProcessId = Environment.ProcessId,
                Pipe = _pipeName,
                CivilVersion = PyCivilApp.HostYear.ToString(CultureInfo.InvariantCulture),
                Series = HostVersionInfo.ResolveSeriesFromYear(PyCivilApp.HostYear),
                HostDisplayName = PyCivilApp.HostDisplayName,
                PyCivilVersion = PyCivilConstants.GetVersion(),
                Engine = PyCivilApp.ScriptEngine.EngineName,
                Started = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            };

            string temp = _instanceFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(temp, instance.ToJson(includePipe: true).ToJsonString(new JsonSerializerOptions { WriteIndented = true }), Utf8NoBom);
            File.Move(temp, _instanceFilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            PyCivilLog.Warn("Agent", $"Could not write agent instance registration file: {ex.Message}");
        }
    }

    private void RemoveInstanceFile()
    {
        try
        {
            if (File.Exists(_instanceFilePath))
                File.Delete(_instanceFilePath);
        }
        catch
        {
            // Best-effort cleanup.
        }
    }

    private static List<string> ReadStringArray(JsonNode? node)
    {
        var list = new List<string>();
        if (node is not JsonArray arr)
            return list;

        foreach (JsonNode? item in arr)
        {
            if (item is JsonValue val && val.TryGetValue(out string? s))
                list.Add(s);
        }

        return list;
    }

    private static string FormatError(JsonNode? id, int code, string message, string errorType, string outcome) =>
        FormatError(id, code, message, new JsonObject { ["type"] = errorType, ["outcome"] = outcome });

    private static string FormatError(JsonNode? id, int code, string message, JsonObject data)
    {
        var obj = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["error"] = new JsonObject
            {
                ["code"] = code,
                ["message"] = message,
                ["data"] = data,
            },
        };
        return obj.ToJsonString();
    }
}
