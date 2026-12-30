namespace PyCivil.Runtime;

/// <summary>
/// Abstraction boundary for embedded Python script execution engines (e.g. IronPython 3).
/// </summary>
public interface IScriptEngine
{
    /// <summary>Human-readable name of the script engine.</summary>
    string EngineName { get; }

    /// <summary>
    /// Executes the script described by <paramref name="context"/>.
    /// </summary>
    /// <param name="context">Execution parameters, search paths, and scope variables.</param>
    /// <returns>The captured result of executing the script.</returns>
    ScriptExecutionResult ExecuteFile(ScriptExecutionContext context);
}
