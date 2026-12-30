using Autodesk.AutoCAD.Runtime;
using PyCivil.Civil3D.Bootstrap;
using PyCivil.Civil3D.Session;
using PyCivil.Core;
using PyCivil.Core.Config;
using PyCivil.Core.Diagnostics;
using PyCivil.Runtime.IronPython;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

[assembly: ExtensionApplication(typeof(PyCivil.Civil3D.PyCivilApp))]
[assembly: CommandClass(typeof(PyCivil.Civil3D.Commands.PyCivilCommands))]

namespace PyCivil.Civil3D;

/// <summary>
/// AutoCAD / Civil 3D 2026 extension entry point for PyCivil.
/// </summary>
public sealed class PyCivilApp : IExtensionApplication
{
    internal static PyCivilPaths Paths { get; private set; } = new();
    internal static PyCivilConfigStore ConfigStore { get; private set; } = new();
    internal static PyCivilConfig Config { get; private set; } = PyCivilConfig.CreateDefault();
    internal static IronPythonEngine ScriptEngine { get; private set; } = new();
    internal static SessionManager Session { get; private set; } = new();

    public void Initialize()
    {
        AssemblyBootstrap.Install();

        Paths = new PyCivilPaths();
        ConfigStore = new PyCivilConfigStore(Paths);

        var configWarnings = new List<string>();
        Config = ConfigStore.LoadOrCreate(msg => configWarnings.Add(msg));

        PyCivilLog.Initialize(
            Paths.LogsDirectory,
            Config.LogLevel,
            Config.MaxLogRetentionDays,
            contextProvider: TryGetActiveDocumentName,
            editorNotifier: WriteToEditor);

        ScriptEngine.Dispose();
        ScriptEngine = new IronPythonEngine(new IronPythonEngineOptions
        {
            DefaultPersistentEngine = Config.PersistentEngine,
        });

        string version = PyCivilConstants.GetVersion();
        PyCivilLog.Info(
            "Startup",
            $"Initialized v{version} ({PyCivilConstants.TargetHost} / .NET 10 / {ScriptEngine.EngineName}). Config='{ConfigStore.SettingsFilePath}'",
            notifyEditor: true);

        foreach (string warning in configWarnings)
            PyCivilLog.Warn("Config", warning, notifyEditor: true);

        Session = new SessionManager();
        Session.Initialize();
    }

    public void Terminate()
    {
        PyCivilLog.Info("Startup", "PyCivil terminating.");
        Session.Terminate();
        ScriptEngine.Dispose();
        AssemblyBootstrap.Uninstall();
        PyCivilLog.Shutdown();
    }

    internal static void RefreshConfig()
    {
        Config = ConfigStore.LoadOrCreate(msg => PyCivilLog.Warn("Config", msg, notifyEditor: true));
    }

    internal static void WriteToEditor(string message)
    {
        try
        {
            AcadApp.DocumentManager.MdiActiveDocument?.Editor.WriteMessage($"\n[PyCivil] {message}");
        }
        catch
        {
            // MdiActiveDocument can be null or unavailable during early host startup/shutdown.
        }
    }

    private static string? TryGetActiveDocumentName()
    {
        try
        {
            return AcadApp.DocumentManager.MdiActiveDocument?.Name;
        }
        catch
        {
            return null;
        }
    }
}
