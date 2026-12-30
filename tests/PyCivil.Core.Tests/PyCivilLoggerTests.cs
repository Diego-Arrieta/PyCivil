using PyCivil.Core.Config;
using PyCivil.Core.Diagnostics;
using Xunit;

namespace PyCivil.Core.Tests;

public sealed class PyCivilLoggerTests : IDisposable
{
    private readonly string _logDir;

    public PyCivilLoggerTests()
    {
        _logDir = Path.Combine(Path.GetTempPath(), $"PyCivilLoggerTests-{Guid.NewGuid():N}");
    }

    [Fact]
    public void Log_RespectsMinimumLevel_AndWritesFormattedEntries()
    {
        var notified = new List<string>();
        var logger = new PyCivilLogger(
            _logDir,
            PyCivilLogLevel.Info,
            retentionDays: 7,
            contextProvider: () => @"C:\drawings\Site.dwg",
            editorNotifier: msg => notified.Add(msg));

        logger.Debug("Test", "hidden debug");
        logger.Info("Startup", "started ok", notifyEditor: true);
        logger.Warn("Config", "using fallback");

        string content = File.ReadAllText(logger.CurrentLogFilePath);

        Assert.DoesNotContain("hidden debug", content);
        Assert.Contains("[INFO] [Startup] [Site.dwg] started ok", content);
        Assert.Contains("[WARN] [Config] [Site.dwg] using fallback", content);
        Assert.Single(notified);
        Assert.Equal("started ok", notified[0]);
    }

    [Fact]
    public void GetRecentErrors_ReturnsLastNErrorsInOrder()
    {
        var logger = new PyCivilLogger(_logDir, PyCivilLogLevel.Debug);

        logger.Info("Test", "not an error");
        logger.Error("Test", "error one");
        logger.Error("Test", "error two", new InvalidOperationException("boom"));
        logger.Error("Test", "error three");

        IReadOnlyList<string> recent = logger.GetRecentErrors(2);

        Assert.Equal(2, recent.Count);
        Assert.Contains("error two", recent[0]);
        Assert.Contains("error three", recent[1]);
    }

    [Fact]
    public void PruneOldLogs_DeletesOnlyExpiredDailyLogs()
    {
        Directory.CreateDirectory(_logDir);
        var referenceUtc = new DateTime(2026, 12, 30, 0, 0, 0, DateTimeKind.Utc);
        string oldLog = Path.Combine(_logDir, "pycivil-20261201.log");
        string recentLog = Path.Combine(_logDir, "pycivil-20261228.log");
        string unrelated = Path.Combine(_logDir, "notes.log");

        File.WriteAllText(oldLog, "old");
        File.WriteAllText(recentLog, "recent");
        File.WriteAllText(unrelated, "keep");

        var logger = new PyCivilLogger(_logDir, retentionDays: 14);
        int deleted = logger.PruneOldLogs(referenceUtc);

        Assert.Equal(1, deleted);
        Assert.False(File.Exists(oldLog));
        Assert.True(File.Exists(recentLog));
        Assert.True(File.Exists(unrelated));
    }

    public void Dispose()
    {
        if (Directory.Exists(_logDir))
            Directory.Delete(_logDir, recursive: true);
    }
}
