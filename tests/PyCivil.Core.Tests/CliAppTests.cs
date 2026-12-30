using System.Net;
using System.Text;
using PyCivil.CLI;
using Xunit;

namespace PyCivil.Core.Tests;

public sealed class CliAppTests : IDisposable
{
    private readonly string _tempDir;
    private readonly PyCivilPaths _paths;
    private readonly string _bundleDest;
    private readonly string _fakeAcadDir;

    public CliAppTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"PyCivilCliTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _paths = new PyCivilPaths(Path.Combine(_tempDir, "userdata"));
        _bundleDest = Path.Combine(_tempDir, "ApplicationPlugins", "PyCivil.bundle");
        _fakeAcadDir = Path.Combine(_tempDir, "AutoCAD2026");
        Directory.CreateDirectory(_fakeAcadDir);
    }

    [Fact]
    public void VersionAndHelp_Succeed()
    {
        (int codeV, string outV, _) = Invoke("--version");
        Assert.Equal(0, codeV);
        Assert.Contains("pycivil", outV);

        (int codeH, string outH, _) = Invoke("help");
        Assert.Equal(0, codeH);
        Assert.Contains("doctor", outH);
        Assert.Contains("attach", outH);
    }

    [Fact]
    public void Env_ReportsPaths()
    {
        (int code, string stdout, _) = Invoke("env");
        Assert.Equal(0, code);
        Assert.Contains(_paths.UserDataDirectory, stdout);
        Assert.Contains(_bundleDest, stdout);
    }

    [Fact]
    public void Attach_Doctor_And_Detach_RoundTrip()
    {
        string sourceBundle = Path.Combine(_tempDir, "src-bundle");
        string contents = Path.Combine(sourceBundle, "Contents");
        Directory.CreateDirectory(Path.Combine(contents, "lib"));
        Directory.CreateDirectory(Path.Combine(contents, "pycivillib"));
        File.WriteAllText(Path.Combine(sourceBundle, "PackageContents.xml"), "<ApplicationPackage />");
        File.WriteAllText(Path.Combine(contents, "PyCivil.Civil3D.dll"), "dll");
        File.WriteAllText(Path.Combine(contents, "lib", "ironpython-stdlib.zip"), "zip");
        File.WriteAllText(Path.Combine(_fakeAcadDir, "accoreconsole.exe"), "exe");

        (int attachCode, _, _) = Invoke("attach", "--source", sourceBundle);
        Assert.Equal(0, attachCode);
        Assert.True(File.Exists(Path.Combine(_bundleDest, "PackageContents.xml")));

        (int doctorCode, string doctorOut, _) = Invoke("doctor");
        Assert.Equal(0, doctorCode);
        Assert.Contains("[PASS]", doctorOut);
        Assert.DoesNotContain("[FAIL]", doctorOut);

        (int detachCode, _, _) = Invoke("detach");
        Assert.Equal(0, detachCode);
        Assert.False(Directory.Exists(_bundleDest));
    }

    [Fact]
    public void Extensions_AddListDisableEnableRemove_Work()
    {
        string extRoot = Path.Combine(_tempDir, "ext-root");
        string sampleExt = Path.Combine(extRoot, "Sample.extension");
        Directory.CreateDirectory(sampleExt);

        Assert.Equal(0, Invoke("extensions", "add", extRoot).Code);
        Assert.Equal(0, Invoke("extensions", "disable", "Sample.extension").Code);

        (int listCode1, string listOut1, _) = Invoke("extensions", "list");
        Assert.Equal(0, listCode1);
        Assert.Contains("Sample.extension", listOut1);
        Assert.Contains("disabled", listOut1);

        Assert.Equal(0, Invoke("extensions", "enable", "Sample.extension").Code);
        (int listCode2, string listOut2, _) = Invoke("extensions", "list");
        Assert.Equal(0, listCode2);
        Assert.Contains("enabled", listOut2);

        Assert.Equal(0, Invoke("extensions", "remove", extRoot).Code);
    }

    [Fact]
    public void UpdateCheck_UsesInjectedHttpHandler()
    {
        const string json = """
            {
              "tag_name": "v9.9.0",
              "name": "PyCivil v9.9.0",
              "html_url": "https://github.com/Diego-Arrieta/PyCivil/releases/tag/v9.9.0",
              "body": "Notes",
              "assets": []
            }
            """;

        using var handler = new FakeJsonHandler(json);
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var app = new CliApp(stdout, stderr, _paths, _bundleDest, _fakeAcadDir, handler);

        int code = app.Run(["update", "--check"]);
        Assert.Equal(0, code);
        Assert.Contains("9.9.0", stdout.ToString());
        Assert.Contains("Update available", stdout.ToString());
    }

    [Fact]
    public void AgentConfig_Runs_Show_And_SessionRefusals_Work()
    {
        (int cfgCode1, string cfgOut1, _) = Invoke("agent", "config");
        Assert.Equal(0, cfgCode1);
        Assert.Contains("policy", cfgOut1);
        Assert.Contains("ask", cfgOut1);
        Assert.Contains("manual", cfgOut1);

        Assert.Equal(0, Invoke("agent", "config", "policy", "auto").Code);
        Assert.Equal(0, Invoke("agent", "config", "session-start", "auto").Code);
        Assert.Equal(0, Invoke("agent", "config", "reckless", "on").Code);
        Assert.Equal(0, Invoke("agent", "config", "disable").Code);

        (int cfgCode2, string cfgOut2, _) = Invoke("agent", "config");
        Assert.Equal(0, cfgCode2);
        Assert.Contains("auto", cfgOut2);
        Assert.Contains("True", cfgOut2);
        Assert.Contains("False", cfgOut2);

        (int startCode, _, string startErr) = Invoke("agent", "session", "start");
        Assert.NotEqual(0, startCode);
        Assert.Contains("PYCIVILAGENT", startErr);

        (int runsCode, string runsOut, _) = Invoke("agent", "runs");
        Assert.Equal(0, runsCode);
        Assert.Contains("No recorded agent runs", runsOut);

        (int showCode, _, string showErr) = Invoke("agent", "show", "missing123");
        Assert.NotEqual(0, showCode);
        Assert.Contains("No recorded run", showErr);
    }

    [Fact]
    public void McpServer_HandlesInitializeListCallAndUnknownMethod()
    {
        string requests = string.Join('\n',
        [
            """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18"}}""",
            """{"jsonrpc":"2.0","method":"notifications/initialized"}""",
            """{"jsonrpc":"2.0","id":2,"method":"tools/list"}""",
            """{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"get_run","arguments":{"run_id":"doesnotexist"}}}""",
            """{"jsonrpc":"2.0","id":4,"method":"nope/unknown"}""",
        ]);

        using var input = new StringReader(requests);
        using var output = new StringWriter();
        var server = new McpServer(input, output, _paths, inputClosedGracePeriod: TimeSpan.FromSeconds(5));

        Assert.Equal(0, server.RunLoop());

        Dictionary<int, string> replies = output.ToString()
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .ToDictionary(
                line => System.Text.Json.Nodes.JsonNode.Parse(line)!["id"]!.GetValue<int>(),
                line => line);
        Assert.Equal(4, replies.Count);
        Assert.Contains("\"protocolVersion\":\"2025-06-18\"", replies[1]);
        Assert.Contains("list_civil_instances", replies[2]);
        Assert.Contains("request_session", replies[2]);
        Assert.Contains("get_context", replies[2]);
        Assert.Contains("inspect_elements", replies[2]);
        Assert.Contains("show_elements", replies[2]);
        Assert.Contains("lookup_civil_api", replies[2]);
        Assert.Contains("run_query", replies[2]);
        Assert.Contains("run_modify", replies[2]);
        Assert.Contains("get_run", replies[2]);
        Assert.DoesNotContain("pycivil_env", replies[2]);
        Assert.Contains("run_not_found", replies[3]);
        Assert.Contains("-32601", replies[4]);
    }

    private sealed class FakeJsonHandler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            });
    }

    private (int Code, string StdOut, string StdErr) Invoke(params string[] args)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var app = new CliApp(stdout, stderr, _paths, _bundleDest, _fakeAcadDir);
        int code = app.Run(args);
        return (code, stdout.ToString(), stderr.ToString());
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
