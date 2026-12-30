using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PyCivil.Core.Agent;

/// <summary>
/// Shapes agent run responses for MCP clients: leading status/error fields, UTF-8 byte caps on
/// inline results and output, capped change lists, and actionable IronPython/Civil 3D hints.
/// </summary>
public static class AgentRunResultCompactor
{
    /// <summary>Maximum compact JSON UTF-8 bytes returned inline for <c>result</c>.</summary>
    public const int MaxInlineResultBytes = 32 * 1024;

    /// <summary>Maximum UTF-8 bytes returned inline for <c>output</c>.</summary>
    public const int MaxInlineOutputBytes = 8 * 1024;

    /// <summary>Maximum number of change entries returned inline per change bucket.</summary>
    public const int MaxChangeItems = 20;

    private const int MaxSummaryFields = 50;
    private const int MaxSummaryFieldBytes = 4 * 1024;
    private static readonly JsonSerializerOptions CompactJson = new() { WriteIndented = false };

    private static readonly Regex MissingAttribute = new(
        @"'(?<owner>[\w.]+)' object has no attribute '(?<member>\w+)'",
        RegexOptions.Compiled);

    private static readonly Regex MissingModuleAttribute = new(
        @"module '(?<module>[\w.]+)' has no attribute '(?<member>\w+)'",
        RegexOptions.Compiled);

    private static readonly Regex WrongArgumentCount = new(
        @"(?<member>\w+)\(\) takes (exactly|at least|at most|no) ",
        RegexOptions.Compiled);

    private static readonly Regex CannotImportName = new(
        @"[Cc]annot import name '?(?<name>\w+)'?",
        RegexOptions.Compiled);

    private static readonly Regex ReadOnlyAttribute = new(
        @"attribute '(?<member>\w+)' of '(?<owner>\w+)' object is read-only",
        RegexOptions.Compiled);

    /// <summary>
    /// Compacts a host run response into a concise payload tailored for MCP clients.
    /// </summary>
    public static JsonObject Compact(JsonObject run)
    {
        ArgumentNullException.ThrowIfNull(run);

        var compact = new JsonObject
        {
            ["status"] = run["status"]?.DeepClone(),
            ["run_id"] = run["run_id"]?.DeepClone(),
        };

        if (run["error"] is JsonObject error)
        {
            var shaped = new JsonObject
            {
                ["type"] = error["type"]?.DeepClone(),
                ["message"] = error["message"]?.DeepClone(),
            };
            if (error["traceback"] is JsonNode tb)
                shaped["traceback"] = tb.DeepClone();
            string? hint = HintFor(error);
            if (hint is not null)
                shaped["hint"] = hint;
            compact["error"] = shaped;
        }

        if (run["since_last_call"] is JsonObject sinceLastCall)
            compact["since_last_call"] = sinceLastCall.DeepClone();

        string? mode = run["mode"]?.GetValue<string>();
        if (mode != "query" && run.ContainsKey("decision"))
            compact["decision"] = run["decision"]?.DeepClone();

        if (run.ContainsKey("approval") && run["approval"] is not null)
            compact["approval"] = run["approval"]?.DeepClone();

        bool recordWritten = run["record_written"]?.GetValue<bool>() ?? true;
        if (!recordWritten)
            compact["record_written"] = false;

        if (run["result"] is JsonNode resultNode)
            compact["result"] = resultNode.DeepClone();

        if (run["result_truncated"]?.GetValue<bool>() == true)
        {
            compact["result_truncated"] = true;
            compact["result_note"] = "The result was too large to return inline; page it with get_run(run_id, offset, length).";
        }

        string? output = run["output"]?.GetValue<string>();
        if (!string.IsNullOrEmpty(output))
        {
            compact["output"] = output;
            if (run["output_truncated"]?.GetValue<bool>() == true)
                compact["output_truncated"] = true;
        }

        if (recordWritten)
            LimitInline(compact);

        if (run["changes"] is JsonObject changes && HasChanges(changes))
            compact["changes"] = CompactChanges(changes);

        CopyIfNotEmpty(run, compact, "warnings");
        CopyIfNotEmpty(run, compact, "blocked");

        if (run["engine"] is not null)
            compact["engine"] = run["engine"]!.DeepClone();
        if (run.ContainsKey("elapsed_ms"))
            compact["elapsed_ms"] = run["elapsed_ms"]?.DeepClone();
        if (run["reckless"]?.GetValue<bool>() == true)
            compact["reckless"] = true;

        return compact;
    }

    /// <summary>
    /// Enforces inline UTF-8 byte caps on <c>result</c> and <c>output</c> in place.
    /// </summary>
    public static void LimitInline(JsonObject response)
    {
        if (response["result"] is JsonNode resultNode)
        {
            int resultBytes = AgentTextCut.Utf8Bytes(resultNode.ToJsonString(CompactJson));
            if (resultBytes > MaxInlineResultBytes)
            {
                response.Remove("result");
                response["result_truncated"] = true;
                response["result_summary"] = Summarize(resultNode);
                response["result_note"] =
                    $"The result is {resultBytes} bytes of JSON, more than the {MaxInlineResultBytes} returned inline; "
                    + "result_summary gives its shape. Read it a page at a time with get_run(run_id, offset=0), or return less from the script.";
            }
        }

        string? output = response["output"]?.GetValue<string>();
        if (!string.IsNullOrEmpty(output) && AgentTextCut.Utf8Bytes(output) > MaxInlineOutputBytes)
        {
            response["output"] = AgentTextCut.KeepEndsOfUtf8(output, MaxInlineOutputBytes);
            response["output_truncated"] = true;
            response["output_note"] =
                $"Only the start and end of the output are returned inline, {MaxInlineOutputBytes} bytes together; "
                + "get_run(run_id) holds the full recorded output.";
        }
    }

    /// <summary>
    /// Builds a structural hint when an error message suggests a missing AutoCAD/Civil 3D API member or Python 3.4 syntax issue.
    /// </summary>
    public static string? HintFor(JsonObject error)
    {
        string type = error["type"]?.GetValue<string>() ?? string.Empty;
        string message = error["message"]?.GetValue<string>() ?? string.Empty;
        string traceback = error["traceback"]?.GetValue<string>() ?? string.Empty;

        if (string.Equals(type, "SyntaxError", StringComparison.OrdinalIgnoreCase)
            && (message.Contains("f-string", StringComparison.OrdinalIgnoreCase)
                || Regex.IsMatch(traceback, @"\bf[""']")))
        {
            return "IronPython 3.4.3 does not support f-strings. Use \"{0}\".format(value) instead.";
        }

        Match attr = MissingAttribute.Match(message);
        if (attr.Success)
        {
            string owner = attr.Groups["owner"].Value;
            string member = attr.Groups["member"].Value;
            return $"Call lookup_civil_api(name='{owner}') or lookup_civil_api(name='{owner}.{member}') to inspect available members.";
        }

        Match modAttr = MissingModuleAttribute.Match(message);
        if (modAttr.Success)
        {
            return $"Check the exact symbol name in module '{modAttr.Groups["module"].Value}' with lookup_civil_api.";
        }

        Match importMatch = CannotImportName.Match(message);
        if (importMatch.Success)
        {
            return $"Call lookup_civil_api(name='{importMatch.Groups["name"].Value}') to verify its namespace and name.";
        }

        Match argCount = WrongArgumentCount.Match(message);
        if (argCount.Success)
        {
            return $"Check the overloads of '{argCount.Groups["member"].Value}' with lookup_civil_api.";
        }

        Match readOnly = ReadOnlyAttribute.Match(message);
        if (readOnly.Success)
        {
            return $"'{readOnly.Groups["owner"].Value}.{readOnly.Groups["member"].Value}' is read-only. Check writable properties or methods with lookup_civil_api.";
        }

        return null;
    }

    /// <summary>
    /// Extracts a candidate AutoCAD/Civil 3D type or member name from an error object so the MCP server
    /// can enrich the hint via a non-blocking <c>lookup_api</c> call.
    /// </summary>
    public static string? ExtractMissingApiName(JsonObject error)
    {
        string message = error["message"]?.GetValue<string>() ?? string.Empty;
        Match attr = MissingAttribute.Match(message);
        if (attr.Success)
        {
            string owner = attr.Groups["owner"].Value;
            if (owner.Length > 0 && char.IsUpper(owner[0]))
                return owner;
        }

        Match importMatch = CannotImportName.Match(message);
        if (importMatch.Success)
            return importMatch.Groups["name"].Value;

        return null;
    }

    private static bool HasChanges(JsonObject changes)
    {
        int added = changes["added_count"]?.GetValue<int>() ?? 0;
        int modified = changes["modified_count"]?.GetValue<int>() ?? 0;
        int erased = changes["erased_count"]?.GetValue<int>() ?? 0;
        return added > 0 || modified > 0 || erased > 0;
    }

    private static JsonObject CompactChanges(JsonObject changes)
    {
        var result = new JsonObject();
        if (changes["summary"] is not null)
            result["summary"] = changes["summary"]!.DeepClone();
        if (changes["added_count"] is not null)
            result["added_count"] = changes["added_count"]!.DeepClone();
        if (changes["modified_count"] is not null)
            result["modified_count"] = changes["modified_count"]!.DeepClone();
        if (changes["erased_count"] is not null)
            result["erased_count"] = changes["erased_count"]!.DeepClone();
        if (changes["by_type"] is JsonObject byType && byType.Count > 0)
            result["by_type"] = byType.DeepClone();

        CapArray(changes, result, "added");
        CapArray(changes, result, "modified");
        CapArray(changes, result, "erased");
        return result;
    }

    private static void CapArray(JsonObject source, JsonObject target, string key)
    {
        if (source[key] is not JsonArray array || array.Count == 0)
            return;

        var capped = new JsonArray();
        for (int i = 0; i < Math.Min(MaxChangeItems, array.Count); i++)
            capped.Add(array[i]?.DeepClone());
        target[key] = capped;
    }

    private static void CopyIfNotEmpty(JsonObject source, JsonObject target, string key)
    {
        if (source[key] is JsonArray arr && arr.Count > 0)
            target[key] = arr.DeepClone();
    }

    private static JsonObject Summarize(JsonNode node)
    {
        if (node is JsonArray array)
        {
            return new JsonObject
            {
                ["type"] = "array",
                ["count"] = array.Count,
            };
        }

        if (node is JsonObject obj)
        {
            var fields = new JsonObject();
            int usedBytes = 0;
            int count = 0;
            foreach (KeyValuePair<string, JsonNode?> prop in obj)
            {
                if (count >= MaxSummaryFields || usedBytes >= MaxSummaryFieldBytes)
                {
                    fields["..."] = $"{obj.Count - count} more field(s)";
                    break;
                }

                string desc = prop.Value switch
                {
                    null => "null",
                    JsonArray a => $"array[{a.Count}]",
                    JsonObject o => $"object({o.Count} keys)",
                    JsonValue v => v.ToJsonString(CompactJson).Length > 80
                        ? $"value({AgentTextCut.Utf8Bytes(v.ToJsonString(CompactJson))} bytes)"
                        : v.ToJsonString(CompactJson),
                    _ => "value",
                };
                fields[prop.Key] = desc;
                usedBytes += AgentTextCut.Utf8Bytes(prop.Key) + AgentTextCut.Utf8Bytes(desc);
                count++;
            }

            return new JsonObject
            {
                ["type"] = "object",
                ["field_count"] = obj.Count,
                ["fields"] = fields,
            };
        }

        return new JsonObject
        {
            ["type"] = node.GetValueKind().ToString().ToLowerInvariant(),
            ["bytes"] = AgentTextCut.Utf8Bytes(node.ToJsonString(CompactJson)),
        };
    }
}
