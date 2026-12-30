using System.Diagnostics;
using System.Net;
using System.Text;
using PyCivil.Core.Updates;
using Xunit;

namespace PyCivil.Core.Tests;

public sealed class UpdatesAndGitTests : IDisposable
{
    private readonly string _tempDir;

    public UpdatesAndGitTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"PyCivilUpdatesTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void GitExtensionService_CloneInspectAndPull_LocalRepo()
    {
        if (!GitExtensionService.IsGitAvailable())
            return;

        string originDir = Path.Combine(_tempDir, "OriginExt.extension");
        Directory.CreateDirectory(originDir);
        RunGit(originDir, "init");
        RunGit(originDir, "config", "user.email", "test@pycivil.local");
        RunGit(originDir, "config", "user.name", "PyCivil Test");
        File.WriteAllText(Path.Combine(originDir, "extension.json"), """{"name":"OriginExt"}""");
        RunGit(originDir, "add", ".");
        RunGit(originDir, "commit", "-m", "initial");

        string destRoot = Path.Combine(_tempDir, "installed");
        GitOperationResult cloned = GitExtensionService.CloneExtension(originDir, destRoot);
        Assert.True(cloned.Success, cloned.Message);
        Assert.NotNull(cloned.TargetPath);
        Assert.True(File.Exists(Path.Combine(cloned.TargetPath!, "extension.json")));

        GitRepoStatus status = GitExtensionService.InspectRepo(cloned.TargetPath!);
        Assert.True(status.IsGitRepo);
        Assert.NotNull(status.ShortCommit);
        Assert.False(status.HasLocalChanges);
        Assert.Contains("@", GitExtensionService.FormatStatusBadge(status));

        // Add a second commit upstream and pull.
        File.WriteAllText(Path.Combine(originDir, "README.md"), "updated");
        RunGit(originDir, "add", ".");
        RunGit(originDir, "commit", "-m", "update readme");

        GitOperationResult pulled = GitExtensionService.PullExtension(cloned.TargetPath!);
        Assert.True(pulled.Success, pulled.Message);
        Assert.True(File.Exists(Path.Combine(cloned.TargetPath!, "README.md")));
    }

    [Fact]
    public void GitExtensionService_RejectsInvalidSource()
    {
        GitOperationResult result = GitExtensionService.CloneExtension("ftp://example.com/repo.git", _tempDir);
        Assert.False(result.Success);
        Assert.Contains("Unsupported", result.Message);
    }

    [Fact]
    public async Task ReleaseUpdateChecker_DetectsNewerVersionAndMsiAsset()
    {
        const string json = """
            {
              "tag_name": "v0.3.0",
              "name": "PyCivil v0.3.0",
              "html_url": "https://github.com/Diego-Arrieta/PyCivil/releases/tag/v0.3.0",
              "body": "Release notes here",
              "assets": [
                {
                  "name": "PyCivil-v0.3.0.msi",
                  "browser_download_url": "https://example.com/PyCivil-v0.3.0.msi"
                }
              ]
            }
            """;

        using var handler = new StubHttpHandler(json);
        using var checker = new ReleaseUpdateChecker(handler);

        ReleaseUpdateInfo newer = await checker.CheckForUpdateAsync("0.2.0");
        Assert.True(newer.UpdateAvailable);
        Assert.Equal("0.3.0", newer.LatestVersion);
        Assert.Equal("PyCivil-v0.3.0.msi", newer.MsiFileName);
        Assert.Equal("https://example.com/PyCivil-v0.3.0.msi", newer.MsiDownloadUrl);

        ReleaseUpdateInfo same = await checker.CheckForUpdateAsync("0.3.0");
        Assert.False(same.UpdateAvailable);

        ReleaseUpdateInfo ahead = await checker.CheckForUpdateAsync("0.4.0");
        Assert.False(ahead.UpdateAvailable);
    }

    [Theory]
    [InlineData("0.2.0", "v0.3.0", true)]
    [InlineData("v0.2.0", "0.2.0", false)]
    [InlineData("0.3.0", "0.2.9", false)]
    [InlineData("0.2.0-beta.1", "0.2.1", true)]
    public void ReleaseUpdateChecker_IsNewerVersion_ComparesCorrectly(string current, string latest, bool expected)
    {
        Assert.Equal(expected, ReleaseUpdateChecker.IsNewerVersion(current, latest));
    }

    private static void RunGit(string workingDir, params string[] args)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "git",
            WorkingDirectory = workingDir,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (string arg in args)
            psi.ArgumentList.Add(arg);

        using Process proc = Process.Start(psi)!;
        proc.WaitForExit();
        Assert.True(proc.ExitCode == 0, $"git {string.Join(' ', args)} failed: {proc.StandardError.ReadToEnd()}");
    }

    private sealed class StubHttpHandler(string jsonResponse) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var resp = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(jsonResponse, Encoding.UTF8, "application/json"),
            };
            return Task.FromResult(resp);
        }
    }

    public void Dispose()
    {
        if (!Directory.Exists(_tempDir))
            return;

        foreach (string file in Directory.EnumerateFiles(_tempDir, "*", SearchOption.AllDirectories))
            File.SetAttributes(file, FileAttributes.Normal);

        Directory.Delete(_tempDir, recursive: true);
    }
}
