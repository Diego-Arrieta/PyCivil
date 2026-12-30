using PyCivil.Runtime;
using PyCivil.Runtime.IronPython;
using Xunit;

namespace PyCivil.Runtime.Tests;

public sealed class AgentRunnerTests : IDisposable
{
    private readonly IronPythonEngine _engine = new();
    private readonly string _workspace;

    public AgentRunnerTests()
    {
        _workspace = Path.Combine(Path.GetTempPath(), $"PyCivilAgentRunner-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_workspace);
    }

    public sealed class TestBridge
    {
        public string Source { get; set; } = string.Empty;
        public string InputsJson { get; set; } = "{}";
        public double TimeoutSeconds { get; set; } = 10.0;
        public bool Reckless { get; set; }
        public string? Workspace { get; set; }
        public object? Document { get; set; }
        public object? Database { get; set; }
        public object? Editor { get; set; }
        public object? CivilDocument { get; set; }
        public string? ResultJson { get; set; }
        public string Output { get; set; } = string.Empty;
        public bool OutputTruncated { get; set; }
        public string? ErrorType { get; set; }
        public string? ErrorMessage { get; set; }
        public string? Traceback { get; set; }
        public bool TimedOut { get; set; }
    }

    private TestBridge Run(TestBridge bridge)
    {
        var context = new ScriptExecutionContext
        {
            ScriptPath = "<agent-test>",
            CommandName = "agent.test",
            PersistentEngine = true,
            Variables = new Dictionary<string, object?> { ["__agent_bridge__"] = bridge },
        };
        ScriptExecutionResult res = _engine.ExecuteCode("import pycivil.agent._runner as _r\n_r.run(__agent_bridge__)\n", context);
        Assert.True(res.Success, res.FormattedError);
        return bridge;
    }

    [Fact]
    public void Runner_ReturnsJsonResult_Inputs_AndCapturesOutput()
    {
        TestBridge b = Run(new TestBridge
        {
            Source = "print('hello agent')\nresult = {'sum': inputs['a'] + inputs['b']}\n",
            InputsJson = """{"a": 19, "b": 23}""",
        });

        Assert.Null(b.ErrorType);
        Assert.Contains("hello agent", b.Output);
        Assert.Contains("\"sum\": 42", b.ResultJson);
    }

    [Fact]
    public void Runner_EnforcesTimeout_EvenWithBareExceptAndBaseException()
    {
        TestBridge whileBridge = Run(new TestBridge
        {
            Source = """
                while True:
                    try:
                        pass
                    except:
                        pass
                """,
            TimeoutSeconds = 0.05,
        });
        Assert.True(whileBridge.TimedOut);
        Assert.Equal("timeout", whileBridge.ErrorType);

        TestBridge forBridge = Run(new TestBridge
        {
            Source = """
                for i in range(100000000):
                    try:
                        pass
                    except BaseException:
                        pass
                """,
            TimeoutSeconds = 0.05,
        });
        Assert.True(forBridge.TimedOut);
        Assert.Equal("timeout", forBridge.ErrorType);
    }

    [Fact]
    public void Runner_CapsOversizedOutput_HeadAndTail()
    {
        TestBridge b = Run(new TestBridge
        {
            Source = "print('START-' + ('x' * 100000) + '-END')\n",
        });

        Assert.True(b.OutputTruncated);
        Assert.Contains("START-", b.Output);
        Assert.Contains("-END", b.Output);
        Assert.Contains("truncated", b.Output);
    }

    [Fact]
    public void Runner_WorkspaceModulesReloadFresh_WithoutShadowingStdlib()
    {
        string helperPath = Path.Combine(_workspace, "my_unique_helper_99.py");
        string shadowJsonPath = Path.Combine(_workspace, "json.py");
        File.WriteAllText(helperPath, "VALUE = 1\n");
        File.WriteAllText(shadowJsonPath, "SHADOWED = True\n");

        TestBridge b1 = Run(new TestBridge
        {
            Source = "import json\nimport my_unique_helper_99 as h\nresult = {'v': h.VALUE, 'shadowed': hasattr(json, 'SHADOWED')}\n",
            Workspace = _workspace,
        });
        Assert.Null(b1.ErrorType);
        Assert.Contains("\"v\": 1", b1.ResultJson);
        Assert.Contains("\"shadowed\": false", b1.ResultJson);

        File.WriteAllText(helperPath, "VALUE = 2\n");
        TestBridge b2 = Run(new TestBridge
        {
            Source = "import my_unique_helper_99 as h\nresult = {'v': h.VALUE}\n",
            Workspace = _workspace,
        });
        Assert.Null(b2.ErrorType);
        Assert.Contains("\"v\": 2", b2.ResultJson);
    }

    [Fact]
    public void Runner_CapturesRuntimeErrorsWithTraceback()
    {
        TestBridge b = Run(new TestBridge
        {
            Source = "def boom():\n    return 1 / 0\nboom()\n",
        });

        Assert.Equal("ZeroDivisionError", b.ErrorType);
        Assert.NotNull(b.Traceback);
        Assert.Contains("boom", b.Traceback);
    }

    public void Dispose()
    {
        _engine.Dispose();
        if (Directory.Exists(_workspace))
            Directory.Delete(_workspace, recursive: true);
    }
}
