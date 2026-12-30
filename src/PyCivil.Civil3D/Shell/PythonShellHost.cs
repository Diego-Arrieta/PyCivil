using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using Autodesk.AutoCAD.ApplicationServices;
using PyCivil.Civil3D.Execution;
using PyCivil.Civil3D.Ribbon;
using PyCivil.Core;
using PyCivil.Core.Diagnostics;
using PyCivil.Runtime.IronPython;
using PyCivil.UI.Output;
using PyCivil.UI.Shell;

namespace PyCivil.Civil3D.Shell;

/// <summary>
/// Manages PyCivil's singleton non-modal IronPython 3 REPL shell window inside Civil 3D.
/// </summary>
internal static class PythonShellHost
{
    private static PythonShellWindow? s_window;
    private static IronPythonReplSession? s_repl;

    public static void ShowOrFocus()
    {
        if (s_window is not null && s_window.IsLoaded)
        {
            s_window.ApplyVisualTheme(RibbonIconLoader.IsDarkTheme());
            if (s_window.WindowState == WindowState.Minimized)
                s_window.WindowState = WindowState.Normal;
            s_window.Activate();
            return;
        }

        EnsureReplSession();

        string banner = string.Join(
            Environment.NewLine,
            [
                $"{PyCivilConstants.ProductName} v{PyCivilConstants.GetVersion()} — IronPython 3.4.3 Interactive Shell",
                "Variables precargadas: doc, db, ed, civil_doc, __pycivil_version__",
                "Consejo: importa 'from pycivil import civil, output, forms, preflight'",
            ]);

        var window = new PythonShellWindow(
            executeCallback: Execute,
            resetCallback: Reset,
            completionCallback: GetCompletions,
            darkTheme: RibbonIconLoader.IsDarkTheme(),
            banner: banner);

        TryAttachOwner(window);
        window.Closed += (_, _) => s_window = null;

        s_window = window;
        window.Show();
    }

    public static void Close()
    {
        try
        {
            s_window?.Close();
        }
        catch
        {
            // Ignore shutdown errors.
        }
        finally
        {
            s_window = null;
        }

        s_repl?.Dispose();
        s_repl = null;
    }

    private static void EnsureReplSession()
    {
        s_repl ??= new IronPythonReplSession(
            pyCivilLibPath: PyCivilApp.ScriptEngine.PyCivilLibPath,
            stdLibPath: PyCivilApp.ScriptEngine.StdLibPath,
            extraSearchPaths: PyCivilApp.Session.CurrentDiscovery.LibraryPaths,
            referencedAssemblies: ScriptRunner.CollectHostAssemblies());
    }

    private static ShellExecutionResult Execute(string code)
    {
        EnsureReplSession();
        RefreshContext();

        ReplExecutionResult result = s_repl!.Execute(code);
        return new ShellExecutionResult(result.Success, result.Output, result.Error);
    }

    private static IReadOnlyList<string> GetCompletions(string prefix)
    {
        EnsureReplSession();
        RefreshContext();
        return s_repl!.GetCompletions(prefix);
    }

    private static void Reset()
    {
        s_repl?.Reset();
        RefreshContext();
        PyCivilLog.Info("Shell", "Python Shell REPL session reset.");
    }

    private static void RefreshContext()
    {
        if (s_repl is null)
            return;

        s_repl.UpdateSearchPaths(PyCivilApp.Session.CurrentDiscovery.LibraryPaths);

        Document? doc = ScriptRunner.TryGetActiveDocument();
        IOutputHost outputHost = PyCivilApp.IsGuiSession
            ? PyCivilApp.OutputWindows.CreateHost("PyCivil Shell Output", clearOnFirstWrite: false)
            : new HeadlessOutputHost(RibbonIconLoader.IsDarkTheme());

        Dictionary<string, object?> hostVars = ScriptRunner.BuildHostVariables(
            doc,
            component: null,
            outputHost,
            isSelfInit: false);

        hostVars["doc"] = doc;
        hostVars["db"] = doc?.Database;
        hostVars["ed"] = doc?.Editor;
        hostVars["civil_doc"] = hostVars["__civil__"];

        Dictionary<string, object?> builtins = ScriptRunner.BuildBuiltinVariables(hostVars);
        s_repl.RefreshHostVariables(hostVars, builtins);
    }

    private static void TryAttachOwner(Window window)
    {
        try
        {
            IntPtr handle = Process.GetCurrentProcess().MainWindowHandle;
            if (handle != IntPtr.Zero)
            {
                new WindowInteropHelper(window).Owner = handle;
                window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
        }
        catch
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
    }
}
