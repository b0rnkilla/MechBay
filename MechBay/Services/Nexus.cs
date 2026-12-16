using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MechBay;

/// <summary> Nexus v3 trennt spielbezogene IDs von globalen IDs und Dateireihen. </summary>
internal sealed class Nexus(HttpClient client, string key)
{
    private const string GAME = "mechwarrior5mercenaries";
    private const string API = "https://api.nexusmods.com/v3/";
    private static readonly HttpClient _download = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });

    /// <summary> Übergibt den API-Key nur an Nexus. Der CDN-Abruf erhält ausschließlich die signierte Adresse. </summary>
    public async Task DownloadAsync(Nxm ticket, Release file, string path, IProgress<long> progress, CancellationToken token)
    {
        if (ticket.ModId != file.ModId || ticket.FileId != file.FileId || !file.SupportsManager ||
            ticket.Expires <= DateTimeOffset.UtcNow.ToUnixTimeSeconds() || key.Length == 0)
            throw new InvalidDataException("NXM");

        string query = $"key={Uri.EscapeDataString(ticket.Key)}&expires={ticket.Expires}";
        var data = await GetAsync($"games/{GAME}/mod-file-versions/{file.FileId}/download-link?{query}", token);
        var url = data.GetProperty("links").EnumerateArray().Select(e => e.GetProperty("url").GetString()).FirstOrDefault();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var source) || source.Scheme != "https" || !source.IsDefaultPort || source.UserInfo.Length != 0 ||
            !(source.Host.EndsWith(".nexusmods.com", StringComparison.OrdinalIgnoreCase) || source.Host.EndsWith(".nexus-cdn.com", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Nexus CDN");

        using var response = await _download.GetAsync(source, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        if (file.Bytes <= 0 || file.Bytes > new DriveInfo(Path.GetPathRoot(path)!).AvailableFreeSpace || response.Content.Headers.ContentLength is long n && n != file.Bytes)
            throw new InvalidDataException("Archive size");
        using var stream = await response.Content.ReadAsStreamAsync(token);
        using var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        byte[] buffer = new byte[128 * 1024];
        long total = 0, last = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, token)) > 0)
        {
            total += read;
            if (total > file.Bytes)
                throw new InvalidDataException("Archive size");
            await target.WriteAsync(buffer.AsMemory(0, read), token);
            if (total - last >= 1024 * 1024)
                progress.Report(last = total);
        }
        if (total != file.Bytes)
            throw new InvalidDataException("Archive size");
    }

    /// <summary> Kanonische MW5-Modseite. </summary>
    public static string Page(int id) => $"https://www.nexusmods.com/{GAME}/mods/{id}";

    /// <summary> Dateiliste zum Vergleich der Download- und Upload-Daten ohne Vorauswahl eines Downloads. </summary>
    public static string FilesPage(int id) => $"{Page(id)}?tab=files";

    /// <summary> Nur MW5-Seiten zulassen. Die optionale Download-ID dient allein zur Vorauswahl. </summary>
    public static bool TryParse(string input, out int mod, out int file)
    {
        mod = file = 0;
        if (!Uri.TryCreate(input.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != "https" || !uri.IsDefaultPort ||
            uri.UserInfo.Length != 0 || uri.Host is not ("nexusmods.com" or "www.nexusmods.com"))
            return false;

        var match = Regex.Match(uri.AbsolutePath, $"^/{GAME}/mods/([0-9]+)/?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        int.TryParse(Regex.Match(uri.Query, @"(?:[?&])file_id=([0-9]+)(?:&|$)").Groups[1].Value, out file);
        return match.Success && int.TryParse(match.Groups[1].Value, out mod) && mod > 0;
    }

    private static string Id(string id) => Regex.IsMatch(id, @"^[0-9]{1,24}$") ? id : throw new InvalidDataException("Nexus ID");

    private async Task<JsonElement> GetAsync(string endpoint, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, API + endpoint);
        request.Headers.Add("Application-Name", "MechBay");
        string version = typeof(Nexus).Assembly.GetName().Version!.ToString(3);
        request.Headers.Add("Application-Version", version);
        request.Headers.UserAgent.ParseAdd($"MechBay/{version}");
        if (key.Length > 0)
            request.Headers.Add("apikey", key);

        using var response = await client.SendAsync(request, token);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>(token)).GetProperty("data");
    }

    /// <summary> Nur aktive Dateireihen abfragen. Die ältere Historie wird bei Bedarf separat geladen. </summary>
    public async Task<(string Title, List<History> Groups)> LookupAsync(int mod, CancellationToken token)
    {
        var info = await GetAsync($"games/{GAME}/mods/{mod}", token);
        var files = await GetAsync($"mods/{Id(info.GetProperty("id").ToString())}/files", token);
        var groups = new List<History>();
        foreach (var file in files.GetProperty("mod_files").EnumerateArray())
            if (file.GetProperty("is_active").GetBoolean())
                groups.Add(await VersionsAsync(mod, file.GetProperty("id").ToString(), token));

        return (info.GetProperty("name").ToString(), groups);
    }

    /// <summary> Speichert keine zeitlich begrenzten Download-URLs. </summary>
    public async Task<History> VersionsAsync(int mod, string group, CancellationToken token)
    {
        var data = await GetAsync($"mod-files/{Id(group)}/versions", token);
        var releases = new List<Release>();
        foreach (var item in data.GetProperty("versions").EnumerateArray())
        {
            string Field(string name) => item.GetProperty(name).ToString();
            if (item.GetProperty("file").GetProperty("id").ToString() != group)
                throw new InvalidDataException("Nexus file");
            DateTimeOffset? uploaded = item.TryGetProperty("uploaded_at", out var date) && date.ValueKind == JsonValueKind.String &&
                date.TryGetDateTimeOffset(out var value) ? value : null;
            releases.Add(new(mod, group, Id(Field("id")), int.Parse(Field("game_scoped_id")), Field("name"),
                Field("version"), Field("category"), decimal.Parse(Field("position"), CultureInfo.InvariantCulture),
                long.Parse(Field("size_in_bytes")), item.GetProperty("supports_mod_managers").GetBoolean(), uploaded));
        }
        return new(group, DateTimeOffset.UtcNow, releases.OrderByDescending(r => r.Position).ToArray());
    }
}
