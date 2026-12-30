using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.Civil.ApplicationServices;
using PyCivil.Civil3D.Ribbon;
using PyCivil.Core;
using PyCivil.Core.Diagnostics;
using PyCivil.Core.Extensions;
using PyCivil.Runtime;
using PyCivil.UI.Output;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace PyCivil.Civil3D.Execution;

/// <summary>
/// Centralized runner bridging pyCivil execution requests to <see cref="PyCivilApp.ScriptEngine"/>.
/// </summary>
internal static class ScriptRunner
{
    private static readonly ConcurrentDictionary<string, object?> s_sessionEnvVars =
        new(StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> HostAssemblyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "accoremgd",
        "acdbmgd",
        "acmgd",
        "AeccDbMgd",
        "AeccPressurePipesMgd",
        "AecBaseMgd",
        "AecPropDataMgd",
        "AdWindows",
        "AcWindows",
    };

    public static ScriptExecutionResult RunRequest(ScriptExecutionRequest request, Document? activeDoc)
    {
        EngineDirective? engineDirective = request.Component.Engine;
        bool persistent = engineDirective?.Persistent ?? PyCivilApp.Config.PersistentEngine;
        IOutputHost outputHost = CreateOutputHost(request.Component.DisplayName.Replace("\n", " "));
        Dictionary<string, object?> vars = BuildHostVariables(activeDoc, request.Component, outputHost, request.RunSelfInit);

        var context = new ScriptExecutionContext
        {
            ScriptPath = Path.GetFullPath(request.ScriptPath),
            CommandName = request.Component.Name,
            CommandUniqueId = request.Component.UniqueId,
            CommandDirectory = request.Component.DirectoryPath,
            ExtensionRoot = request.ExtensionRoot,
            SearchPaths = request.LibraryPaths,
            IsShiftClick = request.IsShiftClick,
            IsDebugMode = request.IsDebugMode || PyCivilApp.Config.DebugMode,
            CleanEngine = engineDirective?.Clean ?? false,
            FullFrame = engineDirective?.FullFrame ?? false,
            PersistentEngine = persistent,
            ReferencedAssemblies = CollectHostAssemblies(),
            Variables = vars,
            BuiltinVariables = BuildBuiltinVariables(vars),
        };

        return ExecuteAndReport(context, activeDoc);
    }

    public static ScriptExecutionResult RunFilePath(
        string scriptPath,
        Document? activeDoc,
        string? commandName = null,
        string? extensionRoot = null,
        IReadOnlyList<string>? extraSearchPaths = null)
    {
        string fullPath = Path.GetFullPath(scriptPath);
        string displayName = commandName ?? Path.GetFileNameWithoutExtension(fullPath);
        IOutputHost outputHost = CreateOutputHost(displayName);
        Dictionary<string, object?> vars = BuildHostVariables(activeDoc, component: null, outputHost, isSelfInit: false);

        var context = new ScriptExecutionContext
        {
            ScriptPath = fullPath,
            CommandName = displayName,
            ExtensionRoot = extensionRoot,
            SearchPaths = extraSearchPaths ?? [],
            IsDebugMode = PyCivilApp.Config.DebugMode,
            PersistentEngine = PyCivilApp.Config.PersistentEngine,
            ReferencedAssemblies = CollectHostAssemblies(),
            Variables = vars,
            BuiltinVariables = BuildBuiltinVariables(vars),
        };

        return ExecuteAndReport(context, activeDoc);
    }

    public static void RunStartupScript(ParsedExtension extension, IReadOnlyList<string> libraryPaths)
    {
        if (string.IsNullOrWhiteSpace(extension.StartupScriptPath) || !File.Exists(extension.StartupScriptPath))
            return;

        try
        {
            Document? activeDoc = TryGetActiveDocument();
            IOutputHost outputHost = new HeadlessOutputHost(RibbonIconLoader.IsDarkTheme());
            Dictionary<string, object?> vars = BuildHostVariables(activeDoc, component: null, outputHost, isSelfInit: false);

            var context = new ScriptExecutionContext
            {
                ScriptPath = extension.StartupScriptPath,
                CommandName = $"{extension.DisplayName}.startup",
                CommandUniqueId = $"{extension.DisplayName}.__startup__",
                CommandDirectory = extension.DirectoryPath,
                ExtensionRoot = extension.DirectoryPath,
                SearchPaths = libraryPaths,
                IsDebugMode = PyCivilApp.Config.DebugMode,
                PersistentEngine = PyCivilApp.Config.PersistentEngine,
                ReferencedAssemblies = CollectHostAssemblies(),
                Variables = vars,
                BuiltinVariables = BuildBuiltinVariables(vars),
            };

            PyCivilLog.Info("Startup", $"Running startup script '{extension.StartupScriptPath}'");
            ScriptExecutionResult result = PyCivilApp.ScriptEngine.ExecuteFile(context);
            ReportOutput(result, activeDoc);
            if (!result.Success)
            {
                PyCivilLog.Error(
                    "Startup",
                    $"Startup script for '{extension.Name}' failed (exit {result.ExitCode}).\n{result.FormattedError}",
                    result.Exception,
                    notifyEditor: true);
            }
        }
        catch (Exception ex)
        {
            PyCivilLog.Error("Startup", $"Unhandled error running startup.py for '{extension.Name}'.", ex, notifyEditor: true);
        }
    }

    public static void TryRunSmartButtonInit(
        ParsedComponent component,
        ParsedExtension extension,
        IReadOnlyList<string> libraryPaths)
    {
        if (component.Kind != BundleKind.SmartButton ||
            string.IsNullOrWhiteSpace(component.ScriptPath) ||
            !File.Exists(component.ScriptPath))
        {
            return;
        }

        try
        {
            string source = File.ReadAllText(component.ScriptPath);
            if (!source.Contains("def __selfinit__", StringComparison.Ordinal))
                return;

            Document? activeDoc = TryGetActiveDocument();
            IOutputHost outputHost = new HeadlessOutputHost(RibbonIconLoader.IsDarkTheme());
            Dictionary<string, object?> vars = BuildHostVariables(activeDoc, component, outputHost, isSelfInit: true);

            string wrapperCode = string.Concat(
                source,
                "\n\nif '__selfinit__' in globals() and callable(__selfinit__):\n",
                "    __selfinit__(__bundle__)\n");

            var context = new ScriptExecutionContext
            {
                ScriptPath = component.ScriptPath,
                CommandName = $"{component.Name}.__selfinit__",
                CommandUniqueId = component.UniqueId,
                CommandDirectory = component.DirectoryPath,
                ExtensionRoot = extension.DirectoryPath,
                SearchPaths = libraryPaths,
                IsDebugMode = PyCivilApp.Config.DebugMode,
                PersistentEngine = PyCivilApp.Config.PersistentEngine,
                ReferencedAssemblies = CollectHostAssemblies(),
                Variables = vars,
                BuiltinVariables = BuildBuiltinVariables(vars),
            };

            ScriptExecutionResult result = PyCivilApp.ScriptEngine.ExecuteCode(wrapperCode, context);
            if (!result.Success)
            {
                PyCivilLog.Warn(
                    "SmartButton",
                    $"__selfinit__ failed for '{component.UniqueId}': {result.FormattedError}",
                    result.Exception);
            }
        }
        catch (Exception ex)
        {
            PyCivilLog.Warn("SmartButton", $"Could not run __selfinit__ for '{component.UniqueId}'.", ex);
        }
    }

    private static IOutputHost CreateOutputHost(string title)
    {
        if (PyCivilApp.IsGuiSession)
            return PyCivilApp.OutputWindows.CreateHost($"pyCivil — {title}", clearOnFirstWrite: true);

        return new HeadlessOutputHost(RibbonIconLoader.IsDarkTheme())
        {
            Title = $"pyCivil — {title}",
        };
    }

    private static ScriptExecutionResult ExecuteAndReport(ScriptExecutionContext context, Document? activeDoc)
    {
        PyCivilLog.Info("Runtime", $"Executing '{context.CommandName}' ({context.ScriptPath})");
        ScriptExecutionResult result = PyCivilApp.ScriptEngine.ExecuteFile(context);
        ReportOutput(result, activeDoc);

        if (!result.Success)
        {
            string errorText = string.IsNullOrWhiteSpace(result.FormattedError)
                ? result.StandardError
                : result.FormattedError;

            PyCivilLog.Error(
                "Runtime",
                $"Script '{context.CommandName}' failed (exit {result.ExitCode}).\n{errorText}",
                result.Exception);

            WriteErrorLine(activeDoc, $"[ERROR] Script '{context.CommandName}' failed (exit {result.ExitCode}):\n{errorText}");
            return result;
        }

        PyCivilLog.Info("Runtime", $"Script '{context.CommandName}' completed in {result.Elapsed.TotalMilliseconds:F1} ms.");
        return result;
    }

    private static void ReportOutput(ScriptExecutionResult result, Document? activeDoc)
    {
        if (string.IsNullOrEmpty(result.StandardOutput))
            return;

        string normalized = result.StandardOutput.Replace("\r\n", "\n").TrimEnd('\n');
        foreach (string line in normalized.Split('\n'))
        {
            if (activeDoc is not null)
                activeDoc.Editor.WriteMessage($"\n{line}");
            else
                PyCivilApp.WriteToEditor(line);
        }
    }

    private static void WriteErrorLine(Document? activeDoc, string message)
    {
        if (activeDoc is not null)
            activeDoc.Editor.WriteMessage($"\n[pyCivil]{message}");
        else
            PyCivilApp.WriteToEditor(message);
    }

    internal static Dictionary<string, object?> BuildHostVariables(
        Document? activeDoc,
        ParsedComponent? component,
        IOutputHost outputHost,
        bool isSelfInit) =>
        new()
        {
            ["__acad_doc__"] = activeDoc,
            ["__db__"] = activeDoc?.Database,
            ["__ed__"] = activeDoc?.Editor,
            ["__civil__"] = TryGetCivilDocument(),
            ["__pycivil_version__"] = PyCivilConstants.GetVersion(),
            ["__bundle__"] = component,
            ["__output__"] = outputHost,
            ["__forms__"] = PyCivilApp.FormsHost,
            ["__selfinit_phase__"] = isSelfInit,
        };

    internal static Dictionary<string, object?> BuildBuiltinVariables(
        IReadOnlyDictionary<string, object?> hostVars) =>
        new()
        {
            ["__acad_doc__"] = hostVars["__acad_doc__"],
            ["__db__"] = hostVars["__db__"],
            ["__ed__"] = hostVars["__ed__"],
            ["__civil__"] = hostVars["__civil__"],
            ["__pycivil_version__"] = hostVars["__pycivil_version__"],
            ["__output__"] = hostVars["__output__"],
            ["__forms__"] = hostVars["__forms__"],
            ["__pycivil_envvars__"] = s_sessionEnvVars,
        };

    internal static IReadOnlyList<Assembly> CollectHostAssemblies()
    {
        var assemblies = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a =>
            {
                string? name = a.GetName().Name;
                return name is not null && HostAssemblyNames.Contains(name);
            })
            .ToList();

        assemblies.Add(typeof(PyCivilLog).Assembly);
        assemblies.Add(typeof(IOutputHost).Assembly);
        assemblies.Add(typeof(System.Windows.Window).Assembly);
        assemblies.Add(typeof(System.Windows.Media.Visual).Assembly);
        assemblies.Add(typeof(System.Windows.DependencyObject).Assembly);
        return assemblies;
    }

    internal static Document? TryGetActiveDocument()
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

    internal static object? TryGetCivilDocument()
    {
        try
        {
            return GetCivilDocumentCore();
        }
        catch
        {
            return null;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static object? GetCivilDocumentCore() => CivilApplication.ActiveDocument;
}
