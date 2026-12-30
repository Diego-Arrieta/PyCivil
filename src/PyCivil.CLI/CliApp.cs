using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;
using Microsoft.Win32;
using PyCivil.Core;
using PyCivil.Core.Config;
using PyCivil.Core.Extensions;
using PyCivil.Core.Updates;

namespace PyCivil.CLI;

/// <summary>
/// Testable implementation of the <c>pycivil</c> command-line interface.
/// </summary>
public sealed class CliApp
{
    private const int DefaultFallbackYear = 2026;
    private readonly TextWriter _stdout;
    private readonly TextWriter _stderr;
    private readonly PyCivilPaths _paths;
    private readonly string _bundleDestination;
    private readonly string? _explicitAcadDir;
    private readonly HttpMessageHandler? _httpHandler;

    public CliApp(
        TextWriter stdout,
        TextWriter stderr,
        PyCivilPaths? paths = null,
        string? bundleDestination = null,
        string? acadDir = null,
        HttpMessageHandler? httpHandler = null)
    {
        _stdout = stdout ?? throw new ArgumentNullException(nameof(stdout));
        _stderr = stderr ?? throw new ArgumentNullException(nameof(stderr));
        _paths = paths ?? new PyCivilPaths();
        _bundleDestination = string.IsNullOrWhiteSpace(bundleDestination)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Autodesk",
                "ApplicationPlugins",
                "PyCivil.bundle")
            : Path.GetFullPath(bundleDestination);
        _explicitAcadDir = string.IsNullOrWhiteSpace(acadDir) ? null : acadDir;
        _httpHandler = httpHandler;
    }

    public int Run(string[] args)
    {
        if (args.Length == 0)
        {
            PrintHelp();
            return 0;
        }

        string cmd = args[0].Trim().ToLowerInvariant();
        string[] rest = args.Length > 1 ? args[1..] : [];

        return cmd switch
        {
            "--version" or "-v" or "version" => PrintVersion(),
            "help" or "--help" or "-h" => PrintHelp(),
            "env" => RunEnv(),
            "doctor" => RunDoctor(),
            "attach" => RunAttach(rest),
            "detach" => RunDetach(),
            "extensions" or "ext" => RunExtensions(rest),
            "update" => RunUpdate(rest),
            "run" => RunScript(rest),
            "mcp" => RunMcpServer(),
            _ => UnknownCommand(args[0]),
        };
    }

    private int PrintVersion()
    {
        _stdout.WriteLine($"pycivil {PyCivilConstants.GetVersion()}");
        return 0;
    }

    private int PrintHelp()
    {
        _stdout.WriteLine($"PyCivil CLI v{PyCivilConstants.GetVersion()} — Civil 3D 2025-2027 automation & management");
        _stdout.WriteLine();
        _stdout.WriteLine("Usage:");
        _stdout.WriteLine("  pycivil --version                        Show version");
        _stdout.WriteLine("  pycivil env                              Show environment and detected paths");
        _stdout.WriteLine("  pycivil doctor                           Validate Civil 3D 2025-2027 & PyCivil installation");
        _stdout.WriteLine("  pycivil attach [--source <bundleDir>]    Install PyCivil.bundle into ApplicationPlugins");
        _stdout.WriteLine("  pycivil detach                           Remove PyCivil.bundle from ApplicationPlugins");
        _stdout.WriteLine("  pycivil extensions list                  List discovered extensions");
        _stdout.WriteLine("  pycivil extensions add <dir>             Add an extra extensions root directory");
        _stdout.WriteLine("  pycivil extensions remove <dir>          Remove an extra extensions root directory");
        _stdout.WriteLine("  pycivil extensions enable <name>         Enable an extension");
        _stdout.WriteLine("  pycivil extensions disable <name>        Disable an extension");
        _stdout.WriteLine("  pycivil extensions install <git-url> [--name <folder>]");
        _stdout.WriteLine("  pycivil extensions update [<name>|--all] Pull Git-based extensions");
        _stdout.WriteLine("  pycivil update [--check]                 Check GitHub Releases for updates");
        _stdout.WriteLine("  pycivil run <script.py> [--dwg <file>] [--year <2025|2026|2027>] [--dll <PyCivil.Civil3D.dll>]");
        _stdout.WriteLine("  pycivil mcp                              Start MCP stdio server (for agy)");
        return 0;
    }

    private int UnknownCommand(string command)
    {
        _stderr.WriteLine($"Unknown command: '{command}'. Run 'pycivil help' for usage.");
        return 2;
    }

    private int RunEnv()
    {
        IReadOnlyList<HostInstallation> hosts = ResolveHosts();
        HostInstallation? primary = hosts.FirstOrDefault();

        _stdout.WriteLine($"PyCivil Version   : {PyCivilConstants.GetVersion()}");
        _stdout.WriteLine($"Target Host       : {PyCivilConstants.TargetHost}");
        _stdout.WriteLine($".NET Runtime      : {RuntimeInformation.FrameworkDescription}");
        _stdout.WriteLine($"User Data Dir     : {_paths.UserDataDirectory}");
        _stdout.WriteLine($"Config File       : {_paths.SettingsFilePath} ({(File.Exists(_paths.SettingsFilePath) ? "exists" : "missing")})");
        _stdout.WriteLine($"Logs Dir          : {_paths.LogsDirectory}");
        _stdout.WriteLine($"User Extensions   : {_paths.UserExtensionsDirectory}");
        _stdout.WriteLine($"Bundle Installed  : {_bundleDestination} ({(Directory.Exists(_bundleDestination) ? "yes" : "no")})");
        if (hosts.Count == 0)
        {
            _stdout.WriteLine("Civil 3D Installs : none found (expected 2025-2027)");
        }
        else
        {
            _stdout.WriteLine($"Civil 3D Installs : {hosts.Count} detected");
            foreach (HostInstallation host in hosts)
            {
                _stdout.WriteLine(
                    $"  - {host.Year} ({host.Series}, {host.BundleSubfolder}): {host.DirectoryPath} [acad={(File.Exists(host.AcadExePath) ? "ok" : "missing")}, accore={(File.Exists(host.AcCoreConsolePath) ? "ok" : "missing")}]");
            }
        }
        if (primary is not null)
            _stdout.WriteLine($"Default Host      : Civil 3D {primary.Year} ({primary.Series})");
        _stdout.WriteLine($"WebView2 Runtime  : {(IsWebView2Installed() ? "detected" : "not detected (WPF fallback active)")}");
        return 0;
    }

    private int RunDoctor()
    {
        int failures = 0;

        void Check(string label, bool ok, bool required, string detail)
        {
            string tag = ok ? "PASS" : (required ? "FAIL" : "WARN");
            if (!ok && required)
                failures++;
            _stdout.WriteLine($"[{tag}] {label}: {detail}");
        }

        IReadOnlyList<HostInstallation> hosts = ResolveHosts();
        HostInstallation? primary = hosts.FirstOrDefault(h => File.Exists(h.AcCoreConsolePath)) ?? hosts.FirstOrDefault();

        string manifestPath = Path.Combine(_bundleDestination, "PackageContents.xml");
        string contentsDir = Path.Combine(_bundleDestination, "Contents");
        string r25Dll = Path.Combine(contentsDir, "R25", "PyCivil.Civil3D.dll");
        string r26Dll = Path.Combine(contentsDir, "R26", "PyCivil.Civil3D.dll");
        string legacyDll = Path.Combine(contentsDir, "PyCivil.Civil3D.dll");
        bool hasAnyDll = File.Exists(r25Dll) || File.Exists(r26Dll) || File.Exists(legacyDll);
        string stdLibZip = Path.Combine(contentsDir, "lib", "ironpython-stdlib.zip");
        string pyCivilLib = Path.Combine(contentsDir, "pycivillib");

        Check("Civil 3D 2025-2027 installation", hosts.Count > 0, required: true,
            hosts.Count > 0 ? string.Join(", ", hosts.Select(h => $"{h.Year} ({h.DirectoryPath})")) : "none found");
        Check("accoreconsole.exe", primary is not null && File.Exists(primary.AcCoreConsolePath), required: true,
            primary?.AcCoreConsolePath ?? "(missing)");
        Check("PyCivil.bundle directory", Directory.Exists(_bundleDestination), required: true, _bundleDestination);
        Check("PackageContents.xml", IsValidPackageXml(manifestPath), required: true, manifestPath);
        Check("PyCivil.Civil3D.dll (R25/R26)", hasAnyDll, required: true,
            $"R25={(File.Exists(r25Dll) ? "ok" : "missing")}, R26={(File.Exists(r26Dll) ? "ok" : "missing")}{(File.Exists(legacyDll) ? ", legacy=ok" : "")}");
        Check("ironpython-stdlib.zip", File.Exists(stdLibZip), required: true, stdLibZip);
        Check("pycivillib directory", Directory.Exists(pyCivilLib), required: true, pyCivilLib);
        Check("pycivil_config.json", File.Exists(_paths.SettingsFilePath), required: false, _paths.SettingsFilePath);
        Check("Logs directory writable", IsDirectoryWritable(_paths.LogsDirectory), required: true, _paths.LogsDirectory);
        Check("WebView2 Runtime", IsWebView2Installed(), required: false, "Optional (pure-WPF fallback available)");

        _stdout.WriteLine(failures == 0
            ? "Doctor completed with 0 failure(s)."
            : $"Doctor completed with {failures} failure(s).");

        return failures == 0 ? 0 : 1;
    }

    private int RunAttach(string[] args)
    {
        string? source = GetOptionValue(args, "--source") ?? FindDefaultSourceBundle();
        if (string.IsNullOrWhiteSpace(source) || !Directory.Exists(source))
        {
            _stderr.WriteLine("Could not find source PyCivil.bundle directory. Pass --source <bundleDir>.");
            return 1;
        }

        string fullSource = Path.GetFullPath(source);
        if (Directory.Exists(_bundleDestination))
            Directory.Delete(_bundleDestination, recursive: true);

        CopyDirectoryRecursive(fullSource, _bundleDestination);
        _stdout.WriteLine($"Attached '{fullSource}' -> '{_bundleDestination}'.");
        return 0;
    }

    private int RunDetach()
    {
        if (!Directory.Exists(_bundleDestination))
        {
            _stdout.WriteLine($"Bundle not installed at '{_bundleDestination}'.");
            return 0;
        }

        Directory.Delete(_bundleDestination, recursive: true);
        _stdout.WriteLine($"Detached '{_bundleDestination}'.");
        return 0;
    }

    private int RunExtensions(string[] args)
    {
        if (args.Length == 0 || string.Equals(args[0], "list", StringComparison.OrdinalIgnoreCase))
            return ListExtensions();

        string sub = args[0].Trim().ToLowerInvariant();
        if (sub == "update")
            return UpdateExtensions(args[1..]);

        if (args.Length < 2 || string.IsNullOrWhiteSpace(args[1]))
        {
            _stderr.WriteLine($"Missing argument for 'extensions {sub}'.");
            return 2;
        }

        string value = args[1].Trim();
        var store = new PyCivilConfigStore(_paths);
        PyCivilConfig config = store.LoadOrCreate();

        switch (sub)
        {
            case "install":
            {
                string? nameOverride = GetOptionValue(args, "--name");
                GitOperationResult res = GitExtensionService.CloneExtension(
                    value,
                    _paths.UserExtensionsDirectory,
                    nameOverride);
                if (res.Success)
                {
                    _stdout.WriteLine(res.Message);
                    return 0;
                }

                _stderr.WriteLine(res.Message);
                return 1;
            }
            case "add":
            {
                string full = Path.GetFullPath(value);
                if (!config.ExtensionDirectories.Any(d => string.Equals(d, full, StringComparison.OrdinalIgnoreCase)))
                    config.ExtensionDirectories.Add(full);
                store.Save(config);
                _stdout.WriteLine($"Added extension directory: {full}");
                return 0;
            }
            case "remove":
            {
                string full = Path.GetFullPath(value);
                int removed = config.ExtensionDirectories.RemoveAll(d =>
                    string.Equals(d, value, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(d, full, StringComparison.OrdinalIgnoreCase));
                store.Save(config);
                _stdout.WriteLine($"Removed {removed} extension directory entry(ies).");
                return 0;
            }
            case "disable":
            {
                if (!config.DisabledExtensions.Any(x => string.Equals(x, value, StringComparison.OrdinalIgnoreCase)))
                    config.DisabledExtensions.Add(value);
                store.Save(config);
                _stdout.WriteLine($"Disabled extension: {value}");
                return 0;
            }
            case "enable":
            {
                int removed = config.DisabledExtensions.RemoveAll(x =>
                    string.Equals(x, value, StringComparison.OrdinalIgnoreCase));
                store.Save(config);
                _stdout.WriteLine(removed > 0
                    ? $"Enabled extension: {value}"
                    : $"Extension was already enabled: {value}");
                return 0;
            }
            default:
                _stderr.WriteLine($"Unknown extensions subcommand: '{args[0]}'.");
                return 2;
        }
    }

    private int UpdateExtensions(string[] args)
    {
        bool updateAll = args.Length == 0 || args.Any(a => string.Equals(a, "--all", StringComparison.OrdinalIgnoreCase));
        string? targetName = updateAll ? null : args[0].Trim();

        var store = new PyCivilConfigStore(_paths);
        PyCivilConfig config = store.Load();
        var roots = new List<string> { _paths.UserExtensionsDirectory };
        roots.AddRange(config.ExtensionDirectories);

        ExtensionDiscoveryResult discovery = ExtensionManager.Discover(roots, config);
        var gitExts = discovery.Extensions
            .Where(ext => GitExtensionService.InspectRepo(ext.DirectoryPath).IsGitRepo)
            .Where(ext => updateAll ||
                          string.Equals(ext.Name, targetName, StringComparison.OrdinalIgnoreCase) ||
                          string.Equals(ext.DisplayName, targetName, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (gitExts.Count == 0)
        {
            _stdout.WriteLine("No matching Git-based extensions found to update.");
            return 0;
        }

        int failures = 0;
        foreach (ParsedExtension ext in gitExts)
        {
            GitOperationResult res = GitExtensionService.PullExtension(ext.DirectoryPath);
            if (res.Success)
                _stdout.WriteLine(res.Message);
            else
            {
                failures++;
                _stderr.WriteLine(res.Message);
            }
        }

        return failures == 0 ? 0 : 1;
    }

    private int RunUpdate(string[] args)
    {
        _ = args;
        string current = PyCivilConstants.GetVersion();
        try
        {
            using var checker = new ReleaseUpdateChecker(_httpHandler);
            ReleaseUpdateInfo info = checker.CheckForUpdateAsync(current).GetAwaiter().GetResult();

            if (info.UpdateAvailable)
            {
                _stdout.WriteLine($"Update available: v{info.LatestVersion} (current: v{info.CurrentVersion})");
                if (!string.IsNullOrWhiteSpace(info.ReleaseUrl))
                    _stdout.WriteLine($"Release URL: {info.ReleaseUrl}");
                if (!string.IsNullOrWhiteSpace(info.MsiDownloadUrl))
                    _stdout.WriteLine($"MSI Asset  : {info.MsiFileName} ({info.MsiDownloadUrl})");
            }
            else
            {
                _stdout.WriteLine($"PyCivil v{info.CurrentVersion} is up to date (latest: v{info.LatestVersion}).");
            }

            return 0;
        }
        catch (Exception ex)
        {
            _stderr.WriteLine($"Update check failed: {ex.Message}");
            return 1;
        }
    }

    private int ListExtensions()
    {
        var store = new PyCivilConfigStore(_paths);
        PyCivilConfig config = store.Load();

        var roots = new List<string>();
        string bundledExt = Path.Combine(_bundleDestination, "Contents", PyCivilConstants.DefaultExtensionsFolderName);
        if (Directory.Exists(bundledExt))
            roots.Add(bundledExt);
        roots.Add(_paths.UserExtensionsDirectory);
        roots.AddRange(config.ExtensionDirectories);

        ExtensionDiscoveryResult discovery = ExtensionManager.Discover(roots, config);
        _stdout.WriteLine($"Extensions ({discovery.Extensions.Count}):");
        foreach (ParsedExtension ext in discovery.Extensions)
        {
            string status = ext.IsEnabled ? "enabled" : "disabled";
            _stdout.WriteLine($"  - {ext.Name} [{ext.Kind}, {status}] tabs={ext.Tabs.Count} hooks={ext.Hooks.Count} path={ext.DirectoryPath}");
        }

        return 0;
    }

    private int RunMcpServer()
    {
        var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        using var input = new StreamReader(Console.OpenStandardInput(), utf8NoBom, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        using var output = new StreamWriter(Console.OpenStandardOutput(), utf8NoBom) { AutoFlush = true };

        var server = new McpServer(input, output, cliArgs =>
        {
            using var stdout = new StringWriter();
            using var stderr = new StringWriter();
            var runner = new CliApp(stdout, stderr, _paths, _bundleDestination, _explicitAcadDir, _httpHandler);
            int code = runner.Run(cliArgs);
            return (code, stdout.ToString(), stderr.ToString());
        });

        return server.RunLoop();
    }

    private IReadOnlyList<HostInstallation> ResolveHosts()
    {
        if (_explicitAcadDir is not null)
        {
            if (!Directory.Exists(_explicitAcadDir))
                return [];

            int year = InferYearFromPath(_explicitAcadDir);
            return
            [
                new HostInstallation(
                    Year: year,
                    Series: HostVersionInfo.ResolveSeriesFromYear(year),
                    DirectoryPath: _explicitAcadDir,
                    AcadExePath: Path.Combine(_explicitAcadDir, "acad.exe"),
                    AcCoreConsolePath: Path.Combine(_explicitAcadDir, "accoreconsole.exe"),
                    BundleSubfolder: HostVersionInfo.ResolveBundleSubfolder(year)),
            ];
        }

        return HostVersionInfo.DiscoverInstallations();
    }

    private static int InferYearFromPath(string path)
    {
        for (int year = HostVersionInfo.MaxSupportedHostYear; year >= HostVersionInfo.MinSupportedHostYear; year--)
        {
            if (path.Contains(year.ToString(), StringComparison.Ordinal))
                return year;
        }

        return DefaultFallbackYear;
    }

    private int RunScript(string[] args)
    {
        if (args.Length == 0)
        {
            _stderr.WriteLine("Missing script path. Usage: pycivil run <script.py> [--dwg <file.dwg>] [--year <2025|2026|2027>] [--dll <PyCivil.Civil3D.dll>]");
            return 2;
        }

        string scriptPath = Path.GetFullPath(args[0]);
        if (!File.Exists(scriptPath))
        {
            _stderr.WriteLine($"Script not found: '{scriptPath}'.");
            return 1;
        }

        string? dwgPath = GetOptionValue(args, "--dwg");
        if (!string.IsNullOrWhiteSpace(dwgPath))
        {
            dwgPath = Path.GetFullPath(dwgPath);
            if (!File.Exists(dwgPath))
            {
                _stderr.WriteLine($"DWG not found: '{dwgPath}'.");
                return 1;
            }
        }

        IReadOnlyList<HostInstallation> hosts = ResolveHosts();
        HostInstallation? selectedHost = null;
        string? yearArg = GetOptionValue(args, "--year");
        if (!string.IsNullOrWhiteSpace(yearArg) && int.TryParse(yearArg, out int requestedYear))
        {
            selectedHost = hosts.FirstOrDefault(h => h.Year == requestedYear);
            if (selectedHost is null)
            {
                _stderr.WriteLine($"Civil 3D {requestedYear} installation not found.");
                return 1;
            }
        }
        else
        {
            selectedHost = hosts.FirstOrDefault(h => File.Exists(h.AcCoreConsolePath)) ?? hosts.FirstOrDefault();
        }

        if (selectedHost is null || !File.Exists(selectedHost.AcCoreConsolePath))
        {
            _stderr.WriteLine("No AutoCAD/Civil 3D 2025-2027 accoreconsole.exe installation found.");
            return 1;
        }

        string? dllPath = GetOptionValue(args, "--dll")
            ?? HostVersionInfo.ResolveBundleDllPath(_bundleDestination, selectedHost.Year);
        dllPath = Path.GetFullPath(dllPath);
        if (!File.Exists(dllPath))
        {
            _stderr.WriteLine($"PyCivil.Civil3D.dll not found: '{dllPath}'. Pass --dll <path>.");
            return 1;
        }

        string accoreExe = selectedHost.AcCoreConsolePath;

        string tempScr = Path.Combine(Path.GetTempPath(), $"pycivil-run-{Guid.NewGuid():N}.scr");
        try
        {
            string scr = $"NETLOAD\r\n{dllPath}\r\nPYCIVILRUNFILE\r\n{scriptPath}\r\nQUIT\r\n";
            File.WriteAllText(tempScr, scr, Encoding.ASCII);

            var psi = new ProcessStartInfo
            {
                FileName = accoreExe,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            if (!string.IsNullOrWhiteSpace(dwgPath))
            {
                psi.ArgumentList.Add("/i");
                psi.ArgumentList.Add(dwgPath);
            }
            psi.ArgumentList.Add("/s");
            psi.ArgumentList.Add(tempScr);

            using Process? proc = Process.Start(psi);
            if (proc is null)
            {
                _stderr.WriteLine("Failed to start accoreconsole.exe.");
                return 1;
            }

            string stdOut = proc.StandardOutput.ReadToEnd();
            string stdErr = proc.StandardError.ReadToEnd();
            proc.WaitForExit();

            if (!string.IsNullOrEmpty(stdOut))
                _stdout.Write(stdOut);
            if (!string.IsNullOrEmpty(stdErr))
                _stderr.Write(stdErr);

            return proc.ExitCode;
        }
        finally
        {
            try
            {
                if (File.Exists(tempScr))
                    File.Delete(tempScr);
            }
            catch
            {
                // Best-effort temp cleanup.
            }
        }
    }

    private static string? GetOptionValue(string[] args, string optionName)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], optionName, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }

        return null;
    }

    private static string? FindDefaultSourceBundle()
    {
        string[] starts = [AppContext.BaseDirectory, Directory.GetCurrentDirectory()];
        foreach (string start in starts)
        {
            string? dir = start;
            for (int i = 0; i < 6 && !string.IsNullOrEmpty(dir); i++)
            {
                string distBundle = Path.Combine(dir, "dist", "PyCivil.bundle");
                if (Directory.Exists(distBundle))
                    return distBundle;

                string directBundle = Path.Combine(dir, "PyCivil.bundle");
                if (Directory.Exists(directBundle) && File.Exists(Path.Combine(directBundle, "PackageContents.xml")))
                    return directBundle;

                dir = Path.GetDirectoryName(dir);
            }
        }

        return null;
    }

    private static bool IsValidPackageXml(string path)
    {
        if (!File.Exists(path))
            return false;

        try
        {
            XDocument doc = XDocument.Load(path);
            return doc.Root?.Name.LocalName == "ApplicationPackage";
        }
        catch
        {
            return false;
        }
    }

    private static bool IsDirectoryWritable(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            string probe = Path.Combine(dir, $".write-test-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsWebView2Installed()
    {
        if (!OperatingSystem.IsWindows())
            return false;

        string[] keys =
        [
            @"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}",
            @"SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}",
        ];

        foreach (string subKey in keys)
        {
            try
            {
                using RegistryKey? hklm = Registry.LocalMachine.OpenSubKey(subKey);
                if (hklm?.GetValue("pv") is string v1 && !string.IsNullOrWhiteSpace(v1))
                    return true;

                using RegistryKey? hkcu = Registry.CurrentUser.OpenSubKey(subKey);
                if (hkcu?.GetValue("pv") is string v2 && !string.IsNullOrWhiteSpace(v2))
                    return true;
            }
            catch
            {
                // Registry probe is best-effort.
            }
        }

        return false;
    }

    private static void CopyDirectoryRecursive(string sourceDir, string destinationDir)
    {
        Directory.CreateDirectory(destinationDir);
        foreach (string file in Directory.EnumerateFiles(sourceDir))
        {
            string targetFile = Path.Combine(destinationDir, Path.GetFileName(file));
            File.Copy(file, targetFile, overwrite: true);
        }

        foreach (string subDir in Directory.EnumerateDirectories(sourceDir))
        {
            string targetSub = Path.Combine(destinationDir, Path.GetFileName(subDir));
            CopyDirectoryRecursive(subDir, targetSub);
        }
    }
}
