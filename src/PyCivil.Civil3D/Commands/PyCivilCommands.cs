using System.Runtime.InteropServices;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;
using PyCivil.Core;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace PyCivil.Civil3D.Commands;

/// <summary>
/// Built-in AutoCAD commands exposed by PyCivil.
/// </summary>
public sealed class PyCivilCommands
{
    [CommandMethod("PYCIVILINFO")]
    public void ShowInfo()
    {
        string version = PyCivilConstants.GetVersion();
        string runtime = RuntimeInformation.FrameworkDescription;
        string acadDocName = GetActiveAcadDocumentName();
        bool hasCivilDoc = HasActiveCivilDocument();

        PyCivilApp.WriteToEditor($"=== {PyCivilConstants.ProductName} v{version} ===");
        PyCivilApp.WriteToEditor($"Host: {PyCivilConstants.TargetHost}");
        PyCivilApp.WriteToEditor($"Runtime: {runtime}");
        PyCivilApp.WriteToEditor($"Script Engine: {PyCivilConstants.PythonEngineName} (planned)");
        PyCivilApp.WriteToEditor($"Active AutoCAD Document: {acadDocName}");
        PyCivilApp.WriteToEditor($"Civil 3D Document Available: {(hasCivilDoc ? "Yes" : "No")}");
    }

    [CommandMethod("PYCIVILRELOAD")]
    public void ReloadExtensions()
    {
        PyCivilApp.WriteToEditor(
            "[PyCivil] Dynamic extension reload will be available in the extension loader phase.");
    }

    private static string GetActiveAcadDocumentName()
    {
        try
        {
            return AcadApp.DocumentManager.MdiActiveDocument?.Name ?? "(none)";
        }
        catch
        {
            return "(unavailable)";
        }
    }

    private static bool HasActiveCivilDocument()
    {
        try
        {
            return CivilApplication.ActiveDocument is not null;
        }
        catch
        {
            return false;
        }
    }
}
