using System.Globalization;
using System.Text;
using PyCivil.Core.Config;

namespace PyCivil.Core.Diagnostics;

/// <summary>
/// Thread-safe daily rolling file logger with optional host editor notification.
/// </summary>
public sealed class PyCivilLogger
{
    private const string FilePrefix = "pycivil-";
    private const string FileExtension = ".log";
    private const string DateFormat = "yyyyMMdd";

    private readonly object _sync = new();
    private readonly int _retentionDays;
    private readonly Func<string?>? _contextProvider;
    private readonly Action<string>? _editorNotifier;

    /// <summary>
    /// Initializes a new instance of <see cref="PyCivilLogger"/>.
    /// </summary>
    /// <param name="logDirectory">Directory where daily log files are stored.</param>
    /// <param name="minimumLevel">Minimum severity level written to disk.</param>
    /// <param name="retentionDays">Number of days to keep daily log files.</param>
    /// <param name="contextProvider">Optional provider returning active document context.</param>
    /// <param name="editorNotifier">Optional callback for echoing messages to the host editor.</param>
    public PyCivilLogger(
        string logDirectory,
        PyCivilLogLevel minimumLevel = PyCivilLogLevel.Info,
        int retentionDays = 14,
        Func<string?>? contextProvider = null,
        Action<string>? editorNotifier = null)
    {
        LogDirectory = Path.GetFullPath(logDirectory);
        MinimumLevel = minimumLevel;
        _retentionDays = Math.Max(1, retentionDays);
        _contextProvider = contextProvider;
        _editorNotifier = editorNotifier;
    }

    /// <summary>Directory where daily log files are stored.</summary>
    public string LogDirectory { get; }

    /// <summary>Full path to today's active log file.</summary>
    public string CurrentLogFilePath => GetLogFilePath(DateTime.Now);

    /// <summary>Minimum severity level recorded by this logger.</summary>
    public PyCivilLogLevel MinimumLevel { get; set; }

    /// <summary>Records a debug message.</summary>
    public void Debug(string module, string message) =>
        Write(PyCivilLogLevel.Debug, module, message, ex: null, notifyEditor: false);

    /// <summary>Records an informational message.</summary>
    public void Info(string module, string message, bool notifyEditor = false) =>
        Write(PyCivilLogLevel.Info, module, message, ex: null, notifyEditor);

    /// <summary>Records a warning message.</summary>
    public void Warn(string module, string message, Exception? ex = null, bool notifyEditor = false) =>
        Write(PyCivilLogLevel.Warning, module, message, ex, notifyEditor);

    /// <summary>Records an error message.</summary>
    public void Error(string module, string message, Exception? ex = null, bool notifyEditor = false) =>
        Write(PyCivilLogLevel.Error, module, message, ex, notifyEditor);

    /// <summary>
    /// Reads up to <paramref name="maxCount"/> most recent error lines from today's log file.
    /// </summary>
    public IReadOnlyList<string> GetRecentErrors(int maxCount = 10)
    {
        if (maxCount <= 0)
            return [];

        string path = CurrentLogFilePath;
        lock (_sync)
        {
            if (!File.Exists(path))
                return [];

            try
            {
                var matches = new List<string>();
                foreach (string line in File.ReadLines(path))
                {
                    if (line.Contains("[ERROR]", StringComparison.Ordinal))
                        matches.Add(line);
                }

                if (matches.Count <= maxCount)
                    return matches;

                return matches.GetRange(matches.Count - maxCount, maxCount);
            }
            catch
            {
                return [];
            }
        }
    }

    /// <summary>
    /// Deletes daily log files older than the configured retention period.
    /// </summary>
    /// <param name="referenceUtc">Optional reference date in UTC (defaults to <see cref="DateTime.UtcNow"/>).</param>
    /// <returns>The number of deleted log files.</returns>
    public int PruneOldLogs(DateTime? referenceUtc = null)
    {
        DateTime cutoffDate = (referenceUtc ?? DateTime.UtcNow).Date.AddDays(-_retentionDays);
        int deleted = 0;

        lock (_sync)
        {
            if (!Directory.Exists(LogDirectory))
                return 0;

            try
            {
                foreach (string file in Directory.EnumerateFiles(LogDirectory, $"{FilePrefix}*{FileExtension}"))
                {
                    string fileName = Path.GetFileNameWithoutExtension(file);
                    if (!fileName.StartsWith(FilePrefix, StringComparison.OrdinalIgnoreCase))
                        continue;

                    string datePart = fileName[FilePrefix.Length..];
                    if (!DateTime.TryParseExact(
                            datePart,
                            DateFormat,
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.None,
                            out DateTime fileDate))
                    {
                        continue;
                    }

                    if (fileDate.Date < cutoffDate)
                    {
                        File.Delete(file);
                        deleted++;
                    }
                }
            }
            catch
            {
                // Log pruning is best-effort only.
            }
        }

        return deleted;
    }

    private void Write(
        PyCivilLogLevel level,
        string module,
        string message,
        Exception? ex,
        bool notifyEditor)
    {
        if (notifyEditor)
        {
            try
            {
                string prefix = level == PyCivilLogLevel.Info ? string.Empty : $"[{FormatLevel(level)}] ";
                _editorNotifier?.Invoke($"{prefix}{message}");
            }
            catch
            {
                // Never break execution if the host editor cannot be reached.
            }
        }

        if (level < MinimumLevel)
            return;

        string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        string? context = TryGetContext();

        var sb = new StringBuilder();
        sb.Append(timestamp)
            .Append(" [").Append(FormatLevel(level)).Append(']')
            .Append(" [").Append(string.IsNullOrWhiteSpace(module) ? "General" : module).Append(']');

        if (!string.IsNullOrWhiteSpace(context))
            sb.Append(" [").Append(Path.GetFileName(context)).Append(']');

        sb.Append(' ').Append(message);

        if (ex is not null)
        {
            sb.AppendLine()
                .Append("  Exception: ").Append(ex.GetType().FullName).Append(": ").Append(ex.Message);
            if (!string.IsNullOrWhiteSpace(ex.StackTrace))
                sb.AppendLine().Append(ex.StackTrace);
        }

        string entry = sb.ToString();
        string path = CurrentLogFilePath;

        lock (_sync)
        {
            try
            {
                Directory.CreateDirectory(LogDirectory);
                File.AppendAllText(path, entry + Environment.NewLine, Encoding.UTF8);
            }
            catch
            {
                // Swallowing I/O errors ensures logging never crashes Civil 3D.
            }
        }
    }

    private string? TryGetContext()
    {
        try
        {
            return _contextProvider?.Invoke();
        }
        catch
        {
            return null;
        }
    }

    private string GetLogFilePath(DateTime date) =>
        Path.Combine(LogDirectory, $"{FilePrefix}{date.ToString(DateFormat, CultureInfo.InvariantCulture)}{FileExtension}");

    private static string FormatLevel(PyCivilLogLevel level) => level switch
    {
        PyCivilLogLevel.Debug => "DEBUG",
        PyCivilLogLevel.Info => "INFO",
        PyCivilLogLevel.Warning => "WARN",
        PyCivilLogLevel.Error => "ERROR",
        _ => level.ToString().ToUpperInvariant(),
    };
}

/// <summary>
/// Ambient static facade forwarding to the active <see cref="PyCivilLogger"/> instance.
/// </summary>
public static class PyCivilLog
{
    private static PyCivilLogger? s_logger;

    /// <summary>Gets whether the global logger has been initialized.</summary>
    public static bool IsInitialized => s_logger is not null;

    /// <summary>Directory where daily log files are stored.</summary>
    public static string LogDirectory => s_logger?.LogDirectory ?? new PyCivilPaths().LogsDirectory;

    /// <summary>Full path to today's active log file.</summary>
    public static string CurrentLogFilePath =>
        s_logger?.CurrentLogFilePath
        ?? Path.Combine(LogDirectory, $"pycivil-{DateTime.Now:yyyyMMdd}.log");

    /// <summary>Minimum severity level currently configured.</summary>
    public static PyCivilLogLevel MinimumLevel => s_logger?.MinimumLevel ?? PyCivilLogLevel.Info;

    /// <summary>
    /// Initializes the global logger and prunes expired daily log files.
    /// </summary>
    public static void Initialize(
        string logDirectory,
        PyCivilLogLevel minimumLevel = PyCivilLogLevel.Info,
        int retentionDays = 14,
        Func<string?>? contextProvider = null,
        Action<string>? editorNotifier = null)
    {
        var logger = new PyCivilLogger(
            logDirectory,
            minimumLevel,
            retentionDays,
            contextProvider,
            editorNotifier);

        logger.PruneOldLogs();
        s_logger = logger;
    }

    /// <summary>Releases the global logger reference.</summary>
    public static void Shutdown() => s_logger = null;

    /// <summary>Records a debug message.</summary>
    public static void Debug(string module, string message) => s_logger?.Debug(module, message);

    /// <summary>Records an informational message.</summary>
    public static void Info(string module, string message, bool notifyEditor = false) =>
        s_logger?.Info(module, message, notifyEditor);

    /// <summary>Records a warning message.</summary>
    public static void Warn(string module, string message, Exception? ex = null, bool notifyEditor = false) =>
        s_logger?.Warn(module, message, ex, notifyEditor);

    /// <summary>Records an error message.</summary>
    public static void Error(string module, string message, Exception? ex = null, bool notifyEditor = false) =>
        s_logger?.Error(module, message, ex, notifyEditor);

    /// <summary>
    /// Reads up to <paramref name="maxCount"/> most recent error lines from today's log file.
    /// </summary>
    public static IReadOnlyList<string> GetRecentErrors(int maxCount = 10) =>
        s_logger?.GetRecentErrors(maxCount) ?? [];
}
