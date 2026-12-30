using System.Diagnostics;
using System.Windows.Input;
using Autodesk.AutoCAD.ApplicationServices;
using PyCivil.Civil3D.Execution;
using PyCivil.Core.Diagnostics;
using PyCivil.Core.Extensions;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;
using Keyboard = System.Windows.Input.Keyboard;
using ModifierKeys = System.Windows.Input.ModifierKeys;

namespace PyCivil.Civil3D.Ribbon;

/// <summary>
/// WPF <see cref="ICommand"/> bridging Ribbon button clicks to pyCivil execution and click modifiers.
/// </summary>
internal sealed class RibbonCommandHandler : ICommand
{
    private readonly ParsedComponent _component;
    private readonly ParsedExtension _extension;
    private readonly IReadOnlyList<string> _libraryPaths;
    private readonly PendingCommandQueue _queue;

    public RibbonCommandHandler(
        ParsedComponent component,
        ParsedExtension extension,
        IReadOnlyList<string> libraryPaths,
        PendingCommandQueue queue)
    {
        _component = component;
        _extension = extension;
        _libraryPaths = libraryPaths;
        _queue = queue;
    }

    public event EventHandler? CanExecuteChanged
    {
        add { }
        remove { }
    }

    public bool CanExecute(object? parameter) => true;

    public void Execute(object? parameter)
    {
        try
        {
            ModifierKeys modifiers = Keyboard.Modifiers;
            bool isAlt = (modifiers & ModifierKeys.Alt) == ModifierKeys.Alt;
            bool isCtrl = (modifiers & ModifierKeys.Control) == ModifierKeys.Control;
            bool isShift = (modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;

            if (isAlt)
            {
                OpenBundleFolder();
                return;
            }

            if (isCtrl)
            {
                OpenScriptInEditor();
                return;
            }

            switch (_component.Kind)
            {
                case BundleKind.UrlButton:
                    OpenHyperlink();
                    break;
                case BundleKind.LinkButton:
                    ExecuteLinkedCommand();
                    break;
                case BundleKind.PushButton:
                case BundleKind.SmartButton:
                    ExecutePythonCommand(isShift);
                    break;
            }
        }
        catch (Exception ex)
        {
            PyCivilLog.Error("Ribbon", $"Error handling click for '{_component.UniqueId}'.", ex, notifyEditor: true);
        }
    }

    private void OpenBundleFolder()
    {
        if (string.IsNullOrWhiteSpace(_component.DirectoryPath) || !Directory.Exists(_component.DirectoryPath))
            return;

        PyCivilLog.Info("Ribbon", $"Alt+Click: opening folder '{_component.DirectoryPath}'");
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_component.DirectoryPath}\"")
        {
            UseShellExecute = true,
        });
    }

    private void OpenScriptInEditor()
    {
        string? target = _component.ScriptPath ?? _component.BundleFilePath;
        if (string.IsNullOrWhiteSpace(target) || !File.Exists(target))
        {
            OpenBundleFolder();
            return;
        }

        string editor = PyCivilApp.Config.ExternalEditorPath;
        PyCivilLog.Info("Ribbon", $"Ctrl+Click: opening '{target}'");

        if (!string.IsNullOrWhiteSpace(editor) && File.Exists(editor))
        {
            Process.Start(new ProcessStartInfo(editor, $"\"{target}\"")
            {
                UseShellExecute = true,
            });
            return;
        }

        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
    }

    private void OpenHyperlink()
    {
        if (string.IsNullOrWhiteSpace(_component.Hyperlink))
        {
            PyCivilApp.WriteToEditor($"URL button '{_component.Name}' has no 'hyperlink' defined in bundle.yaml.");
            return;
        }

        PyCivilLog.Info("Ribbon", $"Opening URL '{_component.Hyperlink}'");
        Process.Start(new ProcessStartInfo(_component.Hyperlink) { UseShellExecute = true });
    }

    private void ExecuteLinkedCommand()
    {
        string? commandName = _component.CommandName?.Trim();
        if (string.IsNullOrWhiteSpace(commandName))
        {
            PyCivilApp.WriteToEditor($"Link button '{_component.Name}' has no 'command' defined in bundle.yaml.");
            return;
        }

        Document? doc = TryGetActiveDocument();
        if (doc is null)
        {
            if (_component.IsZeroDoc && TryRunBuiltInZeroDoc(commandName))
                return;

            PyCivilApp.WriteToEditor($"Command '{commandName}' requires an active AutoCAD/Civil 3D document.");
            return;
        }

        PyCivilLog.Info("Ribbon", $"Dispatching linked command '{commandName}'");
        doc.SendStringToExecute(commandName + " ", activate: true, wrapUpInactiveDoc: false, echoCommand: true);
    }

    private static bool TryRunBuiltInZeroDoc(string commandName)
    {
        var commands = new Commands.PyCivilCommands();
        switch (commandName.ToUpperInvariant())
        {
            case "PYCIVILRELOAD":
                commands.ReloadExtensions();
                return true;
            case "PYCIVILINFO":
                commands.ShowInfo();
                return true;
            case "PYCIVILDEPS":
                commands.ShowDependencies();
                return true;
            case "PYCIVILLOGS":
                commands.OpenLogs();
                return true;
            case "PYCIVILLOGFOLDER":
                commands.OpenLogFolder();
                return true;
            case "PYCIVILCONFIG":
                commands.OpenConfig();
                return true;
            case "PYCIVILEXTENSIONS":
                commands.ListExtensions();
                return true;
            default:
                return false;
        }
    }

    private void ExecutePythonCommand(bool isShiftClick)
    {
        Document? doc = TryGetActiveDocument();
        bool hasDoc = doc is not null;
        IReadOnlyList<string> selectedTypes = hasDoc && _component.ContextRules.Count > 0
            ? SelectionContextProvider.GetSelectedEntityTypeNames(doc)
            : [];

        if (!ContextRule.EvaluateAll(_component.ContextRules, selectedTypes, hasDoc))
        {
            string reason = !hasDoc
                ? "an active AutoCAD/Civil 3D document"
                : "a matching entity selection";
            PyCivilApp.WriteToEditor($"Command '{_component.DisplayName.Replace("\n", " ")}' requires {reason}.");
            return;
        }

        string? scriptPath = isShiftClick && _component.HasConfigScript
            ? _component.ConfigScriptPath
            : _component.ScriptPath;

        if (string.IsNullOrWhiteSpace(scriptPath) || !File.Exists(scriptPath))
        {
            PyCivilApp.WriteToEditor($"Script not found for button '{_component.Name}'.");
            return;
        }

        var request = new ScriptExecutionRequest
        {
            Component = _component,
            ExtensionRoot = _extension.DirectoryPath,
            ScriptPath = scriptPath,
            IsShiftClick = isShiftClick,
            IsDebugMode = PyCivilApp.Config.DebugMode,
            LibraryPaths = _libraryPaths,
        };

        if (doc is null && _component.IsZeroDoc)
        {
            ScriptRunner.RunRequest(request, activeDoc: null);
            return;
        }

        if (doc is null)
        {
            PyCivilApp.WriteToEditor("Open a drawing before running this pyCivil command.");
            return;
        }

        _queue.Enqueue(request);
        doc.SendStringToExecute("_.PYCIVILRUN ", activate: true, wrapUpInactiveDoc: false, echoCommand: false);
    }

    private static Document? TryGetActiveDocument()
    {
        try
        {
            return AcadApp.DocumentManager.MdiActiveDocument;
        }
        catch
        {
            return null;
        }
    }
}
