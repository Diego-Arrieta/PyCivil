using PyCivil.UI.Output;
using Xunit;

namespace PyCivil.UI.Tests;

public sealed class OutputDocumentBuilderTests
{
    [Fact]
    public void AppendMarkdown_RendersHeadingAndTableWithMarkdig()
    {
        var builder = new OutputDocumentBuilder();
        builder.AppendMarkdown("# Titulo\n\n| A | B |\n| --- | --- |\n| 1 | 2 |");

        string html = builder.BuildFullHtml(darkTheme: true, "Test Report");

        Assert.Contains("<h1", html);
        Assert.Contains(">Titulo</h1>", html);
        Assert.Contains("<table>", html);
        Assert.Contains("<td>1</td>", html);
        Assert.Contains("--bg: #1e1e1e", html);
    }

    [Fact]
    public void FreezeUnfreeze_BuffersUntilUnfrozen()
    {
        var builder = new OutputDocumentBuilder();
        builder.Freeze();
        builder.AppendPlainText("buffered");

        Assert.DoesNotContain("buffered", builder.GetBodyHtml());

        builder.Unfreeze();
        Assert.Contains("buffered", builder.GetBodyHtml());
    }

    [Fact]
    public void NextPageAndNavigation_SwitchPagesCleanly()
    {
        var builder = new OutputDocumentBuilder();
        builder.AppendPlainText("page-one");
        builder.NextPage();
        builder.AppendPlainText("page-two");

        Assert.Equal(2, builder.PageCount);
        Assert.Equal(1, builder.CurrentPageIndex);
        Assert.Contains("page-two", builder.GetBodyHtml());

        Assert.True(builder.TryNavigateBack());
        Assert.Contains("page-one", builder.GetBodyHtml());
        Assert.True(builder.TryNavigateForward());
        Assert.Contains("page-two", builder.GetBodyHtml());

        builder.Clear();
        Assert.Equal(string.Empty, builder.GetBodyHtml());
    }

    [Fact]
    public void BuildFullHtml_LightThemeUsesLightColors()
    {
        var builder = new OutputDocumentBuilder();
        builder.AppendCode("print('hi')", "python");

        string html = builder.BuildFullHtml(darkTheme: false, "Light");

        Assert.Contains("--bg: #ffffff", html);
        Assert.Contains("language-python", html);
    }
}
