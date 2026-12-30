using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using PyCivil.Core;
using PyCivil.Core.Agent;

namespace PyCivil.CLI;

/// <summary>
/// Zero-dependency dual-era Model Context Protocol (MCP) JSON-RPC 2.0 server over stdio.
/// Routes live Civil 3D tool calls to running <c>PyCivil.Civil3D</c> agent hosts over per-user
/// Windows named pipes and reads run records directly from disk.
/// </summary>
public sealed class McpServer
{
    private const string LatestLegacyVersion = "2025-06-18";
    private static readonly string[] SupportedLegacyVersions =
    [
        "2025-06-18",
        "2025-03-26",
        "2024-11-05",
    ];

    private static readonly TimeSpan ProgressInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan AbandonedCallsWait = TimeSpan.FromSeconds(10);

    /// <summary>Default grace period to let in-flight calls complete after stdin EOF.</summary>
    public static readonly TimeSpan DefaultInputClosedGracePeriod = TimeSpan.FromMinutes(5);

    private const int MaxTitleLength = 120;
    private const int MaxReasonLength = 300;
    private const int MaxInspectHandles = 50;
    private const int MaxRunResultPage = AgentRunRecordStore.MaxResultPageChars;

    private const string ServerInstructions =
        "pyCivil MCP connects to running Autodesk Civil 3D 2025-2027 sessions via a local named pipe.\n"
        + "Workflow:\n"
        + "1. Call get_context first to discover open drawings and their opaque `document` keys (call list_civil_instances if multiple sessions may be open).\n"
        + "2. If a model call fails with session_inactive, call request_session with a brief reason and wait for the user to approve it in Civil 3D (or run PYCIVILAGENT).\n"
        + "3. Before writing AutoCAD/Civil 3D API code, check signatures with lookup_civil_api.\n"
        + "4. Scripts run on IronPython 3.4.3 (Python 3.4 syntax): DO NOT use f-strings; use \"{0}\".format(val). Assign `result` to return JSON data.\n"
        + "5. Prefer run_query for read-only inspection and run_modify with dry_run=true to preview changes before requesting commit approval.";

    private readonly TextReader _input;
    private readonly TextWriter _output;
    private readonly PyCivilPaths _paths;
    private readonly AgentRunRecordStore _runs;
    private readonly string? _defaultCivil;
    private readonly TimeSpan _inputClosedGracePeriod;
    private readonly object _writeLock = new();
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _civilGates = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _pendingCalls = new(StringComparer.Ordinal);
    private readonly AsyncLocal<CancellationToken> _callCancellation = new();
    private readonly AsyncLocal<string?> _sentRequestId = new();
    private readonly AsyncLocal<string?> _callClientName = new();
    private readonly List<McpTool> _tools;
    private volatile string? _legacyClientName;

    /// <summary>
    /// Initializes a new instance of <see cref="McpServer"/>.
    /// </summary>
    public McpServer(
        TextReader input,
        TextWriter output,
        PyCivilPaths? paths = null,
        string? defaultCivil = null,
        TimeSpan? inputClosedGracePeriod = null)
    {
        _input = input ?? throw new ArgumentNullException(nameof(input));
        _output = output ?? throw new ArgumentNullException(nameof(output));
        _paths = paths ?? new PyCivilPaths();
        _runs = new AgentRunRecordStore(_paths.AgentRunsDirectory);
        _defaultCivil = string.IsNullOrWhiteSpace(defaultCivil) ? null : defaultCivil.Trim();
        _inputClosedGracePeriod = inputClosedGracePeriod ?? DefaultInputClosedGracePeriod;
        _tools = CreateTools();
    }

    /// <summary>
    /// Reads newline-delimited JSON-RPC 2.0 messages until EOF and writes responses to stdout.
    /// </summary>
    public int RunLoop()
    {
        var inFlight = new List<(Task Task, CancellationTokenSource Cancellation, string Key)>();
        var lines = new BoundedLineReader(_input);

        while (true)
        {
            string? line;
            try
            {
                line = lines.ReadLine();
            }
            catch (InvalidDataException ex)
            {
                Write(CreateError(null, -32700, $"Parse error: {ex.Message}"));
                continue;
            }

            if (line is null)
                break;

            if (string.IsNullOrWhiteSpace(line))
                continue;

            JsonObject? message;
            try
            {
                message = JsonNode.Parse(line) as JsonObject;
                if (message is null)
                {
                    Write(CreateError(null, -32600, "Invalid Request"));
                    continue;
                }
            }
            catch (JsonException)
            {
                Write(CreateError(null, -32700, "Parse error"));
                continue;
            }

            string? method = GetString(message["method"]);
            JsonNode? id = message["id"]?.DeepClone();

            // Notifications have no id.
            if (id is null)
            {
                if (method == "notifications/cancelled" && GetString(message["jsonrpc"]) == "2.0")
                    Cancel((message["params"] as JsonObject)?["requestId"]);
                continue;
            }

            if (id is not JsonValue idVal || !IsValidId(idVal))
            {
                Write(CreateError(null, -32600, "Invalid Request"));
                continue;
            }

            if (method is null)
            {
                Write(CreateError(id, -32600, "Invalid Request"));
                continue;
            }

            JsonObject parameters = message["params"] as JsonObject ?? new JsonObject();
            bool modern = McpProtocol.IsModern(parameters);
            if (modern && !IsModernId(idVal))
            {
                Write(CreateError(null, -32600, "Invalid Request: a modern request needs a string or integer id."));
                continue;
            }

            try
            {
                if (modern)
                    McpProtocol.Validate(parameters);

                switch (method)
                {
                    case "initialize" when !modern:
                        if (GetString(parameters["protocolVersion"]) is null)
                        {
                            Write(CreateError(id, -32602, "Invalid params: missing or invalid 'protocolVersion'; expected a string."));
                            break;
                        }
                        Write(CreateResult(id, Initialize(parameters)));
                        break;

                    case "ping":
                        Write(CreateResult(id, Envelope(modern, new JsonObject())));
                        break;

                    case "server/discover" when modern:
                        Write(CreateResult(id, McpProtocol.Discover(ServerInstructions)));
                        break;

                    case "tools/list":
                    {
                        var toolArray = new JsonArray();
                        foreach (McpTool tool in _tools)
                            toolArray.Add(tool.Describe());
                        Write(CreateResult(id, Envelope(modern, new JsonObject { ["tools"] = toolArray }, cacheable: true)));
                        break;
                    }

                    case "tools/call":
                    {
                        inFlight.RemoveAll(call => call.Task.IsCompleted);
                        var cts = new CancellationTokenSource();
                        string key = id.ToJsonString();
                        bool tracked = _pendingCalls.TryAdd(key, cts);
                        inFlight.Add((Task.Run(() =>
                        {
                            try
                            {
                                CallTool(id, parameters, cts, modern);
                            }
                            finally
                            {
                                if (tracked)
                                    _pendingCalls.TryRemove(key, out _);
                            }
                        }), cts, key));
                        break;
                    }

                    default:
                        Write(CreateError(id, -32601, "Method not found"));
                        break;
                }
            }
            catch (McpRequestException ex)
            {
                Write(CreateError(id, ex.Code, ex.Message, ex.Details));
            }
            catch
            {
                Write(CreateError(id, -32603, "Internal error"));
            }
        }

        Task[] openTasks = inFlight.Select(c => c.Task).ToArray();
        if (openTasks.Length == 0 || Task.WaitAll(openTasks, _inputClosedGracePeriod))
            return 0;

        foreach (var call in inFlight)
            Cancel(call.Cancellation);

        _ = Task.WaitAll(openTasks, AbandonedCallsWait);
        return 0;
    }

    private static JsonObject Envelope(bool modern, JsonObject result, bool cacheable = false, string cacheScope = "public") =>
        modern ? McpProtocol.Complete(result, cacheable, cacheScope) : result;

    private JsonObject Initialize(JsonObject parameters)
    {
        _legacyClientName = ((parameters["clientInfo"] as JsonObject)?["name"] is JsonValue nv && nv.TryGetValue(out string? cn))
            ? cn
            : null;

        string? requested = GetString(parameters["protocolVersion"]);
        string negotiated = requested is not null && SupportedLegacyVersions.Contains(requested, StringComparer.Ordinal)
            ? requested
            : LatestLegacyVersion;

        return new JsonObject
        {
            ["protocolVersion"] = negotiated,
            ["capabilities"] = new JsonObject
            {
                ["tools"] = new JsonObject { ["listChanged"] = false },
            },
            ["serverInfo"] = new JsonObject
            {
                ["name"] = "pycivil",
                ["title"] = "pyCivil",
                ["version"] = PyCivilConstants.GetVersion(),
            },
            ["instructions"] = ServerInstructions,
        };
    }

    private void Cancel(JsonNode? requestId)
    {
        if (requestId is null)
            return;
        if (_pendingCalls.TryGetValue(requestId.ToJsonString(), out CancellationTokenSource? cts))
            Cancel(cts);
    }

    private static void Cancel(CancellationTokenSource cts)
    {
        if (!Monitor.TryEnter(cts))
            return;
        try
        {
            cts.Cancel();
        }
        finally
        {
            Monitor.Exit(cts);
        }
    }

    private void CallTool(JsonNode id, JsonObject parameters, CancellationTokenSource cts, bool modern)
    {
        _callCancellation.Value = cts.Token;
        _sentRequestId.Value = null;
        _callClientName.Value = modern ? McpProtocol.ClientName(parameters) : _legacyClientName;
        Timer? progress = null;

        try
        {
            JsonObject result;
            try
            {
                string? name = GetString(parameters["name"]);
                if (string.IsNullOrWhiteSpace(name))
                {
                    AnswerUnlessCancelled(cts, CreateError(id, -32602, "Invalid params: missing or invalid 'name'; expected a non-empty string."));
                    return;
                }

                if (parameters["arguments"] is not null and not JsonObject)
                {
                    AnswerUnlessCancelled(cts, CreateError(id, -32602, "Invalid params: 'arguments' must be an object."));
                    return;
                }

                JsonObject arguments = parameters["arguments"] as JsonObject ?? new JsonObject();
                JsonNode? progressToken = (parameters["_meta"] as JsonObject)?["progressToken"]?.DeepClone();
                progress = StartProgress(progressToken);

                JsonNode? payload = Dispatch(name, arguments);
                bool isError = payload is JsonObject obj && GetString(obj["status"]) == "error";
                string text = payload is null ? "null" : payload.ToJsonString();
                result = ToolResult(text, isError);
            }
            catch (AgentException ex)
            {
                result = ToolResult(ex.ToJson().ToJsonString(), isError: true);
            }
            catch (Exception) when (_sentRequestId.Value is not null)
            {
                result = ToolResult(
                    new AgentException(
                        AgentErrorCodes.ServerError,
                        "Civil 3D answered, but pycivil could not process the answer.",
                        AgentOutcome.Unknown,
                        _sentRequestId.Value).ToJson().ToJsonString(),
                    isError: true);
            }
            catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
            {
                result = ToolResult(
                    new JsonObject
                    {
                        ["error"] = AgentErrorCodes.InvalidParams,
                        ["message"] = "Invalid tool argument type or format.",
                    }.ToJsonString(),
                    isError: true);
            }
            catch (Exception ex)
            {
                result = ToolResult(
                    new JsonObject
                    {
                        ["error"] = AgentErrorCodes.ServerError,
                        ["message"] = $"The pycivil MCP server failed ({ex.GetType().Name}). No request was sent to Civil 3D.",
                    }.ToJsonString(),
                    isError: true);
            }

            StopProgress(progress);
            progress = null;
            AnswerUnlessCancelled(cts, CreateResult(id, Envelope(modern, result)));
        }
        finally
        {
            StopProgress(progress);
        }
    }

    private void AnswerUnlessCancelled(CancellationTokenSource cts, JsonObject message)
    {
        lock (_writeLock)
        {
            lock (cts)
            {
                if (!cts.IsCancellationRequested)
                    WriteUnlessClosed(message);
            }
        }
    }

    private JsonNode? Dispatch(string name, JsonObject arguments)
    {
        McpTool tool = _tools.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.Ordinal))
            ?? throw new AgentException(AgentErrorCodes.UnknownTool, $"Unknown tool: {name}");
        return tool.Handle(arguments);
    }

    private SemaphoreSlim GateFor(AgentInstance instance) =>
        _civilGates.GetOrAdd(instance.Pipe, _ => new SemaphoreSlim(1, 1));

    private JsonObject ListInstances()
    {
        List<AgentInstance> discovered = AgentPipeClient.GetInstances(_paths.AgentInstancesDirectory);
        Task<JsonObject>[] probes = discovered.Select(inst => Task.Run(() => DescribeInstance(inst))).ToArray();
        Task.WaitAll(probes);

        var array = new JsonArray();
        foreach (Task<JsonObject> probe in probes)
            array.Add(probe.Result);

        return new JsonObject
        {
            ["instances"] = array,
            ["default_selector"] = _defaultCivil,
        };
    }

    private JsonObject DescribeInstance(AgentInstance instance)
    {
        JsonObject entry = instance.ToJson(includePipe: false);
        SemaphoreSlim gate = GateFor(instance);
        if (!gate.Wait(0))
        {
            entry["busy"] = true;
            return entry;
        }

        try
        {
            JsonObject pong = AgentPipeClient.Ping(instance, WithClient(new JsonObject()));
            entry["responding"] = true;
            if (pong["session"] is JsonObject session)
                entry["session"] = session.DeepClone();
        }
        catch (AgentException ex) when (ex.Code == AgentErrorCodes.CivilBusy && AgentPipeClient.PipeExists(instance.Pipe))
        {
            entry["busy"] = true;
        }
        catch (AgentException)
        {
            entry["responding"] = false;
        }
        finally
        {
            gate.Release();
        }

        return entry;
    }

    private JsonNode? CallCivil(JObjectProxy arguments, string method, JsonObject parameters, bool exclusive = true)
    {
        string? selector = GetSelector(arguments.Node);
        AgentInstance instance = AgentPipeClient.Resolve(
            string.IsNullOrWhiteSpace(selector) ? _defaultCivil : selector,
            _paths.AgentInstancesDirectory);

        string requestId = AgentPipeClient.NewRequestId();
        CancellationToken cancellation = _callCancellation.Value;
        WithClient(parameters);

        if (!exclusive)
        {
            _sentRequestId.Value ??= requestId;
            try
            {
                return AgentPipeClient.Call(instance, method, parameters, cancellation, requestId);
            }
            catch (AgentException ex) when (ex.Code == AgentErrorCodes.CivilBusy && !cancellation.IsCancellationRequested)
            {
                // Fall through and wait on the instance gate like any other call.
            }
        }

        SemaphoreSlim gate = GateFor(instance);
        try
        {
            gate.Wait(cancellation);
        }
        catch (OperationCanceledException)
        {
            throw new AgentException(
                AgentErrorCodes.Cancelled,
                "The call was cancelled while waiting for an earlier call to the same Civil 3D instance. The request was not sent, so it is safe to send again.",
                AgentOutcome.NotSent);
        }

        try
        {
            JsonNode? answer = AgentPipeClient.Call(instance, method, parameters, cancellation, requestId);
            if (method == "run" || _sentRequestId.Value is null)
                _sentRequestId.Value = requestId;
            return answer;
        }
        finally
        {
            gate.Release();
        }
    }

    private JsonObject WithClient(JsonObject parameters)
    {
        string? name = _callClientName.Value;
        if (!string.IsNullOrWhiteSpace(name))
            parameters["client"] = name;
        return parameters;
    }

    private JsonObject RunScript(JsonObject arguments, string mode)
    {
        string? script = GetString(arguments["script"]);
        if (string.IsNullOrWhiteSpace(script))
            throw new AgentException(AgentErrorCodes.InvalidParams, "'script' is required.");

        var parameters = WithTitle(arguments, new JsonObject
        {
            ["script"] = script,
            ["mode"] = mode,
            ["inputs"] = arguments["inputs"]?.DeepClone() ?? new JsonObject(),
        });
        WithDocument(arguments, parameters);

        if (arguments["workspace"] is not null)
            parameters["workspace"] = arguments["workspace"]!.DeepClone();
        if (arguments["timeout_s"] is not null)
            parameters["timeout_s"] = arguments["timeout_s"]!.DeepClone();

        JsonObject raw = CallCivil(new JObjectProxy(arguments), "run", parameters) as JsonObject
            ?? new JsonObject { ["status"] = "error" };
        JsonObject compact = AgentRunResultCompactor.Compact(raw);
        EnrichMissingApiHint(arguments, compact);
        return compact;
    }

    private void EnrichMissingApiHint(JsonObject arguments, JsonObject compact)
    {
        if (compact["error"] is not JsonObject error)
            return;

        string? missing = AgentRunResultCompactor.ExtractMissingApiName(error);
        if (missing is null)
            return;

        try
        {
            if (CallCivil(new JObjectProxy(arguments), "lookup_api", new JsonObject { ["name"] = missing }, exclusive: false) is JsonObject lookup
                && lookup["found"]?.GetValue<bool>() == true)
            {
                string? pyImport = GetString(lookup["python_import"]);
                if (!string.IsNullOrWhiteSpace(pyImport))
                    error["hint"] = $"Found '{missing}'. Import with: {pyImport}. Call lookup_civil_api(name='{missing}') for members.";
            }
        }
        catch
        {
            // Hint enrichment is best-effort.
        }
    }

    private JsonNode? LookupCivilApi(JsonObject arguments)
    {
        string? name = GetString(arguments["name"]);
        if (string.IsNullOrWhiteSpace(name))
            name = GetString(arguments["query"]);
        if (string.IsNullOrWhiteSpace(name))
            throw new AgentException(AgentErrorCodes.InvalidParams, "'name' (or its alias 'query') is required.");

        return CallCivil(new JObjectProxy(arguments), "lookup_api", new JsonObject { ["name"] = name }, exclusive: false);
    }

    private JsonObject GetRun(JsonObject arguments)
    {
        string? runId = GetString(arguments["run_id"]);
        if (string.IsNullOrWhiteSpace(runId))
            throw new AgentException(AgentErrorCodes.InvalidParams, "'run_id' is required.");

        int? offset = arguments["offset"] is JsonValue ov ? ov.GetValue<int>() : null;
        int? length = arguments["length"] is JsonValue lv ? lv.GetValue<int>() : null;
        return _runs.ReadRun(runId, offset, length);
    }

    private static JsonObject WithTitle(JsonObject arguments, JsonObject parameters)
    {
        string? title = GetString(arguments["title"])?.Trim();
        if (string.IsNullOrEmpty(title))
            throw new AgentException(AgentErrorCodes.InvalidParams, "'title' is required: briefly describe what this call does.");
        if (title.Length > MaxTitleLength)
            throw new AgentException(AgentErrorCodes.InvalidParams, $"'title' must be at most {MaxTitleLength} characters.");

        parameters["title"] = title;
        string? reason = Reason(arguments);
        if (reason is not null)
            parameters["reason"] = reason;
        return parameters;
    }

    private static JsonObject WithDocument(JsonObject arguments, JsonObject parameters)
    {
        string? key = GetString(arguments["document"])?.Trim();
        if (string.IsNullOrEmpty(key))
            throw new AgentException(AgentErrorCodes.InvalidParams, "'document' is required: pass a drawing key from get_context's open_documents.");
        parameters["document"] = key;
        return parameters;
    }

    private static string? Reason(JsonObject arguments)
    {
        string? reason = GetString(arguments["reason"])?.Trim();
        if (reason is not null && reason.Length > MaxReasonLength)
            throw new AgentException(AgentErrorCodes.InvalidParams, $"'reason' must be at most {MaxReasonLength} characters.");
        return string.IsNullOrEmpty(reason) ? null : reason;
    }

    private static string? GetSelector(JsonObject arguments)
    {
        JsonNode? node = arguments["civil"];
        if (node is null || node is not JsonValue val)
            return null;
        if (val.TryGetValue(out string? str))
            return str;
        if (val.TryGetValue(out int num))
            return num.ToString(CultureInfo.InvariantCulture);
        if (val.TryGetValue(out long lnum))
            return lnum.ToString(CultureInfo.InvariantCulture);
        return null;
    }

    private Timer? StartProgress(JsonNode? progressToken)
    {
        if (progressToken is null)
            return null;

        int ticks = 0;
        return new Timer(_ =>
        {
            ticks++;
            WriteUnlessClosed(new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["method"] = "notifications/progress",
                ["params"] = new JsonObject
                {
                    ["progressToken"] = progressToken.DeepClone(),
                    ["progress"] = ticks,
                    ["message"] = "Waiting for Civil 3D (a modify run waits for user approval inside Civil 3D)",
                },
            });
        }, null, ProgressInterval, ProgressInterval);
    }

    private static void StopProgress(Timer? progress)
    {
        if (progress is null)
            return;
        using var finished = new ManualResetEvent(false);
        progress.Dispose(finished);
        finished.WaitOne();
    }

    private void Write(JsonObject message)
    {
        string text = message.ToJsonString();
        lock (_writeLock)
        {
            _output.WriteLine(text);
            _output.Flush();
        }
    }

    private void WriteUnlessClosed(JsonObject message)
    {
        try
        {
            Write(message);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
        }
    }

    private static JsonObject CreateResult(JsonNode id, JsonObject result) =>
        new()
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id.DeepClone(),
            ["result"] = result,
        };

    private static JsonObject CreateError(JsonNode? id, int code, string message, JsonObject? data = null)
    {
        var error = new JsonObject
        {
            ["code"] = code,
            ["message"] = message,
        };
        if (data is not null)
            error["data"] = data.DeepClone();

        return new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id?.DeepClone(),
            ["error"] = error,
        };
    }

    private static JsonObject ToolResult(string text, bool isError) =>
        new()
        {
            ["content"] = new JsonArray
            {
                new JsonObject
                {
                    ["type"] = "text",
                    ["text"] = text,
                },
            },
            ["isError"] = isError,
        };

    private static JsonObject CivilProperty() =>
        new()
        {
            ["type"] = new JsonArray("string", "integer", "null"),
            ["description"] = "Target Civil 3D session: year (e.g. \"2026\"), series (\"R25\"/\"R26\"), or process id. Optional when only one session is running.",
        };

    private static JsonObject DocumentProperty(string? description = null) =>
        new()
        {
            ["type"] = "string",
            ["description"] = description ?? "Opaque drawing key from get_context (open_documents[].key).",
        };

    private static JsonObject TitleProperty(string? description = null) =>
        new()
        {
            ["type"] = "string",
            ["maxLength"] = MaxTitleLength,
            ["description"] = description ?? "Brief summary of what this call does, shown to the user inside Civil 3D.",
        };

    private static JsonObject ReasonProperty(string? description = null) =>
        new()
        {
            ["type"] = "string",
            ["maxLength"] = MaxReasonLength,
            ["description"] = description ?? "Optional reason explaining why this call is needed.",
        };

    private static JsonObject TimeoutProperty() =>
        new()
        {
            ["type"] = "number",
            ["minimum"] = 0.001,
            ["maximum"] = 3600,
            ["description"] = "Seconds the script may run before stopping and rolling back (default 300, max 3600).",
        };

    private static JsonObject WorkspaceProperty() =>
        new()
        {
            ["type"] = "string",
            ["description"] = "Absolute path to a folder containing helper Python modules, appended last to sys.path and re-imported fresh each run.",
        };

    private List<McpTool> CreateTools() =>
    [
        new McpTool(
            "list_civil_instances",
            readOnly: true,
            destructive: false,
            openWorld: false,
            required: [],
            description: "List running Civil 3D sessions hosting the pyCivil agent named pipe, with their version, series, PID, responsiveness, and session state.",
            properties: () => new JsonObject(),
            handler: _ => ListInstances()),

        new McpTool(
            "request_session",
            readOnly: true,
            destructive: false,
            openWorld: false,
            required: [],
            description: "Prompt the user inside Civil 3D to authorize an agent session on open drawings. Rate-limited to once per minute; only the user can approve.",
            properties: () => new JsonObject
            {
                ["reason"] = ReasonProperty("Why you need access to the open Civil 3D drawings."),
                ["civil"] = CivilProperty(),
            },
            handler: args => CallCivil(new JObjectProxy(args), "request_session", new JsonObject { ["reason"] = Reason(args) })),

        new McpTool(
            "get_context",
            readOnly: true,
            destructive: false,
            openWorld: false,
            required: [],
            description: "Snapshot of the target Civil 3D host: version, series, scripting notes, agent policy/session, open drawings with `key` values, active drawing summary, and changes since the last call. Call this first.",
            properties: () => new JsonObject
            {
                ["civil"] = CivilProperty(),
            },
            handler: args => CallCivil(new JObjectProxy(args), "get_context", new JsonObject())),

        new McpTool(
            "inspect_elements",
            readOnly: true,
            destructive: false,
            openWorld: false,
            required: ["handles", "title", "document"],
            description: "Inspect up to 50 AutoCAD/Civil 3D entities by hex handle inside a read-only transaction: class, layer, bounds, metadata, scalar properties, and XData apps.",
            properties: () => new JsonObject
            {
                ["handles"] = new JsonObject
                {
                    ["type"] = "array",
                    ["items"] = new JsonObject { ["type"] = "string" },
                    ["minItems"] = 1,
                    ["maxItems"] = MaxInspectHandles,
                    ["description"] = "Hex entity handles (1 to 50).",
                },
                ["parameters"] = new JsonObject
                {
                    ["type"] = "boolean",
                    ["description"] = "Include reflected scalar properties and XData app names (default true).",
                },
                ["document"] = DocumentProperty(),
                ["title"] = TitleProperty(),
                ["reason"] = ReasonProperty(),
                ["civil"] = CivilProperty(),
            },
            handler: args => CallCivil(
                new JObjectProxy(args),
                "inspect_elements",
                WithDocument(args, WithTitle(args, new JsonObject
                {
                    ["handles"] = args["handles"]?.DeepClone(),
                    ["parameters"] = args["parameters"]?.DeepClone() ?? true,
                })))),

        new McpTool(
            "show_elements",
            readOnly: false,
            destructive: false,
            openWorld: false,
            required: ["title", "document"],
            description: "Select, highlight, unhighlight, or reset presentation of entities on the active drawing (by hex handles and/or layer names), optionally zooming to them. Does not modify the database.",
            properties: () => new JsonObject
            {
                ["action"] = new JsonObject
                {
                    ["type"] = "string",
                    ["enum"] = new JsonArray("select", "highlight", "unhighlight", "reset"),
                    ["description"] = "select (default), highlight, unhighlight, or reset.",
                },
                ["handles"] = new JsonObject
                {
                    ["type"] = "array",
                    ["items"] = new JsonObject { ["type"] = "string" },
                    ["description"] = "Hex entity handles.",
                },
                ["layers"] = new JsonObject
                {
                    ["type"] = "array",
                    ["items"] = new JsonObject { ["type"] = "string" },
                    ["description"] = "Layer names whose ModelSpace entities should be targeted.",
                },
                ["zoom"] = new JsonObject
                {
                    ["type"] = "boolean",
                    ["description"] = "Zoom the active view to enclose the targeted entities.",
                },
                ["document"] = DocumentProperty("Opaque key of the active drawing to present elements in."),
                ["title"] = TitleProperty(),
                ["reason"] = ReasonProperty(),
                ["civil"] = CivilProperty(),
            },
            handler: args => CallCivil(
                new JObjectProxy(args),
                "show",
                WithDocument(args, WithTitle(args, new JsonObject
                {
                    ["action"] = args["action"]?.DeepClone() ?? "select",
                    ["handles"] = args["handles"]?.DeepClone(),
                    ["layers"] = args["layers"]?.DeepClone(),
                    ["zoom"] = args["zoom"]?.DeepClone() ?? false,
                })))),

        new McpTool(
            "lookup_civil_api",
            readOnly: true,
            destructive: false,
            openWorld: false,
            required: [],
            description: "Reflect over the running AutoCAD and Civil 3D .NET assemblies (e.g. 'TinSurface', 'Autodesk.Civil.DatabaseServices.Alignment', 'Line.StartPoint'). Runs without blocking Civil 3D's main thread.",
            properties: () => new JsonObject
            {
                ["name"] = new JsonObject { ["type"] = "string", ["description"] = "Type name or Type.Member." },
                ["query"] = new JsonObject { ["type"] = "string", ["description"] = "Alias for name." },
                ["civil"] = CivilProperty(),
            },
            handler: LookupCivilApi),

        new McpTool(
            "run_query",
            readOnly: false,
            destructive: true,
            openWorld: true,
            required: ["script", "title", "document"],
            description: "Run a read-only IronPython 3.4.3 script in Civil 3D and return `result`, captured output, and any error. All database changes are rolled back and fail with query_modified_model. Avoid f-strings; use .format().",
            properties: () => new JsonObject
            {
                ["script"] = new JsonObject { ["type"] = "string", ["description"] = "IronPython 3.4.3 source. Assign `result` to return JSON data." },
                ["document"] = DocumentProperty(),
                ["title"] = TitleProperty(),
                ["reason"] = ReasonProperty(),
                ["inputs"] = new JsonObject { ["type"] = "object", ["description"] = "Values exposed to the script as the `inputs` dict." },
                ["timeout_s"] = TimeoutProperty(),
                ["workspace"] = WorkspaceProperty(),
                ["civil"] = CivilProperty(),
            },
            handler: args => RunScript(args, "query")),

        new McpTool(
            "run_modify",
            readOnly: false,
            destructive: true,
            openWorld: true,
            required: ["script", "title", "document"],
            description: "Run an IronPython 3.4.3 script that modifies a Civil 3D drawing. With dry_run=true changes are previewed and rolled back. Otherwise policy 'readonly' refuses, 'ask' highlights changes and prompts the user in Civil 3D, and 'auto' commits directly as one Undo. Avoid f-strings; use .format().",
            properties: () => new JsonObject
            {
                ["script"] = new JsonObject { ["type"] = "string", ["description"] = "IronPython 3.4.3 source. Assign `result` to return JSON data." },
                ["document"] = DocumentProperty(),
                ["title"] = TitleProperty("Brief summary shown in Civil 3D's approval prompt."),
                ["reason"] = ReasonProperty(),
                ["dry_run"] = new JsonObject { ["type"] = "boolean", ["description"] = "Preview change summary and roll back instead of committing." },
                ["inputs"] = new JsonObject { ["type"] = "object", ["description"] = "Values exposed to the script as the `inputs` dict." },
                ["timeout_s"] = TimeoutProperty(),
                ["workspace"] = WorkspaceProperty(),
                ["civil"] = CivilProperty(),
            },
            handler: args => RunScript(args, (args["dry_run"]?.GetValue<bool>() ?? false) ? "dry_run" : "modify")),

        new McpTool(
            "get_run",
            readOnly: true,
            destructive: false,
            openWorld: false,
            required: ["run_id"],
            description: "Read a recorded agent run by `run_id` or `request_id` directly from disk (works without Civil 3D). Pass `offset`/`length` to page large results.",
            properties: () => new JsonObject
            {
                ["run_id"] = new JsonObject { ["type"] = "string", ["description"] = "Run id or request id (req-...)." },
                ["offset"] = new JsonObject { ["type"] = "integer", ["minimum"] = 0, ["description"] = "Character offset into a truncated result." },
                ["length"] = new JsonObject { ["type"] = "integer", ["minimum"] = 1, ["maximum"] = MaxRunResultPage, ["description"] = "Characters to return (default 32768, max 204800)." },
            },
            handler: GetRun),
    ];

    private static string? GetString(JsonNode? node) =>
        node is JsonValue val && val.TryGetValue(out string? s) ? s : null;

    private static bool IsValidId(JsonValue val)
    {
        JsonElement el = val.GetValue<JsonElement>();
        return el.ValueKind is JsonValueKind.String or JsonValueKind.Number or JsonValueKind.Null;
    }

    private static bool IsModernId(JsonValue val)
    {
        JsonElement el = val.GetValue<JsonElement>();
        return el.ValueKind is JsonValueKind.String or JsonValueKind.Number;
    }

    private readonly struct JObjectProxy(JsonObject node)
    {
        public JsonObject Node { get; } = node;
    }

    private sealed class McpTool
    {
        private readonly bool _readOnly;
        private readonly bool _destructive;
        private readonly bool _openWorld;
        private readonly string[] _required;
        private readonly string _description;
        private readonly Func<JsonObject> _properties;
        private readonly Func<JsonObject, JsonNode?> _handler;

        public McpTool(
            string name,
            bool readOnly,
            bool destructive,
            bool openWorld,
            string[] required,
            string description,
            Func<JsonObject> properties,
            Func<JsonObject, JsonNode?> handler)
        {
            Name = name;
            _readOnly = readOnly;
            _destructive = destructive;
            _openWorld = openWorld;
            _required = required;
            _description = description;
            _properties = properties;
            _handler = handler;
        }

        public string Name { get; }

        public JsonNode? Handle(JsonObject arguments)
        {
            ValidateProperties(_properties(), arguments, string.Empty);
            return _handler(arguments);
        }

        public JsonObject Describe()
        {
            var req = new JsonArray();
            foreach (string r in _required)
                req.Add(r);

            return new JsonObject
            {
                ["name"] = Name,
                ["description"] = _description,
                ["inputSchema"] = new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = _properties(),
                    ["required"] = req,
                },
                ["annotations"] = new JsonObject
                {
                    ["readOnlyHint"] = _readOnly,
                    ["destructiveHint"] = _destructive,
                    ["openWorldHint"] = _openWorld,
                },
            };
        }

        private static void ValidateProperties(JsonObject schemaProps, JsonObject values, string prefix)
        {
            foreach (KeyValuePair<string, JsonNode?> prop in schemaProps)
            {
                if (!values.ContainsKey(prop.Key))
                    continue;

                JsonNode? value = values[prop.Key];
                ValidateValue((JsonObject)prop.Value!, value, prefix + prop.Key);
            }
        }

        private static void ValidateValue(JsonObject schema, JsonNode? value, string name)
        {
            string[] allowedTypes = ReadTypes(schema["type"]);
            if (!allowedTypes.Any(t => MatchesType(value, t)))
                throw new AgentException(AgentErrorCodes.InvalidParams, $"'{name}' must be of type {string.Join(" or ", allowedTypes)}.");

            if (value is null)
                return;

            if (value is JsonValue jv && jv.GetValue<JsonElement>().ValueKind == JsonValueKind.Number)
            {
                double num = ToDouble(jv);
                if (schema["minimum"] is JsonValue minV && num < ToDouble(minV))
                    throw new AgentException(AgentErrorCodes.InvalidParams, $"'{name}' must be at least {ToDouble(minV).ToString(CultureInfo.InvariantCulture)}.");
                if (schema["maximum"] is JsonValue maxV && num > ToDouble(maxV))
                    throw new AgentException(AgentErrorCodes.InvalidParams, $"'{name}' must be at most {ToDouble(maxV).ToString(CultureInfo.InvariantCulture)}.");
            }

            if (value is JsonArray arr)
            {
                if (schema["minItems"] is JsonValue minI && arr.Count < (int)ToDouble(minI))
                    throw new AgentException(AgentErrorCodes.InvalidParams, $"'{name}' must have at least {(int)ToDouble(minI)} items.");
                if (schema["maxItems"] is JsonValue maxI && arr.Count > (int)ToDouble(maxI))
                    throw new AgentException(AgentErrorCodes.InvalidParams, $"'{name}' must have at most {(int)ToDouble(maxI)} items.");
                if (schema["items"] is JsonObject itemSchema)
                {
                    for (int i = 0; i < arr.Count; i++)
                        ValidateValue(itemSchema, arr[i], $"{name}[{i}]");
                }
            }

            if (value is JsonObject obj && schema["properties"] is JsonObject nestedProps)
                ValidateProperties(nestedProps, obj, name + ".");
        }

        private static double ToDouble(JsonValue value)
        {
            if (value.TryGetValue(out double d))
                return d;
            if (value.TryGetValue(out long l))
                return l;
            if (value.TryGetValue(out int i))
                return i;
            if (value.TryGetValue(out decimal m))
                return (double)m;
            return value.GetValue<JsonElement>().GetDouble();
        }

        private static string[] ReadTypes(JsonNode? typeNode)
        {
            if (typeNode is JsonArray arr)
                return arr.Select(t => t?.GetValue<string>() ?? "any").ToArray();
            if (typeNode is JsonValue val && val.TryGetValue(out string? single) && single is not null)
                return [single];
            return ["any"];
        }

        private static bool MatchesType(JsonNode? value, string type)
        {
            if (type == "any")
                return true;
            if (value is null)
                return type == "null";

            return type switch
            {
                "null" => false,
                "string" => value is JsonValue s && s.GetValue<JsonElement>().ValueKind == JsonValueKind.String,
                "boolean" => value is JsonValue b && b.GetValue<JsonElement>().ValueKind is JsonValueKind.True or JsonValueKind.False,
                "object" => value is JsonObject,
                "array" => value is JsonArray,
                "integer" => value is JsonValue i && IsInteger(i.GetValue<JsonElement>()),
                "number" => value is JsonValue n && n.GetValue<JsonElement>().ValueKind == JsonValueKind.Number && double.IsFinite(n.GetValue<double>()),
                _ => true,
            };
        }

        private static bool IsInteger(JsonElement el)
        {
            if (el.ValueKind != JsonValueKind.Number)
                return false;
            if (el.TryGetInt64(out _))
                return true;
            double d = el.GetDouble();
            return double.IsFinite(d) && Math.Floor(d) == d;
        }
    }
}
