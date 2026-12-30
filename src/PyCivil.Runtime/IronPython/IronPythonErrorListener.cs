using Microsoft.Scripting;
using Microsoft.Scripting.Hosting;

namespace PyCivil.Runtime.IronPython;

/// <summary>
/// Collects syntax and compilation diagnostics reported by the IronPython compiler.
/// </summary>
internal sealed class IronPythonErrorListener : ErrorListener
{
    private readonly List<string> _errors = [];

    public IReadOnlyList<string> Errors => _errors;

    public override void ErrorReported(
        ScriptSource source,
        string message,
        SourceSpan span,
        int errorCode,
        Severity severity)
    {
        string severityLabel = severity.ToString().ToUpperInvariant();
        string path = string.IsNullOrWhiteSpace(source?.Path) ? "<string>" : source.Path;
        _errors.Add($"[{severityLabel}] {path} ({span.Start.Line}:{span.Start.Column}): {message}");
    }
}
