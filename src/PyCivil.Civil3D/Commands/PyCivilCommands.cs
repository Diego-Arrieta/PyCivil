using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;
using PyCivil.Civil3D.Bootstrap;
using PyCivil.Core;
using PyCivil.Core.Diagnostics;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace PyCivil.Civil3D.Commands;

/// <summary>
/// Built-in AutoCAD commands exposed by PyCivil.
/// </summary>
public sealed class PyCivilCommands
{
    [CommandMethod("PYCIVILINFO", CommandFlags.Session)]
    public void ShowInfo()
    {
        string version = PyCivilConstants.GetVersion();
        string runtime = RuntimeInformation.FrameworkDescription;
        string acadDocName = GetActiveAcadDocumentName();
        bool hasCivilDoc = HasActiveCivilDocument();

        PyCivilLog.Info("Commands", "Executed PYCIVILINFO");
        PyCivilApp.WriteToEditor($"=== {PyCivilConstants.ProductName} v{version} ===");
        PyCivilApp.WriteToEditor($"Host: {PyCivilConstants.TargetHost}");
        PyCivilApp.WriteToEditor($"Runtime: {runtime}");
        PyCivilApp.WriteToEditor($"Script Engine: {PyCivilConstants.PythonEngineName} (Phase 2)");
        PyCivilApp.WriteToEditor($"Active AutoCAD Document: {acadDocName}");
        PyCivilApp.WriteToEditor($"Civil 3D Document Available: {(hasCivilDoc ? "Yes" : "No")}");
        PyCivilApp.WriteToEditor($"Config File: {PyCivilApp.ConfigStore.SettingsFilePath}");
        PyCivilApp.WriteToEditor($"Log File: {PyCivilLog.CurrentLogFilePath} (Level: {PyCivilApp.Config.LogLevel})");
        PyCivilApp.WriteToEditor(
            $"Extension Dirs: {(PyCivilApp.Config.ExtensionDirectories.Count == 0 ? "(default only)" : string.Join("; ", PyCivilApp.Config.ExtensionDirectories))}");
    }

    [CommandMethod("PYCIVILDEPS", CommandFlags.Session)]
    public void ShowDependencies()
    {
        PyCivilLog.Info("Diagnostics", "Executed PYCIVILDEPS");

        var lines = new List<string>
        {
            $"PyCivil v{PyCivilConstants.GetVersion()}",
            $"Time: {DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}",
        };
        lines.AddRange(AssemblyBootstrap.Diagnostics());

        foreach (string line in lines)
            PyCivilApp.WriteToEditor(line);

        WriteDepsLog(lines);
    }

    [CommandMethod("PYCIVILLOGS", CommandFlags.Session)]
    public void OpenLogs()
    {
        PyCivilLog.Info("Diagnostics", "Executed PYCIVILLOGS");

        string logPath = PyCivilLog.CurrentLogFilePath;
        string logDir = PyCivilLog.LogDirectory;
        IReadOnlyList<string> recentErrors = PyCivilLog.GetRecentErrors(5);

        PyCivilApp.WriteToEditor($"Log file: {logPath}");
        if (recentErrors.Count == 0)
        {
            PyCivilApp.WriteToEditor("No errors recorded in today's log.");
        }
        else
        {
            PyCivilApp.WriteToEditor($"Last {recentErrors.Count} error(s) today:");
            foreach (string line in recentErrors)
                PyCivilApp.WriteToEditor($"  {line}");
        }

        try
        {
            if (File.Exists(logPath))
            {
                Process.Start(new ProcessStartInfo(logPath) { UseShellExecute = true });
            }
            else
            {
                Directory.CreateDirectory(logDir);
                Process.Start(new ProcessStartInfo(logDir) { UseShellExecute = true });
            }
        }
        catch (System.Exception ex)
        {
            PyCivilLog.Error("Diagnostics", "Failed to open log file.", ex, notifyEditor: true);
        }
    }

    [CommandMethod("PYCIVILLOGFOLDER", CommandFlags.Session)]
    public void OpenLogFolder()
    {
        PyCivilLog.Info("Diagnostics", "Executed PYCIVILLOGFOLDER");

        string logDir = PyCivilLog.LogDirectory;
        string logPath = PyCivilLog.CurrentLogFilePath;

        try
        {
            Directory.CreateDirectory(logDir);
            PyCivilApp.WriteToEditor($"Log folder: {logDir}");

            ProcessStartInfo startInfo = File.Exists(logPath)
                ? new ProcessStartInfo("explorer.exe", $"/select,\"{logPath}\"") { UseShellExecute = true }
                : new ProcessStartInfo(logDir) { UseShellExecute = true };

            Process.Start(startInfo);
        }
        catch (System.Exception ex)
        {
            PyCivilLog.Error("Diagnostics", "Failed to open log folder.", ex, notifyEditor: true);
        }
    }

    [CommandMethod("PYCIVILCONFIG", CommandFlags.Session)]
    public void OpenConfig()
    {
        PyCivilLog.Info("Config", "Executed PYCIVILCONFIG");

        PyCivilApp.ConfigStore.LoadOrCreate(msg => PyCivilLog.Warn("Config", msg, notifyEditor: true));
        string configPath = PyCivilApp.ConfigStore.SettingsFilePath;

        PyCivilApp.WriteToEditor($"Config file: {configPath}");
        PyCivilApp.WriteToEditor(
            $"Theme={PyCivilApp.Config.Theme}, LogLevel={PyCivilApp.Config.LogLevel}, PersistentEngine={PyCivilApp.Config.PersistentEngine}");

        try
        {
            Process.Start(new ProcessStartInfo(configPath) { UseShellExecute = true });
        }
        catch (System.Exception ex)
        {
            PyCivilLog.Error("Config", "Failed to open configuration file.", ex, notifyEditor: true);
        }
    }

    [CommandMethod("PYCIVILRELOAD", CommandFlags.Session)]
    public void ReloadExtensions()
    {
        PyCivilLog.Info("Commands", "Executed PYCIVILRELOAD (placeholder until Phase 4)");
        PyCivilApp.WriteToEditor(
            "Dynamic extension reload will be available in the extension loader phase (Phase 4).");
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
            return CheckCivilDocumentCore();
        }
        catch
        {
            // Running inside plain AutoCAD or accoreconsole.exe without Civil 3D vertical loaded.
            return false;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool CheckCivilDocumentCore() => CivilApplication.ActiveDocument is not null;

    private static void WriteDepsLog(IEnumerable<string> lines)
    {
        try
        {
            Directory.CreateDirectory(PyCivilLog.LogDirectory);
            File.WriteAllLines(Path.Combine(PyCivilLog.LogDirectory, "deps.log"), lines);
        }
        catch
        {
            // Best-effort diagnostic file.
        }
    }
}
