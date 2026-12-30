using PyCivil.Runtime.IronPython;
using Xunit;

namespace PyCivil.Runtime.Tests;

public sealed class IronPythonEngineTests : IDisposable
{
    private readonly IronPythonEngine _engine = new();
    private readonly string _tempDir;

    public IronPythonEngineTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"PyCivilRuntimeTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void ExecuteCode_CapturesUtf8StdoutAndStderr()
    {
        var streamedOut = new List<string>();
        var streamedErr = new List<string>();

        var context = new ScriptExecutionContext
        {
            ScriptPath = "<utf8-test>",
            CommandName = "Utf8Test",
            OnStandardOutput = chunk => streamedOut.Add(chunk),
            OnStandardError = chunk => streamedErr.Add(chunk),
        };

        const string code = """
            import sys
            print("Hola Civil 3D: áéíóúñ")
            sys.stderr.write("aviso-prueba\n")
            """;

        ScriptExecutionResult result = _engine.ExecuteCode(code, context);

        Assert.True(result.Success, result.FormattedError);
        Assert.Equal(0, result.ExitCode);
        Assert.Contains("Hola Civil 3D: áéíóúñ", result.StandardOutput);
        Assert.Contains("aviso-prueba", result.StandardError);
        Assert.Contains("áéíóúñ", string.Concat(streamedOut));
        Assert.Contains("aviso-prueba", string.Concat(streamedErr));
    }

    [Fact]
    public void ExecuteCode_ImportsStdLibFromZip()
    {
        Assert.NotNull(_engine.StdLibPath);
        Assert.True(File.Exists(_engine.StdLibPath) || Directory.Exists(_engine.StdLibPath));

        const string code = """
            import os, json, re, csv, math, datetime, collections
            from urllib.parse import urlparse
            data = {
                "sqrt": math.sqrt(9),
                "match": bool(re.match(r"^C3D-\d+$", "C3D-2026")),
                "host": urlparse("https://github.com/Diego-Arrieta/PyCivil").netloc,
                "count": collections.Counter(["a", "b", "a"])["a"],
            }
            print(json.dumps(data, sort_keys=True))
            """;

        ScriptExecutionResult result = _engine.ExecuteCode(
            code,
            new ScriptExecutionContext
            {
                ScriptPath = "<stdlib-test>",
                CommandName = "StdLibTest",
            });

        Assert.True(result.Success, result.FormattedError);
        Assert.Contains("\"count\": 2", result.StandardOutput);
        Assert.Contains("\"host\": \"github.com\"", result.StandardOutput);
        Assert.Contains("\"match\": true", result.StandardOutput);
        Assert.Contains("\"sqrt\": 3.0", result.StandardOutput);
    }

    [Fact]
    public void ExecuteFile_InjectsBuiltinsAndHostVariables()
    {
        string scriptPath = Path.Combine(_tempDir, "host_vars.py");
        File.WriteAllText(
            scriptPath,
            """
            import sys
            print("NAME=" + __name__)
            print("CMD=" + __commandname__)
            print("SHIFT=" + str(__shiftclick__))
            print("PYCIVIL=" + str(__pycivil__))
            print("HOST=" + host_obj.Label)
            print("ARG1=" + sys.argv[1])
            """);

        var hostObj = new SampleHostObject("Corridor-01");
        ScriptExecutionResult result = _engine.ExecuteFile(
            new ScriptExecutionContext
            {
                ScriptPath = scriptPath,
                CommandName = "HostVarsCmd",
                IsShiftClick = true,
                Arguments = ["custom-arg"],
                Variables = new Dictionary<string, object?> { ["host_obj"] = hostObj },
            });

        Assert.True(result.Success, result.FormattedError);
        Assert.Contains("NAME=__main__", result.StandardOutput);
        Assert.Contains("CMD=HostVarsCmd", result.StandardOutput);
        Assert.Contains("SHIFT=True", result.StandardOutput);
        Assert.Contains("PYCIVIL=True", result.StandardOutput);
        Assert.Contains("HOST=Corridor-01", result.StandardOutput);
        Assert.Contains("ARG1=custom-arg", result.StandardOutput);
    }

    [Fact]
    public void ExecuteFile_ResolvesHierarchicalLibSearchPaths()
    {
        string extRoot = Path.Combine(_tempDir, "Test.extension");
        string tabDir = Path.Combine(extRoot, "My.tab");
        string panelDir = Path.Combine(tabDir, "Tools.panel");
        string btnDir = Path.Combine(panelDir, "Run.pushbutton");

        Directory.CreateDirectory(Path.Combine(extRoot, "lib"));
        Directory.CreateDirectory(Path.Combine(tabDir, "lib"));
        Directory.CreateDirectory(Path.Combine(panelDir, "lib"));
        Directory.CreateDirectory(btnDir);

        File.WriteAllText(Path.Combine(extRoot, "lib", "ext_mod.py"), "VAL = 'ext'");
        File.WriteAllText(Path.Combine(tabDir, "lib", "tab_mod.py"), "VAL = 'tab'");
        File.WriteAllText(Path.Combine(panelDir, "lib", "panel_mod.py"), "VAL = 'panel'");

        string scriptPath = Path.Combine(btnDir, "script.py");
        File.WriteAllText(
            scriptPath,
            """
            import ext_mod, tab_mod, panel_mod
            print(ext_mod.VAL + "-" + tab_mod.VAL + "-" + panel_mod.VAL)
            """);

        ScriptExecutionResult result = _engine.ExecuteFile(
            new ScriptExecutionContext
            {
                ScriptPath = scriptPath,
                CommandName = "HierarchyTest",
                ExtensionRoot = extRoot,
            });

        Assert.True(result.Success, result.FormattedError);
        Assert.Contains("ext-tab-panel", result.StandardOutput);
    }

    [Fact]
    public void ExecuteCode_SyntaxError_ReturnsFormattedErrorWithLine()
    {
        ScriptExecutionResult result = _engine.ExecuteCode(
            "x = 1\ndef broken(:\n    pass\n",
            new ScriptExecutionContext
            {
                ScriptPath = "syntax_fail.py",
                CommandName = "SyntaxFail",
            });

        Assert.False(result.Success);
        Assert.Equal(3, result.ExitCode);
        Assert.Contains("syntax_fail.py", result.FormattedError);
        Assert.Contains("2:", result.FormattedError);
    }

    [Fact]
    public void ExecuteCode_RuntimeException_ReturnsFormattedPythonTraceback()
    {
        const string code = """
            def inner():
                return 1 / 0

            inner()
            """;

        ScriptExecutionResult result = _engine.ExecuteCode(
            code,
            new ScriptExecutionContext
            {
                ScriptPath = "runtime_fail.py",
                CommandName = "RuntimeFail",
            });

        Assert.False(result.Success);
        Assert.Equal(2, result.ExitCode);
        Assert.NotNull(result.Exception);
        Assert.Contains("inner", result.FormattedError);
        Assert.Contains("ZeroDivisionError", result.FormattedError);
    }

    [Fact]
    public void ExecuteCode_SystemExitZero_Succeeds_AndNonZero_FailsWithCode()
    {
        ScriptExecutionResult ok = _engine.ExecuteCode(
            "import sys\nsys.exit(0)",
            new ScriptExecutionContext { ScriptPath = "<exit0>", CommandName = "Exit0" });

        ScriptExecutionResult fail = _engine.ExecuteCode(
            "import sys\nsys.exit(7)",
            new ScriptExecutionContext { ScriptPath = "<exit7>", CommandName = "Exit7" });

        Assert.True(ok.Success);
        Assert.Equal(0, ok.ExitCode);
        Assert.False(fail.Success);
        Assert.Equal(7, fail.ExitCode);
    }

    [Fact]
    public void ExecuteCode_FullFrameMode_AllowsSysGetFrame()
    {
        ScriptExecutionResult result = _engine.ExecuteCode(
            "import sys\nf = sys._getframe(0)\nprint(f.f_code.co_name)",
            new ScriptExecutionContext
            {
                ScriptPath = "<frame-test>",
                CommandName = "FrameTest",
                FullFrame = true,
            });

        Assert.True(result.Success, result.FormattedError);
        Assert.Contains("<module>", result.StandardOutput);
    }

    [Fact]
    public void ExecuteCode_CleanAndClearCache_ManageEngineCache()
    {
        _engine.ClearCache();
        Assert.Equal(0, _engine.CachedEngineCount);

        ScriptExecutionResult cleanResult = _engine.ExecuteCode(
            "print('clean')",
            new ScriptExecutionContext
            {
                ScriptPath = "<clean>",
                CommandName = "CleanTest",
                CleanEngine = true,
            });

        Assert.True(cleanResult.Success);
        Assert.Equal(0, _engine.CachedEngineCount);

        ScriptExecutionResult cachedResult = _engine.ExecuteCode(
            "print('cached')",
            new ScriptExecutionContext
            {
                ScriptPath = "<cached>",
                CommandName = "CachedTest",
                PersistentEngine = true,
            });

        Assert.True(cachedResult.Success);
        Assert.Equal(1, _engine.CachedEngineCount);

        _engine.ClearCache();
        Assert.Equal(0, _engine.CachedEngineCount);
    }

    [Fact]
    public void ExecuteFile_MissingFile_ReturnsCleanFailure()
    {
        ScriptExecutionResult result = _engine.ExecuteFile(
            new ScriptExecutionContext
            {
                ScriptPath = Path.Combine(_tempDir, "missing.py"),
                CommandName = "Missing",
            });

        Assert.False(result.Success);
        Assert.Equal(10, result.ExitCode);
        Assert.Contains("not found", result.FormattedError, StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        _engine.Dispose();
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    public sealed record SampleHostObject(string Label);
}
