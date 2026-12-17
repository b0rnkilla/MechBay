using System.Text.Json.Nodes;

namespace MechBay;

/// <summary> Trennt das Einlesen der Pfade von der wiederholbaren Auswertung einer Loadorder. </summary>
internal static class ConflictAnalyzer
{
    /// <summary> Ein unvollständig lesbares Manifest erlaubt keine Aussage über vollständige Überschreibung. </summary>
    public static HashSet<string> ReadPaths(JsonNode? manifest, CancellationToken token)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (manifest is not JsonArray entries)
            return paths;

        foreach (var item in entries)
        {
            token.ThrowIfCancellationRequested();
            if (item is not JsonValue value || !value.TryGetValue<string>(out var raw) || string.IsNullOrWhiteSpace(raw))
                return [];
            string path = raw.Trim().Replace('\\', '/').TrimStart('/');
            if (path.Length == 0 || path.EndsWith('/') || path.Any(char.IsControl))
                return [];
            while (path.Contains("//", StringComparison.Ordinal))
                path = path.Replace("//", "/");
            paths.Add("/" + path);
        }
        return paths;
    }

    /// <summary> Einmaliger Aufbau während des Scans. Einzelpfade benötigen keinen dauerhaften Eintrag. </summary>
    public static ManifestIndex Index(Dictionary<string, HashSet<string>> manifests, CancellationToken token)
    {
        var index = new ManifestIndex();
        var first = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var shared = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (folder, paths) in manifests)
        {
            index.Totals.Add(folder, paths.Count);
            foreach (string path in paths)
            {
                token.ThrowIfCancellationRequested();
                if (first.TryAdd(path, folder))
                    continue;
                if (!shared.TryGetValue(path, out var owners))
                    shared.Add(path, owners = [first[path]]);
                owners.Add(folder);
            }
        }
        foreach (var (path, owners) in shared.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
            index.Shared.Add((path, owners.ToArray()));
        return index;
    }

    /// <summary> Der Sieger eines Assets wird über alle Beteiligten bestimmt, die Richtung jedes Paars separat. </summary>
    public static ConflictReport Analyze(ManifestIndex index, IEnumerable<LocalMod> mods)
    {
        var result = new ConflictReport();
        var active = mods.Where(m => m.Enabled).ToDictionary(m => m.Folder, StringComparer.OrdinalIgnoreCase);
        foreach (string folder in active.Keys)
            result.Mods.Add(folder, new(index.Totals.GetValueOrDefault(folder)));

        var pairs = new Dictionary<(string, string), ConflictPair>();
        foreach (var (path, folders) in index.Shared)
        {
            var owners = folders.Where(active.ContainsKey).Select(f => active[f])
                .OrderByDescending(m => m.Order).ThenBy(m => m.Folder, StringComparer.OrdinalIgnoreCase).ToArray();
            if (owners.Length < 2)
                continue;
            var asset = new AssetConflict(path, owners[0].Order > owners[1].Order ? owners[0] : null);
            for (int i = 0; i < owners.Length; i++)
            {
                var mod = owners[i];
                var stats = result.Mods[mod.Folder];
                stats.Shared++;
                if (mod.Order < owners[0].Order)
                    stats.Lost++;
                for (int j = i + 1; j < owners.Length; j++)
                {
                    var other = owners[j];
                    var key = (mod.Folder, other.Folder);
                    if (!pairs.TryGetValue(key, out var pair))
                    {
                        pair = new(mod, other);
                        pairs.Add(key, pair);
                        var peer = result.Mods[other.Folder];
                        stats.Pairs.Add(pair);
                        peer.Pairs.Add(pair);
                        if (!pair.Tied)
                        {
                            stats.Overrides++;
                            peer.Overridden++;
                        }
                    }
                    pair.Assets.Add(asset);
                }
            }
        }
        result.Pairs.AddRange(pairs.Values.OrderByDescending(p => p.Tied).ThenByDescending(p => p.Assets.Count)
            .ThenBy(p => p.First.Name).ThenBy(p => p.Second.Name));
        return result;
    }
}
