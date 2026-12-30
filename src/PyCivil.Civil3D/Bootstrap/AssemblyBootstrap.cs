using System.Reflection;
using System.Runtime.Loader;

namespace PyCivil.Civil3D.Bootstrap;

/// <summary>
/// Deterministic managed assembly resolver for pyCivil inside AutoCAD / Civil 3D 2026 (.NET 10).
/// Probes <see cref="AssemblyDependencyResolver"/>, the plugin directory, and <c>lib\</c> while
/// explicitly refusing to resolve Autodesk host assemblies.
/// </summary>
internal static class AssemblyBootstrap
{
    private static readonly HashSet<string> HostAssemblyDenylist = new(StringComparer.OrdinalIgnoreCase)
    {
        "acmgd",
        "acdbmgd",
        "accoremgd",
        "acdbmgdbrep",
        "AeccDbMgd",
        "AeccUiMgd",
        "AeccPressurePipesMgd",
        "AdWindows",
        "AcWindows",
        "AdUIMgd",
        "AeciMgdApi64",
    };

    private static readonly string[] DiagnosticPrefixes =
    [
        "PyCivil",
        "IronPython",
        "Microsoft.Scripting",
        "Microsoft.Dynamic",
        "YamlDotNet",
        "Markdig",
        "Microsoft.Web.WebView2",
    ];

    private static readonly List<AssemblyLoadContext> s_hookedContexts = [];
    private static readonly List<string> s_notes = [];
    private static readonly object s_sync = new();

    private static AssemblyDependencyResolver? s_resolver;
    private static AssemblyLoadContext? s_pluginContext;
    private static bool s_installed;
    private static int s_resolveCount;

    public static void Install()
    {
        lock (s_sync)
        {
            if (s_installed)
                return;

            s_installed = true;
            s_pluginContext = AssemblyLoadContext.GetLoadContext(typeof(PyCivilApp).Assembly);
            s_resolver = TryCreateDependencyResolver();

            if (s_pluginContext is not null)
                HookContext(s_pluginContext);

            HookContext(AssemblyLoadContext.Default);
            AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;

            s_notes.Add($"Installed in ALC '{ContextName(s_pluginContext)}'; deps.json resolver={(s_resolver is not null ? "created" : "none")}");
        }
    }

    public static void Uninstall()
    {
        lock (s_sync)
        {
            if (!s_installed)
                return;

            foreach (AssemblyLoadContext context in s_hookedContexts)
            {
                try
                {
                    context.Resolving -= OnResolving;
                }
                catch
                {
                    // Context may already be unloading.
                }
            }

            s_hookedContexts.Clear();
            AppDomain.CurrentDomain.AssemblyResolve -= OnAssemblyResolve;
            s_installed = false;
        }
    }

    public static IReadOnlyList<string> Diagnostics()
    {
        var lines = new List<string>();
        string location = typeof(PyCivilApp).Assembly.Location;
        string? folder = PluginFolder();
        string depsJsonPath = folder is null ? string.Empty : Path.Combine(folder, "PyCivil.Civil3D.deps.json");

        lines.Add($"Plugin folder   : {folder ?? "(unavailable)"}");
        lines.Add($"Plugin assembly : {(string.IsNullOrEmpty(location) ? "(no location)" : location)}");
        lines.Add($"deps.json       : {(folder is not null && File.Exists(depsJsonPath) ? "found next to plugin" : "not present")}");
        lines.Add($"Dep. resolver   : {(s_resolver is not null ? "created" : "not created")}");

        lock (s_sync)
        {
            lines.Add($"Installed       : {s_installed}; hooked ALCs: {s_hookedContexts.Count}; resolves served: {s_resolveCount}");
        }

        lines.Add("Loaded pyCivil & runtime assemblies:");
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies()
                     .Where(a =>
                     {
                         string? name = a.GetName().Name;
                         return name is not null &&
                             DiagnosticPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
                     })
                     .OrderBy(a => a.GetName().Name, StringComparer.OrdinalIgnoreCase))
        {
            AssemblyLoadContext? alc = AssemblyLoadContext.GetLoadContext(assembly);
            lines.Add($"  - {assembly.GetName().Name} v{assembly.GetName().Version} | ALC '{ContextName(alc)}'");
        }

        lines.Add("Active AssemblyLoadContexts:");
        foreach (AssemblyLoadContext alc in AssemblyLoadContext.All)
        {
            bool isPlugin = ReferenceEquals(alc, s_pluginContext);
            bool isDefault = ReferenceEquals(alc, AssemblyLoadContext.Default);
            lines.Add(
                $"  - '{ContextName(alc)}'" +
                (isDefault ? " [default]" : string.Empty) +
                (isPlugin ? " [plugin]" : string.Empty) +
                $" ({alc.Assemblies.Count()} assemblies)");
        }

        lock (s_sync)
        {
            if (s_notes.Count > 0)
            {
                lines.Add("Resolver notes:");
                foreach (string note in s_notes)
                    lines.Add($"  * {note}");
            }
        }

        return lines;
    }

    private static void HookContext(AssemblyLoadContext context)
    {
        if (s_hookedContexts.Contains(context))
            return;

        s_hookedContexts.Add(context);
        context.Resolving += OnResolving;
    }

    private static Assembly? OnResolving(AssemblyLoadContext context, AssemblyName name)
    {
        string? simpleName = name.Name;
        if (string.IsNullOrEmpty(simpleName) || HostAssemblyDenylist.Contains(simpleName))
            return null;

        string? resolvedPath = ProbeAssemblyPath(simpleName);
        if (resolvedPath is null)
            return null;

        try
        {
            Assembly assembly = context.LoadFromAssemblyPath(resolvedPath);
            RecordResolve(simpleName, resolvedPath, context);
            return assembly;
        }
        catch (Exception ex)
        {
            RecordNote($"Failed loading '{simpleName}' from '{resolvedPath}' into '{ContextName(context)}': {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    private static Assembly? OnAssemblyResolve(object? sender, ResolveEventArgs args)
    {
        string simpleName;
        try
        {
            simpleName = new AssemblyName(args.Name).Name ?? string.Empty;
        }
        catch
        {
            return null;
        }

        if (string.IsNullOrEmpty(simpleName) || HostAssemblyDenylist.Contains(simpleName))
            return null;

        string? resolvedPath = ProbeAssemblyPath(simpleName);
        if (resolvedPath is null)
            return null;

        AssemblyLoadContext targetContext = s_pluginContext ?? AssemblyLoadContext.Default;
        try
        {
            Assembly assembly = targetContext.LoadFromAssemblyPath(resolvedPath);
            RecordResolve(simpleName, resolvedPath, targetContext);
            return assembly;
        }
        catch (Exception ex)
        {
            RecordNote($"AppDomain resolve failed for '{simpleName}' from '{resolvedPath}': {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    private static string? ProbeAssemblyPath(string simpleName)
    {
        try
        {
            string? path = s_resolver?.ResolveAssemblyToPath(new AssemblyName(simpleName));
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
                return path;
        }
        catch
        {
            // Fall through to local folder probing.
        }

        string? folder = PluginFolder();
        if (folder is null)
            return null;

        string directCandidate = Path.Combine(folder, simpleName + ".dll");
        if (File.Exists(directCandidate))
            return directCandidate;

        string libCandidate = Path.Combine(folder, "lib", simpleName + ".dll");
        return File.Exists(libCandidate) ? libCandidate : null;
    }

    private static AssemblyDependencyResolver? TryCreateDependencyResolver()
    {
        try
        {
            string location = typeof(PyCivilApp).Assembly.Location;
            return string.IsNullOrEmpty(location) ? null : new AssemblyDependencyResolver(location);
        }
        catch
        {
            return null;
        }
    }

    private static string? PluginFolder()
    {
        string location = typeof(PyCivilApp).Assembly.Location;
        string? folder = string.IsNullOrEmpty(location) ? null : Path.GetDirectoryName(location);
        return !string.IsNullOrEmpty(folder) && Directory.Exists(folder) ? folder : null;
    }

    private static void RecordResolve(string simpleName, string path, AssemblyLoadContext context)
    {
        lock (s_sync)
        {
            s_resolveCount++;
            s_notes.Add($"Resolved '{simpleName}' -> '{path}' into ALC '{ContextName(context)}'");
        }
    }

    private static void RecordNote(string message)
    {
        lock (s_sync)
        {
            s_notes.Add(message);
        }
    }

    private static string ContextName(AssemblyLoadContext? context) =>
        context is null ? "(none)" : context.Name ?? context.GetType().Name;
}
