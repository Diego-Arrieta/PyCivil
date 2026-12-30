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
    public void McpServer_HandlesInitializeListCallAndUnknownMethod()
    {
        string? observedTempFile = null;
        string requests = string.Join('\n',
        [
            """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}""",
            """{"jsonrpc":"2.0","method":"notifications/initialized"}""",
            """{"jsonrpc":"2.0","id":2,"method":"tools/list"}""",
            """{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"pycivil_env","arguments":{}}}""",
            """{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"pycivil_run_script","arguments":{"code":"print('hi')"}}}""",
            """{"jsonrpc":"2.0","id":5,"method":"nope/unknown"}""",
        ]);

        using var input = new StringReader(requests);
        using var output = new StringWriter();
        var server = new McpServer(input, output, args =>
        {
            if (args[0] == "env")
                return (0, "ENV_OK", string.Empty);

            if (args[0] == "run")
            {
                observedTempFile = args[1];
                Assert.True(File.Exists(observedTempFile));
                return (0, "RUN_OK", string.Empty);
            }

            return (1, string.Empty, "unexpected");
        });

        Assert.Equal(0, server.RunLoop());
        Assert.NotNull(observedTempFile);
        Assert.False(File.Exists(observedTempFile));

        string[] lines = output.ToString()
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(5, lines.Length);
        Assert.Contains("protocolVersion", lines[0]);
        Assert.Contains("pycivil_env", lines[1]);
        Assert.Contains("pycivil_doctor", lines[1]);
        Assert.Contains("pycivil_extensions_list", lines[1]);
        Assert.Contains("pycivil_extensions_manage", lines[1]);
        Assert.Contains("pycivil_run_script", lines[1]);
        Assert.Contains("pycivil_check_update", lines[1]);
        Assert.Contains("ENV_OK", lines[2]);
        Assert.Contains("RUN_OK", lines[3]);
        Assert.Contains("-32601", lines[4]);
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
