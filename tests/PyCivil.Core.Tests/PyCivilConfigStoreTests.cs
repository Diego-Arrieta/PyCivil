using PyCivil.Core;
using PyCivil.Core.Config;
using Xunit;

namespace PyCivil.Core.Tests;

public sealed class PyCivilConfigStoreTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly PyCivilConfigStore _store;

    public PyCivilConfigStoreTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"PyCivilConfigTests-{Guid.NewGuid():N}");
        _store = new PyCivilConfigStore(new PyCivilPaths(_tempRoot));
    }

    [Fact]
    public void Load_WhenFileMissing_ReturnsDefaults()
    {
        PyCivilConfig config = _store.Load();

        Assert.Equal(1, config.SchemaVersion);
        Assert.Empty(config.ExtensionDirectories);
        Assert.Empty(config.DisabledExtensions);
        Assert.Equal(PyCivilLogLevel.Info, config.LogLevel);
        Assert.Equal("Auto", config.Theme);
        Assert.True(config.PersistentEngine);
        Assert.True(config.ReloadOnStartup);
        Assert.Equal(14, config.MaxLogRetentionDays);
        Assert.False(File.Exists(_store.SettingsFilePath));
    }

    [Fact]
    public void SaveAndLoad_RoundTripsAllProperties()
    {
        var original = new PyCivilConfig
        {
            SchemaVersion = 2,
            ExtensionDirectories = [@"C:\ext1", @"D:\ext2"],
            DisabledExtensions = ["Legacy.extension"],
            Locale = "es_es",
            LogLevel = PyCivilLogLevel.Debug,
            DebugMode = true,
            ExternalEditorPath = @"C:\Tools\code.exe",
            Theme = "Dark",
            PersistentEngine = false,
            ReloadOnStartup = false,
            MaxLogRetentionDays = 30,
        };

        _store.Save(original);
        PyCivilConfig loaded = _store.Load();

        Assert.Equal(2, loaded.SchemaVersion);
        Assert.Equal(original.ExtensionDirectories, loaded.ExtensionDirectories);
        Assert.Equal(original.DisabledExtensions, loaded.DisabledExtensions);
        Assert.Equal("es_es", loaded.Locale);
        Assert.Equal(PyCivilLogLevel.Debug, loaded.LogLevel);
        Assert.True(loaded.DebugMode);
        Assert.Equal(@"C:\Tools\code.exe", loaded.ExternalEditorPath);
        Assert.Equal("Dark", loaded.Theme);
        Assert.False(loaded.PersistentEngine);
        Assert.False(loaded.ReloadOnStartup);
        Assert.Equal(30, loaded.MaxLogRetentionDays);
    }

    [Fact]
    public void LoadOrCreate_CreatesFileWhenMissing()
    {
        PyCivilConfig config = _store.LoadOrCreate();

        Assert.True(File.Exists(_store.SettingsFilePath));
        Assert.Equal(PyCivilLogLevel.Info, config.LogLevel);
    }

    [Fact]
    public void Load_WhenJsonCorrupt_BacksUpFileAndReturnsDefaults()
    {
        Directory.CreateDirectory(_tempRoot);
        File.WriteAllText(_store.SettingsFilePath, "{ not valid json");

        string? warning = null;
        PyCivilConfig config = _store.Load(msg => warning = msg);

        Assert.NotNull(warning);
        Assert.Equal(PyCivilLogLevel.Info, config.LogLevel);
        Assert.Single(Directory.GetFiles(_tempRoot, "pycivil_config.json.corrupt.*"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }
}
