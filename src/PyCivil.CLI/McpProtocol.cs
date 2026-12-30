using System.Text.Json.Nodes;
using PyCivil.Core;

namespace PyCivil.CLI;

/// <summary>
/// Exception raised when a modern-era MCP request (<c>2026-07-28</c>) fails protocol validation.
/// </summary>
internal sealed class McpRequestException : Exception
{
    public McpRequestException(int code, string message, JsonObject? details = null)
        : base(message)
    {
        Code = code;
        Details = details;
    }

    public int Code { get; }
    public JsonObject? Details { get; }
}

/// <summary>
/// MCP <c>2026-07-28</c> stateless wire rules for <c>pycivil mcp</c>:
/// <c>params._meta</c> protocol version/capabilities, <c>server/discover</c>, and result envelope.
/// </summary>
internal static class McpProtocol
{
    public const string Version = "2026-07-28";
    public const string VersionKey = "io.modelcontextprotocol/protocolVersion";
    public const string ClientInfoKey = "io.modelcontextprotocol/clientInfo";
    public const string CapabilitiesKey = "io.modelcontextprotocol/clientCapabilities";
    public const string ServerInfoKey = "io.modelcontextprotocol/serverInfo";
    public const long CacheTtlMs = 300_000;
    public const int MaxEchoedVersionLength = 256;
    public const int InvalidParams = -32602;
    public const int UnsupportedVersion = -32022;

    public static bool IsModern(JsonObject parameters) =>
        parameters["_meta"] is JsonObject meta
        && (meta.ContainsKey(VersionKey) || meta.ContainsKey(CapabilitiesKey));

    public static string? ClientName(JsonObject parameters) =>
        (((parameters["_meta"] as JsonObject)?[ClientInfoKey] as JsonObject)?["name"] as JsonValue)
            ?.TryGetValue(out string? name) == true
            ? name
            : null;

    public static void Validate(JsonObject parameters)
    {
        var meta = (JsonObject)parameters["_meta"]!;
        if (meta[VersionKey] is not JsonValue versionVal || !versionVal.TryGetValue(out string? requested) || requested is null)
            throw new McpRequestException(InvalidParams, $"Invalid params: '_meta' needs a string '{VersionKey}'.");

        if (meta[CapabilitiesKey] is not JsonObject)
            throw new McpRequestException(InvalidParams, $"Invalid params: '_meta' needs an object '{CapabilitiesKey}'.");

        if (!string.Equals(requested, Version, StringComparison.Ordinal))
        {
            string echoed = requested.Length > MaxEchoedVersionLength
                ? requested[..MaxEchoedVersionLength]
                : requested;
            throw new McpRequestException(
                UnsupportedVersion,
                "Unsupported protocol version",
                new JsonObject
                {
                    ["supported"] = new JsonArray(Version),
                    ["requested"] = echoed,
                });
        }
    }

    public static JsonObject Complete(JsonObject result, bool cacheable = false, string cacheScope = "public")
    {
        var wrapped = new JsonObject
        {
            ["resultType"] = "complete",
        };
        foreach (KeyValuePair<string, JsonNode?> prop in result)
            wrapped[prop.Key] = prop.Value?.DeepClone();

        var meta = wrapped["_meta"] as JsonObject ?? new JsonObject();
        meta[ServerInfoKey] = new JsonObject
        {
            ["name"] = "pycivil",
            ["version"] = PyCivilConstants.GetVersion(),
        };
        wrapped["_meta"] = meta;

        if (cacheable)
        {
            wrapped["ttlMs"] = CacheTtlMs;
            wrapped["cacheScope"] = cacheScope;
        }

        return wrapped;
    }

    public static JsonObject Discover(string instructions) =>
        Complete(
            new JsonObject
            {
                ["supportedVersions"] = new JsonArray(Version),
                ["capabilities"] = new JsonObject
                {
                    ["tools"] = new JsonObject(),
                },
                ["instructions"] = instructions,
            },
            cacheable: true,
            cacheScope: "private");
}
