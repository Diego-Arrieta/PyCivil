using PyCivil.Runtime.IronPython;
using Xunit;

namespace PyCivil.Runtime.Tests;

public sealed class PyCivilLibraryTests : IDisposable
{
    private readonly IronPythonEngine _engine = new();
    private readonly string _tempDir;

    public PyCivilLibraryTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"PyCivilLibTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void CoreUtils_PyUtils_And_CivilGeomUnits_Work()
    {
        const string code = """
            from pycivil.coreutils import pyutils
            from pycivil.civil import geom, units

            assert pyutils.flatten([1, [2, (3, 4)], 5]) == [1, 2, 3, 4, 5]
            assert list(pyutils.chunks([1, 2, 3, 4, 5], 2)) == [[1, 2], [3, 4], [5]]
            assert pyutils.safe_float("12.5") == 12.5
            assert pyutils.safe_float("bad", 9.0) == 9.0
            assert pyutils.safe_int("42") == 42
            assert pyutils.format_station(1234.5) == "1+234.50"
            assert units.format_station(-15.25) == "-0+015.25"

            p1 = geom.pt3d(0, 0, 0)
            p2 = geom.pt3d(3, 4, 12)
            assert abs(geom.distance_2d(p1, p2) - 5.0) < 1e-9
            assert abs(geom.distance_3d(p1, p2) - 13.0) < 1e-9
            mid = geom.midpoint(p1, p2)
            assert abs(mid.X - 1.5) < 1e-9 and abs(mid.Z - 6.0) < 1e-9
            assert abs(units.feet_to_meters(units.meters_to_feet(100.0)) - 100.0) < 1e-9
            print("OK")
            """;

        ScriptExecutionResult result = _engine.ExecuteCode(
            code,
            new ScriptExecutionContext { ScriptPath = "<lib-utils>", CommandName = "LibUtils" });

        Assert.True(result.Success, result.FormattedError);
        Assert.Contains("OK", result.StandardOutput);
    }

    [Fact]
    public void EnvVars_PersistAcrossScriptInvocations()
    {
        var sharedStore = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

        ScriptExecutionResult write = _engine.ExecuteCode(
            "from pycivil import script\nscript.set_envvar('token', 'abc-123')",
            new ScriptExecutionContext
            {
                ScriptPath = "<env-write>",
                CommandName = "EnvWrite",
                BuiltinVariables = new Dictionary<string, object?> { ["__pycivil_envvars__"] = sharedStore },
            });

        ScriptExecutionResult read = _engine.ExecuteCode(
            "from pycivil import script\nprint(script.get_envvar('token', 'missing'))",
            new ScriptExecutionContext
            {
                ScriptPath = "<env-read>",
                CommandName = "EnvRead",
                BuiltinVariables = new Dictionary<string, object?> { ["__pycivil_envvars__"] = sharedStore },
            });

        Assert.True(write.Success, write.FormattedError);
        Assert.True(read.Success, read.FormattedError);
        Assert.Contains("abc-123", read.StandardOutput);
    }

    [Fact]
    public void UserConfig_And_ScriptJsonCsvHelpers_RoundTrip()
    {
        string cfgPath = Path.Combine(_tempDir, "script_cfg.json");
        string jsonPath = Path.Combine(_tempDir, "data.json");
        string csvPath = Path.Combine(_tempDir, "table.csv");

        const string code = """
            from pycivil import script
            from pycivil.userconfig import ScriptConfigStore

            store = ScriptConfigStore(cfg_path)
            sec = store.get_section("my_tool")
            sec.tolerance = 0.05
            sec.set_option("layer", "ROAD")
            store.save_changes()

            reloaded = ScriptConfigStore(cfg_path)
            assert reloaded.get_section("my_tool").tolerance == 0.05
            assert reloaded.get_section("my_tool").get_option("layer") == "ROAD"

            script.dump_json({"ok": True, "count": 3}, json_path)
            assert script.load_json(json_path)["count"] == 3

            script.dump_csv([["A", "1"], ["B", "2"]], csv_path, headers=["Name", "Val"])
            rows = script.load_csv(csv_path)
            assert rows == [["Name", "Val"], ["A", "1"], ["B", "2"]]
            script.get_logger().info("roundtrip ok")
            print("ROUNDTRIP_OK")
            """;

        ScriptExecutionResult result = _engine.ExecuteCode(
            code,
            new ScriptExecutionContext
            {
                ScriptPath = "<lib-io>",
                CommandName = "LibIo",
                Variables = new Dictionary<string, object?>
                {
                    ["cfg_path"] = cfgPath,
                    ["json_path"] = jsonPath,
                    ["csv_path"] = csvPath,
                },
            });

        Assert.True(result.Success, result.FormattedError);
        Assert.Contains("ROUNDTRIP_OK", result.StandardOutput);
        Assert.Contains("roundtrip ok", result.StandardOutput);
    }

    [Fact]
    public void HooksHelper_ReadsBuiltins_And_CancelsEvent()
    {
        var eventArgs = new FakeCancelableEventArgs { Target = "doc1.dwg" };
        var rawArgs = new object();
        var sender = new object();

        const string code = """
            from pycivil import hooks

            assert hooks.get_event_args() is not None
            assert hooks.get_event_args().Target == "doc1.dwg"
            assert hooks.get_raw_event_args() is not None
            assert hooks.get_event_sender() is not None
            assert hooks.cancel_event("unsaved changes") is True
            assert hooks.get_event_args().Cancel is True
            assert hooks.get_event_args().CancelReason == "unsaved changes"
            print("HOOKS_HELPER_OK")
            """;

        ScriptExecutionResult result = _engine.ExecuteCode(
            code,
            new ScriptExecutionContext
            {
                ScriptPath = "<lib-hooks>",
                CommandName = "LibHooks",
                BuiltinVariables = new Dictionary<string, object?>
                {
                    ["__eventargs__"] = eventArgs,
                    ["__raw_eventargs__"] = rawArgs,
                    ["__eventsender__"] = sender,
                },
            });

        Assert.True(result.Success, result.FormattedError);
        Assert.Contains("HOOKS_HELPER_OK", result.StandardOutput);
        Assert.True(eventArgs.Cancel);
        Assert.Equal("unsaved changes", eventArgs.CancelReason);
    }

    [Fact]
    public void PreflightRunner_ComputesScore_And_RendersHtml()
    {
        var outputHost = new FakeOutputHost();

        const string code = """
            from pycivil import preflight, output

            class PassCheck(preflight.PreflightCheck):
                name = "PassCheck"
                def run(self, doc=None, db=None, civil_doc=None):
                    self.add_pass("ok")

            class WarnCheck(preflight.PreflightCheck):
                name = "WarnCheck"
                def run(self, doc=None, db=None, civil_doc=None):
                    self.add_warn("heads up")

            class FailCheck(preflight.PreflightCheck):
                name = "FailCheck"
                def run(self, doc=None, db=None, civil_doc=None):
                    self.add_fail("broken")

            runner = preflight.PreflightRunner([PassCheck(), WarnCheck(), FailCheck()])
            report = runner.run()
            assert report.passed == 1
            assert report.warnings == 1
            assert report.failures == 1
            assert abs(report.score - 50.0) < 0.01

            data = report.to_dict()
            assert len(data["findings"]) == 3
            report.render_html(out=output.get_output())
            print("PREFLIGHT_OK")
            """;

        ScriptExecutionResult result = _engine.ExecuteCode(
            code,
            new ScriptExecutionContext
            {
                ScriptPath = "<lib-preflight>",
                CommandName = "LibPreflight",
                BuiltinVariables = new Dictionary<string, object?>
                {
                    ["__output__"] = outputHost,
                },
            });

        Assert.True(result.Success, result.FormattedError);
        Assert.Contains("PREFLIGHT_OK", result.StandardOutput);
        Assert.True(outputHost.Shown);
        Assert.Contains("Resultados QA/QC", outputHost.Captured);
    }

    [Fact]
    public void ExpandedCivilModules_And_SevenDefaultPreflightChecks_LoadCleanly()
    {
        const string code = """
            from pycivil import preflight
            from pycivil.civil import sites, parcels, pressure_pipes, styles, modify

            assert sites.list_sites() == []
            assert sites.list_feature_lines() == []
            assert sites.list_grading_groups() == []
            assert parcels.list_parcels() == []
            assert pressure_pipes.list_pressure_networks() == []
            assert styles.get_style_inventory() == {}
            assert modify.rename_layers_pattern("A", "B", dry_run=True) == []

            checks = preflight.get_default_checks()
            assert len(checks) == 7
            report = preflight.PreflightRunner(checks).run()
            assert len(report.findings) == 7
            print("EXPANDED_CIVIL_OK")
            """;

        ScriptExecutionResult result = _engine.ExecuteCode(
            code,
            new ScriptExecutionContext
            {
                ScriptPath = "<lib-civil-expanded>",
                CommandName = "LibCivilExpanded",
            });

        Assert.True(result.Success, result.FormattedError);
        Assert.Contains("EXPANDED_CIVIL_OK", result.StandardOutput);
    }

    public sealed class FakeOutputHost
    {
        public string Title { get; set; } = string.Empty;
        public bool Shown { get; private set; }
        public string Captured { get; private set; } = string.Empty;

        public void PrintMarkdown(string text) => Captured += text + "\n";
        public void PrintTable(object rows, object? columns, string? title) => Captured += (title ?? "") + "\n";
        public void Show() => Shown = true;
    }

    public sealed class FakeCancelableEventArgs
    {
        public string? Target { get; set; }
        public bool Cancel { get; set; }
        public string? CancelReason { get; set; }

        public void RequestCancel(string? reason = null)
        {
            Cancel = true;
            CancelReason = reason;
        }
    }

    public void Dispose()
    {
        _engine.Dispose();
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
