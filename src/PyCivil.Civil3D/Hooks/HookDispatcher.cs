using Autodesk.AutoCAD.ApplicationServices;
using PyCivil.Civil3D.Execution;
using PyCivil.Civil3D.Ribbon;
using PyCivil.Core.Diagnostics;
using PyCivil.Core.Extensions;
using PyCivil.Runtime;
using PyCivil.UI.Output;

namespace PyCivil.Civil3D.Hooks;

/// <summary>
/// Executes matching hook scripts with re-entrancy protection and per-hook telemetry.
/// </summary>
internal sealed class HookDispatcher
{
    private sealed class HookStats
    {
        public int ExecutionCount;
        public int ErrorCount;
        public string? LastError;
    }

    private readonly Dictionary<string, HookStats> _stats = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _activeHookIds = new(StringComparer.OrdinalIgnoreCase);

    public void ResetStats()
    {
        _stats.Clear();
        _activeHookIds.Clear();
    }

    public void Dispatch(
        IReadOnlyList<ParsedHook> hooks,
        IReadOnlyList<string> libraryPaths,
        IReadOnlyDictionary<string, string> extensionRoots,
        HookEventContext eventContext,
        object? sender,
        object? rawEventArgs,
        Document? document)
    {
        if (hooks.Count == 0)
            return;

        foreach (ParsedHook hook in hooks)
        {
            if (!HookCatalog.Matches(hook, eventContext.EventName, eventContext.Target))
                continue;

            if (!File.Exists(hook.ScriptPath))
            {
                RecordError(hook.UniqueId, $"Hook script not found: '{hook.ScriptPath}'.");
                continue;
            }

            if (!_activeHookIds.Add(hook.UniqueId))
                continue;

            try
            {
                ExecuteSingleHook(hook, libraryPaths, extensionRoots, eventContext, sender, rawEventArgs, document);
            }
            catch (Exception ex)
            {
                RecordError(hook.UniqueId, ex.Message);
                PyCivilLog.Error("Hooks", $"Unhandled error in hook '{hook.UniqueId}'.", ex);
            }
            finally
            {
                _activeHookIds.Remove(hook.UniqueId);
            }
        }
    }

    public HookDiagnosticEntry ToDiagnostic(ParsedHook hook)
    {
        _stats.TryGetValue(hook.UniqueId, out HookStats? stats);
        return new HookDiagnosticEntry(
            hook.UniqueId,
            hook.EventName,
            hook.TargetFilter,
            hook.ExtensionName,
            hook.ScriptPath,
            stats?.ExecutionCount ?? 0,
            stats?.ErrorCount ?? 0,
            stats?.LastError);
    }

    private void ExecuteSingleHook(
        ParsedHook hook,
        IReadOnlyList<string> libraryPaths,
        IReadOnlyDictionary<string, string> extensionRoots,
        HookEventContext eventContext,
        object? sender,
        object? rawEventArgs,
        Document? document)
    {
        HookStats stats = GetOrCreateStats(hook.UniqueId);
        stats.ExecutionCount++;

        Document? effectiveDoc = document ?? ScriptRunner.TryGetActiveDocument();
        IOutputHost outputHost = new HeadlessOutputHost(RibbonIconLoader.IsDarkTheme())
        {
            Title = $"PyCivil Hook — {hook.UniqueId}",
        };

        Dictionary<string, object?> vars = ScriptRunner.BuildHostVariables(
            effectiveDoc,
            component: null,
            outputHost,
            isSelfInit: false);

        vars["__eventargs__"] = eventContext;
        vars["__eventsender__"] = sender;
        vars["__raw_eventargs__"] = rawEventArgs;
        vars["__hook__"] = hook;

        Dictionary<string, object?> builtins = ScriptRunner.BuildBuiltinVariables(vars);
        builtins["__eventargs__"] = eventContext;
        builtins["__eventsender__"] = sender;
        builtins["__raw_eventargs__"] = rawEventArgs;
        builtins["__hook__"] = hook;

        extensionRoots.TryGetValue(hook.ExtensionName, out string? extRoot);

        var context = new ScriptExecutionContext
        {
            ScriptPath = Path.GetFullPath(hook.ScriptPath),
            CommandName = hook.UniqueId,
            CommandUniqueId = hook.UniqueId,
            CommandDirectory = Path.GetDirectoryName(hook.ScriptPath) ?? string.Empty,
            ExtensionRoot = extRoot,
            SearchPaths = libraryPaths,
            IsDebugMode = PyCivilApp.Config.DebugMode,
            PersistentEngine = PyCivilApp.Config.PersistentEngine,
            ReferencedAssemblies = ScriptRunner.CollectHostAssemblies(),
            Variables = vars,
            BuiltinVariables = builtins,
        };

        ScriptExecutionResult result = PyCivilApp.ScriptEngine.ExecuteFile(context);
        if (!string.IsNullOrEmpty(result.StandardOutput))
        {
            string normalized = result.StandardOutput.Replace("\r\n", "\n").TrimEnd('\n');
            foreach (string line in normalized.Split('\n'))
                PyCivilLog.Info("Hooks", $"[{hook.UniqueId}] {line}");
        }

        if (!result.Success)
        {
            string errorText = string.IsNullOrWhiteSpace(result.FormattedError)
                ? result.StandardError
                : result.FormattedError;

            stats.ErrorCount++;
            stats.LastError = errorText;
            PyCivilLog.Error(
                "Hooks",
                $"Hook '{hook.UniqueId}' failed (exit {result.ExitCode}).\n{errorText}",
                result.Exception);
        }
    }

    private HookStats GetOrCreateStats(string uniqueId)
    {
        if (!_stats.TryGetValue(uniqueId, out HookStats? stats))
        {
            stats = new HookStats();
            _stats[uniqueId] = stats;
        }

        return stats;
    }

    private void RecordError(string uniqueId, string message)
    {
        HookStats stats = GetOrCreateStats(uniqueId);
        stats.ErrorCount++;
        stats.LastError = message;
    }
}
