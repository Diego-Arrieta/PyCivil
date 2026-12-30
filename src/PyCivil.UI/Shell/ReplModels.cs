namespace PyCivil.UI.Shell;

/// <summary>
/// Result returned to <see cref="PythonShellWindow"/> after evaluating user code.
/// </summary>
/// <param name="Success">True when evaluation completed without errors.</param>
/// <param name="Output">Stdout text and/or formatted expression result.</param>
/// <param name="Error">Stderr text or formatted traceback on failure.</param>
public sealed record ShellExecutionResult(bool Success, string Output, string Error);
