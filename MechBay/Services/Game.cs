using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace MechBay;

/// <summary> Liest die MW5-Installation. Das Einlesen erzeugt keine Verzeichnisse im Spiel. </summary>
internal static class Game
{
    /// <summary> Programmdatei im Stammverzeichnis der Installation. </summary>
    public const string EXECUTABLE = "MechWarrior.exe";

    /// <summary> Modverzeichnis unterhalb des ausgewählten Spielstammordners. </summary>
    public static string DirectoryFor(string root) => Path.Combine(root, "MW5Mercs", "Mods");

    /// <summary> Nur ein einzelner lokaler Ordnername ist als Schlüssel zulässig. </summary>
    public static bool ValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Length <= 180 &&
        name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !name.EndsWith('.') && name == name.Trim() &&
        !Regex.IsMatch(name, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)", RegexOptions.IgnoreCase);

    /// <summary> Verknüpfungen dürfen nicht aus dem vorgesehenen Ziel herausführen. </summary>
    public static void CheckPath(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException(path);
    }

    /// <summary> Prüft die Spielstruktur, ohne MW5 zu starten. </summary>
    public static bool Exists(string root) => Path.IsPathFullyQualified(root) && Directory.Exists(DirectoryFor(root)) && File.Exists(Path.Combine(root, EXECUTABLE));

    /// <summary> Akzeptiert auch einen aus dem Explorer kopierten Dateipfad. Gespeichert wird weiterhin nur der Spielordner. </summary>
    public static string RootFromInput(string input)
    {
        string path = input.Trim().Trim('"');
        return Path.GetFileName(path).Equals(EXECUTABLE, StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(path) ?? "" : path;
    }

    /// <summary> Nicht lesbare Mods und Zusatzwerkzeuge bleiben unangetastet. </summary>
    public static Snapshot Scan(string directory, IProgress<string>? progress = null, CancellationToken token = default)
    {
        string list = Path.Combine(directory, "modlist.json");
        var doc = File.Exists(list) ? Storage.Object(list) : new JsonObject();
        var status = doc["modStatus"]?.AsObject() ?? [];
        var result = new Snapshot(doc["gameVersion"]?.ToString() ?? "–", [], []);
        var manifests = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var directories = Directory.GetDirectories(directory);
        for (int i = 0; i < directories.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            string path = directories[i];
            string name = Path.GetFileName(path);
            progress?.Report($"{i + 1} / {directories.Length}   ·   {name}");
            try
            {
                CheckPath(path);
                string file = Path.Combine(path, "mod.json");
                if (!File.Exists(file))
                    continue;

                CheckPath(file);
                var mod = Storage.Object(file);
                var state = status[name];
                manifests[name] = ConflictAnalyzer.ReadPaths(mod["manifest"], token);
                result.Mods.Add(new(name, mod["displayName"]?.ToString() ?? name, mod["version"]?.ToString() ?? "–",
                    mod["author"]?.ToString() ?? "", mod["buildNumber"]?.ToString() ?? "",
                    Number(state?["defaultLoadOrder"] ?? mod["defaultLoadOrder"]) ?? 0, state?["bEnabled"]?.GetValue<bool>() ?? false,
                    OriginalOrder: Number(mod["locOriginalLoadOrder"]), Bytes: DirectorySize(path, token)));
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or JsonException or UnauthorizedAccessException or InvalidDataException)
            {
                result.Warnings.Add(name);
            }
        }

        foreach (var (id, value) in status)
        {
            if (!ulong.TryParse(id, out _) || value is not JsonObject node)
                continue;

            string pak = node["cachedPakPaths"]?.AsArray().FirstOrDefault()?.ToString().Replace('\\', '/') ?? "";
            if (!pak.Contains($"/workshop/content/784080/{id}/", StringComparison.OrdinalIgnoreCase))
                continue;

            string title = KnownWorkshop.GetValueOrDefault(id) ?? Path.GetFileNameWithoutExtension(pak);
            result.Mods.Add(new(id, title, "–", "Steam Workshop", "", Number(node["defaultLoadOrder"]) ?? 0, node["bEnabled"]?.GetValue<bool>() ?? false, true));
        }

        return result with { Manifests = ConflictAnalyzer.Index(manifests, token) };
    }

    private static double? Number(JsonNode? value) =>
        double.TryParse(value?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double n) && double.IsFinite(n) ? n : null;

    /// <summary> Nur Dateilängen summieren. Verknüpfungen überspringen, unvollständige Summen nicht anzeigen. </summary>
    private static long? DirectorySize(string path, CancellationToken token)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false
        };
        try
        {
            long total = 0;
            foreach (var file in new DirectoryInfo(path).EnumerateFiles("*", options))
            {
                token.ThrowIfCancellationRequested();
                total = checked(total + file.Length);
            }
            return total;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OverflowException) { return null; }
    }

    /// <summary> Namen für Workshop-Einträge mit unklaren PAK-Namen. </summary>
    private static readonly Dictionary<string, string> KnownWorkshop = new()
    {
        ["3703998520"] = "Garrisons Revamp", ["2847720734"] = "vonHUD", ["3599419127"] = "UW Mech Screen Fix",
        ["3509992002"] = "Mod Options", ["2618782558"] = "Infantry No Icons", ["2513326516"] = "Enable Infantry",
        ["2538758256"] = "XenoPax Optimize 4.0", ["2800918766"] = "XenoPax Art Optimizer 3.0", ["2507466797"] = "HeatGauge",
        ["3591997468"] = "Thunder of Succession Wars", ["2898674373"] = "MW2 Betty Ultimate"
    };

    /// <summary> Seitenvorschläge werden nie als bestätigte Installationen gespeichert. </summary>
    public static int Suggestion(string folder) => folder switch
    {
        "YetAnotherMechlab" => 459, "Better_AO" or "Cockpit_light" or "UltraVisualAndWeatherV3" => 178,
        "CockpitGlass" => 256, "Wear_HD" or "Wear_HD_DLC" or "Mech_HD_DLC" or "Mech_HD" or "Planet_HD" or "Cockpit_HD" => 139,
        "MechShaderV2" => 222, "BurningAshes" => 1205, "TTRulezAIMod3" => 269, "LeopardColors" => 705, "LeopardRL" => 1107,
        "Subtle_ArtyMarker" => 303, "RealisticHud3" => 1171, "MechWarriorVR" => 1009, "MMVSuper_4070_1" => 155,
        "3703998520" => 1227, "2847720734" => 585, "3509992002" => 537, "2513326516" => 274, "3591997468" => 1322,
        "2898674373" => 774, _ => 0
    };
}
