using System.Windows.Controls;

namespace MechBay;

/// <summary> Stellt Nexus-Upload und lokal bestätigten Download je Dateiversion gegenüber. </summary>
internal partial class FileList : UserControl
{
    private sealed record Choice(Release File, string Detail, string Uploaded, string Downloaded, bool UploadedLater);

    private readonly Texts _text;
    private readonly DownloadHistory _downloads;
    private readonly DateTimeOffset? _lastDownload;

    /// <summary> Die Zuordnung arbeitet weiterhin mit der unveränderten Nexus-Datei. </summary>
    public Release? Selected => (Files.SelectedItem as Choice)?.File;

    public FileList(Texts text, DownloadHistory downloads, DateTimeOffset? lastDownload)
    {
        InitializeComponent();
        _text = text;
        _downloads = downloads;
        _lastDownload = lastDownload;
        LastDownload.Text = lastDownload.HasValue ? text.FileDate(lastDownload) : text["NoDownloadDate"];
        DataContext = text;
    }

    private Choice Describe(Release file)
    {
        string type = file.Category switch
        {
            "main" => _text["MainFile"],
            "optional" => _text["OptionalFile"],
            "old_version" => _text["OldFile"],
            "miscellaneous" => _text["OtherFile"],
            "update" => _text["Update"],
            _ => file.Category
        };
        return new(file, $"{type}  ·  #{file.FileId}", _text.FileDate(file.UploadedAt), _text.FileDate(_downloads.Last(file)), file.UploadedAt > _lastDownload);
    }

    /// <summary> Behält die Vorauswahl auch bei gleichnamigen Dateien eindeutig. </summary>
    public void ShowFiles(List<Release> choices, Release? selected)
    {
        Files.ItemsSource = choices.Select(Describe).ToList();
        Files.SelectedIndex = selected == null ? -1 : choices.IndexOf(selected);
        if (Files.SelectedItem != null)
            Files.ScrollIntoView(Files.SelectedItem);
    }
}
