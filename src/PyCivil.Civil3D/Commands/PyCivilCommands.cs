using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Interop;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using PyCivil.Civil3D.Agent;
using PyCivil.Civil3D.Bootstrap;
using PyCivil.Civil3D.Execution;
using PyCivil.Civil3D.Hooks;
using PyCivil.Civil3D.Ribbon;
using PyCivil.Civil3D.Session;
using PyCivil.Civil3D.Shell;
using PyCivil.Core;
using PyCivil.Core.Config;
using PyCivil.Core.Diagnostics;
using PyCivil.Core.Extensions;
using PyCivil.Core.Updates;
using PyCivil.UI.Tools;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace PyCivil.Civil3D.Commands;

/// <summary>
/// Built-in AutoCAD commands exposed by pyCivil.
/// </summary>
public sealed class PyCivilCommands
{
    private static readonly List<string> s_recentPaletteIds = [];

    [CommandMethod("PYCIVILSEARCH", CommandFlags.Session)]
    public void SearchCommands()
    {
        PyCivilLog.Info("Commands", "Executed PYCIVILSEARCH");
        IReadOnlyList<CommandPaletteItem> items = PyCivilApp.Session.GetPaletteItems();

        if (!PyCivilApp.IsGuiSession)
        {
            PyCivilApp.WriteToEditor($"Indexed commands available for search: {items.Count}");
            return;
        }

        var dialog = new CommandPaletteDialog(items, s_recentPaletteIds, RibbonIconLoader.IsDarkTheme());
        AttachDialogOwner(dialog);
        if (dialog.ShowDialog() != true || dialog.SelectedItem is null)
            return;

        CommandPaletteItem picked = dialog.SelectedItem;
        s_recentPaletteIds.RemoveAll(id => string.Equals(id, picked.UniqueId, StringComparison.OrdinalIgnoreCase));
        s_recentPaletteIds.Insert(0, picked.UniqueId);
        if (s_recentPaletteIds.Count > 10)
            s_recentPaletteIds.RemoveRange(10, s_recentPaletteIds.Count - 10);

        PyCivilApp.Session.TryExecutePaletteItem(picked);
    }

    [CommandMethod("PYCIVILINFO", CommandFlags.Session)]
    public void ShowInfo()
    {
        string version = PyCivilConstants.GetVersion();
        string runtime = RuntimeInformation.FrameworkDescription;
        string acadDocName = GetActiveAcadDocumentName();
        bool hasCivilDoc = ScriptRunner.TryGetCivilDocument() is not null;

        PyCivilLog.Info("Commands", "Executed PYCIVILINFO");
        PyCivilApp.WriteToEditor($"=== {PyCivilConstants.ProductName} v{version} ===");
        PyCivilApp.WriteToEditor($"Host: {PyCivilApp.HostDisplayName} (supported: {PyCivilConstants.TargetHost})");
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

    [CommandMethod("PYCIVILRUN")]
    public void RunQueuedOrNamedCommand()
    {
        Document? doc = AcadApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
        {
            PyCivilApp.WriteToEditor("No active AutoCAD document.");
            return;
        }

        if (PyCivilApp.Session.CommandQueue.TryDequeue(out ScriptExecutionRequest? queued) && queued is not null)
        {
            ScriptRunner.RunRequest(queued, doc);
            return;
        }

        var prompt = new PromptStringOptions("\nEnter pyCivil command name or UniqueId: ")
        {
            AllowSpaces = true,
        };
        PromptResult result = doc.Editor.GetString(prompt);
        if (result.Status != PromptStatus.OK || string.IsNullOrWhiteSpace(result.StringResult))
            return;

        string target = result.StringResult.Trim();
        if (!PyCivilApp.Session.TryResolveCommand(target, out ScriptExecutionRequest? resolved) || resolved is null)
        {
            PyCivilApp.WriteToEditor($"Command not found: '{target}'. Run PYCIVILEXTENSIONS to list discovered commands.");
            return;
        }

        ScriptRunner.RunRequest(resolved, doc);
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

        ScriptRunner.RunFilePath(
            scriptPath,
            doc,
            extraSearchPaths: PyCivilApp.Session.CurrentDiscovery.LibraryPaths);
    }

    [CommandMethod("PYCIVILDEPS", CommandFlags.Session)]
    public void ShowDependencies()
    {
        PyCivilLog.Info("Diagnostics", "Executed PYCIVILDEPS");

        var lines = new List<string>
        {
            $"pyCivil v{PyCivilConstants.GetVersion()}",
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

        ExtensionDiscoveryResult discovery = PyCivilApp.Session.CurrentDiscovery;
        if (discovery.Extensions.Count == 0)
        {
            string locale = string.IsNullOrWhiteSpace(PyCivilApp.Config.Locale)
                ? "es_es"
                : PyCivilApp.Config.Locale;

            discovery = ExtensionManager.Discover(
                SessionManager.GetExtensionRoots(),
                PyCivilApp.Config,
                new ExtensionParseOptions
                {
                    Locale = locale,
                    HostVersionYear = PyCivilApp.HostYear,
                });
        }

        PyCivilApp.WriteToEditor($"=== Extensions ({discovery.Extensions.Count}) ===");
        foreach (ParsedExtension ext in discovery.Extensions)
        {
            string status = ext.IsEnabled ? "enabled" : "disabled";
            PyCivilApp.WriteToEditor(
                $"  - {ext.Name} [{ext.Kind}, {status}] tabs={ext.Tabs.Count} hooks={ext.Hooks.Count}");
        }

        int panelCount = discovery.MergedTabs.Sum(t => t.Children.Count);
        int commandCount = discovery.MergedTabs.Sum(t =>
            t.Children.Sum(p => SessionManager.CountVisibleItems(p.Children)));

        PyCivilApp.WriteToEditor(
            $"Merged UI: {discovery.MergedTabs.Count} tab(s), {panelCount} panel(s), {commandCount} item(s), {discovery.Hooks.Count} hook(s)");

        foreach (ParsedComponent tab in discovery.MergedTabs)
        {
            PyCivilApp.WriteToEditor($"  Tab '{tab.DisplayName}':");
            foreach (ParsedComponent panel in tab.Children)
            {
                PyCivilApp.WriteToEditor(
                    $"    Panel '{panel.DisplayName}' ({SessionManager.CountVisibleItems(panel.Children)} item(s))");
            }
        }

        if (discovery.Diagnostics.Count > 0)
        {
            PyCivilApp.WriteToEditor($"Diagnostics ({discovery.Diagnostics.Count}):");
            foreach (ParseDiagnostic diag in discovery.Diagnostics)
                PyCivilApp.WriteToEditor($"  [{diag.Severity}] {diag.FilePath} ({diag.Line}:{diag.Column}): {diag.Message}");
        }
    }

    [CommandMethod("PYCIVILNAV")]
    public void NavigateLinkedEntities()
    {
        Document? doc = AcadApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;

        SelectionZoomBridge.ExecutePendingNavigation(doc);
    }

    [CommandMethod("PYCIVILOUTPUT", CommandFlags.Session)]
    public void ShowOutputConsole()
    {
        if (!PyCivilApp.IsGuiSession)
        {
            PyCivilApp.WriteToEditor("Output console window is only available in Civil 3D GUI mode.");
            return;
        }

        PyCivilApp.OutputWindows.ShowWindow("pyCivil Output");
    }

    [CommandMethod("PYCIVILHOOKS", CommandFlags.Session)]
    public void ListHooks()
    {
        PyCivilLog.Info("Commands", "Executed PYCIVILHOOKS");

        IReadOnlyList<HookDiagnosticEntry> entries = PyCivilApp.Session.Hooks.GetDiagnostics();
        PyCivilApp.WriteToEditor($"=== Registered Hooks ({entries.Count}) ===");
        if (entries.Count == 0)
        {
            PyCivilApp.WriteToEditor("  (none)");
            return;
        }

        foreach (HookDiagnosticEntry entry in entries)
        {
            string filter = string.IsNullOrWhiteSpace(entry.TargetFilter) ? "*" : entry.TargetFilter;
            PyCivilApp.WriteToEditor(
                $"  - {entry.EventName}[{filter}] ({entry.ExtensionName}) exec={entry.ExecutionCount} err={entry.ErrorCount}");
            if (!string.IsNullOrWhiteSpace(entry.LastError))
                PyCivilApp.WriteToEditor($"      lastError: {entry.LastError}");
        }
    }

    [CommandMethod("PYCIVILSHELL", CommandFlags.Session)]
    public void OpenPythonShell()
    {
        PyCivilLog.Info("Commands", "Executed PYCIVILSHELL");
        if (!PyCivilApp.IsGuiSession)
        {
            PyCivilApp.WriteToEditor("Python Shell is only available in Civil 3D GUI mode.");
            return;
        }

        PythonShellHost.ShowOrFocus();
    }

    [CommandMethod("PYCIVILSETTINGS", CommandFlags.Session)]
    public void OpenSettingsDialog()
    {
        PyCivilLog.Info("Commands", "Executed PYCIVILSETTINGS");
        if (!PyCivilApp.IsGuiSession)
        {
            PyCivilApp.WriteToEditor($"Config file: {PyCivilApp.ConfigStore.SettingsFilePath}");
            PyCivilApp.WriteToEditor(
                $"Locale='{PyCivilApp.Config.Locale}', Theme={PyCivilApp.Config.Theme}, LogLevel={PyCivilApp.Config.LogLevel}, PersistentEngine={PyCivilApp.Config.PersistentEngine}");
            return;
        }

        var dialog = new SettingsDialog(PyCivilApp.Config, RibbonIconLoader.IsDarkTheme());
        AttachDialogOwner(dialog);
        if (dialog.ShowDialog() != true || dialog.ResultConfig is null)
            return;

        PyCivilApp.ConfigStore.Save(dialog.ResultConfig);
        PyCivilApp.RefreshConfig();
        PyCivilApp.Session.Reload(isStartup: false);
        PyCivilApp.WriteToEditor("Settings saved and pyCivil reloaded.");
    }

    [CommandMethod("PYCIVILEXTMGR", CommandFlags.Session)]
    public void OpenExtensionsManager()
    {
        PyCivilLog.Info("Commands", "Executed PYCIVILEXTMGR");
        if (!PyCivilApp.IsGuiSession)
        {
            ListExtensions();
            return;
        }

        ExtensionDiscoveryResult discovery = PyCivilApp.Session.CurrentDiscovery;
        var items = discovery.Extensions
            .Select(ext =>
            {
                GitRepoStatus git = GitExtensionService.InspectRepo(ext.DirectoryPath);
                return new ExtensionItemModel
                {
                    Name = ext.Name,
                    DisplayName = ext.DisplayName,
                    Kind = ext.Kind.ToString(),
                    DirectoryPath = ext.DirectoryPath,
                    TabCount = ext.Tabs.Count,
                    HookCount = ext.Hooks.Count,
                    IsEnabled = ext.IsEnabled,
                    IsGitRepo = git.IsGitRepo,
                    GitInfo = GitExtensionService.FormatStatusBadge(git),
                };
            })
            .ToList();

        var dialog = new ExtensionsManagerDialog(
            items,
            PyCivilApp.Config.ExtensionDirectories,
            RibbonIconLoader.IsDarkTheme(),
            installFromGitCallback: url =>
            {
                GitOperationResult res = GitExtensionService.CloneExtension(url, PyCivilApp.Paths.UserExtensionsDirectory);
                return (res.Success, res.Message);
            },
            updateGitExtensionCallback: dir =>
            {
                GitOperationResult res = GitExtensionService.PullExtension(dir);
                return (res.Success, res.Message);
            });
        AttachDialogOwner(dialog);
        bool saved = dialog.ShowDialog() == true;
        if (!saved && !dialog.RequiresReload)
            return;

        if (saved)
        {
            PyCivilApp.Config.DisabledExtensions = [.. dialog.ResultingDisabledExtensions];
            PyCivilApp.Config.ExtensionDirectories = [.. dialog.ResultingExtensionDirectories];
            PyCivilApp.ConfigStore.Save(PyCivilApp.Config);
            PyCivilApp.RefreshConfig();
        }

        PyCivilApp.Session.Reload(isStartup: false);
        PyCivilApp.WriteToEditor("Extensions updated and pyCivil reloaded.");
    }

    [CommandMethod("PYCIVILUPDATE", CommandFlags.Session)]
    public void CheckForUpdates()
    {
        PyCivilLog.Info("Commands", "Executed PYCIVILUPDATE");
        string current = PyCivilConstants.GetVersion();

        ReleaseUpdateInfo info;
        try
        {
            using var checker = new ReleaseUpdateChecker();
            info = checker.CheckForUpdateAsync(current).GetAwaiter().GetResult();
        }
        catch (System.Exception ex)
        {
            PyCivilLog.Warn("Updates", $"Update check failed: {ex.Message}", notifyEditor: true);
            return;
        }

        string statusMsg = info.UpdateAvailable
            ? $"New version available: v{info.LatestVersion} (installed: v{info.CurrentVersion})"
            : $"pyCivil v{info.CurrentVersion} is up to date (latest: v{info.LatestVersion}).";

        PyCivilApp.WriteToEditor(statusMsg);
        if (!PyCivilApp.IsGuiSession)
        {
            if (!string.IsNullOrWhiteSpace(info.ReleaseUrl))
                PyCivilApp.WriteToEditor($"Release URL: {info.ReleaseUrl}");
            return;
        }

        string summary = info.UpdateAvailable
            ? $"{statusMsg}\n\n{info.ReleaseTitle}\n\n¿Deseas abrir la página del release en GitHub?"
            : statusMsg;

        DialogResult choice = MessageBox.Show(
            summary,
            "pyCivil — Actualizaciones",
            info.UpdateAvailable ? MessageBoxButtons.YesNo : MessageBoxButtons.OK,
            MessageBoxIcon.Information);

        if (info.UpdateAvailable && choice == DialogResult.Yes && !string.IsNullOrWhiteSpace(info.ReleaseUrl))
        {
            Process.Start(new ProcessStartInfo(info.ReleaseUrl) { UseShellExecute = true });
        }
    }

    [CommandMethod("PYCIVILRELOAD", CommandFlags.Session)]
    public void ReloadExtensions()
    {
        PyCivilLog.Info("Commands", "Executed PYCIVILRELOAD");
        PyCivilApp.Session.Reload(isStartup: false);
    }

    [CommandMethod("PYCIVILAGENT", CommandFlags.Session)]
    public void ManageAgentSession()
    {
        PyCivilLog.Info("Commands", "Executed PYCIVILAGENT");
        AgentHost? host = PyCivilApp.Agent;
        if (host is null)
        {
            PyCivilApp.WriteToEditor("pyCivil agent host is not running (disabled or headless session).");
            return;
        }

        Document? doc = AcadApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
        {
            PyCivilApp.WriteToEditor($"Agent session: {host.Session.ToJson().ToJsonString()}");
            return;
        }

        var opts = new PromptKeywordOptions("\nPyCivil Agent [Start/Pause/Resume/End/Status/Policy]: ")
        {
            AllowNone = true,
        };
        opts.Keywords.Add("Start");
        opts.Keywords.Add("Pause");
        opts.Keywords.Add("Resume");
        opts.Keywords.Add("End");
        opts.Keywords.Add("Status");
        opts.Keywords.Add("Policy");
        opts.Keywords.Default = "Status";

        PromptResult choice = doc.Editor.GetKeywords(opts);
        if (choice.Status != PromptStatus.OK)
            return;

        string action = string.IsNullOrWhiteSpace(choice.StringResult) ? "Status" : choice.StringResult;
        switch (action)
        {
            case "Start":
                host.StartSessionFromUserCommand();
                break;
            case "Pause":
                host.PauseSessionFromUserCommand();
                break;
            case "Resume":
                try
                {
                    host.ResumeSessionFromUserCommand();
                }
                catch (System.Exception ex)
                {
                    PyCivilApp.WriteToEditor(ex.Message);
                }
                break;
            case "End":
                host.EndSessionFromUserCommand();
                break;
            case "Policy":
            {
                var pOpts = new PromptKeywordOptions("\nAgent policy [ReadOnly/Ask/Auto]: ")
                {
                    AllowNone = true,
                };
                pOpts.Keywords.Add("ReadOnly");
                pOpts.Keywords.Add("Ask");
                pOpts.Keywords.Add("Auto");
                pOpts.Keywords.Default = PyCivilApp.Config.Agent.Policy.ToString();

                PromptResult pChoice = doc.Editor.GetKeywords(pOpts);
                if (pChoice.Status == PromptStatus.OK && Enum.TryParse(pChoice.StringResult, ignoreCase: true, out AgentPolicy policy))
                {
                    PyCivilApp.Config.Agent.Policy = policy;
                    PyCivilApp.ConfigStore.Save(PyCivilApp.Config);
                    PyCivilApp.WriteToEditor($"Agent policy set to '{policy.ToString().ToLowerInvariant()}'.");
                }
                break;
            }
            default:
                PyCivilApp.WriteToEditor($"Pipe: {host.PipeName}");
                PyCivilApp.WriteToEditor($"Policy: {PyCivilApp.Config.Agent.Policy.ToString().ToLowerInvariant()}");
                PyCivilApp.WriteToEditor($"Session: {host.Session.ToJson().ToJsonString()}");
                break;
        }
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
            Title = "Select Python script to execute in pyCivil",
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

    private static void AttachDialogOwner(System.Windows.Window window)
    {
        try
        {
            IntPtr handle = Process.GetCurrentProcess().MainWindowHandle;
            if (handle != IntPtr.Zero)
            {
                new WindowInteropHelper(window).Owner = handle;
                window.WindowStartupLocation = System.Windows.WindowStartupLocation.CenterOwner;
            }
        }
        catch
        {
            window.WindowStartupLocation = System.Windows.WindowStartupLocation.CenterScreen;
        }
    }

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
