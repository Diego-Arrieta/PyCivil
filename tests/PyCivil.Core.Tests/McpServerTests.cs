using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json.Nodes;
using PyCivil.CLI;
using PyCivil.Core;
using PyCivil.Core.Agent;
using Xunit;

namespace PyCivil.Core.Tests;

[Collection("AgentPipeClient")]
[SupportedOSPlatform("windows")]
public sealed class McpServerTests : IDisposable
{
    private readonly string _tempDir;
    private readonly PyCivilPaths _paths;
    private readonly Func<Process, string> _savedNameReader;
    private readonly AgentPipeServer _pipeServer;
    private readonly ManualResetEventSlim _slowStarted = new(false);
    private readonly ManualResetEventSlim _releaseSlow = new(true);

    public McpServerTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"PyCivilMcpTests-{Guid.NewGuid():N}");
        _paths = new PyCivilPaths(_tempDir);
        Directory.CreateDirectory(_paths.AgentInstancesDirectory);
        Directory.CreateDirectory(_paths.AgentRunsDirectory);

        _savedNameReader = AgentPipeClient.ProcessNameReader;
        AgentPipeClient.ProcessNameReader = _ => "acad";

        string pipeName = AgentPipeName.Create(Environment.ProcessId);
        _pipeServer = new AgentPipeServer(pipeName, HandleFakeHost);
        _pipeServer.Start();

        var inst = new AgentInstance
        {
            ProcessId = Environment.ProcessId,
            Pipe = pipeName,
            CivilVersion = "2026",
            Series = "R25",
            HostDisplayName = "Civil 3D 2026",
            PyCivilVersion = "0.4.0",
            Engine = "IronPython 3.4.3",
            Started = DateTime.UtcNow.ToString("O"),
        };
        File.WriteAllText(
            Path.Combine(_paths.AgentInstancesDirectory, $"{Environment.ProcessId}.json"),
            inst.ToJson(includePipe: true).ToJsonString());
    }

    private string HandleFakeHost(string line, CancellationToken ct)
    {
        var req = JsonNode.Parse(line)!.AsObject();
        JsonNode? id = req["id"]?.DeepClone();
        string method = req["method"]!.GetValue<string>();
        var p = req["params"] as JsonObject ?? new JsonObject();

        JsonObject result = method switch
        {
            "ping" => new JsonObject
            {
                ["ok"] = true,
                ["session"] = new JsonObject { ["state"] = "active" },
            },
            "request_session" => new JsonObject
            {
                ["approved"] = true,
                ["session"] = new JsonObject { ["state"] = "active" },
            },
            "get_context" => new JsonObject
            {
                ["civil"] = new JsonObject { ["version"] = "2026", ["series"] = "R25" },
                ["open_documents"] = new JsonArray(new JsonObject { ["key"] = "doc-abc-1", ["title"] = "Site.dwg" }),
            },
            "inspect_elements" => new JsonObject
            {
                ["count"] = 1,
                ["elements"] = new JsonArray(new JsonObject { ["handle"] = "1A", ["short_type"] = "Line" }),
            },
            "show" => new JsonObject
            {
                ["action"] = p["action"]?.GetValue<string>() ?? "select",
                ["count"] = 1,
                ["zoomed"] = p["zoom"]?.GetValue<bool>() ?? false,
            },
            "lookup_api" => new JsonObject
            {
                ["found"] = true,
                ["full_name"] = "Autodesk.Civil.DatabaseServices.TinSurface",
                ["python_import"] = "from Autodesk.Civil.DatabaseServices import TinSurface",
            },
            "run" => HandleFakeRun(p),
            _ => new JsonObject { ["unknown"] = method },
        };

        return new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["result"] = result,
        }.ToJsonString();
    }

    private JsonObject HandleFakeRun(JsonObject p)
    {
        if (p["script"]?.GetValue<string>() == "SLOW")
        {
            _slowStarted.Set();
            _releaseSlow.Wait(5000);
        }

        string mode = p["mode"]?.GetValue<string>() ?? "query";
        return new JsonObject
        {
            ["status"] = "ok",
            ["run_id"] = "fakerun00001",
            ["mode"] = mode,
            ["decision"] = mode switch
            {
                "modify" => "committed",
                "dry_run" => "dry_run",
                _ => "rolled_back",
            },
            ["result"] = new JsonObject { ["ok"] = true },
            ["output"] = "done",
            ["elapsed_ms"] = 5,
        };
    }

    [Fact]
    public void LegacyAndModernProtocols_AndAllNineTools_Work()
    {
        var store = new AgentRunRecordStore(_paths.AgentRunsDirectory);
        store.WriteRun("fakerun00001", "req-000000000001", "query", "Seed", null, "doc-abc-1", "result = 1", new JsonObject
        {
            ["status"] = "ok",
            ["mode"] = "query",
            ["result"] = "seed-result",
        });

        string modernMeta = """{"io.modelcontextprotocol/protocolVersion":"2026-07-28","io.modelcontextprotocol/clientCapabilities":{},"io.modelcontextprotocol/clientInfo":{"name":"test-client"}}""";
        string badMeta = """{"io.modelcontextprotocol/protocolVersion":"2099-01-01","io.modelcontextprotocol/clientCapabilities":{}}""";

        string requests = string.Join('\n',
        [
            """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2024-11-05"}}""",
            $$$"""{"jsonrpc":"2.0","id":2,"method":"server/discover","params":{"_meta":{{{modernMeta}}}}}""",
            $$$"""{"jsonrpc":"2.0","id":3,"method":"ping","params":{"_meta":{{{badMeta}}}}}""",
            """{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"list_civil_instances","arguments":{}}}""",
            """{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"request_session","arguments":{"reason":"Inspect site"}}}""",
            """{"jsonrpc":"2.0","id":6,"method":"tools/call","params":{"name":"get_context","arguments":{"civil":null}}}""",
            """{"jsonrpc":"2.0","id":7,"method":"tools/call","params":{"name":"inspect_elements","arguments":{"handles":["1A"],"title":"Inspect","document":"doc-abc-1"}}}""",
            """{"jsonrpc":"2.0","id":8,"method":"tools/call","params":{"name":"show_elements","arguments":{"action":"highlight","handles":["1A"],"zoom":true,"title":"Show","document":"doc-abc-1"}}}""",
            """{"jsonrpc":"2.0","id":9,"method":"tools/call","params":{"name":"lookup_civil_api","arguments":{"name":"TinSurface"}}}""",
            """{"jsonrpc":"2.0","id":10,"method":"tools/call","params":{"name":"run_query","arguments":{"script":"result = 1","title":"Query","document":"doc-abc-1"}}}""",
            """{"jsonrpc":"2.0","id":11,"method":"tools/call","params":{"name":"run_modify","arguments":{"script":"result = 1","dry_run":true,"title":"Modify","document":"doc-abc-1"}}}""",
            """{"jsonrpc":"2.0","id":12,"method":"tools/call","params":{"name":"get_run","arguments":{"run_id":"fakerun00001"}}}""",
        ]);

        using var input = new StringReader(requests);
        using var output = new StringWriter();
        var server = new McpServer(input, output, _paths, inputClosedGracePeriod: TimeSpan.FromSeconds(5));
        Assert.Equal(0, server.RunLoop());

        Dictionary<int, JsonObject> replies = output.ToString()
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonNode.Parse(line)!.AsObject())
            .ToDictionary(obj => obj["id"]!.GetValue<int>());

        Assert.Equal(12, replies.Count);
        Assert.Equal("2024-11-05", replies[1]["result"]!["protocolVersion"]!.GetValue<string>());
        Assert.Equal("complete", replies[2]["result"]!["resultType"]!.GetValue<string>());
        Assert.Equal(-32022, replies[3]["error"]!["code"]!.GetValue<int>());
        Assert.Contains("Civil 3D 2026", replies[4]["result"]!["content"]![0]!["text"]!.GetValue<string>());
        Assert.Contains("approved", replies[5]["result"]!["content"]![0]!["text"]!.GetValue<string>());
        Assert.Contains("doc-abc-1", replies[6]["result"]!["content"]![0]!["text"]!.GetValue<string>());
        Assert.Contains("Line", replies[7]["result"]!["content"]![0]!["text"]!.GetValue<string>());
        Assert.Contains("highlight", replies[8]["result"]!["content"]![0]!["text"]!.GetValue<string>());
        Assert.Contains("TinSurface", replies[9]["result"]!["content"]![0]!["text"]!.GetValue<string>());
        Assert.Contains("fakerun00001", replies[10]["result"]!["content"]![0]!["text"]!.GetValue<string>());
        Assert.Contains("dry_run", replies[11]["result"]!["content"]![0]!["text"]!.GetValue<string>());
        Assert.Contains("seed-result", replies[12]["result"]!["content"]![0]!["text"]!.GetValue<string>());
    }

    [Fact]
    public void SchemaValidation_RejectsBadTypesAndExplicitNull()
    {
        string requests = string.Join('\n',
        [
            """{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"inspect_elements","arguments":{"handles":[],"title":"Bad","document":"doc-1"}}}""",
            """{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"run_query","arguments":{"script":null,"title":"Bad","document":"doc-1"}}}""",
            """{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"run_query","arguments":{"script":"result=1","title":"Bad","document":"doc-1","timeout_s":99999}}}""",
        ]);

        using var input = new StringReader(requests);
        using var output = new StringWriter();
        var server = new McpServer(input, output, _paths, inputClosedGracePeriod: TimeSpan.FromSeconds(5));
        Assert.Equal(0, server.RunLoop());

        string[] lines = output.ToString().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);
        foreach (string line in lines)
        {
            Assert.Contains("invalid_params", line);
            Assert.Contains("\"isError\":true", line);
        }
    }

    [Fact]
    public async Task LookupCivilApi_BypassesSlowRunGate()
    {
        _releaseSlow.Reset();
        _slowStarted.Reset();

        using var output = new StringWriter();
        var inputText = string.Join('\n',
        [
            """{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"run_query","arguments":{"script":"SLOW","title":"Slow","document":"doc-abc-1"}}}""",
        ]);

        // Run slow query and lookup_civil_api on a live server via a blocking TextReader.
        using var reader = new QueueTextReader();
        reader.Enqueue(inputText);
        var serverTask = Task.Run(() =>
        {
            var server = new McpServer(reader, output, _paths, inputClosedGracePeriod: TimeSpan.FromSeconds(10));
            server.RunLoop();
        });

        Assert.True(_slowStarted.Wait(5000));

        // Send lookup_civil_api while run_query is still blocked.
        reader.Enqueue("""{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"lookup_civil_api","arguments":{"name":"TinSurface"}}}""");

        // Wait until lookup_civil_api response arrives BEFORE releasing the slow run!
        var sw = Stopwatch.StartNew();
        while (!output.ToString().Contains("\"id\":2") && sw.ElapsedMilliseconds < 5000)
            await Task.Delay(25);

        Assert.Contains("\"id\":2", output.ToString());
        Assert.DoesNotContain("\"id\":1", output.ToString());

        _releaseSlow.Set();
        reader.Complete();
        await serverTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Contains("\"id\":1", output.ToString());
    }

    public void Dispose()
    {
        _releaseSlow.Set();
        _pipeServer.Dispose();
        AgentPipeClient.ProcessNameReader = _savedNameReader;
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    private sealed class QueueTextReader : TextReader
    {
        private readonly System.Collections.Concurrent.BlockingCollection<char> _chars = new();

        public void Enqueue(string line)
        {
            foreach (char ch in line)
                _chars.Add(ch);
            _chars.Add('\n');
        }

        public void Complete() => _chars.CompleteAdding();

        public override int Read() =>
            _chars.TryTake(out char ch, Timeout.Infinite) ? ch : -1;
    }
}
