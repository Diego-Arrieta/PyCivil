using PyCivil.Core;
using PyCivil.Runtime;
using Xunit;

namespace PyCivil.Core.Tests;

public sealed class PyCivilPathsTests
{
    [Fact]
    public void Constructor_WithCustomRoot_ResolvesExpectedSubdirectories()
    {
        string root = Path.Combine(Path.GetTempPath(), "PyCivilTestRoot");
        var paths = new PyCivilPaths(root);
        string expectedRoot = Path.GetFullPath(root);

        Assert.Equal(expectedRoot, paths.UserDataDirectory);
        Assert.Equal(
            Path.Combine(expectedRoot, PyCivilConstants.DefaultExtensionsFolderName),
            paths.UserExtensionsDirectory);
        Assert.Equal(Path.Combine(expectedRoot, "logs"), paths.LogsDirectory);
        Assert.Equal(Path.Combine(expectedRoot, "cache"), paths.CacheDirectory);
        Assert.Equal(Path.Combine(expectedRoot, "pycivil_config.json"), paths.SettingsFilePath);
    }

    [Fact]
    public void Constants_MatchConfiguredTargetAndSuffixes()
    {
        Assert.Equal("PyCivil", PyCivilConstants.ProductName);
        Assert.Equal("Civil 3D 2025-2027", PyCivilConstants.TargetHost);
        Assert.Equal(2025, PyCivilConstants.MinSupportedHostYear);
        Assert.Equal(2027, PyCivilConstants.MaxSupportedHostYear);
        Assert.Equal("IronPython 3", PyCivilConstants.PythonEngineName);
        Assert.Equal(".extension", PyCivilConstants.ExtensionSuffix);
        Assert.Equal(".tab", PyCivilConstants.TabSuffix);
        Assert.Equal(".panel", PyCivilConstants.PanelSuffix);
        Assert.Equal(".pushbutton", PyCivilConstants.PushButtonSuffix);
        Assert.False(string.IsNullOrWhiteSpace(PyCivilConstants.GetVersion()));
    }

    [Fact]
    public void ScriptExecutionContracts_StoreExpectedDefaults()
    {
        var context = new ScriptExecutionContext
        {
            ScriptPath = @"C:\ext\script.py",
            CommandName = "TestCommand",
        };

        var result = new ScriptExecutionResult
        {
            Success = true,
            StandardOutput = "ok",
        };

        Assert.Empty(context.SearchPaths);
        Assert.Empty(context.Variables);
        Assert.False(context.IsDebugMode);
        Assert.True(result.Success);
        Assert.Equal("ok", result.StandardOutput);
        Assert.Equal(string.Empty, result.StandardError);
        Assert.Null(result.Exception);
    }
}
