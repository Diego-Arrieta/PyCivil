using System.Security.Cryptography;
using System.Text.Json.Nodes;
using PyCivil.Core.Config;

namespace PyCivil.Core.Agent;

/// <summary>
/// Lifecycle status of the Civil 3D live agent session.
/// </summary>
public enum SessionStatus
{
    /// <summary>No agent session is currently active.</summary>
    Inactive,

    /// <summary>An agent session is active and accepts model calls for authorized drawings.</summary>
    Active,

    /// <summary>The user paused the session.</summary>
    PausedByUser,

    /// <summary>The host paused the session after an unexpected state change or refusal.</summary>
    PausedByHost,

    /// <summary>An agent paused the session via RPC or CLI.</summary>
    PausedByAgent,
}

/// <summary>
/// Capability token held exclusively by user-initiated Civil 3D handlers
/// (for example the <c>PYCIVILAGENT</c> command or clicking Yes in the session prompt).
/// No RPC or CLI call can construct or obtain this grant.
/// </summary>
public sealed class AgentUserGrant
{
    internal AgentUserGrant()
    {
    }

    /// <summary>
    /// Creates a new user grant token. Intended exclusively for user-interactive host code inside Civil 3D.
    /// </summary>
    public static AgentUserGrant CreateForUserAction() => new();
}

/// <summary>
/// Thread-safe consent state machine controlling which open drawings MCP agents may access.
/// </summary>
public sealed class AgentSessionState
{
    private readonly object _lock = new();
    private readonly HashSet<string> _documentKeys = new(StringComparer.Ordinal);
    private SessionStatus _status = SessionStatus.Inactive;
    private string? _sessionId;
    private string? _pauseReason;
    private AgentSessionStartMode _startMode;
    private DateTime? _lastRequestUtc;

    /// <summary>
    /// Initializes a new instance of <see cref="AgentSessionState"/>.
    /// </summary>
    public AgentSessionState(AgentSessionStartMode startMode = AgentSessionStartMode.Manual)
    {
        _startMode = startMode;
    }

    /// <summary>Current session status.</summary>
    public SessionStatus Status
    {
        get { lock (_lock) return _status; }
    }

    /// <summary>Identifier of the active or paused session, or <see langword="null"/> when inactive.</summary>
    public string? SessionId
    {
        get { lock (_lock) return _sessionId; }
    }

    /// <summary>Configured session start mode (<see cref="AgentSessionStartMode.Manual"/> or <see cref="AgentSessionStartMode.Auto"/>).</summary>
    public AgentSessionStartMode StartMode
    {
        get { lock (_lock) return _startMode; }
        set { lock (_lock) _startMode = value; }
    }

    /// <summary>Optional explanation describing why the session is currently paused.</summary>
    public string? PauseReason
    {
        get { lock (_lock) return _pauseReason; }
    }

    /// <summary>Snapshot of drawing keys currently authorized in the session.</summary>
    public IReadOnlyCollection<string> DocumentKeys
    {
        get { lock (_lock) return _documentKeys.ToArray(); }
    }

    /// <summary>UTC timestamp of the last accepted <c>request_session</c> prompt.</summary>
    public DateTime? LastRequestUtc
    {
        get { lock (_lock) return _lastRequestUtc; }
    }

    /// <summary>
    /// Returns <see langword="true"/> if the drawing key is currently part of an active or paused session.
    /// </summary>
    public bool ContainsDocument(string? docKey)
    {
        if (string.IsNullOrWhiteSpace(docKey))
            return false;

        lock (_lock)
            return _status != SessionStatus.Inactive && _documentKeys.Contains(docKey);
    }

    /// <summary>
    /// Attempts to record a <c>request_session</c> prompt against the cooldown window.
    /// Returns <see langword="false"/> if a previous prompt occurred within <paramref name="cooldown"/>.
    /// </summary>
    public bool TryRecordSessionRequest(DateTime utcNow, TimeSpan cooldown)
    {
        lock (_lock)
        {
            if (_lastRequestUtc is { } last && utcNow - last < cooldown)
                return false;

            _lastRequestUtc = utcNow;
            return true;
        }
    }

    /// <summary>
    /// Starts (or replaces) a session on behalf of the user.
    /// </summary>
    public void StartByUser(AgentUserGrant grant, IEnumerable<string> documentKeys)
    {
        ArgumentNullException.ThrowIfNull(grant);
        ArgumentNullException.ThrowIfNull(documentKeys);

        lock (_lock)
        {
            _documentKeys.Clear();
            foreach (string key in documentKeys)
            {
                if (!string.IsNullOrWhiteSpace(key))
                    _documentKeys.Add(key.Trim());
            }

            _sessionId = NewSessionId();
            _status = SessionStatus.Active;
            _pauseReason = null;
        }
    }

    /// <summary>
    /// Resumes a paused session on behalf of the user.
    /// </summary>
    public void ResumeByUser(AgentUserGrant grant)
    {
        ArgumentNullException.ThrowIfNull(grant);

        lock (_lock)
        {
            if (_status == SessionStatus.Inactive)
                throw new AgentException(AgentErrorCodes.SessionInactive, "No agent session is active to resume.");

            _status = SessionStatus.Active;
            _pauseReason = null;
        }
    }

    /// <summary>
    /// Authorizes an additional drawing in the current session on behalf of the user.
    /// </summary>
    public void AddDocumentByUser(AgentUserGrant grant, string docKey)
    {
        ArgumentNullException.ThrowIfNull(grant);
        if (string.IsNullOrWhiteSpace(docKey))
            return;

        lock (_lock)
        {
            if (_status == SessionStatus.Inactive)
                throw new AgentException(AgentErrorCodes.SessionInactive, "No agent session is active.");

            _documentKeys.Add(docKey.Trim());
        }
    }

    /// <summary>
    /// Removes a drawing from the current session on behalf of the user.
    /// If no drawings remain, the session becomes inactive.
    /// </summary>
    public void RemoveDocumentByUser(AgentUserGrant grant, string docKey)
    {
        ArgumentNullException.ThrowIfNull(grant);
        if (string.IsNullOrWhiteSpace(docKey))
            return;

        lock (_lock)
        {
            _documentKeys.Remove(docKey.Trim());
            if (_documentKeys.Count == 0 && _status != SessionStatus.Inactive)
                ClearSessionLocked();
        }
    }

    /// <summary>Pauses the current session as requested by the user.</summary>
    public void PauseByUser(string? reason = null)
    {
        lock (_lock)
        {
            if (_status == SessionStatus.Inactive)
                return;
            _status = SessionStatus.PausedByUser;
            _pauseReason = string.IsNullOrWhiteSpace(reason) ? "Paused by user." : reason.Trim();
        }
    }

    /// <summary>Ends the current session as requested by the user.</summary>
    public void EndByUser()
    {
        lock (_lock)
            ClearSessionLocked();
    }

    /// <summary>Pauses the current session from the host with an explanation.</summary>
    public void PauseByHost(string reason)
    {
        lock (_lock)
        {
            if (_status == SessionStatus.Inactive)
                return;
            _status = SessionStatus.PausedByHost;
            _pauseReason = string.IsNullOrWhiteSpace(reason) ? "Paused by host." : reason.Trim();
        }
    }

    /// <summary>Pauses the current session as requested by an agent.</summary>
    public void PauseByAgent()
    {
        lock (_lock)
        {
            if (_status == SessionStatus.Inactive)
                return;
            _status = SessionStatus.PausedByAgent;
            _pauseReason = "Paused by agent.";
        }
    }

    /// <summary>
    /// Ends the session as requested by an agent. Refused with <c>session_locked</c> when
    /// <see cref="StartMode"/> is <see cref="AgentSessionStartMode.Auto"/>.
    /// </summary>
    public void EndByAgent()
    {
        lock (_lock)
        {
            if (_startMode == AgentSessionStartMode.Auto)
            {
                throw new AgentException(
                    AgentErrorCodes.SessionLocked,
                    "Agents cannot end a session while session_start is set to 'auto'. Pause the session instead.");
            }

            ClearSessionLocked();
        }
    }

    /// <summary>
    /// Activates the session (or adds newly opened drawings) when <see cref="StartMode"/> is
    /// <see cref="AgentSessionStartMode.Auto"/>.
    /// </summary>
    public void EnsureAutoSession(IEnumerable<string> openDocKeys)
    {
        ArgumentNullException.ThrowIfNull(openDocKeys);

        lock (_lock)
        {
            if (_startMode != AgentSessionStartMode.Auto)
                return;

            var keys = openDocKeys.Where(k => !string.IsNullOrWhiteSpace(k)).Select(k => k.Trim()).ToList();
            if (_status == SessionStatus.Inactive && keys.Count > 0)
            {
                _sessionId = NewSessionId();
                _status = SessionStatus.Active;
                _pauseReason = null;
            }

            if (_status != SessionStatus.Inactive)
            {
                foreach (string key in keys)
                    _documentKeys.Add(key);
            }
        }
    }

    /// <summary>
    /// Removes a closed drawing from the session, ending the session if it was the last drawing.
    /// </summary>
    public void OnDocumentClosed(string docKey)
    {
        if (string.IsNullOrWhiteSpace(docKey))
            return;

        lock (_lock)
        {
            if (!_documentKeys.Remove(docKey.Trim()))
                return;

            if (_documentKeys.Count == 0 && _status != SessionStatus.Inactive)
                ClearSessionLocked();
        }
    }

    /// <summary>
    /// Verifies that the session allows a model call targeting <paramref name="docKey"/>.
    /// </summary>
    public void EnsureDocumentAllowed(
        string? docKey,
        bool allowNoDocument,
        IEnumerable<string> openDocKeys)
    {
        ArgumentNullException.ThrowIfNull(openDocKeys);

        lock (_lock)
        {
            var openList = openDocKeys.Where(k => !string.IsNullOrWhiteSpace(k)).Select(k => k.Trim()).ToList();

            if (_startMode == AgentSessionStartMode.Auto)
            {
                if (_status == SessionStatus.Inactive && (openList.Count > 0 || allowNoDocument))
                {
                    _sessionId = NewSessionId();
                    _status = SessionStatus.Active;
                    _pauseReason = null;
                }

                if (_status != SessionStatus.Inactive)
                {
                    foreach (string key in openList)
                        _documentKeys.Add(key);
                }
            }

            switch (_status)
            {
                case SessionStatus.Inactive:
                    throw new AgentException(
                        AgentErrorCodes.SessionInactive,
                        "No agent session is active in Civil 3D. Call request_session and ask the user to approve it (or run PYCIVILAGENT in Civil 3D).",
                        AgentOutcome.NotRun);
                case SessionStatus.PausedByUser:
                    throw new AgentException(
                        AgentErrorCodes.PausedByUser,
                        _pauseReason ?? "The user paused the agent session. Wait until the user resumes it in Civil 3D (PYCIVILAGENT).",
                        AgentOutcome.NotRun);
                case SessionStatus.PausedByHost:
                    throw new AgentException(
                        AgentErrorCodes.PausedByHost,
                        _pauseReason ?? "The host paused the agent session. Only the user can resume it in Civil 3D (PYCIVILAGENT).",
                        AgentOutcome.NotRun);
                case SessionStatus.PausedByAgent:
                    throw new AgentException(
                        AgentErrorCodes.PausedByAgent,
                        _pauseReason ?? "An agent paused the session. Only the user can resume it in Civil 3D (PYCIVILAGENT).",
                        AgentOutcome.NotRun);
            }

            if (string.IsNullOrWhiteSpace(docKey))
            {
                if (allowNoDocument)
                    return;

                throw new AgentException(
                    AgentErrorCodes.InvalidParams,
                    "'document' is required: pass a drawing key from get_context's open_documents.",
                    AgentOutcome.NotRun);
            }

            if (!_documentKeys.Contains(docKey.Trim()))
            {
                throw new AgentException(
                    AgentErrorCodes.DocumentNotInSession,
                    $"Drawing '{docKey}' is not in the active agent session. Ask the user to authorize it via PYCIVILAGENT or request_session.",
                    AgentOutcome.NotRun);
            }
        }
    }

    /// <summary>Serializes the current session state to JSON.</summary>
    public JsonObject ToJson()
    {
        lock (_lock)
        {
            string stateName = _status switch
            {
                SessionStatus.Inactive => "inactive",
                SessionStatus.Active => "active",
                SessionStatus.PausedByUser => "paused_by_user",
                SessionStatus.PausedByHost => "paused_by_host",
                SessionStatus.PausedByAgent => "paused_by_agent",
                _ => "inactive",
            };

            var docs = new JsonArray();
            foreach (string key in _documentKeys.OrderBy(k => k, StringComparer.Ordinal))
                docs.Add(key);

            var json = new JsonObject
            {
                ["state"] = stateName,
                ["session_id"] = _sessionId,
                ["start_mode"] = _startMode == AgentSessionStartMode.Auto ? "auto" : "manual",
                ["document_keys"] = docs,
            };
            if (_pauseReason is not null)
                json["pause_reason"] = _pauseReason;
            return json;
        }
    }

    private void ClearSessionLocked()
    {
        _status = SessionStatus.Inactive;
        _sessionId = null;
        _pauseReason = null;
        _documentKeys.Clear();
    }

    private static string NewSessionId() =>
        "sess-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
}
