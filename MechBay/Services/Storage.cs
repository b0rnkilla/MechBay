using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MechBay;

/// <summary> Getrennte Datenbereiche für die Demo und jede ausgewählte Installation. </summary>
internal static class Storage
{
    /// <summary> Lesbare JSON-Dateien mit einheitlichen Schlüsseln. </summary>
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    /// <summary> Datenverzeichnis des angemeldeten Benutzers. </summary>
    public static string Home { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MechBay");

    private static string KeyPath => Path.Combine(Home, "nexus.key");

    /// <summary> Für den Platzhalter genügt die Existenz der Schlüsseldatei. </summary>
    public static bool HasKey => File.Exists(KeyPath);

    /// <summary> Stabile Kennung der Installation ohne Pfad im Dateinamen. </summary>
    public static string Area(Settings settings, string home) => settings.Demo
        ? Path.Combine(home, "Demo")
        : Path.Combine(home, "Installations", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(settings.GameDirectory.ToUpperInvariant())))[..16]);

    /// <summary> Fehlende Dateien liefern den Ausgangswert. Beschädigte Dateien werden nicht unbemerkt überschrieben. </summary>
    public static T Read<T>(string path, T initial) => !File.Exists(path) ? initial : JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) ?? throw new InvalidDataException(path);

    /// <summary> Unbekannte MW5-Felder bleiben beim Anpassen der Priorität erhalten. </summary>
    public static JsonObject Object(string path)
    {
        if (new FileInfo(path).Length > 32 * 1024 * 1024)
            throw new InvalidDataException(path);

        return JsonNode.Parse(File.ReadAllText(path), documentOptions: new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }) as JsonObject
            ?? throw new InvalidDataException(path);
    }

    /// <summary> Schreibt zuerst eine vollständige Datei auf demselben Laufwerk. </summary>
    public static void Write<T>(string path, T value, bool backup = true)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, value, Options);
                stream.Flush(true);
            }

            using var check = JsonDocument.Parse(File.ReadAllBytes(temporary));
            if (File.Exists(path))
                File.Replace(temporary, path, backup ? path + ".bak" : null);
            else
                File.Move(temporary, path);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary> Schlüssel sind nur im aktuellen Windows-Benutzerkonto entschlüsselbar. </summary>
    public static string ReadKey() => HasKey ? Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(KeyPath), null, DataProtectionScope.CurrentUser)) : "";

    /// <summary> Nur nach ausdrücklicher Änderung in der Kontoverwaltung aufrufen. </summary>
    public static void SetKey(string key)
    {
        Directory.CreateDirectory(Home);
        if (key.Length == 0)
            File.Delete(KeyPath);
        else
            File.WriteAllBytes(KeyPath, ProtectedData.Protect(Encoding.UTF8.GetBytes(key), null, DataProtectionScope.CurrentUser));
    }
}
