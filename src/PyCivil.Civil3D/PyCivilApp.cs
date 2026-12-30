using Autodesk.AutoCAD.Runtime;
using Autodesk.Windows;
using PyCivil.Civil3D.Bootstrap;
using PyCivil.Civil3D.Execution;
using PyCivil.Civil3D.Ribbon;
using PyCivil.Civil3D.Session;
using PyCivil.Core;
using PyCivil.Core.Config;
using PyCivil.Core.Diagnostics;
using PyCivil.Runtime.IronPython;
using PyCivil.UI.Output;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

[assembly: ExtensionApplication(typeof(PyCivil.Civil3D.PyCivilApp))]
[assembly: CommandClass(typeof(PyCivil.Civil3D.Commands.PyCivilCommands))]

namespace PyCivil.Civil3D;

/// <summary>
/// AutoCAD / Civil 3D 2026 extension entry point for PyCivil.
/// </summary>
public sealed class PyCivilApp : IExtensionApplication
{
    private static PyCivilPaths? s_paths;
    private static PyCivilConfigStore? s_configStore;
    private static PyCivilConfig? s_config;
    private static IronPythonEngine? s_scriptEngine;
    private static SessionManager? s_session;
    private static OutputWindowManager? s_outputWindows;

    internal static PyCivilPaths Paths => s_paths ??= new PyCivilPaths();
    internal static PyCivilConfigStore ConfigStore => s_configStore ??= new PyCivilConfigStore(Paths);
    internal static PyCivilConfig Config => s_config ??= PyCivilConfig.CreateDefault();
    internal static IronPythonEngine ScriptEngine => s_scriptEngine ??= new IronPythonEngine();
    internal static SessionManager Session => s_session ??= new SessionManager();

    internal static OutputWindowManager OutputWindows => s_outputWindows ??= new OutputWindowManager(
        Paths.CacheDirectory,
        linkHandler: SelectionZoomBridge.HandleLinkClick,
        ownerHandleProvider: TryGetMainWindowHandle,
        darkThemeProvider: RibbonIconLoader.IsDarkTheme);

    internal static bool IsGuiSession
    {
        get
        {
            try
            {
                return ComponentManager.Ribbon is not null || TryGetMainWindowHandle() != IntPtr.Zero;
            }
            catch
            {
                return false;
            }
        }
    }

    public void Initialize()
    {
        try
        {
            AssemblyBootstrap.Install();

            s_paths = new PyCivilPaths();
            s_configStore = new PyCivilConfigStore(s_paths);

            var configWarnings = new List<string>();
            s_config = s_configStore.LoadOrCreate(msg => configWarnings.Add(msg));

            PyCivilLog.Initialize(
                s_paths.LogsDirectory,
                s_config.LogLevel,
                s_config.MaxLogRetentionDays,
                contextProvider: TryGetActiveDocumentName,
                editorNotifier: WriteToEditor);

            s_scriptEngine?.Dispose();
            s_scriptEngine = new IronPythonEngine(new IronPythonEngineOptions
            {
                DefaultPersistentEngine = s_config.PersistentEngine,
            });

            s_outputWindows = new OutputWindowManager(
                s_paths.CacheDirectory,
                linkHandler: SelectionZoomBridge.HandleLinkClick,
                ownerHandleProvider: TryGetMainWindowHandle,
                darkThemeProvider: RibbonIconLoader.IsDarkTheme);

            string version = PyCivilConstants.GetVersion();
            PyCivilLog.Info(
                "Startup",
                $"Initialized v{version} ({PyCivilConstants.TargetHost} / .NET 10 / {s_scriptEngine.EngineName}). Config='{s_configStore.SettingsFilePath}'",
                notifyEditor: true);

            foreach (string warning in configWarnings)
                PyCivilLog.Warn("Config", warning, notifyEditor: true);

            s_session = new SessionManager();
            s_session.Initialize();
        }
        catch (System.Exception ex)
        {
            WriteStartupFailure(ex);
            WriteToEditor($"[FATAL] PyCivil failed to initialize: {ex.GetType().Name}: {ex.Message}");
            throw;
        }
    }

    public void Terminate()
    {
        PyCivilLog.Info("Startup", "PyCivil terminating.");
        s_outputWindows?.CloseAll();
        s_session?.Terminate();
        s_scriptEngine?.Dispose();
        AssemblyBootstrap.Uninstall();
        PyCivilLog.Shutdown();
    }

    internal static void RefreshConfig()
    {
        s_config = ConfigStore.LoadOrCreate(msg => PyCivilLog.Warn("Config", msg, notifyEditor: true));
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

    private static IntPtr TryGetMainWindowHandle()
    {
        try
        {
            return System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
        }
        catch
        {
            return IntPtr.Zero;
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

    private static void WriteStartupFailure(System.Exception ex)
    {
        try
        {
            string logDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "PyCivil",
                "logs");
            Directory.CreateDirectory(logDir);
            string entry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {ex}{Environment.NewLine}{Environment.NewLine}";
            File.AppendAllText(Path.Combine(logDir, "startup-error.log"), entry);
        }
        catch
        {
            // Best-effort emergency startup log.
        }
    }
}
