using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;
using PyCivil.Civil3D.Bootstrap;
using PyCivil.Core;
using PyCivil.Core.Diagnostics;
using PyCivil.Core.Extensions;
using PyCivil.Runtime;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace PyCivil.Civil3D.Commands;

/// <summary>
/// Built-in AutoCAD commands exposed by PyCivil.
/// </summary>
public sealed class PyCivilCommands
{
    private static readonly HashSet<string> HostAssemblyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "accoremgd",
        "acdbmgd",
        "acmgd",
        "AeccDbMgd",
        "AeccPressurePipesMgd",
        "AdWindows",
        "AcWindows",
    };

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
        PyCivilApp.WriteToEditor($"Script Engine: {PyCivilApp.ScriptEngine.EngineName}");
        PyCivilApp.WriteToEditor($"StdLib: {PyCivilApp.ScriptEngine.StdLibPath ?? "(not found)"}");
        PyCivilApp.WriteToEditor($"Active AutoCAD Document: {acadDocName}");
        PyCivilApp.WriteToEditor($"Civil 3D Document Available: {(hasCivilDoc ? "Yes" : "No")}");
        PyCivilApp.WriteToEditor($"Config File: {PyCivilApp.ConfigStore.SettingsFilePath}");
        PyCivilApp.WriteToEditor($"Log File: {PyCivilLog.CurrentLogFilePath} (Level: {PyCivilApp.Config.LogLevel})");
        PyCivilApp.WriteToEditor(
            $"Extension Dirs: {(PyCivilApp.Config.ExtensionDirectories.Count == 0 ? "(default only)" : string.Join("; ", PyCivilApp.Config.ExtensionDirectories))}");
    }

    [CommandMethod("PYCIVILRUNFILE")]
    public void RunScriptFile()
    {
        Document? doc = AcadApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
        {
            PyCivilApp.WriteToEditor("No active AutoCAD document.");
            return;
        }

        string? scriptPath = PromptForScriptPath(doc.Editor);
        if (string.IsNullOrWhiteSpace(scriptPath))
            return;

        scriptPath = scriptPath.Trim().Trim('"');
        if (!File.Exists(scriptPath))
        {
            PyCivilApp.WriteToEditor($"Script file not found: {scriptPath}");
            return;
        }

        object? civilDoc = TryGetCivilDocument();
        var variables = new Dictionary<string, object?>
        {
            ["__acad_doc__"] = doc,
            ["__db__"] = doc.Database,
            ["__ed__"] = doc.Editor,
            ["__civil__"] = civilDoc,
            ["__pycivil_version__"] = PyCivilConstants.GetVersion(),
        };

        var context = new ScriptExecutionContext
        {
            ScriptPath = Path.GetFullPath(scriptPath),
            CommandName = Path.GetFileNameWithoutExtension(scriptPath),
            IsDebugMode = PyCivilApp.Config.DebugMode,
            PersistentEngine = PyCivilApp.Config.PersistentEngine,
            ReferencedAssemblies = CollectHostAssemblies(),
            Variables = variables,
        };

        PyCivilLog.Info("Runtime", $"Executing script '{context.ScriptPath}'");
        ScriptExecutionResult result = PyCivilApp.ScriptEngine.ExecuteFile(context);

        if (!string.IsNullOrEmpty(result.StandardOutput))
        {
            foreach (string line in result.StandardOutput.Replace("\r\n", "\n").TrimEnd('\n').Split('\n'))
                doc.Editor.WriteMessage($"\n{line}");
        }

        if (!result.Success)
        {
            string errorText = string.IsNullOrWhiteSpace(result.FormattedError)
                ? result.StandardError
                : result.FormattedError;

            PyCivilLog.Error("Runtime", $"Script '{context.CommandName}' failed (exit {result.ExitCode}).\n{errorText}", result.Exception);
            doc.Editor.WriteMessage($"\n[PyCivil][ERROR] Script failed (exit {result.ExitCode}):\n{errorText}");
            return;
        }

        PyCivilLog.Info("Runtime", $"Script '{context.CommandName}' completed in {result.Elapsed.TotalMilliseconds:F1} ms.");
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

    [CommandMethod("PYCIVILEXTENSIONS", CommandFlags.Session)]
    public void ListExtensions()
    {
        PyCivilLog.Info("Extensions", "Executed PYCIVILEXTENSIONS");

        string? pluginDir = Path.GetDirectoryName(typeof(PyCivilApp).Assembly.Location);
        var roots = new List<string>();
        if (!string.IsNullOrEmpty(pluginDir))
            roots.Add(Path.Combine(pluginDir, PyCivilConstants.DefaultExtensionsFolderName));

        roots.Add(PyCivilApp.Paths.UserExtensionsDirectory);
        roots.AddRange(PyCivilApp.Config.ExtensionDirectories);

        string locale = string.IsNullOrWhiteSpace(PyCivilApp.Config.Locale)
            ? "es_es"
            : PyCivilApp.Config.Locale;

        ExtensionDiscoveryResult discovery = ExtensionManager.Discover(
            roots,
            PyCivilApp.Config,
            new ExtensionParseOptions
            {
                Locale = locale,
                HostVersionYear = PyCivilConstants.TargetHostYear,
            });

        PyCivilApp.WriteToEditor($"=== Extensions ({discovery.Extensions.Count}) ===");
        foreach (ParsedExtension ext in discovery.Extensions)
        {
            string status = ext.IsEnabled ? "enabled" : "disabled";
            PyCivilApp.WriteToEditor(
                $"  - {ext.Name} [{ext.Kind}, {status}] tabs={ext.Tabs.Count} hooks={ext.Hooks.Count}");
        }

        int panelCount = discovery.MergedTabs.Sum(t => t.Children.Count);
        int commandCount = discovery.MergedTabs.Sum(t =>
            t.Children.Sum(p => CountCommandItems(p.Children)));

        PyCivilApp.WriteToEditor(
            $"Merged UI: {discovery.MergedTabs.Count} tab(s), {panelCount} panel(s), {commandCount} command(s), {discovery.Hooks.Count} hook(s)");

        foreach (ParsedComponent tab in discovery.MergedTabs)
        {
            PyCivilApp.WriteToEditor($"  Tab '{tab.DisplayName}':");
            foreach (ParsedComponent panel in tab.Children)
            {
                PyCivilApp.WriteToEditor(
                    $"    Panel '{panel.DisplayName}' ({CountCommandItems(panel.Children)} item(s))");
            }
        }

        if (discovery.Diagnostics.Count > 0)
        {
            PyCivilApp.WriteToEditor($"Diagnostics ({discovery.Diagnostics.Count}):");
            foreach (ParseDiagnostic diag in discovery.Diagnostics)
                PyCivilApp.WriteToEditor($"  [{diag.Severity}] {diag.FilePath} ({diag.Line}:{diag.Column}): {diag.Message}");
        }
    }

    [CommandMethod("PYCIVILRELOAD", CommandFlags.Session)]
    public void ReloadExtensions()
    {
        PyCivilLog.Info("Commands", "Executed PYCIVILRELOAD (placeholder until Phase 4)");
        PyCivilApp.WriteToEditor(
            "Dynamic extension reload will be available in the extension loader phase (Phase 4).");
    }

    private static int CountCommandItems(IReadOnlyList<ParsedComponent> items)
    {
        int count = 0;
        foreach (ParsedComponent item in items)
        {
            if (item.Kind is BundleKind.Separator or BundleKind.Slideout || item.IsExcludedByLayout)
                continue;

            if (BundleKindResolver.IsContainer(item.Kind))
                count += CountCommandItems(item.Children);
            else
                count++;
        }

        return count;
    }

    private static string? PromptForScriptPath(Editor editor)
    {
        var prompt = new PromptStringOptions("\nEnter Python script path (.py) or press Enter to browse: ")
        {
            AllowSpaces = true,
        };

        PromptResult result = editor.GetString(prompt);
        if (result.Status != PromptStatus.OK)
            return null;

        if (!string.IsNullOrWhiteSpace(result.StringResult))
            return result.StringResult;

        if (!IsFileDialogEnabled())
            return null;

        using var dialog = new OpenFileDialog
        {
            Title = "Select Python script to execute in PyCivil",
            Filter = "Python scripts (*.py)|*.py|All files (*.*)|*.*",
            CheckFileExists = true,
        };

        return dialog.ShowDialog() == DialogResult.OK ? dialog.FileName : null;
    }

    private static bool IsFileDialogEnabled()
    {
        try
        {
            object? value = AcadApp.GetSystemVariable("FILEDIA");
            return Convert.ToInt32(value, CultureInfo.InvariantCulture) != 0;
        }
        catch
        {
            return false;
        }
    }

    private static IReadOnlyList<Assembly> CollectHostAssemblies() =>
        AppDomain.CurrentDomain.GetAssemblies()
            .Where(a =>
            {
                string? name = a.GetName().Name;
                return name is not null && HostAssemblyNames.Contains(name);
            })
            .ToArray();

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

    private static bool HasActiveCivilDocument() => TryGetCivilDocument() is not null;

    private static object? TryGetCivilDocument()
    {
        try
        {
            return GetCivilDocumentCore();
        }
        catch
        {
            // Running inside plain AutoCAD or host without Civil 3D vertical initialized.
            return null;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static object? GetCivilDocumentCore() => CivilApplication.ActiveDocument;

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
