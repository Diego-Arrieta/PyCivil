using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json.Nodes;
using PyCivil.Core.Agent;
using Xunit;

namespace PyCivil.Core.Tests;

[CollectionDefinition("AgentPipeClient", DisableParallelization = true)]
public sealed class AgentPipeClientCollection;

[Collection("AgentPipeClient")]
[SupportedOSPlatform("windows")]
public sealed class AgentPipeAndClientTests : IDisposable
{
    private readonly string _instancesDir;
    private readonly HashSet<string> _savedAllowedNames;
    private readonly Func<Process, string> _savedNameReader;
    private readonly List<AgentPipeServer> _servers = [];

    public AgentPipeAndClientTests()
    {
        _instancesDir = Path.Combine(Path.GetTempPath(), $"PyCivilPipeTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_instancesDir);
        _savedAllowedNames = new HashSet<string>(AgentPipeClient.AllowedProcessNames, StringComparer.OrdinalIgnoreCase);
        _savedNameReader = AgentPipeClient.ProcessNameReader;

        // Allow current test host process to act as a fake Civil 3D host during IPC tests.
        AgentPipeClient.ProcessNameReader = _ => "acad";
    }

    [Fact]
    public void PipeName_CreateAndValidate_StrictFormat()
    {
        string name = AgentPipeName.Create(12345);
        Assert.True(AgentPipeName.IsValid(name));
        Assert.StartsWith("pycivil-agent-12345-", name);
        Assert.False(AgentPipeName.IsValid("pycivil-agent-12345"));
        Assert.False(AgentPipeName.IsValid(name + "\n"));
        Assert.False(AgentPipeName.IsValid("other-pipe-12345"));
    }

    [Fact]
    public async Task ServerAndClient_RoundTrip_Concurrent_And_OversizedRefusal()
    {
        string pipeName = AgentPipeName.Create(Environment.ProcessId);
        var server = new AgentPipeServer(pipeName, (line, _) =>
        {
            var req = JsonNode.Parse(line)!.AsObject();
            return new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = req["id"]?.DeepClone(),
                ["result"] = new JsonObject { ["echo"] = req["method"]?.GetValue<string>() },
            }.ToJsonString();
        }, maxLineChars: 256);
        server.Start();
        _servers.Add(server);

        AgentInstance inst = WriteInstanceFile(pipeName, "2026", "R25");
        List<AgentInstance> discovered = AgentPipeClient.GetInstances(_instancesDir);
        Assert.Single(discovered);
        Assert.Equal(inst.Pipe, discovered[0].Pipe);

        // 4 concurrent requests
        JsonNode?[] results = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(i => Task.Run(() => AgentPipeClient.Call(inst, $"ping-{i}", new JsonObject()))));
        for (int i = 0; i < 4; i++)
            Assert.Equal($"ping-{i}", results[i]!["echo"]!.GetValue<string>());

        // Oversized line is refused with request_too_large and outcome=not_run.
        using (var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous))
        {
            client.Connect(3000);
            byte[] huge = Encoding.UTF8.GetBytes(new string('a', 512) + "\n");
            client.Write(huge, 0, huge.Length);
            client.Flush();

            using var reader = new StreamReader(client, new UTF8Encoding(false), leaveOpen: true);
            string? reply = reader.ReadLine();
            Assert.NotNull(reply);
            Assert.Contains(AgentErrorCodes.RequestTooLarge, reply);
            Assert.Contains(AgentOutcome.NotRun, reply);
        }
    }

    [Fact]
    public void Discovery_DeletesStaleRegistration_AndResolvesSelectors()
    {
        // Stale PID file should be removed by GetInstances.
        string stalePipe = AgentPipeName.Create(999999);
        string stalePath = Path.Combine(_instancesDir, "999999.json");
        var stale = new AgentInstance
        {
            ProcessId = 999999,
            Pipe = stalePipe,
            CivilVersion = "2025",
            Series = "R25",
            Started = DateTime.UtcNow.ToString("O"),
        };
        File.WriteAllText(stalePath, stale.ToJson(includePipe: true).ToJsonString());

        string livePipe = AgentPipeName.Create(Environment.ProcessId);
        WriteInstanceFile(livePipe, "2026", "R25");

        List<AgentInstance> instances = AgentPipeClient.GetInstances(_instancesDir);
        Assert.Single(instances);
        Assert.False(File.Exists(stalePath));

        Assert.Equal("2026", AgentPipeClient.Resolve(null, _instancesDir).CivilVersion);
        Assert.Equal("2026", AgentPipeClient.Resolve("2026", _instancesDir).CivilVersion);
        Assert.Equal("R25", AgentPipeClient.Resolve("R25", _instancesDir).Series);
        Assert.Equal(Environment.ProcessId, AgentPipeClient.Resolve(Environment.ProcessId.ToString(), _instancesDir).ProcessId);
        Assert.Equal(AgentErrorCodes.NoCivilInstance,
            Assert.Throws<AgentException>(() => AgentPipeClient.Resolve("2027", _instancesDir)).Code);
    }

    [Fact]
    public void CallerDisconnect_CancelsToken()
    {
        string pipeName = AgentPipeName.Create(Environment.ProcessId);
        var entered = new ManualResetEventSlim(false);
        var cancelled = new ManualResetEventSlim(false);

        var server = new AgentPipeServer(pipeName, (_, ct) =>
        {
            entered.Set();
            ct.WaitHandle.WaitOne(5000);
            if (ct.IsCancellationRequested)
                cancelled.Set();
            return """{"jsonrpc":"2.0","id":"x","result":{}}""";
        });
        server.Start();
        _servers.Add(server);

        using (var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous))
        {
            client.Connect(3000);
            byte[] req = Encoding.UTF8.GetBytes("""{"jsonrpc":"2.0","id":"1","method":"slow","params":{}}""" + "\n");
            client.Write(req, 0, req.Length);
            client.Flush();
            Assert.True(entered.Wait(3000));
        }

        Assert.True(cancelled.Wait(3000));
    }

    private AgentInstance WriteInstanceFile(string pipeName, string year, string series)
    {
        var inst = new AgentInstance
        {
            ProcessId = Environment.ProcessId,
            Pipe = pipeName,
            CivilVersion = year,
            Series = series,
            HostDisplayName = $"Civil 3D {year}",
            PyCivilVersion = "0.4.0",
            Engine = "IronPython 3.4.3",
            Started = DateTime.UtcNow.ToString("O"),
        };
        File.WriteAllText(
            Path.Combine(_instancesDir, $"{Environment.ProcessId}.json"),
            inst.ToJson(includePipe: true).ToJsonString());
        return inst;
    }

    public void Dispose()
    {
        foreach (AgentPipeServer s in _servers)
            s.Dispose();
        AgentPipeClient.AllowedProcessNames = _savedAllowedNames;
        AgentPipeClient.ProcessNameReader = _savedNameReader;
        if (Directory.Exists(_instancesDir))
            Directory.Delete(_instancesDir, recursive: true);
    }
}
