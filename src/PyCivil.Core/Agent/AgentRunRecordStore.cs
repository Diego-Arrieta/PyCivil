using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PyCivil.Core.Agent;

/// <summary>
/// Persists and queries recorded agent runs under <c>%APPDATA%\pyCivil\agent\runs</c>
/// with atomic writes, retention pruning, and surrogate-safe UTF-8-byte-bounded paging.
/// </summary>
public sealed class AgentRunRecordStore
{
    /// <summary>Maximum serialized result length stored inline inside <c>response.json</c> before spilling to <c>result.json</c>.</summary>
    public const int MaxInlineHostResultChars = 262_144;

    /// <summary>Maximum number of recorded runs retained after pruning.</summary>
    public const int MaxRetainedRuns = 200;

    /// <summary>Maximum number of characters returned per <c>get_run</c> page.</summary>
    public const int MaxResultPageChars = 200 * 1024;

    /// <summary>Default number of characters returned per <c>get_run</c> page when no length is given.</summary>
    public const int DefaultResultPageChars = 32 * 1024;

    /// <summary>Maximum inline UTF-8 bytes for a default <c>get_run</c> page.</summary>
    public const int DefaultResultPageMaxBytes = 32 * 1024;

    /// <summary>Fields kept on disk for local audit only and stripped before returning data to MCP clients.</summary>
    public static readonly string[] LocalOnlyFields = ["os_user"];

    private const int PageFieldsBytes = 512;
    private static readonly string[] LongRecordFields = ["output", "script"];
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    private static readonly Regex RunIdPattern = new("^[A-Za-z0-9]+$", RegexOptions.Compiled);
    private static readonly Regex RequestIdPattern = new("^req-[0-9a-f]{12}$", RegexOptions.Compiled);

    private static readonly JsonSerializerOptions CompactJson = new() { WriteIndented = false };
    private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };

    private readonly string _runsDir;

    /// <summary>
    /// Initializes a new instance of <see cref="AgentRunRecordStore"/>.
    /// </summary>
    /// <param name="runsDirectory">Directory holding run record subfolders.</param>
    public AgentRunRecordStore(string runsDirectory)
    {
        if (string.IsNullOrWhiteSpace(runsDirectory))
            throw new ArgumentException("Runs directory cannot be empty.", nameof(runsDirectory));
        _runsDir = Path.GetFullPath(runsDirectory);
    }

    /// <summary>Root directory where run folders are stored.</summary>
    public string RunsDirectory => _runsDir;

    /// <summary>
    /// Writes a run record folder containing <c>request.json</c>, <c>response.json</c>,
    /// optional <c>script.py</c>, and optional <c>result.json</c> when the result exceeds
    /// <see cref="MaxInlineHostResultChars"/>.
    /// </summary>
    /// <returns>Full path to the created run directory, or <see langword="null"/> on failure.</returns>
    public string? WriteRun(
        string runId,
        string? requestId,
        string mode,
        string? title,
        string? reason,
        string? documentKey,
        string? script,
        JsonObject response,
        DateTime? timestampUtc = null)
    {
        ArgumentNullException.ThrowIfNull(response);
        if (string.IsNullOrWhiteSpace(runId))
            throw new ArgumentException("Run id is required.", nameof(runId));

        DateTime ts = timestampUtc ?? DateTime.UtcNow;
        string folderName = $"{ts:yyyyMMdd-HHmmss}-{runId}";
        string runDir = Path.Combine(_runsDir, folderName);

        try
        {
            Directory.CreateDirectory(runDir);

            var request = new JsonObject
            {
                ["run_id"] = runId,
                ["request_id"] = requestId,
                ["mode"] = mode,
                ["title"] = title,
                ["reason"] = reason,
                ["document"] = documentKey,
                ["timestamp"] = ts.ToString("O", CultureInfo.InvariantCulture),
                ["os_user"] = Environment.UserName,
            };

            var savedResponse = (JsonObject)response.DeepClone();
            savedResponse["run_id"] = runId;
            if (requestId is not null)
                savedResponse["request_id"] = requestId;
            savedResponse["os_user"] = Environment.UserName;

            if (savedResponse["result"] is JsonNode resultNode)
            {
                string resultJson = resultNode.ToJsonString(CompactJson);
                if (resultJson.Length > MaxInlineHostResultChars)
                {
                    WriteAtomic(Path.Combine(runDir, "result.json"), resultJson);
                    savedResponse.Remove("result");
                    savedResponse["result_truncated"] = true;
                    response.Remove("result");
                    response["result_truncated"] = true;
                }
            }

            WriteAtomic(Path.Combine(runDir, "request.json"), request.ToJsonString(IndentedJson));
            WriteAtomic(Path.Combine(runDir, "response.json"), savedResponse.ToJsonString(IndentedJson));

            if (script is not null)
                WriteAtomic(Path.Combine(runDir, "script.py"), script);

            response["record_written"] = true;
            return runDir;
        }
        catch
        {
            response["record_written"] = false;
            return null;
        }
    }

    /// <summary>
    /// Removes the oldest run directories when more than <paramref name="maxRetained"/> exist.
    /// </summary>
    public void PruneOldRuns(int maxRetained = MaxRetainedRuns)
    {
        if (maxRetained < 0 || !Directory.Exists(_runsDir))
            return;

        try
        {
            string[] dirs = Directory.GetDirectories(_runsDir)
                .OrderByDescending(Path.GetFileName, StringComparer.Ordinal)
                .ToArray();

            for (int i = maxRetained; i < dirs.Length; i++)
            {
                try
                {
                    Directory.Delete(dirs[i], recursive: true);
                }
                catch
                {
                    // Best-effort pruning.
                }
            }
        }
        catch
        {
            // Best-effort pruning.
        }
    }

    /// <summary>
    /// Finds a run directory matching either a <c>run_id</c> or a generated <c>request_id</c>
    /// (<c>req-...</c>), scanning newest first.
    /// </summary>
    public string? FindRunDir(string? idOrRequestId)
    {
        if (string.IsNullOrWhiteSpace(idOrRequestId) || !Directory.Exists(_runsDir))
            return null;

        string id = idOrRequestId.Trim();
        bool isRequestId = RequestIdPattern.IsMatch(id);
        if (!isRequestId && !RunIdPattern.IsMatch(id))
            return null;

        string[] dirs = Directory.GetDirectories(_runsDir)
            .OrderByDescending(Path.GetFileName, StringComparer.Ordinal)
            .ToArray();

        if (!isRequestId)
        {
            string suffix = "-" + id;
            foreach (string dir in dirs)
            {
                string name = Path.GetFileName(dir);
                if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    return dir;
            }
            return null;
        }

        foreach (string dir in dirs)
        {
            if (MatchesRequestId(Path.Combine(dir, "request.json"), id)
                || MatchesRequestId(Path.Combine(dir, "response.json"), id))
            {
                return dir;
            }
        }

        return null;
    }

    /// <summary>
    /// Returns summaries of the most recent recorded runs.
    /// </summary>
    public JsonArray ListRuns(int limit = 20)
    {
        var list = new JsonArray();
        if (!Directory.Exists(_runsDir) || limit <= 0)
            return list;

        string[] dirs = Directory.GetDirectories(_runsDir)
            .OrderByDescending(Path.GetFileName, StringComparer.Ordinal)
            .Take(limit)
            .ToArray();

        foreach (string dir in dirs)
        {
            try
            {
                JsonObject? req = TryReadJson(Path.Combine(dir, "request.json"));
                JsonObject? resp = TryReadJson(Path.Combine(dir, "response.json"));
                string runId = resp?["run_id"]?.GetValue<string>()
                    ?? req?["run_id"]?.GetValue<string>()
                    ?? RunIdOf(dir);

                var entry = new JsonObject
                {
                    ["run_id"] = runId,
                    ["request_id"] = req?["request_id"]?.DeepClone() ?? resp?["request_id"]?.DeepClone(),
                    ["timestamp"] = req?["timestamp"]?.DeepClone(),
                    ["mode"] = req?["mode"]?.DeepClone() ?? resp?["mode"]?.DeepClone(),
                    ["title"] = req?["title"]?.DeepClone(),
                    ["status"] = resp?["status"]?.DeepClone(),
                    ["decision"] = resp?["decision"]?.DeepClone(),
                    ["elapsed_ms"] = resp?["elapsed_ms"]?.DeepClone(),
                };
                list.Add(entry);
            }
            catch
            {
                // Skip unreadable folders.
            }
        }

        return list;
    }

    /// <summary>
    /// Reads a recorded run by <c>run_id</c> or <c>request_id</c>, stripping local-only fields
    /// and optionally returning only a page of the serialized result.
    /// </summary>
    /// <exception cref="AgentException"><c>run_not_found</c> when no matching record exists.</exception>
    public JsonObject ReadRun(string idOrRequestId, int? offset = null, int? length = null)
    {
        string runDir = FindRunDir(idOrRequestId)
            ?? throw new AgentException(AgentErrorCodes.RunNotFound, $"No recorded run with id '{idOrRequestId}'.");

        JsonObject run = TryReadJson(Path.Combine(runDir, "response.json")) ?? new JsonObject();
        WithoutLocalOnlyFields(run);

        string scriptPath = Path.Combine(runDir, "script.py");
        if (File.Exists(scriptPath))
            run["script"] = File.ReadAllText(scriptPath, Utf8NoBom);

        bool paging = offset is not null || length is not null;
        int pageOffset = Math.Max(0, offset ?? 0);
        int pageLength = Math.Min(MaxResultPageChars, Math.Max(1, length ?? DefaultResultPageChars));
        int maxBytes = length is null ? DefaultResultPageMaxBytes : int.MaxValue;

        string resultPath = Path.Combine(runDir, "result.json");
        if (File.Exists(resultPath))
        {
            run["result_page"] = ReadResultPage(resultPath, pageOffset, pageLength, maxBytes);
        }
        else if (run["result"] is JsonNode inline)
        {
            string text = inline.ToJsonString(CompactJson);
            if (AgentTextCut.Utf8Bytes(text) > DefaultResultPageMaxBytes || paging)
            {
                run.Remove("result");
                run["result_page"] = PageOf(text, 0, text.Length, pageOffset, pageLength, maxBytes);
            }
        }

        if (paging)
        {
            return new JsonObject
            {
                ["run_id"] = run["run_id"]?.GetValue<string>() ?? RunIdOf(runDir),
                ["result_page"] = run["result_page"]?.DeepClone(),
            };
        }

        return PageFirst(run);
    }

    /// <summary>Removes <see cref="LocalOnlyFields"/> from a JSON object in place.</summary>
    public static JsonObject WithoutLocalOnlyFields(JsonObject record)
    {
        foreach (string field in LocalOnlyFields)
            record.Remove(field);
        return record;
    }

    private static bool MatchesRequestId(string path, string requestId)
    {
        JsonObject? obj = TryReadJson(path);
        return string.Equals(obj?["request_id"]?.GetValue<string>(), requestId, StringComparison.OrdinalIgnoreCase);
    }

    private static JsonObject? TryReadJson(string path)
    {
        if (!File.Exists(path))
            return null;

        try
        {
            return JsonNode.Parse(File.ReadAllText(path, Utf8NoBom)) as JsonObject;
        }
        catch
        {
            return null;
        }
    }

    private static string RunIdOf(string runDir)
    {
        string name = Path.GetFileName(runDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        int dash = name.LastIndexOf('-');
        return dash >= 0 && dash + 1 < name.Length ? name[(dash + 1)..] : name;
    }

    private static JsonObject PageFirst(JsonObject run)
    {
        if (run["result_page"] is not JsonNode page)
            return run;

        var ordered = new JsonObject();
        foreach (KeyValuePair<string, JsonNode?> prop in run)
        {
            if (prop.Key != "result_page" && !LongRecordFields.Contains(prop.Key))
                ordered[prop.Key] = prop.Value?.DeepClone();
        }

        ordered["result_page"] = page.DeepClone();
        foreach (string name in LongRecordFields)
        {
            if (run.ContainsKey(name))
                ordered[name] = run[name]?.DeepClone();
        }

        return ordered;
    }

    private static JsonObject ReadResultPage(string path, int offset, int length, int maxBytes)
    {
        var window = new StringBuilder();
        long windowStart = Math.Max(0L, (long)offset - 1);
        long windowEnd = (long)offset + length + 1;
        char[] buffer = new char[64 * 1024];
        long total = 0;

        using (var reader = new StreamReader(path, Utf8NoBom))
        {
            int read;
            while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
            {
                long from = Math.Max(windowStart, total);
                long to = Math.Min(windowEnd, total + read);
                if (to > from)
                    window.Append(buffer, (int)(from - total), (int)(to - from));
                total += read;
            }
        }

        return PageOf(window.ToString(), Math.Min(windowStart, total), total, offset, length, maxBytes);
    }

    private static JsonObject PageOf(
        string window,
        long windowStart,
        long total,
        int offset,
        int length,
        int maxBytes)
    {
        long from = Math.Min(offset, total);
        int at = (int)(from - windowStart);
        if (from > 0 && from < total && char.IsLowSurrogate(window[at]) && char.IsHighSurrogate(window[at - 1]))
        {
            from--;
            at--;
        }

        int count = (int)Math.Min(length, total - from);
        if (count > 0 && from + count < total && char.IsHighSurrogate(window[at + count - 1]))
            count++;

        string page = count > 0 ? window.Substring(at, count) : string.Empty;
        if (maxBytes < int.MaxValue)
            page = AgentTextCut.CutToJsonBytes(page, Math.Max(0, maxBytes - PageFieldsBytes));

        return new JsonObject
        {
            ["offset"] = from,
            ["length"] = page.Length,
            ["total_length"] = total,
            ["text"] = page,
        };
    }

    private static void WriteAtomic(string path, string content)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(temp, content, Utf8NoBom);
        File.Move(temp, path, overwrite: true);
    }
}
