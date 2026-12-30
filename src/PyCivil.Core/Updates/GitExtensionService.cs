using System.Diagnostics;

namespace PyCivil.Core.Updates;

/// <summary>
/// Git metadata inspected from a pyCivil extension directory.
/// </summary>
/// <param name="IsGitRepo">True when the directory is a Git working tree.</param>
/// <param name="Branch">Active branch name, if available.</param>
/// <param name="ShortCommit">Short HEAD commit hash, if available.</param>
/// <param name="RemoteUrl">Configured <c>origin</c> remote URL, if available.</param>
/// <param name="HasLocalChanges">True when <c>git status --porcelain</c> reports modifications.</param>
public sealed record GitRepoStatus(
    bool IsGitRepo,
    string? Branch,
    string? ShortCommit,
    string? RemoteUrl,
    bool HasLocalChanges);

/// <summary>
/// Structured outcome of a Git clone or pull operation.
/// </summary>
/// <param name="Success">True when the operation completed cleanly.</param>
/// <param name="Message">Human-readable summary.</param>
/// <param name="TargetPath">Affected extension directory path, when applicable.</param>
/// <param name="Output">Combined stdout/stderr returned by <c>git</c>.</param>
public sealed record GitOperationResult(
    bool Success,
    string Message,
    string? TargetPath = null,
    string? Output = null);

/// <summary>
/// Safe wrapper around the local <c>git</c> CLI for installing and updating pyCivil extensions.
/// </summary>
public static class GitExtensionService
{
    private const int DefaultTimeoutMs = 60_000;

    /// <summary>Returns <see langword="true"/> when <c>git</c> is available on <c>PATH</c>.</summary>
    public static bool IsGitAvailable()
    {
        (int exitCode, _, _) = RunGit(["--version"], workingDirectory: null, timeoutMs: 5_000);
        return exitCode == 0;
    }

    /// <summary>Inspects whether <paramref name="directory"/> is a Git repository and reads its state.</summary>
    public static GitRepoStatus InspectRepo(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            return new GitRepoStatus(false, null, null, null, false);

        string gitMarker = Path.Combine(directory, ".git");
        if (!Directory.Exists(gitMarker) && !File.Exists(gitMarker))
            return new GitRepoStatus(false, null, null, null, false);

        (int branchCode, string branchOut, _) = RunGit(["-C", directory, "rev-parse", "--abbrev-ref", "HEAD"]);
        if (branchCode != 0)
            return new GitRepoStatus(false, null, null, null, false);

        (_, string commitOut, _) = RunGit(["-C", directory, "rev-parse", "--short", "HEAD"]);
        (_, string remoteOut, _) = RunGit(["-C", directory, "remote", "get-url", "origin"]);
        (_, string statusOut, _) = RunGit(["-C", directory, "status", "--porcelain"]);

        return new GitRepoStatus(
            IsGitRepo: true,
            Branch: string.IsNullOrWhiteSpace(branchOut) ? null : branchOut.Trim(),
            ShortCommit: string.IsNullOrWhiteSpace(commitOut) ? null : commitOut.Trim(),
            RemoteUrl: string.IsNullOrWhiteSpace(remoteOut) ? null : remoteOut.Trim(),
            HasLocalChanges: !string.IsNullOrWhiteSpace(statusOut));
    }

    /// <summary>
    /// Clones a Git repository containing a pyCivil extension into <paramref name="destinationRoot"/>.
    /// </summary>
    public static GitOperationResult CloneExtension(
        string repositoryUrl,
        string destinationRoot,
        string? folderName = null,
        int timeoutMs = DefaultTimeoutMs)
    {
        if (string.IsNullOrWhiteSpace(repositoryUrl))
            return new GitOperationResult(false, "Repository URL cannot be empty.");

        if (string.IsNullOrWhiteSpace(destinationRoot))
            return new GitOperationResult(false, "Destination directory cannot be empty.");

        string trimmedUrl = repositoryUrl.Trim();
        if (!IsSupportedRepoSource(trimmedUrl))
        {
            return new GitOperationResult(
                false,
                $"Unsupported Git repository source '{trimmedUrl}'. Use https://, http://, ssh://, git@, or a local directory path.");
        }

        string targetFolder = ResolveFolderName(trimmedUrl, folderName);
        string targetPath = Path.Combine(Path.GetFullPath(destinationRoot), targetFolder);

        if (Directory.Exists(targetPath))
            return new GitOperationResult(false, $"Target directory already exists: '{targetPath}'.", targetPath);

        Directory.CreateDirectory(destinationRoot);

        // Avoid --depth 1 for local filesystem paths because file:// smart transport can reject shallow clones unless enabled.
        string[] args = Directory.Exists(trimmedUrl)
            ? ["clone", trimmedUrl, targetPath]
            : ["clone", "--depth", "1", trimmedUrl, targetPath];

        (int exitCode, string stdOut, string stdErr) = RunGit(args, workingDirectory: destinationRoot, timeoutMs);
        string combined = CombineOutput(stdOut, stdErr);
        if (exitCode != 0)
        {
            return new GitOperationResult(
                false,
                $"git clone failed (exit {exitCode}): {FirstLineOrDefault(combined, "unknown error")}",
                targetPath,
                combined);
        }

        return new GitOperationResult(
            true,
            $"Cloned '{targetFolder}' into '{targetPath}'.",
            targetPath,
            combined);
    }

    /// <summary>
    /// Updates an existing Git-backed extension directory using <c>git pull --ff-only</c>.
    /// </summary>
    public static GitOperationResult PullExtension(string extensionDirectory, int timeoutMs = DefaultTimeoutMs)
    {
        if (string.IsNullOrWhiteSpace(extensionDirectory) || !Directory.Exists(extensionDirectory))
            return new GitOperationResult(false, $"Directory not found: '{extensionDirectory}'.");

        GitRepoStatus status = InspectRepo(extensionDirectory);
        if (!status.IsGitRepo)
            return new GitOperationResult(false, $"Not a Git repository: '{extensionDirectory}'.", extensionDirectory);

        (int exitCode, string stdOut, string stdErr) = RunGit(["-C", extensionDirectory, "pull", "--ff-only"], workingDirectory: null, timeoutMs);
        string combined = CombineOutput(stdOut, stdErr);
        if (exitCode != 0)
        {
            return new GitOperationResult(
                false,
                $"git pull failed (exit {exitCode}): {FirstLineOrDefault(combined, "unknown error")}",
                extensionDirectory,
                combined);
        }

        string name = Path.GetFileName(extensionDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        bool alreadyUpToDate = combined.Contains("Already up to date", StringComparison.OrdinalIgnoreCase);
        string summary = alreadyUpToDate
            ? $"'{name}' is already up to date."
            : $"Updated '{name}': {FirstLineOrDefault(combined, "ok")}";

        return new GitOperationResult(true, summary, extensionDirectory, combined);
    }

    /// <summary>Formats a compact Git badge string suitable for UI tables.</summary>
    public static string FormatStatusBadge(GitRepoStatus status)
    {
        if (!status.IsGitRepo)
            return "local";

        string branch = status.Branch ?? "HEAD";
        string commit = status.ShortCommit is null ? string.Empty : $"@{status.ShortCommit}";
        string dirty = status.HasLocalChanges ? "*" : string.Empty;
        return $"{branch}{commit}{dirty}";
    }

    private static bool IsSupportedRepoSource(string url) =>
        url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
        || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
        || url.StartsWith("ssh://", StringComparison.OrdinalIgnoreCase)
        || url.StartsWith("git@", StringComparison.OrdinalIgnoreCase)
        || url.StartsWith("file://", StringComparison.OrdinalIgnoreCase)
        || Directory.Exists(url);

    private static string ResolveFolderName(string url, string? overrideName)
    {
        string raw = string.IsNullOrWhiteSpace(overrideName)
            ? ExtractRepoName(url)
            : overrideName.Trim();

        raw = SanitizeFileName(raw);
        if (raw.EndsWith(".extension", StringComparison.OrdinalIgnoreCase) ||
            raw.EndsWith(".lib", StringComparison.OrdinalIgnoreCase))
        {
            return raw;
        }

        return raw + ".extension";
    }

    private static string ExtractRepoName(string url)
    {
        string trimmed = url.TrimEnd('/', '\\');
        int sep = Math.Max(trimmed.LastIndexOf('/'), trimmed.LastIndexOf('\\'));
        if (sep < 0)
            sep = trimmed.LastIndexOf(':');

        string leaf = sep >= 0 && sep + 1 < trimmed.Length ? trimmed[(sep + 1)..] : trimmed;
        if (leaf.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
            leaf = leaf[..^4];

        return string.IsNullOrWhiteSpace(leaf) ? "extension" : leaf;
    }

    private static string SanitizeFileName(string name)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        return new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
    }

    private static (int ExitCode, string StdOut, string StdErr) RunGit(
        IEnumerable<string> arguments,
        string? workingDirectory = null,
        int timeoutMs = DefaultTimeoutMs)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "git",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };

            if (!string.IsNullOrWhiteSpace(workingDirectory) && Directory.Exists(workingDirectory))
                psi.WorkingDirectory = workingDirectory;

            foreach (string arg in arguments)
                psi.ArgumentList.Add(arg);

            using Process? process = Process.Start(psi);
            if (process is null)
                return (-1, string.Empty, "Could not start git process.");

            Task<string> outTask = process.StandardOutput.ReadToEndAsync();
            Task<string> errTask = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(timeoutMs))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                    // Best-effort timeout termination.
                }
                return (-1, string.Empty, $"git timed out after {timeoutMs} ms.");
            }

            Task.WaitAll([outTask, errTask], millisecondsTimeout: 5_000);
            return (process.ExitCode, outTask.Result, errTask.Result);
        }
        catch (Exception ex)
        {
            return (-1, string.Empty, ex.Message);
        }
    }

    private static string CombineOutput(string stdOut, string stdErr)
    {
        if (string.IsNullOrWhiteSpace(stdOut))
            return stdErr.Trim();
        if (string.IsNullOrWhiteSpace(stdErr))
            return stdOut.Trim();
        return $"{stdOut.Trim()}{Environment.NewLine}{stdErr.Trim()}";
    }

    private static string FirstLineOrDefault(string text, string fallback)
    {
        if (string.IsNullOrWhiteSpace(text))
            return fallback;

        int nl = text.IndexOfAny(['\r', '\n']);
        return nl >= 0 ? text[..nl] : text;
    }
}
