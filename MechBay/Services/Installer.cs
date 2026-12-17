using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using SharpCompress.Archives;
using SharpCompress.Common;

namespace MechBay;

/// <summary> Bereitet genau einen MW5-Mod außerhalb von Mods vor. Nur bestätigte Änderungen gelangen ins Spiel. </summary>
internal sealed class Installer : IDisposable
{
    private const long MAX_BYTES = 64L * 1024 * 1024 * 1024;
    private readonly string _mods;
    private readonly string _work;
    private readonly string _area;
    private readonly Func<string, bool> _isRunning;

    /// <summary> Temporärer Ordner auf dem Ziellaufwerk für den atomaren Verzeichniswechsel. </summary>
    public Installer(string mods) : this(mods, IsRunning) { }

    /// <summary> Ermittelt den Sicherungsordner, ohne beim Lesen der Einstellungen einen Ordner anzulegen. </summary>
    public static string BackupRoot(string mods) => Path.Combine(Directory.GetParent(mods)!.FullName, ".MechBay");

    /// <summary> Lokale Uhrzeit für die manuelle Wiederherstellung. Gleichzeitige Sicherungen getrennt halten. </summary>
    private string CreateBackup(string prefix)
    {
        string name = Path.Combine(_area, $"{prefix}-{DateTime.Now:yyyy-MM-dd-HHmmss}");
        string path = name;
        for (int i = 2; Directory.Exists(path) || File.Exists(path); i++)
            path = $"{name}-{i}";
        Directory.CreateDirectory(path);
        Game.CheckPath(path);
        return path;
    }

    /// <summary> Tests mit künstlichen Installationen verwenden eine eigene Prozessabfrage. </summary>
    internal Installer(string mods, Func<string, bool> isRunning)
    {
        _isRunning = isRunning;
        _mods = Path.GetFullPath(mods);
        Game.CheckPath(_mods);
        string parent = Directory.GetParent(_mods)!.FullName;
        Game.CheckPath(parent);
        _area = BackupRoot(_mods);
        Directory.CreateDirectory(_area);
        Game.CheckPath(_area);
        _work = Path.Combine(_area, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_work);
    }

    /// <summary> Nur der validierte Einzelordner wird später verschoben. </summary>
    public string Folder { get; private set; } = "";
    /// <summary> Tatsächliche Bezeichnung des Pakets aus dem Archiv. </summary>
    public string Name { get; private set; } = "";
    /// <summary> Lokale Versionsangaben vor der Installation sichern. </summary>
    public LocalStamp? Stamp { get; private set; }
    /// <summary> Archivprüfsumme für den Profilvergleich. </summary>
    public string Digest { get; private set; } = "";
    /// <summary> Vorbereitete Quelldateien. </summary>
    private string Source { get; set; } = "";

    /// <summary> Extrahiert ausschließlich reguläre Dateien. Ungültige Pfade führen zum Abbruch des gesamten Vorgangs. </summary>
    public async Task PrepareAsync(string archive, Release? expected, string? digest, CancellationToken token)
    {
        using var input = File.OpenRead(archive);
        if (expected is { Bytes: > 0 } && input.Length != expected.Bytes)
            throw new InvalidDataException("Archive size");
        Digest = Convert.ToHexString(await SHA256.HashDataAsync(input, token));
        if (digest != null && !string.Equals(digest, Digest, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("DigestMismatch");
        input.Position = 0;
        using var package = ArchiveFactory.OpenArchive(input);

        long available = Math.Min(MAX_BYTES, new DriveInfo(Path.GetPathRoot(_work)!).AvailableFreeSpace - 64 * 1024 * 1024);
        int count = 0;
        byte[] buffer = new byte[128 * 1024];
        if (package.IsSolid || package.Type == ArchiveType.SevenZip)
        {
            using var reader = package.ExtractAllEntries();
            while (reader.MoveToNextEntry())
                await ExtractAsync(reader.Entry, () => reader.OpenEntryStream());
        }
        else
        {
            foreach (var item in package.Entries)
                await ExtractAsync(item, item.OpenEntryStream);
        }

        async Task ExtractAsync(IEntry entry, Func<Stream> open)
        {
            token.ThrowIfCancellationRequested();
            string key = (entry.Key ?? "").Replace('/', '\\');
            if (entry.IsDirectory)
                key = key.TrimEnd('\\');
            if (++count > 50000 || entry.LinkTarget != null || entry.IsEncrypted || key.Split('\\').Any(segment => !Game.ValidName(segment)))
                throw new InvalidDataException("Archive path");
            if (entry.IsDirectory)
                return;

            string output = Path.GetFullPath(Path.Combine(_work, key));
            if (!output.StartsWith(_work + "\\", StringComparison.OrdinalIgnoreCase) || entry.Size > available ||
                Path.GetExtension(output).ToLowerInvariant() is ".exe" or ".dll" or ".bat" or ".cmd" or ".ps1" or ".lnk" or ".com" or ".msi" or ".vbs" or ".scr" or ".url")
                throw new InvalidDataException(key);

            // Lose Beilagen wie READMEs überspringen. Eine mod.json im Archivstamm muss als solche erkennbar bleiben.
            if (!key.Contains('\\') && !key.Equals("mod.json", StringComparison.OrdinalIgnoreCase))
                return;

            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            using var source = open();
            using var file = new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            int read;
            while ((read = await source.ReadAsync(buffer, token)) > 0)
            {
                available -= read;
                if (available < 0)
                    throw new InvalidDataException("Archive size");
                await file.WriteAsync(buffer.AsMemory(0, read), token);
            }
        }

        string[] manifests = Directory.GetFiles(_work, "mod.json", SearchOption.AllDirectories);
        if (manifests.Length != 1)
            throw new InvalidDataException("mod.json");
        // Nur dieser Ordner wird installiert. Andere Beilagen bleiben im temporären Arbeitsverzeichnis.
        Source = Path.GetDirectoryName(manifests[0])!;
        Folder = Path.GetFileName(Source);
        if (Source == _work || !Game.ValidName(Folder) || Folder.Equals("Mods", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("ArchiveFolder");
        if (!Directory.Exists(Path.Combine(Source, "Paks")) || !Directory.EnumerateFiles(Path.Combine(Source, "Paks"), "*.pak", SearchOption.AllDirectories).Any())
            throw new InvalidDataException("MissingPak");
        var manifest = Storage.Object(manifests[0]);
        Stamp = new(manifest["version"]?.ToString() ?? "–", manifest["buildNumber"]?.ToString() ?? "");
        Name = manifest["displayName"]?.ToString() ?? throw new InvalidDataException("displayName");
    }

    private static bool IsRunning(string name)
    {
        var processes = Process.GetProcessesByName(name);
        foreach (var item in processes)
            item.Dispose();
        return processes.Length > 0;
    }

    /// <summary> Prüft bei jedem Schreibvorgang nochmals, ob MW5 läuft. </summary>
    private void EnsureClosed()
    {
        foreach (string process in new[] { "MechWarrior", "MechWarrior-Win64-Shipping" })
            if (_isRunning(process))
                throw new IOException(process);
    }

    private static void PreserveConfig(string old, string target)
    {
        if (!Directory.Exists(old))
            return;
        Game.CheckPath(old);
        Directory.CreateDirectory(target);
        foreach (string file in Directory.EnumerateFiles(old))
        {
            Game.CheckPath(file);
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), true);
        }
        foreach (string directory in Directory.EnumerateDirectories(old))
            PreserveConfig(directory, Path.Combine(target, Path.GetFileName(directory)));
    }

    /// <summary> Sichert alle betroffenen JSON-Dateien vor der ersten Änderung. Workshop-Ordner bleiben unverändert. </summary>
    public string Apply(IEnumerable<LocalMod> changes)
    {
        EnsureClosed();
        string list = Path.Combine(_mods, "modlist.json");
        Game.CheckPath(list);
        var doc = Storage.Object(list);
        var statuses = doc["modStatus"]!.AsObject();
        var writes = new List<(string Path, JsonObject Value)>();
        foreach (var item in changes)
        {
            if (!Game.ValidName(item.Folder))
                throw new InvalidDataException();
            if (!item.Workshop)
            {
                string path = Path.Combine(_mods, item.Folder);
                Game.CheckPath(path);
                string config = Path.Combine(path, "mod.json");
                Game.CheckPath(config);
                var meta = Storage.Object(config);
                meta["locOriginalLoadOrder"] ??= meta["defaultLoadOrder"]?.DeepClone();
                meta["defaultLoadOrder"] = item.Order;
                writes.Add((config, meta));
            }
            var status = (statuses[item.Folder] ??= new JsonObject()).AsObject();
            status["bEnabled"] = item.Enabled;
            status["defaultLoadOrder"] = item.Order;
        }
        writes.Add((list, doc));
        string backup = CreateBackup("Order");
        string Saved(string path) => Path.Combine(backup, Path.GetRelativePath(_mods, path));
        foreach (var (file, _) in writes)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Saved(file))!);
            File.Copy(file, Saved(file));
        }
        int done = 0;
        try
        {
            foreach (var (file, json) in writes)
            {
                Storage.Write(file, json, false);
                done++;
            }
        }
        catch
        {
            foreach (var (file, _) in writes.Take(done))
                File.Copy(Saved(file), file, true);
            throw;
        }
        return backup;
    }

    /// <summary> Der alte Ordner bleibt als Sicherung erhalten. Bei einem Fehler wird auch die Modliste zurückgesetzt. </summary>
    public string Commit(LocalMod? current, Action saveLinks, double? profileOrder = null)
    {
        EnsureClosed();
        if (Name.Length == 0 || current?.Workshop == true || (current != null && !current.Folder.Equals(Folder, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Mod folder");
        string destination = Path.Combine(_mods, Folder);
        if (Directory.Exists(destination) != (current != null))
            throw new IOException(destination);
        string list = Path.Combine(_mods, "modlist.json");
        string backup = CreateBackup("Backup");
        bool hasList = File.Exists(list);
        if (hasList)
        {
            Game.CheckPath(list);
            File.Copy(list, Path.Combine(backup, "modlist.json"));
        }
        var doc = hasList ? Storage.Object(list) : new JsonObject();
        string manifest = Path.Combine(Source, "mod.json");
        var mod = Storage.Object(manifest);
        if (current != null)
        {
            Game.CheckPath(destination);
            Game.CheckPath(Path.Combine(destination, "mod.json"));
            var prior = Storage.Object(Path.Combine(destination, "mod.json"));
            var before = doc["modStatus"]?[Folder];
            if (before != null && ((before["bEnabled"]?.GetValue<bool>() ?? false) != current.Enabled ||
                (before["defaultLoadOrder"]?.GetValue<double>() ?? current.Order) != current.Order))
                throw new IOException("modlist.json");
            PreserveConfig(Path.Combine(destination, "Config"), Path.Combine(Source, "Config"));
            mod["locOriginalLoadOrder"] = prior["locOriginalLoadOrder"]?.DeepClone() ?? mod["defaultLoadOrder"]?.DeepClone();
        }
        if ((profileOrder ?? current?.Order) is { } order)
        {
            mod["locOriginalLoadOrder"] ??= mod["defaultLoadOrder"]?.DeepClone() ?? 0;
            mod["defaultLoadOrder"] = order;
            Storage.Write(manifest, mod, false);
        }
        var statuses = (doc["modStatus"] ??= new JsonObject()).AsObject();
        var status = (statuses[Folder] ??= new JsonObject()).AsObject();
        status["bEnabled"] = profileOrder.HasValue || current?.Enabled == true;
        status["defaultLoadOrder"] = mod["defaultLoadOrder"]?.DeepClone() ?? 0;
        var paths = new JsonArray();
        foreach (string pak in Directory.EnumerateFiles(Path.Combine(Source, "Paks"), "*.pak", SearchOption.AllDirectories))
            paths.Add($"../../../MW5Mercs/Mods/{Folder}/{Path.GetRelativePath(Source, pak).Replace('\\', '/')}");
        status["cachedPakPaths"] = paths;
        string original = Path.Combine(backup, current?.Folder ?? Folder);
        if (current != null)
            Directory.Move(destination, original);

        bool moved = false, wrote = false;
        try
        {
            Directory.Move(Source, destination);
            moved = true;
            Storage.Write(list, doc, false);
            wrote = true;
            saveLinks();
        }
        catch
        {
            if (moved)
                Directory.Move(destination, Source);
            if (current != null)
                Directory.Move(original, destination);
            if (wrote && hasList)
                File.Copy(Path.Combine(backup, "modlist.json"), list, true);
            else if (wrote)
                File.Delete(list);
            throw;
        }
        return backup;
    }

    /// <summary> Entfernt nur den für diesen Vorgang angelegten temporären Ordner. </summary>
    public void Dispose()
    {
        if (Directory.Exists(_work))
            Directory.Delete(_work, true);
    }
}
