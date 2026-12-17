using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace MechBay;

/// <summary> Konfliktanzeige der Modliste. Der Nexus-Status bleibt davon unabhängig. </summary>
internal sealed partial record Row
{
    private string ConflictKey => Conflicts switch
    {
        null => Data.Local == null ? "Missing" : "Off",
        { Total: 0 } => "NoManifest",
        { FullyOverridden: true } => "AllLost",
        { Overrides: > 0, Overridden: > 0 } => "BothWays",
        { Overrides: > 0 } => "Overrides",
        { Overridden: > 0 } => "Overridden",
        { Ties: > 0 } => "Tied",
        _ => "NoOverlap"
    };

    public string NameColor => ConflictKey switch
    {
        "Overrides" => "#C5A3FF", "Overridden" => "#FFD56C", "BothWays" => "#FF9ACC",
        "AllLost" => "#FF817B", "NoManifest" => "#92AEC9", "Off" => "#AAB4C0",
        "Tied" => "#FFAD57", _ => "#EDF1F5"
    };

    public string ConflictStatus => Text[ConflictKey];
    public string ConflictTip => ConflictStatus + (Conflicts?.Pairs.Count > 0 ? "\n" + Text["ConflictHint"] : "");
    public string ConflictCounts
    {
        get
        {
            if (Conflicts == null || Conflicts.Pairs.Count == 0)
                return Conflicts?.Total == 0 ? "?" : "–";
            var counts = new List<string>();
            if (Conflicts.Overrides > 0)
                counts.Add($"↑ {Conflicts.Overrides}");
            if (Conflicts.Overridden > 0)
                counts.Add($"↓ {Conflicts.Overridden}");
            if (Conflicts.Ties > 0)
                counts.Add($"= {Conflicts.Ties}");
            return string.Join("  ", counts);
        }
    }
}

/// <summary> Hintergrund relativ zur markierten Mod, auch bei wiederverwendeten Tabellenzeilen. </summary>
internal sealed class SelectionConflict : IMultiValueConverter
{
    private static readonly Brush _above = new SolidColorBrush(Color.FromRgb(45, 37, 65));
    private static readonly Brush _below = new SolidColorBrush(Color.FromRgb(54, 46, 28));
    private static readonly Brush _tied = new SolidColorBrush(Color.FromRgb(62, 40, 35));

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values is not [Row row, Row selected] || row == selected || selected.Conflicts == null)
            return Brushes.Transparent;
        var pair = selected.Conflicts.Pairs.Find(p => p.Other(selected.Data.Folder).Folder == row.Data.Folder);
        if (pair == null)
            return Brushes.Transparent;
        if (pair.Tied)
            return _tied;
        return pair.First.Folder == row.Data.Folder ? _above : _below;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
