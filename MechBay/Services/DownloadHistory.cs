using System.Text.Json;

namespace MechBay;

/// <summary> Letzter abgeschlossener MechBay-Download je globaler Nexus-Versions-ID. Bleibt außerhalb der Profile und des Nexus-Caches. </summary>
internal sealed class DownloadHistory
{
    private readonly string _path;
    private readonly Dictionary<string, DateTimeOffset> _dates = [];

    /// <summary> Bei einem Lesefehler dürfen bestehende Daten nicht überschrieben werden. </summary>
    public bool Available { get; private set; } = true;

    public DownloadHistory(string area)
    {
        _path = Path.Combine(area, "downloads.json");
        try
        {
            _dates = Storage.Read<Dictionary<string, DateTimeOffset>>(_path, []);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            Available = false;
        }
    }

    /// <summary> Ein fehlender Eintrag sagt nichts über Downloads im Browser aus. </summary>
    public DateTimeOffset? Last(Release file) => _dates.TryGetValue(file.VersionId, out var date) ? date : null;

    /// <summary> Ein Speicherfehler im Verlauf darf die Installation des bereits geladenen Archivs nicht verhindern. </summary>
    public void Record(Release file, DateTimeOffset completed)
    {
        if (!Available)
            return;

        _dates[file.VersionId] = completed;
        try
        {
            Storage.Write(_path, _dates, backup: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Available = false;
        }
    }
}
