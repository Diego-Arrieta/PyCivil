using System.Diagnostics;
using System.Reflection;
using System.Text;
using IronPython.Compiler;
using IronPython.Hosting;
using IronPython.Runtime;
using IronPython.Runtime.Exceptions;
using Microsoft.Scripting;
using Microsoft.Scripting.Hosting;
using DlrScriptEngine = Microsoft.Scripting.Hosting.ScriptEngine;

namespace PyCivil.Runtime.IronPython;

/// <summary>
/// Embedded IronPython 3.4.3 implementation of <see cref="IScriptEngine"/>.
/// </summary>
public sealed class IronPythonEngine : IScriptEngine, IDisposable
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly object _executionSync = new();
    private readonly ScriptEngineManager _engineManager = new();
    private readonly IronPythonEngineOptions _options;

    /// <summary>
    /// Initializes a new instance of <see cref="IronPythonEngine"/>.
    /// </summary>
    public IronPythonEngine(IronPythonEngineOptions? options = null)
    {
        _options = options ?? new IronPythonEngineOptions();
        StdLibPath = ResolveStdLibPath(_options.StdLibPath);
        PyCivilLibPath = ResolvePyCivilLibPath(_options.PyCivilLibPath);
    }

    /// <inheritdoc />
    public string EngineName => "IronPython 3.4.3";

    /// <summary>Resolved path to the IronPython standard library (<c>.zip</c> or directory), if found.</summary>
    public string? StdLibPath { get; }

    /// <summary>Resolved path to the <c>pycivillib</c> directory, if found.</summary>
    public string? PyCivilLibPath { get; }

    /// <summary>Number of currently cached engine instances.</summary>
    public int CachedEngineCount => _engineManager.CachedEngineCount;

    /// <summary>Evicts all cached IronPython engines.</summary>
    public void ClearCache() => _engineManager.ClearAll();

    /// <inheritdoc />
    public ScriptExecutionResult ExecuteFile(ScriptExecutionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (string.IsNullOrWhiteSpace(context.ScriptPath) || !File.Exists(context.ScriptPath))
        {
            string message = $"Script file not found: '{context.ScriptPath}'";
            context.OnStandardError?.Invoke(message + Environment.NewLine);
            return new ScriptExecutionResult
            {
                Success = false,
                ExitCode = 10,
                StandardError = message,
                FormattedError = message,
            };
        }

        return ExecuteCore(
            context,
            sourceFactory: engine =>
                engine.CreateScriptSourceFromFile(context.ScriptPath, Utf8NoBom, SourceCodeKind.File));
    }

    /// <inheritdoc />
    public ScriptExecutionResult ExecuteCode(string code, ScriptExecutionContext context)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(context);

        return ExecuteCore(
            context,
            sourceFactory: engine =>
                engine.CreateScriptSourceFromString(code, context.ScriptPath, SourceCodeKind.File));
    }

    /// <inheritdoc />
    public void Dispose() => ClearCache();

    private ScriptExecutionResult ExecuteCore(
        ScriptExecutionContext context,
        Func<DlrScriptEngine, ScriptSource> sourceFactory)
    {
        var stopwatch = Stopwatch.StartNew();
        bool usePersistent = !context.CleanEngine
            && context.PersistentEngine
            && _options.DefaultPersistentEngine;

        var stdout = new CallbackTextStream(context.OnStandardOutput);
        var stderr = new CallbackTextStream(context.OnStandardError);

        DlrScriptEngine? engine = null;
        ScriptScope? scope = null;
        Dictionary<string, (bool Existed, object? PreviousValue)>? savedBuiltins = null;
        bool shouldShutdownFresh = !usePersistent;

        lock (_executionSync)
        {
            try
            {
                engine = usePersistent
                    ? _engineManager.GetOrCreateEngine(context.FullFrame, context.IsDebugMode)
                    : _engineManager.CreateFreshEngine(context.FullFrame, context.IsDebugMode);

                engine.Runtime.IO.SetOutput(stdout, Utf8NoBom);
                engine.Runtime.IO.SetErrorOutput(stderr, Utf8NoBom);
                engine.Runtime.IO.SetInput(Stream.Null, Utf8NoBom);

                LoadReferencedAssemblies(engine.Runtime, context.ReferencedAssemblies);

                IReadOnlyList<string> searchPaths = ScriptPathBuilder.Build(
                    context,
                    PyCivilLibPath,
                    StdLibPath);
                engine.SetSearchPaths(searchPaths.ToList());

                SetSysArgv(engine, context);

                scope = engine.CreateScope();
                InjectVariables(scope, context);
                savedBuiltins = ApplyBuiltins(engine, context);

                var compilerOptions = (PythonCompilerOptions)engine.GetCompilerOptions(scope);
                compilerOptions.ModuleName = "__main__";
                compilerOptions.Module |= ModuleOptions.Initialize;

                ScriptSource source = sourceFactory(engine);
                var errorListener = new IronPythonErrorListener();
                CompiledCode? compiled = source.Compile(compilerOptions, errorListener);

                if (compiled is null || errorListener.Errors.Count > 0)
                {
                    string compileError = errorListener.Errors.Count > 0
                        ? string.Join(Environment.NewLine, errorListener.Errors)
                        : $"Failed to compile script '{context.ScriptPath}'.";

                    stderr.AppendLine(compileError);
                    stopwatch.Stop();
                    return new ScriptExecutionResult
                    {
                        Success = false,
                        ExitCode = 3,
                        StandardOutput = stdout.GetText(),
                        StandardError = stderr.GetText(),
                        FormattedError = compileError,
                        Elapsed = stopwatch.Elapsed,
                    };
                }

                compiled.Execute(scope);
                stopwatch.Stop();

                return new ScriptExecutionResult
                {
                    Success = true,
                    ExitCode = 0,
                    StandardOutput = stdout.GetText(),
                    StandardError = stderr.GetText(),
                    Elapsed = stopwatch.Elapsed,
                };
            }
            catch (SystemExitException sysExit)
            {
                stopwatch.Stop();
                int exitCode = ResolveExitCode(sysExit, stderr);
                return new ScriptExecutionResult
                {
                    Success = exitCode == 0,
                    ExitCode = exitCode,
                    StandardOutput = stdout.GetText(),
                    StandardError = stderr.GetText(),
                    FormattedError = exitCode == 0 ? string.Empty : stderr.GetText(),
                    Elapsed = stopwatch.Elapsed,
                };
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                string formatted = FormatException(engine, ex);
                stderr.AppendLine(formatted);

                return new ScriptExecutionResult
                {
                    Success = false,
                    ExitCode = 2,
                    StandardOutput = stdout.GetText(),
                    StandardError = stderr.GetText(),
                    FormattedError = formatted,
                    Exception = ex,
                    Elapsed = stopwatch.Elapsed,
                };
            }
            finally
            {
                if (engine is not null)
                {
                    if (savedBuiltins is not null)
                        RestoreBuiltins(engine, savedBuiltins);

                    if (scope is not null && !usePersistent)
                        ClearScopeVariables(scope);

                    try
                    {
                        engine.Runtime.IO.SetOutput(Stream.Null, Utf8NoBom);
                        engine.Runtime.IO.SetErrorOutput(Stream.Null, Utf8NoBom);
                        engine.Runtime.IO.SetInput(Stream.Null, Utf8NoBom);
                    }
                    catch
                    {
                        // Ignore stream reset errors during teardown.
                    }

                    if (shouldShutdownFresh)
                    {
                        try
                        {
                            engine.Runtime.Shutdown();
                        }
                        catch
                        {
                            // Best-effort cleanup of fresh runtime.
                        }
                    }
                }
            }
        }
    }

    private static void LoadReferencedAssemblies(
        ScriptRuntime runtime,
        IReadOnlyList<Assembly> assemblies)
    {
        if (assemblies.Count == 0)
            return;

        foreach (Assembly assembly in assemblies)
        {
            if (assembly is null)
                continue;

            try
            {
                runtime.LoadAssembly(assembly);
            }
            catch
            {
                // Ignore assemblies that are already loaded or cannot be added dynamically.
            }
        }
    }

    private static void SetSysArgv(DlrScriptEngine engine, ScriptExecutionContext context)
    {
        var argv = new PythonList();
        argv.Add(context.ScriptPath);
        foreach (string arg in context.Arguments)
            argv.Add(arg);

        engine.GetSysModule().SetVariable("argv", argv);
    }

    private static void InjectVariables(ScriptScope scope, ScriptExecutionContext context)
    {
        string commandDir = !string.IsNullOrWhiteSpace(context.CommandDirectory)
            ? context.CommandDirectory
            : SafeDirectoryName(context.ScriptPath);

        scope.SetVariable("__file__", context.ScriptPath);
        scope.SetVariable("__name__", "__main__");
        scope.SetVariable("__commandpath__", commandDir);
        scope.SetVariable("__commandname__", context.CommandName);
        scope.SetVariable("__commanduniqueid__", context.CommandUniqueId ?? context.CommandName);
        scope.SetVariable("__extensionpath__", context.ExtensionRoot ?? string.Empty);
        scope.SetVariable("__shiftclick__", context.IsShiftClick);
        scope.SetVariable("__debug__", context.IsDebugMode);
        scope.SetVariable("__pycivil__", true);

        foreach (KeyValuePair<string, object?> entry in context.Variables)
            scope.SetVariable(entry.Key, entry.Value);
    }

    private static Dictionary<string, (bool Existed, object? PreviousValue)> ApplyBuiltins(
        DlrScriptEngine engine,
        ScriptExecutionContext context)
    {
        var saved = new Dictionary<string, (bool, object?)>(StringComparer.Ordinal);
        ScriptScope builtins = engine.GetBuiltinModule();

        string commandDir = !string.IsNullOrWhiteSpace(context.CommandDirectory)
            ? context.CommandDirectory
            : SafeDirectoryName(context.ScriptPath);

        void SetTracked(string name, object? value)
        {
            if (!saved.ContainsKey(name))
            {
                bool existed = builtins.TryGetVariable(name, out object? prev);
                saved[name] = (existed, prev);
            }

            builtins.SetVariable(name, value);
        }

        SetTracked("__commandpath__", commandDir);
        SetTracked("__commandname__", context.CommandName);
        SetTracked("__commanduniqueid__", context.CommandUniqueId ?? context.CommandName);
        SetTracked("__extensionpath__", context.ExtensionRoot ?? string.Empty);
        SetTracked("__shiftclick__", context.IsShiftClick);

        foreach (KeyValuePair<string, object?> entry in context.BuiltinVariables)
            SetTracked(entry.Key, entry.Value);

        return saved;
    }

    private static void RestoreBuiltins(
        DlrScriptEngine engine,
        Dictionary<string, (bool Existed, object? PreviousValue)> saved)
    {
        try
        {
            ScriptScope builtins = engine.GetBuiltinModule();
            foreach (KeyValuePair<string, (bool Existed, object? PreviousValue)> entry in saved)
            {
                if (entry.Value.Existed)
                    builtins.SetVariable(entry.Key, entry.Value.PreviousValue);
                else
                    builtins.RemoveVariable(entry.Key);
            }
        }
        catch
        {
            // Best-effort builtin restoration.
        }
    }

    private static void ClearScopeVariables(ScriptScope scope)
    {
        try
        {
            foreach (string name in scope.GetVariableNames().ToList())
            {
                if (!name.StartsWith("__", StringComparison.Ordinal))
                    scope.RemoveVariable(name);
            }
        }
        catch
        {
            // Scope cleanup is best-effort only.
        }
    }

    private static int ResolveExitCode(SystemExitException sysExit, CallbackTextStream stderr)
    {
        int code = sysExit.GetExitCode(out object? otherCode);
        if (otherCode is string message && !string.IsNullOrEmpty(message))
        {
            stderr.AppendLine(message);
            return code == 0 ? 1 : code;
        }

        return code;
    }

    private static string FormatException(DlrScriptEngine? engine, Exception ex)
    {
        string? pythonTraceback = null;
        if (engine is not null)
        {
            try
            {
                pythonTraceback = engine.GetService<ExceptionOperations>()?.FormatException(ex);
            }
            catch
            {
                // Fall back to CLR exception string below.
            }
        }

        string clrSummary = $"{ex.GetType().FullName}: {ex.Message}";
        return string.IsNullOrWhiteSpace(pythonTraceback)
            ? clrSummary
            : $"{pythonTraceback.TrimEnd()}{Environment.NewLine}[CLR] {clrSummary}";
    }

    private static string? ResolveStdLibPath(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured))
            return File.Exists(configured) || Directory.Exists(configured) ? Path.GetFullPath(configured) : null;

        string? baseDir = GetRuntimeDirectory();
        if (baseDir is null)
            return null;

        string? parentDir = Path.GetDirectoryName(baseDir);
        string[] candidates =
        [
            Path.Combine(baseDir, "lib", "ironpython-stdlib.zip"),
            Path.Combine(baseDir, "ironpython-stdlib.zip"),
            Path.Combine(baseDir, "lib", "stdlib"),
            Path.Combine(baseDir, "Lib"),
            parentDir is not null ? Path.Combine(parentDir, "lib", "ironpython-stdlib.zip") : string.Empty,
            parentDir is not null ? Path.Combine(parentDir, "lib", "stdlib") : string.Empty,
            parentDir is not null ? Path.Combine(parentDir, "lib") : string.Empty,
        ];

        return candidates.FirstOrDefault(path =>
            !string.IsNullOrEmpty(path) && (File.Exists(path) || Directory.Exists(path)));
    }

    private static string? ResolvePyCivilLibPath(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured))
            return Directory.Exists(configured) ? Path.GetFullPath(configured) : null;

        string? baseDir = GetRuntimeDirectory();
        if (baseDir is null)
            return null;

        string? parentDir = Path.GetDirectoryName(baseDir);
        string[] candidates =
        [
            Path.Combine(baseDir, "pycivillib"),
            parentDir is not null ? Path.Combine(parentDir, "pycivillib") : string.Empty,
        ];

        return candidates.FirstOrDefault(path => !string.IsNullOrEmpty(path) && Directory.Exists(path));
    }

    private static string? GetRuntimeDirectory()
    {
        string location = typeof(IronPythonEngine).Assembly.Location;
        string? dir = string.IsNullOrEmpty(location) ? AppContext.BaseDirectory : Path.GetDirectoryName(location);
        return !string.IsNullOrEmpty(dir) && Directory.Exists(dir) ? dir : null;
    }

    private static string SafeDirectoryName(string path)
    {
        try
        {
            return Path.GetDirectoryName(path) ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }
}
