using Autodesk.AutoCAD.Runtime;
using PyCivil.Core;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

[assembly: ExtensionApplication(typeof(PyCivil.Civil3D.PyCivilApp))]
[assembly: CommandClass(typeof(PyCivil.Civil3D.Commands.PyCivilCommands))]

namespace PyCivil.Civil3D;

/// <summary>
/// AutoCAD / Civil 3D 2026 extension entry point for PyCivil.
/// </summary>
public sealed class PyCivilApp : IExtensionApplication
{
    public void Initialize()
    {
        string version = PyCivilConstants.GetVersion();
        WriteToEditor(
            $"[PyCivil] Initialized v{version} ({PyCivilConstants.TargetHost} / .NET 10)");
    }

    public void Terminate()
    {
        // Reserved for ribbon teardown and runtime cleanup in upcoming phases.
    }

    internal static void WriteToEditor(string message)
    {
        try
        {
            AcadApp.DocumentManager.MdiActiveDocument?.Editor.WriteMessage($"\n{message}");
        }
        catch
        {
            // MdiActiveDocument can be null or unavailable during early host startup/shutdown.
        }
    }
}
