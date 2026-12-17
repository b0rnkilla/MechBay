namespace MechBay;

/// <summary> Lokale Einstellungen ohne Anmeldedaten. </summary>
internal sealed record Settings(string Language = "de", string GameDirectory = "", bool CheckOnStartup = true);

/// <summary> Identität einer Datei innerhalb einer Nexus-Modseite. FileId ist die spielbezogene Download-ID. </summary>
internal sealed record Release(int ModId, string GroupId, string VersionId, int FileId, string Name, string Version,
    string Category, decimal Position, long Bytes = 0, bool SupportsManager = true, DateTimeOffset? UploadedAt = null)
{
    /// <summary> Downloadseite mit genau der gewählten Datei. </summary>
    public string Url => $"{Nexus.FilesPage(ModId)}&file_id={FileId}";

    /// <summary> Archivierte Dateien bleiben für den Versionsvergleich erhalten. </summary>
    public bool Active => Category is "main" or "optional" or "update" or "miscellaneous";

    /// <summary> Eindeutige Auswahl auch bei identischen Versionsbezeichnungen. </summary>
    public string Label => $"{Name}   ·   {Version}   ·   #{FileId}   ·   {Category}";
}

/// <summary> Eine Verknüpfung gilt immer für eine bestimmte Dateireihe, auch bei optionalen Mods. </summary>
internal sealed record Link(string Folder, int ModId, string GroupId, string Name, Release? Installed = null,
    Release? Target = null, bool Pinned = false, string? Digest = null, string? ExpectedDigest = null,
    LocalStamp? Stamp = null, ProfilePlacement? Placement = null);

/// <summary> Die tatsächlichen Angaben der mod.json können vom Nexus-Versionsnamen abweichen. </summary>
internal sealed record LocalStamp(string Version, string Build);

/// <summary> Einmaliger Installationsauftrag für eine aktive Mod des importierten Profils. </summary>
internal sealed record ProfilePlacement(double Order, string GameVersion);

/// <summary> Stand der letzten erfolgreichen Abfrage einer Dateireihe. </summary>
internal sealed record History(string GroupId, DateTimeOffset Checked, Release[] Versions)
{
    /// <summary> Reihenfolge aus Nexus verwenden, da Versionsnamen beliebiger Text sind. </summary>
    public Release? Latest => Versions.Where(v => v.Active).MaxBy(v => v.Position);
}

/// <summary> Aus dem Spiel gelesene Daten. Workshop-Dateien werden nicht verändert. </summary>
internal sealed record LocalMod(string Folder, string Name, string Version, string Author, string Build, double Order, bool Enabled,
    bool Workshop = false, double? OriginalOrder = null, long? Bytes = null);

/// <summary> Eingelesene Installation und übersprungene Einträge. </summary>
internal sealed record Snapshot(string GameVersion, List<LocalMod> Mods, List<string> Warnings)
{
    public ManifestIndex Manifests { get; init; } = new();
}

/// <summary> Vergleicht ausschließlich nachgewiesene Versionen derselben Dateireihe. </summary>
internal sealed record Entry(LocalMod? Local, Link? Source, History? History, bool Failed = false)
{
    /// <summary> Ordnerschlüssel für Profil und Modliste. </summary>
    public string Folder => Local?.Folder ?? Source!.Folder;
    /// <summary> Anzeigename im Modverzeichnis. </summary>
    public string Name => Local?.Name ?? Source!.Name;
    /// <summary> Eine vorgemerkte, fehlende Mod am vorgesehenen Platz anzeigen. </summary>
    public double? Order => Local?.Order ?? Source?.Placement?.Order;
    /// <summary> Formatierte Priorität. </summary>
    public string Priority => Order?.ToString("0.##") ?? "–";
    /// <summary> Lokale Versionsangabe aus der mod.json. </summary>
    public string Version => Local?.Version ?? "–";
    /// <summary> Ein Versionsname allein bestätigt keine konkrete Nexus-Datei oder Archivprüfsumme. </summary>
    public Release? Installed => Local == null || Changed ? null : Source?.Installed;

    private bool Changed => Source?.Stamp is { } stamp
        ? Local != null && (stamp.Version != Local.Version || stamp.Build != Local.Build)
        : History?.Latest is { } latest && Source?.Installed?.VersionId == latest.VersionId && OlderThan(latest);

    /// <summary> Profilpriorität ausschließlich für die bestätigte Installation im passenden Spiel. </summary>
    public double? ProfileOrder(string gameVersion) =>
        Source is { Target: not null, Placement: { } plan } && plan.GameVersion == gameVersion && gameVersion != "–" ? plan.Order : null;

    /// <summary> Nur ein eindeutiger Rückstand innerhalb derselben Dateireihe gilt als Update. </summary>
    private bool OlderThan(Release latest)
    {
        if (Local == null || Local.Version is "" or "–")
            return false;
        var matches = History!.Versions.Where(v => v.GroupId == latest.GroupId &&
            string.Equals(v.Version.Trim(), Local.Version.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
        return matches.Length > 0 && matches.All(v => v.Position < latest.Position);
    }

    /// <summary> Geplante Zieldatei, bei Profilen auf die exakte Version begrenzt. </summary>
    public Release? Download => Source?.Target ?? (Source?.Pinned == true && Installed != null ? Installed : History?.Latest);
    /// <summary> Reihenfolge der Prüfungen verhindert scheinbare Updates durch externe Änderungen. </summary>
    public string State
    {
        get
        {
            if (Local?.Workshop == true)
                return "Workshop";
            if (Source == null)
                return "Unlinked";
            if (Failed)
                return "Failed";
            if (Source.Target != null)
                return "Pending";
            if (Local == null)
                return "Missing";
            if (Changed)
                return History?.Latest is { } available && OlderThan(available) ? "Update" : "Verify";
            if (Source.Installed == null)
                return "Verify";
            if (Source.Pinned)
                return "Pinned";
            if (History?.Latest is not { } latest)
                return "Unknown";

            var current = History.Versions.FirstOrDefault(v => v.VersionId == Source.Installed.VersionId);
            if (current == null || current.GroupId != latest.GroupId)
                return "Verify";
            if (current.VersionId == latest.VersionId)
                return "Current";
            return current.Position < latest.Position ? "Update" : "Verify";
        }
    }
}

/// <summary> Profil ohne lokale Pfade oder Zugangsdaten. </summary>
internal sealed record Profile(int FormatVersion, string Name, string GameVersion, ProfileItem[] Mods);

/// <summary> Exakte Zieldatei und gewünschte Spielpriorität. </summary>
internal sealed record ProfileItem(string Folder, string Name, double Order, Release? File, string? Digest, bool Workshop);
