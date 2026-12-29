namespace Warcrown.Online;

/// <summary>Portable, single-line relay configuration. Opening the menu only reads local settings.</summary>
public static class RelaySettings
{
    public const string FileName = "warcrown-server.txt";
    private const int MaxFileSize = 512;

    /// <summary>Null means automatic discovery. An invalid override must never silently select another service.</summary>
    public static string? ReadOverride(string directory, string? environment)
    {
        if (!string.IsNullOrWhiteSpace(environment))
            return environment.Trim();

        string path = Path.Combine(directory, FileName);
        if (!File.Exists(path))
            return null;

        try
        {
            if (new FileInfo(path).Length <= MaxFileSize)
                return File.ReadAllText(path).Trim();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

        return "";
    }

    /// <summary>Only the public address comes from the release. Never send a room code or player data here.</summary>
    public static async Task<Uri?> FromReleaseAsync(string source, CancellationToken stop)
    {
        if (!Uri.TryCreate(source, UriKind.Absolute, out var url) || url.Scheme != "https" || url.UserInfo.Length > 0)
            return null;

        using var http = new HttpClient(new HttpClientHandler { UseCookies = false, MaxAutomaticRedirections = 4 })
        {
            Timeout = TimeSpan.FromSeconds(7),
            MaxResponseContentBufferSize = MaxFileSize
        };

        try
        {
            using var response = await http.GetAsync(url, stop);
            if (!response.IsSuccessStatusCode || response.RequestMessage?.RequestUri?.Scheme != "https")
                return null;

            return ParseRelease(await response.Content.ReadAsStringAsync(stop));
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException)
        {
            return null;
        }
    }

    public static Uri? ParseRelease(string text)
    {
        string value = text.Trim();
        if (!value.StartsWith("wss://", StringComparison.OrdinalIgnoreCase))
            return null;

        var endpoint = RoomAddress.ParseServer(value);
        return endpoint is { IsLoopback: false } ? endpoint : null;
    }
}
