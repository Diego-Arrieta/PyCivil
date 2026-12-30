using System.Net.Http.Headers;
using System.Text.Json;

namespace PyCivil.Core.Updates;

/// <summary>
/// Result returned by <see cref="ReleaseUpdateChecker.CheckForUpdateAsync"/>.
/// </summary>
/// <param name="CurrentVersion">Currently installed pyCivil version.</param>
/// <param name="LatestVersion">Latest published GitHub release version.</param>
/// <param name="UpdateAvailable">True when <paramref name="LatestVersion"/> is newer than <paramref name="CurrentVersion"/>.</param>
/// <param name="ReleaseTitle">Release title reported by GitHub.</param>
/// <param name="ReleaseUrl">Browser URL of the release page.</param>
/// <param name="ReleaseNotes">Markdown release notes body.</param>
/// <param name="MsiDownloadUrl">Direct download URL of the first attached <c>.msi</c> asset, if present.</param>
/// <param name="MsiFileName">File name of the attached <c>.msi</c> asset, if present.</param>
public sealed record ReleaseUpdateInfo(
    string CurrentVersion,
    string LatestVersion,
    bool UpdateAvailable,
    string ReleaseTitle,
    string ReleaseUrl,
    string ReleaseNotes,
    string? MsiDownloadUrl,
    string? MsiFileName);

/// <summary>
/// Checks GitHub Releases for newer versions of pyCivil and optionally downloads the MSI installer.
/// </summary>
public sealed class ReleaseUpdateChecker : IDisposable
{
    /// <summary>Default GitHub repository slug (<c>owner/repo</c>).</summary>
    public const string DefaultRepository = "Diego-Arrieta/PyCivil";

    private readonly HttpClient _http;
    private readonly bool _ownsClient;
    private readonly string _repository;

    /// <summary>
    /// Initializes a new instance of <see cref="ReleaseUpdateChecker"/>.
    /// </summary>
    /// <param name="handler">Optional custom handler (used for unit testing without network access).</param>
    /// <param name="repository">GitHub repository slug (<c>owner/repo</c>).</param>
    public ReleaseUpdateChecker(HttpMessageHandler? handler = null, string repository = DefaultRepository)
    {
        _repository = string.IsNullOrWhiteSpace(repository) ? DefaultRepository : repository.Trim();
        _ownsClient = handler is null;
        _http = handler is null
            ? new HttpClient { Timeout = TimeSpan.FromSeconds(15) }
            : new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(15) };
    }

    /// <summary>
    /// Queries GitHub Releases API for the latest published release and compares it against <paramref name="currentVersion"/>.
    /// </summary>
    public async Task<ReleaseUpdateInfo> CheckForUpdateAsync(
        string currentVersion,
        string? githubToken = null,
        CancellationToken cancellationToken = default)
    {
        string endpoint = $"https://api.github.com/repos/{_repository}/releases/latest";
        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("pyCivil", NormalizeNumericToken(currentVersion)));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

        string? token = string.IsNullOrWhiteSpace(githubToken)
            ? Environment.GetEnvironmentVariable("GITHUB_TOKEN")
            : githubToken.Trim();
        if (!string.IsNullOrWhiteSpace(token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using HttpResponseMessage response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"GitHub Releases query failed ({(int)response.StatusCode} {response.ReasonPhrase}).");
        }

        return ParseReleaseJson(currentVersion, body);
    }

    /// <summary>
    /// Downloads a release asset URL to <paramref name="destinationPath"/>.
    /// </summary>
    public async Task<string> DownloadAssetAsync(
        string downloadUrl,
        string destinationPath,
        string? githubToken = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(downloadUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        using var request = new HttpRequestMessage(HttpMethod.Get, downloadUrl);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("pyCivil", "updater"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/octet-stream"));

        string? token = string.IsNullOrWhiteSpace(githubToken)
            ? Environment.GetEnvironmentVariable("GITHUB_TOKEN")
            : githubToken.Trim();
        if (!string.IsNullOrWhiteSpace(token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using HttpResponseMessage response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        string? parent = Path.GetDirectoryName(Path.GetFullPath(destinationPath));
        if (!string.IsNullOrEmpty(parent))
            Directory.CreateDirectory(parent);

        await using Stream source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using FileStream target = File.Create(destinationPath);
        await source.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
        return Path.GetFullPath(destinationPath);
    }

    /// <summary>
    /// Compares two semantic version strings (ignoring leading <c>v</c> and pre-release suffixes).
    /// </summary>
    public static bool IsNewerVersion(string currentVersion, string latestVersion)
    {
        if (!TryParseVersion(currentVersion, out Version? current) ||
            !TryParseVersion(latestVersion, out Version? latest))
        {
            return false;
        }

        return latest > current;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_ownsClient)
            _http.Dispose();
    }

    private static ReleaseUpdateInfo ParseReleaseJson(string currentVersion, string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;

        string tagName = root.TryGetProperty("tag_name", out JsonElement tagEl) ? tagEl.GetString() ?? "" : "";
        string latest = tagName.Trim().TrimStart('v', 'V');
        string title = root.TryGetProperty("name", out JsonElement nameEl) ? nameEl.GetString() ?? tagName : tagName;
        string htmlUrl = root.TryGetProperty("html_url", out JsonElement urlEl) ? urlEl.GetString() ?? "" : "";
        string notes = root.TryGetProperty("body", out JsonElement bodyEl) ? bodyEl.GetString() ?? "" : "";

        string? msiUrl = null;
        string? msiName = null;
        if (root.TryGetProperty("assets", out JsonElement assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement asset in assetsEl.EnumerateArray())
            {
                string? name = asset.TryGetProperty("name", out JsonElement aName) ? aName.GetString() : null;
                if (name is not null && name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
                {
                    msiName = name;
                    msiUrl = asset.TryGetProperty("browser_download_url", out JsonElement aUrl)
                        ? aUrl.GetString()
                        : null;
                    break;
                }
            }
        }

        bool updateAvailable = IsNewerVersion(currentVersion, latest);
        return new ReleaseUpdateInfo(
            CurrentVersion: currentVersion.Trim().TrimStart('v', 'V'),
            LatestVersion: latest,
            UpdateAvailable: updateAvailable,
            ReleaseTitle: string.IsNullOrWhiteSpace(title) ? $"pyCivil v{latest}" : title,
            ReleaseUrl: htmlUrl,
            ReleaseNotes: notes,
            MsiDownloadUrl: msiUrl,
            MsiFileName: msiName);
    }

    private static bool TryParseVersion(string? raw, out Version? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        string cleaned = NormalizeNumericToken(raw);
        return Version.TryParse(cleaned, out version);
    }

    private static string NormalizeNumericToken(string raw)
    {
        string trimmed = raw.Trim().TrimStart('v', 'V');
        int cut = trimmed.IndexOfAny(['-', '+', ' ']);
        return cut >= 0 ? trimmed[..cut] : trimmed;
    }
}
