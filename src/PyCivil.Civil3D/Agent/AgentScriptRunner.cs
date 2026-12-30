using System.Runtime.CompilerServices;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.ApplicationServices;
using PyCivil.Civil3D.Execution;
using PyCivil.Core;
using PyCivil.Runtime;
using PyCivil.UI.Output;

namespace PyCivil.Civil3D.Agent;

/// <summary>
/// Data bridge shared between <see cref="AgentScriptRunner"/> and <c>pycivil.agent._runner</c>.
/// </summary>
public sealed class AgentScriptBridge
{
    /// <summary>Submitted Python source code.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>JSON-encoded dictionary passed to the script as <c>inputs</c>.</summary>
    public string InputsJson { get; set; } = "{}";

    /// <summary>Soft execution timeout enforced by loop-header rewriting when not reckless.</summary>
    public double TimeoutSeconds { get; set; } = 300.0;

    /// <summary>When true, disables loop-header rewriting and broad exception narrowing.</summary>
    public bool Reckless { get; set; }

    /// <summary>Optional folder appended to <c>sys.path</c> for fresh-reimported helper modules.</summary>
    public string? Workspace { get; set; }

    /// <summary>Target AutoCAD <see cref="Autodesk.AutoCAD.ApplicationServices.Document"/>.</summary>
    public object? Document { get; set; }

    /// <summary>Target AutoCAD <see cref="Autodesk.AutoCAD.DatabaseServices.Database"/>.</summary>
    public object? Database { get; set; }

    /// <summary>Target AutoCAD <see cref="Autodesk.AutoCAD.EditorInput.Editor"/>.</summary>
    public object? Editor { get; set; }

    /// <summary>Target Civil 3D <see cref="Autodesk.Civil.ApplicationServices.CivilDocument"/>, if available.</summary>
    public object? CivilDocument { get; set; }

    /// <summary>JSON-serialized <c>result</c> value returned by the script.</summary>
    public string? ResultJson { get; set; }

    /// <summary>Captured stdout/stderr output.</summary>
    public string Output { get; set; } = string.Empty;

    /// <summary>True when stdout/stderr exceeded the runner's capture cap.</summary>
    public bool OutputTruncated { get; set; }

    /// <summary>Exception type name if the script failed.</summary>
    public string? ErrorType { get; set; }

    /// <summary>Exception message if the script failed.</summary>
    public string? ErrorMessage { get; set; }

    /// <summary>Formatted Python traceback if the script failed.</summary>
    public string? Traceback { get; set; }

    /// <summary>True when the script was stopped by the timeout guard.</summary>
    public bool TimedOut { get; set; }
}

/// <summary>
/// Executes MCP agent scripts through <see cref="PyCivilApp.ScriptEngine"/> and <c>pycivil.agent._runner</c>.
/// </summary>
internal static class AgentScriptRunner
{
    private const string BootstrapCode = "import pycivil.agent._runner as _r\n_r.run(__agent_bridge__)\n";
    private static int s_warmed;

    public static AgentScriptBridge Execute(
        Document? doc,
        string source,
        string inputsJson,
        double timeoutSeconds,
        bool reckless,
        string? workspace,
        string commandName)
    {
        Database? db = doc?.Database;
        object? civilDoc = db is not null ? TryGetCivilDocumentFor(db) : null;

        var bridge = new AgentScriptBridge
        {
            Source = source,
            InputsJson = string.IsNullOrWhiteSpace(inputsJson) ? "{}" : inputsJson,
            TimeoutSeconds = timeoutSeconds,
            Reckless = reckless,
            Workspace = workspace,
            Document = doc,
            Database = db,
            Editor = doc?.Editor,
            CivilDocument = civilDoc,
        };

        var outputHost = new HeadlessOutputHost();
        var vars = new Dictionary<string, object?>
        {
            ["__acad_doc__"] = doc,
            ["__db__"] = db,
            ["__ed__"] = doc?.Editor,
            ["__civil__"] = civilDoc,
            ["__pycivil_version__"] = PyCivilConstants.GetVersion(),
            ["__output__"] = outputHost,
            ["__forms__"] = PyCivilApp.FormsHost,
            ["__agent_bridge__"] = bridge,
        };

        var context = new ScriptExecutionContext
        {
            ScriptPath = "<agent-bootstrap>",
            CommandName = commandName,
            SearchPaths = PyCivilApp.Session.CurrentDiscovery.LibraryPaths,
            PersistentEngine = true,
            ReferencedAssemblies = ScriptRunner.CollectHostAssemblies(),
            Variables = vars,
            BuiltinVariables = ScriptRunner.BuildBuiltinVariables(vars),
        };

        ScriptExecutionResult execResult = PyCivilApp.ScriptEngine.ExecuteCode(BootstrapCode, context);
        if (!execResult.Success && string.IsNullOrEmpty(bridge.ErrorType))
        {
            bridge.ErrorType = execResult.Exception?.GetType().Name ?? "RuntimeError";
            bridge.ErrorMessage = string.IsNullOrWhiteSpace(execResult.FormattedError)
                ? execResult.StandardError
                : execResult.FormattedError;
            bridge.Traceback = execResult.FormattedError;
        }

        return bridge;
    }

    public static void WarmUp()
    {
        if (Interlocked.Exchange(ref s_warmed, 1) != 0)
            return;

        try
        {
            _ = Execute(
                doc: null,
                source: "result = 1\n",
                inputsJson: "{}",
                timeoutSeconds: 10,
                reckless: false,
                workspace: null,
                commandName: "agent.warmup");
        }
        catch
        {
            // Warm-up is best-effort only.
        }
    }

    private static object? TryGetCivilDocumentFor(Database db)
    {
        try
        {
            return GetCivilDocumentForCore(db);
        }
        catch
        {
            return null;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static object GetCivilDocumentForCore(Database db) => CivilDocument.GetCivilDocument(db);
}
