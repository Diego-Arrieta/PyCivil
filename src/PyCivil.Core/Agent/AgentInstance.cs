using System.Text.Json.Nodes;

namespace PyCivil.Core.Agent;

/// <summary>
/// Metadata describing a running Civil 3D process hosting the PyCivil agent named pipe.
/// </summary>
public sealed class AgentInstance
{
    /// <summary>Host Civil 3D process id.</summary>
    public int ProcessId { get; set; }

    /// <summary>Named pipe identifier (<c>pycivil-agent-&lt;pid&gt;-&lt;nonce&gt;</c>).</summary>
    public string Pipe { get; set; } = string.Empty;

    /// <summary>Civil 3D release year as text (e.g. <c>"2026"</c>).</summary>
    public string CivilVersion { get; set; } = string.Empty;

    /// <summary>AutoCAD/Civil 3D series identifier (e.g. <c>"R25"</c>, <c>"R26"</c>).</summary>
    public string Series { get; set; } = string.Empty;

    /// <summary>Human-readable host display name (e.g. <c>"Civil 3D 2026"</c>).</summary>
    public string HostDisplayName { get; set; } = string.Empty;

    /// <summary>PyCivil version running inside the host.</summary>
    public string PyCivilVersion { get; set; } = string.Empty;

    /// <summary>Embedded Python engine name.</summary>
    public string Engine { get; set; } = string.Empty;

    /// <summary>ISO-8601 UTC timestamp when the host registered itself.</summary>
    public string Started { get; set; } = string.Empty;

    /// <summary>
    /// Serializes this registration to JSON.
    /// </summary>
    /// <param name="includePipe">Whether to include the secret pipe name (true for instance files, false for public MCP listings).</param>
    public JsonObject ToJson(bool includePipe = false)
    {
        var json = new JsonObject
        {
            ["pid"] = ProcessId,
            ["civil_version"] = CivilVersion,
            ["series"] = Series,
            ["host_display_name"] = HostDisplayName,
            ["pycivil_version"] = PyCivilVersion,
            ["engine"] = Engine,
            ["started"] = Started,
        };
        if (includePipe)
            json["pipe"] = Pipe;
        return json;
    }

    /// <summary>
    /// Parses an <see cref="AgentInstance"/> from a registration JSON object.
    /// </summary>
    public static AgentInstance FromJson(JsonObject json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return new AgentInstance
        {
            ProcessId = json["pid"]?.GetValue<int>() ?? 0,
            Pipe = json["pipe"]?.GetValue<string>() ?? string.Empty,
            CivilVersion = json["civil_version"]?.GetValue<string>() ?? string.Empty,
            Series = json["series"]?.GetValue<string>() ?? string.Empty,
            HostDisplayName = json["host_display_name"]?.GetValue<string>() ?? string.Empty,
            PyCivilVersion = json["pycivil_version"]?.GetValue<string>() ?? string.Empty,
            Engine = json["engine"]?.GetValue<string>() ?? string.Empty,
            Started = json["started"]?.GetValue<string>() ?? string.Empty,
        };
    }

    /// <summary>
    /// Returns a concise human-readable description of the host instance.
    /// </summary>
    public string Describe()
    {
        string name = string.IsNullOrWhiteSpace(HostDisplayName)
            ? $"Civil 3D {CivilVersion}".Trim()
            : HostDisplayName;
        string seriesPart = string.IsNullOrWhiteSpace(Series) ? string.Empty : $", {Series}";
        return $"{name} (pid {ProcessId}{seriesPart})";
    }
}
