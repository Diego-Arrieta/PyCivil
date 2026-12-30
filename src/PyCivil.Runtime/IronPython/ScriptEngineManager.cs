using System.Text;
using IronPython.Hosting;
using Microsoft.Scripting.Hosting;
using DlrScriptEngine = Microsoft.Scripting.Hosting.ScriptEngine;

namespace PyCivil.Runtime.IronPython;

/// <summary>
/// Thread-safe cache and factory for embedded IronPython 3 <see cref="DlrScriptEngine"/> instances.
/// </summary>
public sealed class ScriptEngineManager
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly object _sync = new();
    private readonly Dictionary<(bool FullFrame, bool DebugMode), DlrScriptEngine> _cache = [];

    /// <summary>Number of currently cached engine instances.</summary>
    public int CachedEngineCount
    {
        get
        {
            lock (_sync)
            {
                return _cache.Count;
            }
        }
    }

    /// <summary>
    /// Gets a cached engine matching the requested flags, creating one if absent.
    /// </summary>
    public DlrScriptEngine GetOrCreateEngine(bool fullFrame, bool debugMode)
    {
        var key = (fullFrame, debugMode);
        lock (_sync)
        {
            if (_cache.TryGetValue(key, out DlrScriptEngine? existing))
                return existing;

            DlrScriptEngine created = CreateEngineWithUtf8Streams(fullFrame, debugMode);
            _cache[key] = created;
            return created;
        }
    }

    /// <summary>
    /// Creates an uncached, isolated IronPython 3 engine instance.
    /// </summary>
    public DlrScriptEngine CreateFreshEngine(bool fullFrame, bool debugMode) =>
        CreateEngineWithUtf8Streams(fullFrame, debugMode);

    /// <summary>
    /// Evicts all cached engines (used on <c>PYCIVILRELOAD</c> and host shutdown).
    /// </summary>
    public void ClearAll()
    {
        List<DlrScriptEngine> evicted;
        lock (_sync)
        {
            evicted = [.. _cache.Values];
            _cache.Clear();
        }

        foreach (DlrScriptEngine engine in evicted)
        {
            try
            {
                engine.Runtime.Shutdown();
            }
            catch
            {
                // Best-effort cleanup during reload/shutdown.
            }
        }
    }

    /// <summary>
    /// Creates an IronPython 3 engine with UTF-8 streams already attached to its runtime.
    /// </summary>
    /// <remarks>
    /// IronPython 3 binds <c>sys.stdout</c>/<c>sys.stderr</c> encodings when the engine is first
    /// constructed. Inside GUI processes without a console (such as <c>acad.exe</c>), the default
    /// console code page is 0 (<c>codepage___0</c>), causing <c>print()</c> to throw unless UTF-8
    /// streams are configured before calling <see cref="Python.GetEngine(ScriptRuntime)"/>.
    /// </remarks>
    private static DlrScriptEngine CreateEngineWithUtf8Streams(bool fullFrame, bool debugMode)
    {
        var options = new Dictionary<string, object>();
        if (fullFrame)
        {
            options["Frames"] = true;
            options["FullFrames"] = true;
        }

        if (debugMode)
            options["Debug"] = true;

        ScriptRuntime runtime = Python.CreateRuntime(options);
        runtime.IO.SetOutput(Stream.Null, Utf8NoBom);
        runtime.IO.SetErrorOutput(Stream.Null, Utf8NoBom);
        runtime.IO.SetInput(Stream.Null, Utf8NoBom);
        return Python.GetEngine(runtime);
    }
}
