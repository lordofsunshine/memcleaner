using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;

namespace MemCleaner.Services;

public enum UpdateCheckStatus
{
    Available,
    UpToDate,
    Failed
}

public sealed record UpdateCheckResult(UpdateCheckStatus Status, string Version, string Url)
{
    public static UpdateCheckResult Failed() => new(UpdateCheckStatus.Failed, string.Empty, string.Empty);
}

public sealed class UpdateService
{
    public const string ReleasesPage = "https://github.com/lordofsunshine/memcleaner/releases/latest";

    private const string ApiUrl = "https://api.github.com/repos/lordofsunshine/memcleaner/releases/latest";

    private static readonly HttpClient Client = CreateClient();

    public static string CurrentVersionText
    {
        get
        {
            var normalized = Normalize(Assembly.GetExecutingAssembly().GetName().Version);
            return normalized ?? "1.0.0";
        }
    }

    public async Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, ApiUrl);
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("memcleaner", CurrentVersionText));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

            using var response = await Client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                LogService.Warn("Update check returned HTTP status " + (int)response.StatusCode + ".");
                return UpdateCheckResult.Failed();
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var document = await JsonDocument.ParseAsync(stream, default, cancellationToken).ConfigureAwait(false);

            if (!document.RootElement.TryGetProperty("tag_name", out var tagElement)
                || tagElement.ValueKind != JsonValueKind.String)
            {
                LogService.Warn("The latest release did not contain a version tag.");
                return UpdateCheckResult.Failed();
            }

            var latest = ParseVersion(tagElement.GetString());
            var current = ParseVersion(CurrentVersionText);

            if (latest is null || current is null)
            {
                LogService.Warn("The latest release version could not be parsed.");
                return UpdateCheckResult.Failed();
            }

            var page = ReleasesPage;
            if (document.RootElement.TryGetProperty("html_url", out var urlElement)
                && urlElement.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(urlElement.GetString()))
            {
                page = urlElement.GetString()!;
            }

            return latest.CompareTo(current) > 0
                ? new UpdateCheckResult(UpdateCheckStatus.Available, Normalize(latest) ?? latest.ToString(), page)
                : new UpdateCheckResult(UpdateCheckStatus.UpToDate, Normalize(current) ?? current.ToString(), page);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            LogService.Warn("Update check failed: " + error.Message);
            return UpdateCheckResult.Failed();
        }
    }

    public static Version? ParseVersion(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var value = text.Trim().TrimStart('v', 'V', '.');

        var cut = value.IndexOfAny(new[] { '-', '+', ' ' });
        if (cut >= 0)
        {
            value = value[..cut];
        }

        if (!Version.TryParse(value, out var parsed))
        {
            return null;
        }

        return new Version(
            Math.Max(parsed.Major, 0),
            Math.Max(parsed.Minor, 0),
            Math.Max(parsed.Build, 0),
            Math.Max(parsed.Revision, 0));
    }

    private static string? Normalize(Version? version)
    {
        if (version is null)
        {
            return null;
        }

        return new Version(
            Math.Max(version.Major, 0),
            Math.Max(version.Minor, 0),
            Math.Max(version.Build, 0)).ToString(3);
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue { NoCache = true };
        return client;
    }
}
