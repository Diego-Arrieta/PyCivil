using Xunit;

namespace PyCivil.Core.Tests;

public sealed class HostVersionInfoTests : IDisposable
{
    private readonly string _tempDir;

    public HostVersionInfoTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"PyCivilHostVerTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Theory]
    [InlineData(25, 0, 2025)]
    [InlineData(25, 1, 2026)]
    [InlineData(26, 0, 2027)]
    [InlineData(26, 1, 2028)]
    public void ResolveYearFromAutoCadVersion_MapsCorrectly(int major, int minor, int expectedYear)
    {
        Assert.Equal(expectedYear, HostVersionInfo.ResolveYearFromAutoCadVersion(new Version(major, minor)));
    }

    [Fact]
    public void ResolveYearFromAutoCadVersion_UsesFallbackWhenNull()
    {
        Assert.Equal(2026, HostVersionInfo.ResolveYearFromAutoCadVersion(null, 2026));
    }

    [Theory]
    [InlineData(2025, "R25.0", "R25")]
    [InlineData(2026, "R25.1", "R25")]
    [InlineData(2027, "R26.0", "R26")]
    public void SeriesAndBundleSubfolder_MapCorrectly(int year, string expectedSeries, string expectedSubfolder)
    {
        Assert.Equal(expectedSeries, HostVersionInfo.ResolveSeriesFromYear(year));
        Assert.Equal(expectedSubfolder, HostVersionInfo.ResolveBundleSubfolder(year));
    }

    [Fact]
    public void DiscoverInstallations_ReturnsNewestFirst()
    {
        Directory.CreateDirectory(Path.Combine(_tempDir, "AutoCAD 2025"));
        Directory.CreateDirectory(Path.Combine(_tempDir, "AutoCAD 2027"));
        Directory.CreateDirectory(Path.Combine(_tempDir, "AutoCAD 2022")); // outside 2025-2027

        IReadOnlyList<HostInstallation> found = HostVersionInfo.DiscoverInstallations(_tempDir);
        Assert.Equal(2, found.Count);
        Assert.Equal(2027, found[0].Year);
        Assert.Equal("R26", found[0].BundleSubfolder);
        Assert.Equal(2025, found[1].Year);
        Assert.Equal("R25", found[1].BundleSubfolder);
    }

    [Fact]
    public void ResolveBundleDllPath_PrefersSeriesSubfolder()
    {
        string r25Dir = Path.Combine(_tempDir, "Contents", "R25");
        Directory.CreateDirectory(r25Dir);
        string r25Dll = Path.Combine(r25Dir, "PyCivil.Civil3D.dll");
        File.WriteAllText(r25Dll, "dll");

        Assert.Equal(r25Dll, HostVersionInfo.ResolveBundleDllPath(_tempDir, 2025));
        Assert.Equal(r25Dll, HostVersionInfo.ResolveBundleDllPath(_tempDir, 2026));
        Assert.Equal(
            Path.Combine(_tempDir, "Contents", "PyCivil.Civil3D.dll"),
            HostVersionInfo.ResolveBundleDllPath(_tempDir, 2027));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
