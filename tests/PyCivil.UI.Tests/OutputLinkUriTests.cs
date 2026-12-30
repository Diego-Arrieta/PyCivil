using PyCivil.UI.Output;
using Xunit;

namespace PyCivil.UI.Tests;

public sealed class OutputLinkUriTests
{
    [Fact]
    public void TryParse_SelectAndZoomLinks_ParseHandlesAndZoomFlag()
    {
        Assert.True(OutputLinkUri.TryParse("pycivil://select?handles=1A2B,3C4D&zoom=1", out OutputLinkUri? sel));
        Assert.NotNull(sel);
        Assert.Equal(OutputLinkAction.Select, sel.Action);
        Assert.Equal(["1A2B", "3C4D"], sel.Handles);
        Assert.True(sel.Zoom);

        Assert.True(OutputLinkUri.TryParse("pycivil://zoom?handles=FF01", out OutputLinkUri? zoom));
        Assert.NotNull(zoom);
        Assert.Equal(OutputLinkAction.Zoom, zoom.Action);
        Assert.Equal(["FF01"], zoom.Handles);
        Assert.True(zoom.Zoom);
    }

    [Fact]
    public void TryParse_OpenPathAndExternalUrl_Succeed()
    {
        string openUri = OutputLinkUri.BuildOpenPathUri(@"C:\temp\report.csv");
        Assert.True(OutputLinkUri.TryParse(openUri, out OutputLinkUri? open));
        Assert.NotNull(open);
        Assert.Equal(OutputLinkAction.OpenPath, open.Action);
        Assert.Equal(@"C:\temp\report.csv", open.TargetPath);

        Assert.True(OutputLinkUri.TryParse("https://github.com/Diego-Arrieta/PyCivil", out OutputLinkUri? ext));
        Assert.NotNull(ext);
        Assert.Equal(OutputLinkAction.ExternalUrl, ext.Action);
    }

    [Theory]
    [InlineData("")]
    [InlineData("pycivil://select")]
    [InlineData("pycivil://unknown?foo=bar")]
    [InlineData("not a uri")]
    public void TryParse_InvalidUris_ReturnFalse(string raw)
    {
        Assert.False(OutputLinkUri.TryParse(raw, out _));
    }

    [Fact]
    public void BuildSelectUri_RoundTrips()
    {
        string built = OutputLinkUri.BuildSelectUri(["A1", "B2"], zoom: false);
        Assert.True(OutputLinkUri.TryParse(built, out OutputLinkUri? parsed));
        Assert.NotNull(parsed);
        Assert.Equal(["A1", "B2"], parsed.Handles);
        Assert.False(parsed.Zoom);
    }
}
