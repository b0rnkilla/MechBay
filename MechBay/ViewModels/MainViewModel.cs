using CommunityToolkit.Mvvm.ComponentModel;
using System.Globalization;
using System.Text.Json;

namespace MechBay;

/// <summary> Beschriftungen beider Sprachen werden gemeinsam geladen. </summary>
internal sealed class Texts(string language)
{
    private static readonly Dictionary<string, string[]> _strings = Load();

    /// <summary> Übersetzung für die aktive Sprache. </summary>
    public string this[string key] => _strings[key][language == "en" ? 1 : 0];

    /// <summary> Beide Zeitangaben der Dateiauswahl verwenden die lokale Zeitzone. </summary>
    public string FileDate(DateTimeOffset? date) => date?.ToLocalTime().ToString(language == "en" ? "yyyy-MM-dd HH:mm" : "dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) ?? "—";

    /// <summary> Binäre Größenstufen mit Dezimaltrennzeichen der gewählten Sprache. </summary>
    public string FileSize(long? bytes)
    {
        if (bytes == null)
            return "–";
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double size = bytes.Value;
        int i = 0;
        while (size >= 1024 && i < units.Length - 1)
        {
            size /= 1024;
            i++;
        }
        return size.ToString("0.#", CultureInfo.GetCultureInfo(language == "en" ? "en-US" : "de-DE")) + " " + units[i];
    }

    private static Dictionary<string, string[]> Load()
    {
        using var stream = typeof(Texts).Assembly.GetManifestResourceStream("MechBay.Resources.Strings.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, string[]>>(stream)!;
    }
}

/// <summary> Darstellung einer Zeile mit getrennten lokalen und bestätigten Nexus-Versionen. </summary>
internal sealed record Row(Entry Data, Texts Text, bool PriorityChanged = false)
{
    public string Label => Text[Data.State];
    public string LocalVersion => Data.Source?.Installed?.Version ?? Data.Version;
    public string OriginalOrder => Data.Local?.OriginalOrder?.ToString("0", CultureInfo.InvariantCulture) ?? "–";
    public string Size => Text.FileSize(Data.Local?.Bytes);
    public string FolderName => Data.Local?.Folder ?? "–";
    public string Latest => Data.History?.Latest?.Version ?? "–";
    public string Source => Data.Local?.Workshop == true ? "Steam Workshop" : Data.Source is { } link ? $"Nexus #{link.ModId}" : Text["Local"];
    public string Status => Text[Data.Local == null ? "Missing" : Data.Local.Enabled ? "Enabled" : "Off"];
    public string Color => Data.State switch
    {
        "Update" or "Pending" or "Verify" => "#FFAD57",
        "Current" => "#76D8AC", "Workshop" => "#8CC8FE", "Failed" => "#FF8980", "Pinned" => "#BDACFF", _ => "#B4BECA"
    };
    public string Hint => Text[Data.Local?.Workshop == true ? "SteamHint" : Data.State == "Verify" ? "Uncertain" : "Notice"];
    public string CheckDate => Data.History?.Checked.ToLocalTime().ToString("g") ?? "–";
    public double Opacity => Data.Local?.Enabled == false ? 0.63 : 1;
}

/// <summary> Koordiniert Einlesen, Zuordnungen und Aktualitätsprüfung ohne automatische Installation. </summary>
internal sealed partial class MainViewModel(string? dataRoot = null, Nexus? nexus = null) : ObservableObject
{
    #region Fields

    private readonly string _home = dataRoot ?? Storage.Home;
    private static readonly HttpClient _client = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(35) };
    private readonly Dictionary<string, History> _cache = [];
    private readonly HashSet<string> _failed = [];
    private readonly HashSet<string> _checked = [];
    private Snapshot _snapshot = new("–", [], []);
    private List<Link> _links = [];
    private DownloadHistory? _downloads;
    private Nexus? _api;

    [ObservableProperty] private Texts _text = new("de");
    [ObservableProperty] private string _activity = "";
    [ObservableProperty] private string _step = "";
    [ObservableProperty] private Row? _selected;
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private List<Row> _rows = [];

    #endregion

    #region Properties

    public Settings Config { get; private set; } = new();
    public string Area => Storage.Area(Config, _home);
    public string DownloadDirectory => Path.Combine(Area, "Downloads");
    public string ColumnFile => Path.Combine(_home, "columns.json");
    public DownloadHistory Downloads => _downloads ??= new(Area);
    public string Mods { get; private set; } = "";
    public string GameVersion => _snapshot.GameVersion;
    public bool CanWrite { get; private set; }
    public bool CanCheck => _api != null && _links.Count > 0;
    public string Footer
    {
        get
        {
            string count = _checked.Count + _failed.Count > 0 ? $"{Text["Updated"]} · {_checked.Count}" : $"{_snapshot.Mods.Count} {Text["Scan"]}";
            return $"{count}     {Text["Errors"]} · {_failed.Count + _snapshot.Warnings.Count}";
        }
    }
    public string? ScanWarnings => _snapshot.Warnings.Count == 0 ? null : Text["Broken"] + " · " + string.Join(", ", _snapshot.Warnings);
    public string Title => Text["LocalProfile"];
    public string Summary => $"{Rows.Count} Mods     ·     {Rows.Count(r => r.Data.Local?.Enabled == true)} {Text["active"]}     ·     {Rows.Count(r => r.Data.State == "Update")} {(Rows.Count(r => r.Data.State == "Update") == 1 ? "Update" : "Updates")}";
    public string Search { get; set; } = "";
    public int Filter { get; set; }
    public IEnumerable<Row> Visible => Rows.Where(r => (Filter switch
    {
        1 => r.Data.State == "Update", 2 => r.Data.Local?.Workshop == true, 3 => r.Data.Source == null && r.Data.Local?.Workshop == false,
        4 => r.Data.Local?.Enabled == false, _ => true
    }) && (r.Data.Name.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase) || r.Data.Folder.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase)));

    public IEnumerable<Row> Queue => Rows.Where(r => r.Data.Download != null && r.Data.State is "Update" or "Missing" or "Pending" or "Verify");
    private Nexus Api => _api ?? throw new InvalidOperationException(Text["NoKey"]);
    private string LinkFile => Path.Combine(Area, "mods.json");
    private string CacheFile => Path.Combine(Area, "nexus-cache.json");

    #endregion

    #region Methods

    private void Rebuild(string? select = null)
    {
        select ??= Selected?.Data.Folder;
        var entries = new List<Entry>();
        foreach (var mod in _draft ?? _snapshot.Mods)
        {
            var link = _links.Find(l => l.Folder.Equals(mod.Folder, StringComparison.OrdinalIgnoreCase));
            entries.Add(new(mod, link, link == null ? null : _cache.GetValueOrDefault(link.GroupId), link != null && _failed.Contains(link.GroupId)));
        }
        foreach (var link in _links.Where(l => !entries.Any(e => e.Source == l)))
            entries.Add(new(null, link, _cache.GetValueOrDefault(link.GroupId), _failed.Contains(link.GroupId)));

        var changed = Changes().Select(m => m.Folder).ToHashSet();
        Rows = entries.OrderByDescending(e => e.Local?.Order ?? double.MaxValue).Select(e => new Row(e, Text, changed.Contains(e.Folder))).ToList();
        OnPropertyChanged(nameof(Visible));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(GameVersion));
        OnPropertyChanged(nameof(Footer));
        OnPropertyChanged(nameof(ScanWarnings));
        Selected = Visible.FirstOrDefault(r => r.Data.Folder == select) ?? Visible.FirstOrDefault(r => r.Data.State == "Update") ?? Visible.FirstOrDefault();
    }

    private void SaveLinks(List<Link> updated)
    {
        Storage.Write(LinkFile, updated);
        _links = updated;
        _checked.IntersectWith(updated.Select(l => l.GroupId));
        _failed.IntersectWith(updated.Select(l => l.GroupId));
    }

    private void StoreCache() => Storage.Write(CacheFile, _cache.Values.ToArray());

    /// <summary> Die Freigabe für Änderungen am Spiel gilt nur bis zum Schließen der Anwendung. </summary>
    public void Open(Settings config, bool allowChanges, Snapshot? scanned = null)
    {
        string newArea = Storage.Area(config, _home);
        string root = config.GameDirectory;
        if (!Game.Exists(root))
            throw new DirectoryNotFoundException(Text["WrongPath"]);

        var snapshot = scanned ?? Game.Scan(Game.DirectoryFor(root));
        var histories = Storage.Read<History[]>(Path.Combine(newArea, "nexus-cache.json"), []);
        var links = Storage.Read<List<Link>>(Path.Combine(newArea, "mods.json"), []);
        _api = nexus;
        if (_api == null && _home == Storage.Home && Storage.ReadKey() is { Length: > 0 } key)
            _api = new Nexus(_client, key);
        Config = config;
        _downloads = null;
        Text = new(config.Language);
        Mods = Game.DirectoryFor(root);
        CanWrite = allowChanges;
        _draft = null;
        _failed.Clear();
        _checked.Clear();
        _cache.Clear();
        foreach (var history in histories)
            _cache[history.GroupId] = history;
        _links = links;
        _snapshot = snapshot;
        Search = "";
        Filter = 0;
        Rebuild();
        Storage.Write(Path.Combine(_home, "settings.json"), config);
        OnPropertyChanged(string.Empty);
    }

    /// <summary> Umschalten erfordert keine erneute Anmeldung. </summary>
    public void SwitchLanguage(string language)
    {
        Config = Config with { Language = language };
        Text = new(language);
        Storage.Write(Path.Combine(_home, "settings.json"), Config);
        Rebuild();
        OnPropertyChanged(string.Empty);
    }

    public void Refresh(string? select = null)
    {
        _snapshot = Game.Scan(Mods);
        Rebuild(select);
    }

    /// <summary> Schreibzugriff bei Abwahl oder Ordnerwechsel bereits vor dem neuen Scan sperren. </summary>
    public void RevokeChanges()
    {
        CanWrite = false;
        OnPropertyChanged(nameof(CanWrite));
        OnPropertyChanged(nameof(DragHelp));
    }

    /// <summary> Die Dateisystemabfrage läuft außerhalb des UI-Threads, die Anzeige bleibt bedienbar. </summary>
    public async Task<Snapshot> ScanAsync(Settings settings, CancellationToken token)
    {
        Activity = new Texts(settings.Language)["Scanning"];
        Step = "";
        string title = Activity;
        var progress = new Progress<string>(value =>
        {
            if (Activity == title)
                Step = value;
        });
        try
        {
            return await Task.Run(() => Game.Scan(Game.DirectoryFor(settings.GameDirectory), progress, token), token);
        }
        finally { FinishActivity(); }
    }

    public async Task RescanAsync(CancellationToken token)
    {
        _snapshot = await ScanAsync(Config, token);
        Rebuild();
    }

    public void FinishActivity() => (Activity, Step) = ("", "");

    public void ApplyFilter()
    {
        string? selected = Selected?.Data.Folder;
        OnPropertyChanged(nameof(Visible));
        Selected = Visible.FirstOrDefault(r => r.Data.Folder == selected) ?? Visible.FirstOrDefault();
    }

    /// <summary> Nur ein bestätigter Download für die ausgewählte Release-ID gelangt ins temporäre Archiv. </summary>
    public async Task<string> DownloadAsync(Nxm ticket, Release file, IProgress<long> progress, CancellationToken token)
    {
        if (!CanWrite)
            throw new InvalidOperationException(Text["NoWrite"]);
        string archive = await DownloadStore.ReceiveAsync(DownloadDirectory, file, path => Api.DownloadAsync(ticket, file, path, progress, token));
        Downloads.Record(file, DateTimeOffset.UtcNow);
        return archive;
    }

    public Task<(string Title, List<History> Groups, DateTimeOffset? LastDownload)> LookupAsync(int id, CancellationToken token, bool includeLastDownload = false) =>
        Api.LookupAsync(id, token, includeLastDownload);

    /// <summary> Bei unbekannter Ausgangsversion bleibt die Mod bis zur Bestätigung ungeprüft. </summary>
    public void Bind(Release file, History history, LocalMod? mod, bool installed)
    {
        string folder = mod?.Folder ?? $"Nexus-{file.ModId}-{file.GroupId}";
        if (_links.Any(l => l.GroupId == file.GroupId && l.Folder != folder) || mod?.Workshop == true)
            throw new InvalidOperationException(Text["Duplicate"]);

        var link = new Link(folder, file.ModId, file.GroupId, file.Name, installed ? file : null,
            installed ? null : file, history.Latest?.VersionId != file.VersionId);
        _cache[file.GroupId] = history;
        _failed.Remove(file.GroupId);
        StoreCache();
        SetLink(folder, link);
    }

    public void SetLink(string folder, Link? link)
    {
        var next = _links.Where(l => l.Folder != folder).ToList();
        if (link != null)
            next.Add(link);
        SaveLinks(next);
        Rebuild(folder);
    }

    /// <summary> Prüft pro Dateireihe einmal und kennzeichnet fehlgeschlagene Abrufe explizit. </summary>
    public async Task CheckAsync(CancellationToken token, bool rescan = true)
    {
        if (rescan)
            await RescanAsync(token);
        if (!CanCheck)
            throw new InvalidOperationException(Text[_links.Count == 0 ? "NoLinks" : "NoKey"]);

        var groups = _links.DistinctBy(l => l.GroupId).ToArray();
        _failed.Clear();
        _checked.Clear();
        Activity = Text["Checking"];
        try
        {
            for (int i = 0; i < groups.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                var link = groups[i];
                Step = $"{i + 1} / {groups.Length}   ·   {link.Name}";
                try
                {
                    _cache[link.GroupId] = await Api.VersionsAsync(link.ModId, link.GroupId, token);
                    _checked.Add(link.GroupId);
                }
                catch (HttpRequestException ex) when (ex.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.TooManyRequests)
                {
                    _failed.UnionWith(groups.Skip(i).Select(l => l.GroupId));
                    throw;
                }
                catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException)
                {
                    _failed.Add(link.GroupId);
                }
            }
            StoreCache();
        }
        finally
        {
            FinishActivity();
            Rebuild();
        }
    }

    /// <summary> Bestehende Ordner nur ersetzen, wenn die Zuordnung vor dem Entpacken feststand. </summary>
    public async Task<string> InstallAsync(Installer prepared, Entry entry, Release file)
    {
        if (!CanWrite)
            throw new InvalidOperationException(Text["NoWrite"]);
        if (entry.Source == null || entry.Source.GroupId != file.GroupId || entry.Source.ModId != file.ModId ||
            (entry.Local == null && entry.Folder != $"Nexus-{file.ModId}-{file.GroupId}" && entry.Folder != prepared.Folder))
            throw new InvalidDataException(Text["WrongArchive"]);

        var next = _links.Where(l => l.Folder != entry.Folder).ToList();
        if (next.Any(l => l.Folder.Equals(prepared.Folder, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(Text["Duplicate"]);
        next.Add(entry.Source with { Folder = prepared.Folder, Installed = file, Target = null, Digest = prepared.Digest, ExpectedDigest = null });
        string backup = await Task.Run(() => prepared.Commit(entry.Local, () => Storage.Write(LinkFile, next)));
        _links = next;
        _snapshot = await Task.Run(() => Game.Scan(Mods));
        Rebuild(prepared.Folder);
        return backup;
    }

    /// <summary> Merkt nur serverseitig wiedergefundene, exakte Dateiversionen vor. </summary>
    public async Task<int> PlanAsync(Profile profile, CancellationToken token)
    {
        if (_api == null)
            throw new InvalidOperationException(Text["NoKey"]);

        int missing = 0;
        var next = _links.ToList();
        foreach (var item in profile.Mods)
        {
            var present = Find(item.Folder);
            if (Profiles.Compare(item, present) is "Match" or "Order")
                continue;
            if (item.File is not { } target || item.Workshop || present?.Local?.Workshop == true ||
                next.Any(l => l.GroupId == target.GroupId && l.Folder != item.Folder))
            {
                missing++;
                continue;
            }

            var (_, groups, _) = await LookupAsync(target.ModId, token);
            var history = groups.Find(h => h.GroupId == target.GroupId);
            var real = history?.Versions.FirstOrDefault(v => v.VersionId == target.VersionId && v.FileId == target.FileId && v.Category is not ("removed" or "archived"));
            if (history == null || real == null)
            {
                missing++;
                continue;
            }
            _cache[history.GroupId] = history;
            next.RemoveAll(l => l.Folder == item.Folder);
            next.Add(new(item.Folder, real.ModId, real.GroupId, real.Name, present?.Source?.Installed, real, true, present?.Source?.Digest, item.Digest));
        }
        StoreCache();
        SaveLinks(next);
        Rebuild();
        return missing;
    }

    public Entry? Find(string folder) => Rows.Find(r => r.Data.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase))?.Data;

    #endregion
}
