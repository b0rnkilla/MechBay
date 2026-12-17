namespace MechBay;

/// <summary> Pro Scan bleiben nur die Gesamtzahlen und mehrfach belegte Pfade im Speicher. </summary>
internal sealed class ManifestIndex
{
    public Dictionary<string, int> Totals { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<(string Path, string[] Folders)> Shared { get; } = [];
}

/// <summary> Die höchste aktive Priorität entscheidet über den Pfad. Bei Gleichstand bleibt sie ungeklärt. </summary>
internal sealed record AssetConflict(string Path, LocalMod? Winner)
{
    public string Name => System.IO.Path.GetFileName(Path);
}

/// <summary> Ein Modpaar teilt sich eine Liste von Pfaden. Die höhere LO steht vorne. </summary>
internal sealed record ConflictPair(LocalMod First, LocalMod Second)
{
    public bool Tied => First.Order == Second.Order;
    public List<AssetConflict> Assets { get; } = [];
    public LocalMod Other(string folder) => First.Folder == folder ? Second : First;
}

/// <summary> Zählt betroffene und verdrängte Pfade einmal pro Mod, unabhängig von der Anzahl ihrer Konkurrenten. </summary>
internal sealed class ModConflicts(int total)
{
    public int Total { get; } = total;
    public int Shared { get; set; }
    public int Lost { get; set; }
    public bool FullyOverridden => Total > 0 && Lost == Total;
    public List<ConflictPair> Pairs { get; } = [];
    public int Overrides { get; set; }
    public int Overridden { get; set; }
    public int Ties => Pairs.Count - Overrides - Overridden;
}

/// <summary> Ergebnis für die gesamte aktive Modliste, unabhängig von Suchbegriff und Filter. </summary>
internal sealed class ConflictReport
{
    public Dictionary<string, ModConflicts> Mods { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<ConflictPair> Pairs { get; } = [];
    public int Unchecked => Mods.Values.Count(m => m.Total == 0);
}
