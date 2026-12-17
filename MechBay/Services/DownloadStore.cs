namespace MechBay;

/// <summary> Nur selbst geladene Archive verwalten. Manuell ausgewählte Dateien bleiben immer am ursprünglichen Ort. </summary>
internal static class DownloadStore
{
    /// <summary> Erst vollständige Downloads erhalten ihren lesbaren Namen. Einen früheren Versuch nie überschreiben. </summary>
    public static async Task<string> ReceiveAsync(string directory, Release file, Func<string, Task> receive)
    {
        Directory.CreateDirectory(directory);
        Game.CheckPath(directory);
        string temporary = Path.Combine(directory, $"{Guid.NewGuid():N}.part");
        try
        {
            await receive(temporary);
            if (new FileInfo(temporary).Length != file.Bytes)
                throw new InvalidDataException("Archive size");

            string name = $"{file.Name} - {file.Version} - {file.FileId}";
            if (!Game.ValidName(name) || name.Length > 100)
                name = $"Nexus-{file.ModId}-{file.FileId}";
            string extension = Extension(temporary);
            string target = Path.Combine(directory, name + extension);
            for (int i = 2; File.Exists(target) || Directory.Exists(target); i++)
                target = Path.Combine(directory, $"{name} ({i}){extension}");
            File.Move(temporary, target);
            return target;
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary> Die Endung stammt aus der Dateisignatur, nie aus einer signierten Nexus-Adresse. </summary>
    private static string Extension(string path)
    {
        using var stream = File.OpenRead(path);
        Span<byte> header = stackalloc byte[6];
        var bytes = header[..stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false)];
        if (bytes.StartsWith("PK"u8))
            return ".zip";
        if (bytes.StartsWith("Rar!"u8))
            return ".rar";
        if (bytes.SequenceEqual(new byte[] { 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C }))
            return ".7z";
        return ".archive";
    }
}
