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
internal sealed partial record Row(Entry Data, Texts Text, bool PriorityChanged = false, ModConflicts? Conflicts = null)
{
    public string Label => Text[Data.State];
    public string LocalVersion => Data.Installed?.Version ?? Data.Version;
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
    private List<LocalMod>? _analyzedMods;
    private Snapshot _snapshot = new("–", [], []);
    private List<Link> _links = [];
    private DownloadHistory? _downloads;
    private Nexus? _api;

    [ObservableProperty] private Texts _text = new("de");
    [ObservableProperty] private string _activity = "";
    [ObservableProperty] private string _step = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ConflictTab))] private Row? _selected;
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
    public ConflictReport Report { get; private set; } = new();
    public string ConflictCount => $"{Report.Pairs.Count} {Text[Report.Pairs.Count == 1 ? "Conflict" : "Conflicts"]}";
    public string UncheckedCount => $"{Report.Unchecked} {Text["NotScanned"]}";
    public string ConflictTab => Selected?.Conflicts?.Pairs.Count is > 0 and var count ? $"{Text["Conflicts"]} ({count})" : Text["Conflicts"];
    public string Search { get; set; } = "";
    public int Filter { get; set; }
    public IEnumerable<Row> Visible => Rows.Where(r => (Filter switch
    {
        1 => r.Data.State == "Update", 2 => r.Data.Local?.Workshop == true, 3 => r.Data.Source == null && r.Data.Local?.Workshop == false,
        4 => r.Data.Local?.Enabled == false,
        5 => r.Conflicts?.Pairs.Count > 0, 6 => r.Conflicts?.Overrides > 0, 7 => r.Conflicts?.Overridden > 0,
        8 => r.Conflicts?.FullyOverridden == true, 9 => r.Conflicts?.Total == 0, _ => true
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
        // Jeder Scan und jede Drag-and-drop-Vorschau erzeugt eine neue Liste. Nexus-Abfragen ändern sie nicht.
        var mods = _draft ?? _snapshot.Mods;
        if (!ReferenceEquals(_analyzedMods, mods))
        {
            Report = ConflictAnalyzer.Analyze(_snapshot.Manifests, mods);
            _analyzedMods = mods;
        }
        Rows = entries.OrderByDescending(e => e.Order ?? double.MaxValue)
            .Select(e => new Row(e, Text, changed.Contains(e.Folder), Report.Mods.GetValueOrDefault(e.Folder))).ToList();
        OnPropertyChanged(nameof(ConflictCount));
        OnPropertyChanged(nameof(UncheckedCount));
        OnPropertyChanged(nameof(ConflictTab));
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
        UpgradeLinks();
        Search = "";
        Filter = 0;
        Rebuild();
        Storage.Write(Path.Combine(_home, "settings.json"), config);
        OnPropertyChanged(string.Empty);
    }

    /// <summary> Alte Zuordnungen einmalig ergänzen. Nur nachweislich automatisch gesetzte Fixierungen entfernen. </summary>
    private void UpgradeLinks()
    {
        if (!_links.Any(l => l.Stamp == null && (l.Installed != null || l.Pinned)))
            return;

        Link[] previous = [];
        if (_links.Any(l => l.Pinned && l.Stamp == null && l.Installed != null))
        {
            try { previous = Storage.Read<Link[]>(LinkFile + ".bak", []); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
            {
                // Ohne Nachweis bleibt eine möglicherweise manuelle Fixierung erhalten.
            }
        }

        var updated = _links.ToList();
        for (int i = 0; i < updated.Count; i++)
        {
            var link = updated[i];
            if (link.Stamp != null)
                continue;
            bool automatic = link.Pinned && (link.Target != null || previous.Any(old => old.Pinned &&
                old.Folder == link.Folder && old.Target != null && old.Target.VersionId == link.Installed?.VersionId &&
                old.GroupId == link.GroupId && old.ModId == link.ModId));
            var local = _snapshot.Mods.Find(m => m.Folder.Equals(link.Folder, StringComparison.OrdinalIgnoreCase));
            var entry = new Entry(local, link, _cache.GetValueOrDefault(link.GroupId));
            if (local is { Workshop: false } && entry.Installed != null)
                link = link with { Stamp = new(local.Version, local.Build) };
            updated[i] = automatic ? link with { Pinned = false } : link;
        }
        if (!_links.SequenceEqual(updated))
            SaveLinks(updated);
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
            installed ? null : file, Stamp: installed && mod != null ? new(mod.Version, mod.Build) : null);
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
            (entry.Source.Target is { } target && (target.VersionId != file.VersionId || target.FileId != file.FileId)) ||
            (entry.Local == null && (entry.Source.Placement != null || entry.Folder != $"Nexus-{file.ModId}-{file.GroupId}") &&
                !entry.Folder.Equals(prepared.Folder, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException(Text["WrongArchive"]);

        var next = _links.Where(l => !l.Folder.Equals(entry.Folder, StringComparison.OrdinalIgnoreCase)).ToList();
        if (next.Any(l => l.Folder.Equals(prepared.Folder, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(Text["Duplicate"]);
        next.Add(entry.Source with
        {
            Folder = prepared.Folder, Installed = file, Target = null, Digest = prepared.Digest,
            ExpectedDigest = null, Placement = null, Stamp = prepared.Stamp,
            Pinned = entry.Source.Pinned && entry.Source.Installed?.VersionId == file.VersionId
        });
        double? order = entry.ProfileOrder(GameVersion);
        string backup = await Task.Run(() => prepared.Commit(entry.Local, () => Storage.Write(LinkFile, next), order));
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
                next.Any(l => l.GroupId == target.GroupId && !l.Folder.Equals(item.Folder, StringComparison.OrdinalIgnoreCase)))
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
            _failed.Remove(history.GroupId);
            next.RemoveAll(l => l.Folder.Equals(item.Folder, StringComparison.OrdinalIgnoreCase));
            var installed = present?.Installed;
            next.Add(new(present?.Local?.Folder ?? item.Folder, real.ModId, real.GroupId, real.Name, installed, real,
                Pinned: installed?.VersionId == real.VersionId && present?.Source?.Pinned == true,
                Digest: installed == null ? null : present?.Source?.Digest, ExpectedDigest: item.Digest,
                Stamp: present?.Source?.Stamp, Placement: new(item.Order, profile.GameVersion)));
        }
        StoreCache();
        SaveLinks(next);
        Rebuild();
        return missing;
    }

    public Entry? Find(string folder) => Rows.Find(r => r.Data.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase))?.Data;

    #endregion
}
