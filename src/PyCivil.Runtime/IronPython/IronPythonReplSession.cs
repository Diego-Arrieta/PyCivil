using System.Diagnostics;
using System.Reflection;
using System.Text;
using IronPython.Hosting;
using Microsoft.Scripting;
using Microsoft.Scripting.Hosting;
using DlrScriptEngine = Microsoft.Scripting.Hosting.ScriptEngine;

namespace PyCivil.Runtime.IronPython;

/// <summary>
/// Result returned by a single interactive REPL evaluation in <see cref="IronPythonReplSession"/>.
/// </summary>
/// <param name="Success">True when evaluation completed without syntax or runtime errors.</param>
/// <param name="Output">Captured stdout plus formatted expression <c>repr()</c>, if any.</param>
/// <param name="Error">Captured stderr and formatted Python traceback on failure.</param>
/// <param name="Elapsed">Wall-clock duration of the evaluation.</param>
public sealed record ReplExecutionResult(
    bool Success,
    string Output,
    string Error,
    TimeSpan Elapsed);

/// <summary>
/// Persistent interactive IronPython 3.4.3 REPL session for pyCivil's Python Shell.
/// </summary>
public sealed class IronPythonReplSession : IDisposable
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly object _sync = new();
    private readonly string? _pyCivilLibPath;
    private readonly string? _stdLibPath;
    private readonly List<string> _extraSearchPaths;
    private readonly List<Assembly> _referencedAssemblies;
    private readonly Dictionary<string, object?> _pendingVariables = new(StringComparer.Ordinal);
    private readonly Dictionary<string, object?> _pendingBuiltins = new(StringComparer.Ordinal);

    private DlrScriptEngine? _engine;
    private ScriptScope? _scope;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of <see cref="IronPythonReplSession"/>.
    /// </summary>
    public IronPythonReplSession(
        string? pyCivilLibPath = null,
        string? stdLibPath = null,
        IReadOnlyList<string>? extraSearchPaths = null,
        IReadOnlyList<Assembly>? referencedAssemblies = null)
    {
        _pyCivilLibPath = ResolvePyCivilLibPath(pyCivilLibPath);
        _stdLibPath = ResolveStdLibPath(stdLibPath);
        _extraSearchPaths = extraSearchPaths is null ? [] : [.. extraSearchPaths];
        _referencedAssemblies = referencedAssemblies is null ? [] : [.. referencedAssemblies];
    }

    /// <summary>True when the underlying IronPython runtime has been initialized.</summary>
    public bool IsInitialized
    {
        get
        {
            lock (_sync)
            {
                return _engine is not null && _scope is not null;
            }
        }
    }

    /// <summary>
    /// Updates host search paths appended after <c>pycivillib</c> and stdlib.
    /// </summary>
    public void UpdateSearchPaths(IReadOnlyList<string>? extraSearchPaths)
    {
        lock (_sync)
        {
            _extraSearchPaths.Clear();
            if (extraSearchPaths is not null)
                _extraSearchPaths.AddRange(extraSearchPaths);

            if (_engine is not null)
                _engine.SetSearchPaths(BuildSearchPaths());
        }
    }

    /// <summary>
    /// Refreshes scope globals and Python builtin variables exposed inside the REPL.
    /// </summary>
    public void RefreshHostVariables(
        IReadOnlyDictionary<string, object?> variables,
        IReadOnlyDictionary<string, object?>? builtins = null)
    {
        ArgumentNullException.ThrowIfNull(variables);

        lock (_sync)
        {
            foreach (KeyValuePair<string, object?> kvp in variables)
                _pendingVariables[kvp.Key] = kvp.Value;

            if (builtins is not null)
            {
                foreach (KeyValuePair<string, object?> kvp in builtins)
                    _pendingBuiltins[kvp.Key] = kvp.Value;
            }

            if (_engine is not null && _scope is not null)
                ApplyVariablesAndBuiltins(_engine, _scope);
        }
    }

    /// <summary>
    /// Evaluates a single-line expression or multi-line statement block inside the persistent scope.
    /// </summary>
    public ReplExecutionResult Execute(string code)
    {
        if (string.IsNullOrWhiteSpace(code))
            return new ReplExecutionResult(true, string.Empty, string.Empty, TimeSpan.Zero);

        var stopwatch = Stopwatch.StartNew();
        var stdout = new CallbackTextStream();
        var stderr = new CallbackTextStream();

        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            try
            {
                EnsureInitialized();
                DlrScriptEngine engine = _engine!;
                ScriptScope scope = _scope!;

                engine.Runtime.IO.SetOutput(stdout, Utf8NoBom);
                engine.Runtime.IO.SetErrorOutput(stderr, Utf8NoBom);
                engine.Runtime.IO.SetInput(Stream.Null, Utf8NoBom);

                string trimmed = code.Trim();
                bool singleLine = !trimmed.Contains('\n') && !trimmed.Contains('\r');

                if (singleLine && TryEvaluateExpression(engine, scope, trimmed, out object? value))
                {
                    if (value is not null)
                    {
                        string reprText = FormatRepr(engine, value);
                        stdout.AppendLine(reprText);
                    }
                }
                else
                {
                    ScriptSource source = engine.CreateScriptSourceFromString(
                        code,
                        "<pycivil-shell>",
                        SourceCodeKind.Statements);
                    var errorListener = new IronPythonErrorListener();
                    CompiledCode? compiled = source.Compile(errorListener);
                    if (compiled is null || errorListener.Errors.Count > 0)
                    {
                        string syntaxErr = errorListener.Errors.Count > 0
                            ? string.Join(Environment.NewLine, errorListener.Errors)
                            : "Syntax error.";
                        stderr.AppendLine(syntaxErr);
                        stopwatch.Stop();
                        return new ReplExecutionResult(false, stdout.GetText(), stderr.GetText(), stopwatch.Elapsed);
                    }

                    compiled.Execute(scope);
                }

                stopwatch.Stop();
                return new ReplExecutionResult(true, stdout.GetText(), stderr.GetText(), stopwatch.Elapsed);
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                string formatted = FormatException(ex);
                if (!string.IsNullOrWhiteSpace(formatted))
                    stderr.AppendLine(formatted);

                return new ReplExecutionResult(false, stdout.GetText(), stderr.GetText(), stopwatch.Elapsed);
            }
            finally
            {
                if (_engine is not null)
                {
                    _engine.Runtime.IO.SetOutput(Stream.Null, Utf8NoBom);
                    _engine.Runtime.IO.SetErrorOutput(Stream.Null, Utf8NoBom);
                }
            }
        }
    }

    /// <summary>
    /// Computes basic auto-completions using Python <c>dir()</c> for the trailing token or dotted path.
    /// </summary>
    public IReadOnlyList<string> GetCompletions(string prefix)
    {
        lock (_sync)
        {
            if (_disposed)
                return [];

            EnsureInitialized();
            DlrScriptEngine engine = _engine!;
            ScriptScope scope = _scope!;

            string token = ExtractCompletionToken(prefix);
            int lastDot = token.LastIndexOf('.');

            try
            {
                string expr;
                string filter;

                if (lastDot < 0)
                {
                    expr = "sorted(set(list(globals().keys()) + dir(__builtins__)))";
                    filter = token;
                }
                else
                {
                    string target = token[..lastDot];
                    filter = token[(lastDot + 1)..];
                    if (string.IsNullOrWhiteSpace(target))
                        return [];

                    expr = $"sorted(dir({target}))";
                }

                object? raw = engine.Execute(expr, scope);
                if (raw is not System.Collections.IEnumerable enumerable)
                    return [];

                bool includePrivate = filter.StartsWith("__", StringComparison.Ordinal);
                var matches = new List<string>();
                foreach (object? item in enumerable)
                {
                    string? name = item?.ToString();
                    if (string.IsNullOrEmpty(name))
                        continue;

                    if (!includePrivate && name.StartsWith("__", StringComparison.Ordinal))
                        continue;

                    if (string.IsNullOrEmpty(filter) ||
                        name.StartsWith(filter, StringComparison.OrdinalIgnoreCase))
                    {
                        matches.Add(name);
                    }
                }

                return matches;
            }
            catch
            {
                return [];
            }
        }
    }

    /// <summary>
    /// Disposes the active runtime and scope so the next execution starts from a clean state.
    /// </summary>
    public void Reset()
    {
        lock (_sync)
        {
            ShutdownCurrentEngine();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
                return;

            _disposed = true;
            ShutdownCurrentEngine();
        }
    }

    private void EnsureInitialized()
    {
        if (_engine is not null && _scope is not null)
            return;

        // Attach UTF-8 streams before calling Python.GetEngine to avoid codepage___0 in GUI hosts.
        ScriptRuntime runtime = Python.CreateRuntime();
        runtime.IO.SetOutput(Stream.Null, Utf8NoBom);
        runtime.IO.SetErrorOutput(Stream.Null, Utf8NoBom);
        runtime.IO.SetInput(Stream.Null, Utf8NoBom);

        DlrScriptEngine engine = Python.GetEngine(runtime);

        foreach (Assembly assembly in _referencedAssemblies)
        {
            try
            {
                runtime.LoadAssembly(assembly);
            }
            catch
            {
                // Ignore assemblies that cannot be loaded into DLR.
            }
        }

        engine.SetSearchPaths(BuildSearchPaths());
        ScriptScope scope = engine.CreateScope();

        _engine = engine;
        _scope = scope;
        ApplyVariablesAndBuiltins(engine, scope);
    }

    private void ApplyVariablesAndBuiltins(DlrScriptEngine engine, ScriptScope scope)
    {
        foreach (KeyValuePair<string, object?> kvp in _pendingVariables)
            scope.SetVariable(kvp.Key, kvp.Value);

        ScriptScope builtins = engine.GetBuiltinModule();
        foreach (KeyValuePair<string, object?> kvp in _pendingBuiltins)
            builtins.SetVariable(kvp.Key, kvp.Value);
    }

    private List<string> BuildSearchPaths()
    {
        var paths = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddIfValid(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;

            string full = Path.GetFullPath(path);
            if (seen.Add(full) && (Directory.Exists(full) || File.Exists(full)))
                paths.Add(full);
        }

        AddIfValid(_pyCivilLibPath);
        AddIfValid(_stdLibPath);
        foreach (string extra in _extraSearchPaths)
            AddIfValid(extra);

        return paths;
    }

    private static bool TryEvaluateExpression(
        DlrScriptEngine engine,
        ScriptScope scope,
        string code,
        out object? value)
    {
        value = null;
        ScriptSource exprSource = engine.CreateScriptSourceFromString(
            code,
            "<pycivil-shell>",
            SourceCodeKind.Expression);
        var listener = new IronPythonErrorListener();
        CompiledCode? compiled = exprSource.Compile(listener);
        if (compiled is null || listener.Errors.Count > 0)
            return false;

        value = compiled.Execute(scope);
        return true;
    }

    private static string FormatRepr(DlrScriptEngine engine, object value)
    {
        try
        {
            ScriptScope temp = engine.CreateScope();
            temp.SetVariable("__val__", value);
            object? result = engine.Execute("repr(__val__)", temp);
            return result?.ToString() ?? value.ToString() ?? string.Empty;
        }
        catch
        {
            return value.ToString() ?? string.Empty;
        }
    }

    private string FormatException(Exception ex)
    {
        try
        {
            if (_engine is not null)
            {
                ExceptionOperations? ops = _engine.GetService<ExceptionOperations>();
                if (ops is not null)
                    return ops.FormatException(ex);
            }
        }
        catch
        {
            // Fall back to CLR message.
        }

        return ex.Message;
    }

    private void ShutdownCurrentEngine()
    {
        if (_engine is not null)
        {
            try
            {
                _engine.Runtime.Shutdown();
            }
            catch
            {
                // Best-effort cleanup.
            }
        }

        _engine = null;
        _scope = null;
    }

    private static string ExtractCompletionToken(string prefix)
    {
        if (string.IsNullOrEmpty(prefix))
            return string.Empty;

        int end = prefix.Length;
        int start = end;
        while (start > 0)
        {
            char c = prefix[start - 1];
            if (char.IsLetterOrDigit(c) || c is '_' or '.')
                start--;
            else
                break;
        }

        return prefix[start..end];
    }

    private static string? ResolveStdLibPath(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured))
            return configured;

        string baseDir = Path.GetDirectoryName(typeof(IronPythonReplSession).Assembly.Location) ?? AppContext.BaseDirectory;
        string? parentDir = Path.GetDirectoryName(baseDir);
        string[] candidates =
        [
            Path.Combine(baseDir, "lib", "ironpython-stdlib.zip"),
            Path.Combine(baseDir, "lib"),
            parentDir is not null ? Path.Combine(parentDir, "lib", "ironpython-stdlib.zip") : string.Empty,
            parentDir is not null ? Path.Combine(parentDir, "lib") : string.Empty,
        ];

        return candidates.FirstOrDefault(p => !string.IsNullOrEmpty(p) && (File.Exists(p) || Directory.Exists(p)));
    }

    private static string? ResolvePyCivilLibPath(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured))
            return configured;

        string baseDir = Path.GetDirectoryName(typeof(IronPythonReplSession).Assembly.Location) ?? AppContext.BaseDirectory;
        string direct = Path.Combine(baseDir, "pycivillib");
        if (Directory.Exists(direct))
            return direct;

        string? dir = baseDir;
        for (int i = 0; i < 6 && !string.IsNullOrEmpty(dir); i++)
        {
            string probe = Path.Combine(dir, "pycivillib");
            if (Directory.Exists(probe))
                return probe;

            dir = Path.GetDirectoryName(dir);
        }

        return null;
    }
}
