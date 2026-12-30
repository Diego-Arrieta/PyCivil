using PyCivil.Runtime;
using PyCivil.Runtime.IronPython;
using PyCivil.UI.Output;
using Xunit;

namespace PyCivil.UI.Tests;

public sealed class PyCivilOutputLibraryTests
{
    [Fact]
    public void IronPython_PyCivilOutputAndScript_RenderHtmlLinksAndSvgChart()
    {
        using var engine = new IronPythonEngine();
        Assert.NotNull(engine.PyCivilLibPath);

        var host = new HeadlessOutputHost(darkTheme: true);
        const string code = """
            from pycivil import script, output
            out = script.get_output()
            out.set_title("Test Civil Report")
            out.print_md("# Resumen")
            link = out.linkify("1A2B", title="Align-1", zoom=True)
            out.print_table([[link, "120.50 m"]], columns=["Objeto", "Longitud"], title="Alineamientos")
            out.print_bar_chart(["Line", "Alignment"], [12, 3], title="Conteo", unit="obj")
            out2 = output.get_output()
            out2.insert_divider("Fin")
            """;

        ScriptExecutionResult result = engine.ExecuteCode(
            code,
            new ScriptExecutionContext
            {
                ScriptPath = "<pycivil-output-test>",
                CommandName = "OutputTest",
                BuiltinVariables = new Dictionary<string, object?>
                {
                    ["__output__"] = host,
                    ["__pycivil_version__"] = "0.4.0",
                },
            });

        Assert.True(result.Success, result.FormattedError);
        Assert.True(host.HasContent);

        string html = host.GetHtml();
        Assert.Contains("<h1", html);
        Assert.Contains(">Resumen</h1>", html);
        Assert.Contains("pycivil://select?handles=1A2B&zoom=1", html);
        Assert.Contains("Align-1", html);
        Assert.Contains("<table>", html);
        Assert.Contains("<svg", html);
        Assert.Contains("Fin", html);
    }
}
