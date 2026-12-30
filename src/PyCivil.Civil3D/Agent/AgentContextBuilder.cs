using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.Civil.ApplicationServices;
using PyCivil.Core;
using PyCivil.Core.Agent;
using PyCivil.Core.Config;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace PyCivil.Civil3D.Agent;

/// <summary>
/// Builds the <c>get_context</c> JSON snapshot describing the running Civil 3D host,
/// agent policy/session, open drawings, active drawing summary, and changes since the last call.
/// </summary>
internal static class AgentContextBuilder
{
    public static JsonObject Build(AgentSessionState session, AgentDocumentRegistry docs, bool includeDelta = true)
    {
        AgentConfig agentCfg = PyCivilApp.Config.Agent ?? new AgentConfig();
        int year = PyCivilApp.HostYear;

        var result = new JsonObject
        {
            ["civil"] = new JsonObject
            {
                ["version"] = year.ToString(),
                ["series"] = HostVersionInfo.ResolveSeriesFromYear(year),
                ["display_name"] = PyCivilApp.HostDisplayName,
                ["pycivil_version"] = PyCivilConstants.GetVersion(),
                ["pid"] = Environment.ProcessId,
            },
            ["scripting"] = new JsonObject
            {
                ["engine"] = PyCivilApp.ScriptEngine.EngineName,
                ["python"] = "3.4",
                ["notes"] = new JsonArray
                {
                    "No f-strings (IronPython 3.4.3 / Python 3.4 syntax); use \"{0}\".format(val).",
                    "Assign `result` to return JSON-serializable data.",
                    "Use `with civil.ReadTransaction() as tr:` or `with civil.WriteTransaction(\"desc\") as tr:` from pycivil.civil.",
                },
            },
            ["agent"] = new JsonObject
            {
                ["policy"] = agentCfg.Policy.ToString().ToLowerInvariant(),
                ["session_start"] = agentCfg.SessionStart.ToString().ToLowerInvariant(),
                ["reckless"] = agentCfg.Reckless,
                ["session"] = session.ToJson(),
            },
            ["open_documents"] = docs.GetOpenDocumentsSummary(session),
        };

        Document? active = TryGetActiveDocument();
        if (active is not null)
        {
            string activeKey = docs.GetOrRegisterKey(active);
            bool inSession = session.ContainsDocument(activeKey);
            string filePath = TryGetFilePath(active);
            string title = !string.IsNullOrWhiteSpace(filePath) ? Path.GetFileName(filePath) : (active.Name ?? "Drawing");

            var activeObj = new JsonObject
            {
                ["key"] = activeKey,
                ["title"] = title,
                ["path"] = filePath,
                ["in_session"] = inSession,
            };

            if (inSession)
            {
                activeObj["selection_count"] = TryGetSelectionCount(active);
                JsonObject? civilSummary = TryBuildCivilSummary(active.Database);
                if (civilSummary is not null)
                    activeObj["civil_summary"] = civilSummary;
            }
            else
            {
                activeObj["selection_count"] = null;
                activeObj["civil_summary"] = null;
            }

            result["active_document"] = activeObj;
        }
        else
        {
            result["active_document"] = null;
        }

        if (includeDelta)
        {
            JsonObject? delta = docs.DrainSinceLastCall();
            if (delta is not null)
                result["since_last_call"] = delta;
        }

        return result;
    }

    private static int TryGetSelectionCount(Document doc)
    {
        try
        {
            PromptSelectionResult implied = doc.Editor.SelectImplied();
            return implied.Status == PromptStatus.OK && implied.Value is not null ? implied.Value.Count : 0;
        }
        catch
        {
            return 0;
        }
    }

    private static JsonObject? TryBuildCivilSummary(Database db)
    {
        try
        {
            return BuildCivilSummaryCore(db);
        }
        catch
        {
            return null;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static JsonObject BuildCivilSummaryCore(Database db)
    {
        CivilDocument civilDoc = CivilDocument.GetCivilDocument(db);
        int surfaces = civilDoc.GetSurfaceIds().Count;
        int alignments = civilDoc.GetAlignmentIds().Count;
        int pipeNetworks = civilDoc.GetPipeNetworkIds().Count;
        int corridors = civilDoc.CorridorCollection.Count;
        uint cogoPoints = civilDoc.CogoPoints.Count;

        return new JsonObject
        {
            ["surfaces"] = surfaces,
            ["alignments"] = alignments,
            ["pipe_networks"] = pipeNetworks,
            ["corridors"] = corridors,
            ["cogo_points"] = cogoPoints,
        };
    }

    private static Document? TryGetActiveDocument()
    {
        try { return AcadApp.DocumentManager.MdiActiveDocument; }
        catch { return null; }
    }

    private static string TryGetFilePath(Document doc)
    {
        try { return doc.Database?.Filename ?? string.Empty; }
        catch { return string.Empty; }
    }
}
