using System.Text.Json.Nodes;
using PyCivil.Core.Agent;
using Xunit;

namespace PyCivil.Core.Tests;

public sealed class AgentRunRecordStoreTests : IDisposable
{
    private readonly string _tempDir;
    private readonly AgentRunRecordStore _store;

    public AgentRunRecordStoreTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"PyCivilRunStore-{Guid.NewGuid():N}");
        _store = new AgentRunRecordStore(_tempDir);
    }

    [Fact]
    public void WriteAndRead_ByRunIdAndRequestId_StripsLocalOnlyFields()
    {
        var response = new JsonObject
        {
            ["status"] = "ok",
            ["mode"] = "query",
            ["decision"] = "rolled_back",
            ["result"] = new JsonObject { ["count"] = 42 },
            ["output"] = "hello",
            ["elapsed_ms"] = 12,
        };

        string? dir = _store.WriteRun("abc123def456", "req-0123456789ab", "query", "Count items", "Check", "doc-1", "result = {'count': 42}", response);
        Assert.NotNull(dir);
        Assert.Equal(true, response["record_written"]?.GetValue<bool>());

        JsonObject byRunId = _store.ReadRun("abc123def456");
        Assert.Equal("abc123def456", byRunId["run_id"]?.GetValue<string>());
        Assert.False(byRunId.ContainsKey("os_user"));
        Assert.Equal("result = {'count': 42}", byRunId["script"]?.GetValue<string>());

        JsonObject byReqId = _store.ReadRun("req-0123456789ab");
        Assert.Equal("abc123def456", byReqId["run_id"]?.GetValue<string>());
        Assert.False(byReqId.ContainsKey("os_user"));
    }

    [Fact]
    public void OversizedResult_SpillsToResultJson_AndPagesSurrogateSafely()
    {
        // Include emoji (surrogate pairs) to verify page boundaries never split a pair.
        string big = string.Concat(Enumerable.Repeat("A😀B", 100_000));
        var response = new JsonObject
        {
            ["status"] = "ok",
            ["mode"] = "query",
            ["result"] = big,
        };

        string? dir = _store.WriteRun("bigrun000001", "req-aaaaaaaaaaaa", "query", "Big", null, "doc-1", "result = 'big'", response);
        Assert.NotNull(dir);
        Assert.True(File.Exists(Path.Combine(dir!, "result.json")));
        Assert.True(response["result_truncated"]?.GetValue<bool>());

        JsonObject page1 = _store.ReadRun("bigrun000001", offset: 0, length: 5000);
        var p1 = (JsonObject)page1["result_page"]!;
        string text1 = p1["text"]!.GetValue<string>();
        Assert.NotEmpty(text1);
        Assert.False(char.IsHighSurrogate(text1[^1]));
        Assert.False(char.IsLowSurrogate(text1[0]));

        // Overwrite result.json with unescaped UTF-8 surrogate pair content to test PageOf boundary handling directly.
        File.WriteAllText(Path.Combine(dir!, "result.json"), "\"" + big + "\"");
        int emojiLowIndex = 3; // '"'(0), 'A'(1), high(2), low(3)
        JsonObject pageMid = _store.ReadRun("bigrun000001", offset: emojiLowIndex, length: 10);
        var pm = (JsonObject)pageMid["result_page"]!;
        Assert.Equal(2, pm["offset"]!.GetValue<long>());
        Assert.True(char.IsHighSurrogate(pm["text"]!.GetValue<string>()[0]));
    }

    [Fact]
    public void Compactor_TruncatesResultAndOutput_AndAddsHints()
    {
        var raw = new JsonObject
        {
            ["status"] = "error",
            ["run_id"] = "r1",
            ["mode"] = "modify",
            ["decision"] = "rolled_back",
            ["result"] = new string('x', 40_000),
            ["output"] = new string('y', 12_000),
            ["error"] = new JsonObject
            {
                ["type"] = "AttributeError",
                ["message"] = "'TinSurface' object has no attribute 'FooBar'",
            },
            ["changes"] = new JsonObject
            {
                ["summary"] = "added 25",
                ["added_count"] = 25,
                ["modified_count"] = 0,
                ["erased_count"] = 0,
                ["added"] = new JsonArray(Enumerable.Range(0, 25).Select(i => (JsonNode)new JsonObject { ["handle"] = $"{i:X}" }).ToArray()),
            },
        };

        JsonObject compact = AgentRunResultCompactor.Compact(raw);
        Assert.True(compact["result_truncated"]?.GetValue<bool>());
        Assert.False(compact.ContainsKey("result"));
        Assert.True(compact["output_truncated"]?.GetValue<bool>());
        Assert.True(AgentTextCut.Utf8Bytes(compact["output"]!.GetValue<string>()) <= AgentRunResultCompactor.MaxInlineOutputBytes);
        Assert.Contains("lookup_civil_api", compact["error"]!["hint"]!.GetValue<string>());
        Assert.Equal(AgentRunResultCompactor.MaxChangeItems, ((JsonArray)compact["changes"]!["added"]!).Count);
    }

    [Fact]
    public void PruneOldRuns_KeepsOnlyLatestCount()
    {
        DateTime baseTime = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        for (int i = 0; i < 5; i++)
        {
            _store.WriteRun($"run{i:D3}", null, "query", $"Run {i}", null, "doc-1", "result = 1", new JsonObject { ["status"] = "ok" }, baseTime.AddMinutes(i));
        }

        _store.PruneOldRuns(maxRetained: 2);
        JsonArray listed = _store.ListRuns(10);
        Assert.Equal(2, listed.Count);
        Assert.Equal("run004", listed[0]!["run_id"]!.GetValue<string>());
        Assert.Equal("run003", listed[1]!["run_id"]!.GetValue<string>());
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
