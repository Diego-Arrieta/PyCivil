using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PyCivil.Core;

namespace PyCivil.CLI;

/// <summary>
/// Minimal zero-dependency Model Context Protocol (MCP) JSON-RPC 2.0 server over stdio.
/// Exposes <c>pycivil</c> CLI operations to Antigravity (<c>agy</c>) and other MCP hosts.
/// </summary>
public sealed class McpServer
{
    private const string ProtocolVersion = "2024-11-05";

    private readonly TextReader _input;
    private readonly TextWriter _output;
    private readonly Func<string[], (int ExitCode, string StdOut, string StdErr)> _cliInvoker;

    /// <summary>
    /// Initializes a new instance of <see cref="McpServer"/>.
    /// </summary>
    public McpServer(
        TextReader input,
        TextWriter output,
        Func<string[], (int ExitCode, string StdOut, string StdErr)> cliInvoker)
    {
        _input = input ?? throw new ArgumentNullException(nameof(input));
        _output = output ?? throw new ArgumentNullException(nameof(output));
        _cliInvoker = cliInvoker ?? throw new ArgumentNullException(nameof(cliInvoker));
    }

    /// <summary>
    /// Reads newline-delimited JSON-RPC requests until EOF and writes responses to stdout.
    /// </summary>
    public int RunLoop()
    {
        string? line;
        while ((line = _input.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;

            JsonObject? response = HandleMessage(line);
            if (response is not null)
            {
                _output.WriteLine(response.ToJsonString());
                _output.Flush();
            }
        }

        return 0;
    }

    /// <summary>
    /// Processes a single JSON-RPC 2.0 message and returns the response object, or <see langword="null"/> for notifications.
    /// </summary>
    public JsonObject? HandleMessage(string rawJson)
    {
        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(rawJson);
        }
        catch (JsonException ex)
        {
            return CreateError(id: null, code: -32700, message: $"Parse error: {ex.Message}");
        }

        if (parsed is not JsonObject request)
            return CreateError(id: null, code: -32600, message: "Invalid JSON-RPC request.");

        JsonNode? id = request["id"]?.DeepClone();
        string? method = request["method"]?.GetValue<string>();
        JsonObject? parameters = request["params"] as JsonObject;

        // Notifications have no id and expect no reply.
        if (id is null)
            return null;

        if (string.IsNullOrWhiteSpace(method))
            return CreateError(id, -32600, "Missing method.");

        return method switch
        {
            "initialize" => CreateResult(id, new JsonObject
            {
                ["protocolVersion"] = ProtocolVersion,
                ["capabilities"] = new JsonObject
                {
                    ["tools"] = new JsonObject(),
                },
                ["serverInfo"] = new JsonObject
                {
                    ["name"] = "pycivil",
                    ["version"] = PyCivilConstants.GetVersion(),
                },
            }),
            "ping" => CreateResult(id, new JsonObject()),
            "tools/list" => CreateResult(id, new JsonObject
            {
                ["tools"] = BuildToolDefinitions(),
            }),
            "tools/call" => HandleToolCall(id, parameters),
            _ => CreateError(id, -32601, $"Method not found: '{method}'."),
        };
    }

    private JsonObject HandleToolCall(JsonNode id, JsonObject? parameters)
    {
        string? toolName = parameters?["name"]?.GetValue<string>();
        JsonObject? args = parameters?["arguments"] as JsonObject;

        if (string.IsNullOrWhiteSpace(toolName))
            return CreateError(id, -32602, "Missing tool name in tools/call.");

        string? tempScriptPath = null;
        try
        {
            string[] cliArgs;
            switch (toolName)
            {
                case "pycivil_env":
                    cliArgs = ["env"];
                    break;

                case "pycivil_doctor":
                    cliArgs = ["doctor"];
                    break;

                case "pycivil_extensions_list":
                    cliArgs = ["extensions", "list"];
                    break;

                case "pycivil_check_update":
                    cliArgs = ["update", "--check"];
                    break;

                case "pycivil_extensions_manage":
                {
                    string? action = GetStringArg(args, "action")?.ToLowerInvariant();
                    string? target = GetStringArg(args, "target");
                    string? name = GetStringArg(args, "name");
                    if (action is not ("add" or "remove" or "enable" or "disable" or "install" or "update"))
                        return CreateToolError(id, $"Invalid action '{action}'. Use add, remove, enable, disable, install, or update.");

                    if (action == "update")
                    {
                        cliArgs = string.IsNullOrWhiteSpace(target)
                            ? ["extensions", "update", "--all"]
                            : ["extensions", "update", target];
                        break;
                    }

                    if (string.IsNullOrWhiteSpace(target))
                        return CreateToolError(id, $"Argument 'target' is required for action '{action}'.");

                    var list = new List<string> { "extensions", action, target };
                    if (action == "install" && !string.IsNullOrWhiteSpace(name))
                    {
                        list.Add("--name");
                        list.Add(name);
                    }
                    cliArgs = [.. list];
                    break;
                }

                case "pycivil_run_script":
                {
                    string? scriptPath = GetStringArg(args, "script_path");
                    string? code = GetStringArg(args, "code");
                    string? dwgPath = GetStringArg(args, "dwg_path");
                    string? dllPath = GetStringArg(args, "dll_path");
                    int? year = args?["year"]?.GetValue<int>();

                    if (string.IsNullOrWhiteSpace(scriptPath) && string.IsNullOrWhiteSpace(code))
                        return CreateToolError(id, "Provide either 'script_path' or inline 'code'.");

                    if (string.IsNullOrWhiteSpace(scriptPath))
                    {
                        tempScriptPath = Path.Combine(Path.GetTempPath(), $"pycivil-mcp-{Guid.NewGuid():N}.py");
                        File.WriteAllText(tempScriptPath, code!, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                        scriptPath = tempScriptPath;
                    }

                    var list = new List<string> { "run", scriptPath };
                    if (!string.IsNullOrWhiteSpace(dwgPath))
                    {
                        list.Add("--dwg");
                        list.Add(dwgPath);
                    }
                    if (year.HasValue)
                    {
                        list.Add("--year");
                        list.Add(year.Value.ToString());
                    }
                    if (!string.IsNullOrWhiteSpace(dllPath))
                    {
                        list.Add("--dll");
                        list.Add(dllPath);
                    }
                    cliArgs = [.. list];
                    break;
                }

                default:
                    return CreateError(id, -32602, $"Unknown tool: '{toolName}'.");
            }

            (int exitCode, string stdOut, string stdErr) = _cliInvoker(cliArgs);
            string text = CombineOutput(stdOut, stdErr, exitCode);
            return CreateResult(id, new JsonObject
            {
                ["content"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["type"] = "text",
                        ["text"] = text,
                    },
                },
                ["isError"] = exitCode != 0,
            });
        }
        catch (Exception ex)
        {
            return CreateToolError(id, ex.Message);
        }
        finally
        {
            if (tempScriptPath is not null)
            {
                try
                {
                    if (File.Exists(tempScriptPath))
                        File.Delete(tempScriptPath);
                }
                catch
                {
                    // Best-effort cleanup of inline script temp file.
                }
            }
        }
    }

    private static JsonArray BuildToolDefinitions() =>
    [
        new JsonObject
        {
            ["name"] = "pycivil_env",
            ["description"] = "Inspects the PyCivil, Autodesk Civil 3D 2025-2027, .NET, bundle, and WebView2 environment.",
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject(),
            },
        },
        new JsonObject
        {
            ["name"] = "pycivil_doctor",
            ["description"] = "Runs PyCivil installation health checks (Civil 3D 2025-2027, accoreconsole.exe, bundle manifest, IronPython stdlib, pycivillib, logs).",
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject(),
            },
        },
        new JsonObject
        {
            ["name"] = "pycivil_extensions_list",
            ["description"] = "Lists all discovered PyCivil extensions, their type, enabled/disabled status, tab/hook counts, and paths.",
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject(),
            },
        },
        new JsonObject
        {
            ["name"] = "pycivil_extensions_manage",
            ["description"] = "Manages PyCivil extensions: add/remove search directories, enable/disable extensions, install from Git URL, or update Git extensions.",
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["action"] = new JsonObject
                    {
                        ["type"] = "string",
                        ["enum"] = new JsonArray { "add", "remove", "enable", "disable", "install", "update" },
                        ["description"] = "Operation to perform.",
                    },
                    ["target"] = new JsonObject
                    {
                        ["type"] = "string",
                        ["description"] = "Directory path, extension name, or Git URL (optional for 'update' to update all Git extensions).",
                    },
                    ["name"] = new JsonObject
                    {
                        ["type"] = "string",
                        ["description"] = "Optional folder name override when action is 'install'.",
                    },
                },
                ["required"] = new JsonArray { "action" },
            },
        },
        new JsonObject
        {
            ["name"] = "pycivil_run_script",
            ["description"] = "Executes an IronPython 3.4.3 script headlessly in Autodesk Civil 3D 2025-2027 via accoreconsole.exe. Avoid f-strings; use .format().",
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["script_path"] = new JsonObject
                    {
                        ["type"] = "string",
                        ["description"] = "Path to an existing .py file to execute.",
                    },
                    ["code"] = new JsonObject
                    {
                        ["type"] = "string",
                        ["description"] = "Inline IronPython 3.4.3 code to write to a temporary file and run (if script_path is omitted).",
                    },
                    ["dwg_path"] = new JsonObject
                    {
                        ["type"] = "string",
                        ["description"] = "Optional path to a .dwg file to open before running the script.",
                    },
                    ["year"] = new JsonObject
                    {
                        ["type"] = "integer",
                        ["description"] = "Optional target Civil 3D release year (2025, 2026, or 2027).",
                    },
                    ["dll_path"] = new JsonObject
                    {
                        ["type"] = "string",
                        ["description"] = "Optional path override for PyCivil.Civil3D.dll.",
                    },
                },
            },
        },
        new JsonObject
        {
            ["name"] = "pycivil_check_update",
            ["description"] = "Checks GitHub Releases for a newer version of PyCivil.",
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject(),
            },
        },
    ];

    private static string? GetStringArg(JsonObject? args, string key) =>
        args?[key]?.GetValue<string>();

    private static string CombineOutput(string stdOut, string stdErr, int exitCode)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(stdOut))
            sb.Append(stdOut.TrimEnd());

        if (!string.IsNullOrWhiteSpace(stdErr))
        {
            if (sb.Length > 0)
                sb.AppendLine().AppendLine();
            sb.Append("STDERR:").AppendLine().Append(stdErr.TrimEnd());
        }

        if (sb.Length == 0)
            sb.Append(exitCode == 0 ? "OK" : $"Failed with exit code {exitCode}.");

        return sb.ToString();
    }

    private static JsonObject CreateResult(JsonNode id, JsonObject result) =>
        new()
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["result"] = result,
        };

    private static JsonObject CreateToolError(JsonNode id, string message) =>
        CreateResult(id, new JsonObject
        {
            ["content"] = new JsonArray
            {
                new JsonObject
                {
                    ["type"] = "text",
                    ["text"] = message,
                },
            },
            ["isError"] = true,
        });

    private static JsonObject CreateError(JsonNode? id, int code, string message) =>
        new()
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["error"] = new JsonObject
            {
                ["code"] = code,
                ["message"] = message,
            },
        };
}
