using PyCivil.Runtime.IronPython;
using Xunit;

namespace PyCivil.Runtime.Tests;

public sealed class IronPythonReplSessionTests : IDisposable
{
    private readonly IronPythonReplSession _session = new();

    [Fact]
    public void Execute_PersistsVariablesAcrossCalls_AndEvaluatesExpressions()
    {
        ReplExecutionResult assign = _session.Execute("x = 41");
        Assert.True(assign.Success, assign.Error);
        Assert.Equal(string.Empty, assign.Output);

        ReplExecutionResult eval = _session.Execute("x + 1");
        Assert.True(eval.Success, eval.Error);
        Assert.Contains("42", eval.Output);
    }

    [Fact]
    public void Execute_RunsMultilineStatements_AndCapturesStdout()
    {
        const string code = """
            def greet(name):
                return "hola " + name

            print(greet("PyCivil"))
            """;

        ReplExecutionResult result = _session.Execute(code);
        Assert.True(result.Success, result.Error);
        Assert.Contains("hola PyCivil", result.Output);
    }

    [Fact]
    public void RefreshHostVariables_UpdatesScopeAndBuiltins()
    {
        _session.RefreshHostVariables(
            new Dictionary<string, object?> { ["doc"] = "Drawing1.dwg" },
            new Dictionary<string, object?> { ["__pycivil_version__"] = "9.9.9" });

        ReplExecutionResult first = _session.Execute("doc");
        Assert.True(first.Success, first.Error);
        Assert.Contains("Drawing1.dwg", first.Output);

        _session.RefreshHostVariables(
            new Dictionary<string, object?> { ["doc"] = "Road.dwg" });

        ReplExecutionResult second = _session.Execute("doc");
        Assert.True(second.Success, second.Error);
        Assert.Contains("Road.dwg", second.Output);

        ReplExecutionResult builtin = _session.Execute("import pycivil; print(pycivil.get_builtin('__pycivil_version__'))");
        Assert.True(builtin.Success, builtin.Error);
        Assert.Contains("9.9.9", builtin.Output);
    }

    [Fact]
    public void GetCompletions_ReturnsScopeAndDottedMatches()
    {
        _session.Execute("sample_value = 'abc'");

        IReadOnlyList<string> rootMatches = _session.GetCompletions("sample_");
        Assert.Contains("sample_value", rootMatches);

        IReadOnlyList<string> dottedMatches = _session.GetCompletions("sample_value.up");
        Assert.Contains("upper", dottedMatches);
    }

    [Fact]
    public void Reset_ClearsPreviousScope()
    {
        Assert.True(_session.Execute("ephemeral = 123").Success);
        _session.Reset();

        ReplExecutionResult afterReset = _session.Execute("ephemeral");
        Assert.False(afterReset.Success);
        Assert.Contains("NameError", afterReset.Error);
    }

    public void Dispose() => _session.Dispose();
}
