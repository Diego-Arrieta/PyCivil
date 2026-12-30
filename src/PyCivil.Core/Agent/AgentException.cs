using System.Text.Json.Nodes;

namespace PyCivil.Core.Agent;

/// <summary>
/// Stable outcome markers describing what became of a failed agent request.
/// </summary>
public static class AgentOutcome
{
    /// <summary>The request never reached the host and is safe to retry.</summary>
    public const string NotSent = "not_sent";

    /// <summary>The host refused the request before executing it; safe to retry once idle.</summary>
    public const string NotRun = "not_run";

    /// <summary>The request was sent and no conclusive reply was received; inspect via <c>get_run</c> before retrying.</summary>
    public const string Unknown = "unknown";
}

/// <summary>
/// Stable error codes returned by the Civil 3D agent host and pipe client.
/// </summary>
public static class AgentErrorCodes
{
    /// <summary>Civil 3D is busy or blocked by a modal dialog.</summary>
    public const string CivilBusy = "civil_busy";

    /// <summary>No live Civil 3D instance with an active agent host was found.</summary>
    public const string NoCivilInstance = "no_civil_instance";

    /// <summary>Multiple live Civil 3D instances match the requested selector.</summary>
    public const string AmbiguousCivil = "ambiguous_civil";

    /// <summary>No active drawing is open.</summary>
    public const string NoActiveDocument = "no_active_document";

    /// <summary>The supplied document key does not match any open drawing.</summary>
    public const string UnknownDocument = "unknown_document";

    /// <summary>The requested operation requires the target drawing to be active.</summary>
    public const string WrongDocument = "wrong_document";

    /// <summary>The target drawing is not part of the active agent session.</summary>
    public const string DocumentNotInSession = "document_not_in_session";

    /// <summary>No agent session is currently active.</summary>
    public const string SessionInactive = "session_inactive";

    /// <summary>The user paused the agent session.</summary>
    public const string PausedByUser = "paused_by_user";

    /// <summary>The host paused the agent session.</summary>
    public const string PausedByHost = "paused_by_host";

    /// <summary>An agent paused the session.</summary>
    public const string PausedByAgent = "paused_by_agent";

    /// <summary>The requested session transition is not permitted without user consent.</summary>
    public const string SessionLocked = "session_locked";

    /// <summary>The configured agent policy is read-only.</summary>
    public const string PolicyReadOnly = "policy_readonly";

    /// <summary>The agent host is disabled in configuration.</summary>
    public const string AgentDisabled = "agent_disabled";

    /// <summary>One or more parameters are missing or invalid.</summary>
    public const string InvalidParams = "invalid_params";

    /// <summary>A read-only query modified the drawing database.</summary>
    public const string QueryModifiedModel = "query_modified_model";

    /// <summary>A script returned with an inner transaction left open.</summary>
    public const string TransactionLeftOpen = "transaction_left_open";

    /// <summary>A script exceeded its execution timeout.</summary>
    public const string Timeout = "timeout";

    /// <summary>A script is stuck past its timeout inside an uninterruptible host call.</summary>
    public const string RunHung = "run_hung";

    /// <summary>The JSON-RPC request line exceeded the maximum allowed size.</summary>
    public const string RequestTooLarge = "request_too_large";

    /// <summary>No recorded run matched the provided run id or request id.</summary>
    public const string RunNotFound = "run_not_found";

    /// <summary>No MCP tool matched the requested name.</summary>
    public const string UnknownTool = "unknown_tool";

    /// <summary>The call was cancelled before being sent.</summary>
    public const string Cancelled = "cancelled";

    /// <summary>An unexpected error occurred in the host.</summary>
    public const string InternalError = "internal_error";

    /// <summary>An unexpected error occurred in the MCP server.</summary>
    public const string ServerError = "server_error";
}

/// <summary>
/// Exception carrying a stable agent error code, outcome marker, optional ids, and extra JSON details.
/// </summary>
public sealed class AgentException : Exception
{
    /// <summary>
    /// Initializes a new instance of <see cref="AgentException"/>.
    /// </summary>
    public AgentException(
        string code,
        string message,
        string? outcome = null,
        string? requestId = null,
        string? runId = null,
        JsonObject? details = null)
        : base(message)
    {
        Code = string.IsNullOrWhiteSpace(code) ? AgentErrorCodes.InternalError : code;
        Outcome = outcome;
        RequestId = requestId;
        RunId = runId;
        Details = details;
    }

    /// <summary>Stable machine-readable error code.</summary>
    public string Code { get; }

    /// <summary>One of <see cref="AgentOutcome"/>, or <see langword="null"/>.</summary>
    public string? Outcome { get; }

    /// <summary>Request identifier assigned by the client, when sent.</summary>
    public string? RequestId { get; }

    /// <summary>Run identifier recorded by the host, when available.</summary>
    public string? RunId { get; }

    /// <summary>Optional additional structured fields passed through to callers.</summary>
    public JsonObject? Details { get; }

    /// <summary>Raw message without appended request/run lookup hints.</summary>
    public string HostMessage => base.Message;

    /// <inheritdoc />
    public override string Message
    {
        get
        {
            if (Outcome is null || RequestId is null)
                return base.Message;
            if (RunId is not null)
                return $"{base.Message} (request {RequestId}, run record {RunId}; see 'pycivil agent show {RunId}')";
            if (Outcome == AgentOutcome.Unknown)
                return $"{base.Message} (request {RequestId}; look it up with 'pycivil agent show {RequestId}')";
            return $"{base.Message} (request {RequestId})";
        }
    }

    /// <summary>
    /// Creates an exception marking a request as refused before execution (<see cref="AgentOutcome.NotRun"/>).
    /// </summary>
    public static AgentException NotRun(string message, string code = AgentErrorCodes.CivilBusy) =>
        new(code, message, outcome: AgentOutcome.NotRun);

    /// <summary>
    /// Returns a copy of this exception with extra JSON details merged in without overwriting existing keys.
    /// </summary>
    public AgentException WithDetails(JsonObject details)
    {
        var merged = Details is null ? new JsonObject() : (JsonObject)Details.DeepClone();
        foreach (KeyValuePair<string, JsonNode?> kvp in details)
        {
            if (!merged.ContainsKey(kvp.Key))
                merged[kvp.Key] = kvp.Value?.DeepClone();
        }

        return new AgentException(Code, HostMessage, Outcome, RequestId, RunId, merged);
    }

    /// <summary>
    /// Serializes this error into a JSON object suitable for MCP tool error replies or JSON-RPC <c>data</c>.
    /// </summary>
    public JsonObject ToJson()
    {
        var json = new JsonObject
        {
            ["error"] = Code,
            ["message"] = HostMessage,
        };
        if (Outcome is not null)
            json["outcome"] = Outcome;
        if (RequestId is not null)
            json["request_id"] = RequestId;
        if (RunId is not null)
            json["run_id"] = RunId;
        if (Details is not null)
        {
            foreach (KeyValuePair<string, JsonNode?> kvp in Details)
            {
                if (!json.ContainsKey(kvp.Key))
                    json[kvp.Key] = kvp.Value?.DeepClone();
            }
        }

        return json;
    }
}
