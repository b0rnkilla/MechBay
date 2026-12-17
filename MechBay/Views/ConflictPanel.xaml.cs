using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace MechBay;

/// <summary> Zeigt die Beziehungen der markierten Mod und den Vorrang für die einzelnen Assets. </summary>
internal partial class ConflictPanel : UserControl
{
    private sealed record Partner(string Group, LocalMod Mod, ConflictPair Pair)
    {
        public string Count => $"{Pair.Assets.Count} {(Pair.Assets.Count == 1 ? "Asset" : "Assets")}";
    }

    private Row? _row;

    public ConflictPanel() => InitializeComponent();

    public event Action<string>? Navigate;
    public event Action? Overview;

    /// <summary> Eine neue Vorschau behält den markierten Vergleichspartner, sofern er noch beteiligt ist. </summary>
    public void Show(Row? row)
    {
        if (ReferenceEquals(_row, row))
            return;
        var folder = row?.Data.Folder;
        string? selected = _row?.Data.Folder == folder ? (Partners.SelectedItem as Partner)?.Mod.Folder : null;
        _row = row;
        var stats = row?.Conflicts;
        Coverage.Visibility = stats?.Total > 0 ? Visibility.Visible : Visibility.Collapsed;
        Relations.Visibility = stats?.Pairs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Partners.ItemsSource = null;
        if (row == null || stats == null)
        {
            Note.Text = "";
            return;
        }
        Note.Text = row.Text[stats.Total == 0 ? "ManifestHint" : stats.Pairs.Count == 0 ? "ManifestOnly" : "ConflictHelp"];
        if (stats.Ties > 0)
            Note.Text += " " + row.Text["TieHelp"];
        if (stats.Total == 0)
            return;
        Shared.Text = $"{stats.Shared} / {stats.Total}";
        Lost.Text = $"{stats.Lost} / {stats.Total}  ·  {100d * stats.Lost / stats.Total:0.#} %";
        Covered.Width = new GridLength(stats.Lost, GridUnitType.Star);
        Remaining.Width = new GridLength(stats.Total - stats.Lost, GridUnitType.Star);
        if (stats.Pairs.Count == 0)
            return;
        var partners = new List<Partner>();
        foreach (var pair in stats.Pairs)
        {
            string key = pair.Tied ? "Tied" : pair.First.Folder == folder ? "Overrides" : "OverriddenBy";
            partners.Add(new(row.Text[key], pair.Other(row.Data.Folder), pair));
        }
        var view = new ListCollectionView(partners);
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(Partner.Group)));
        Partners.ItemsSource = view;
        Partners.SelectedItem = partners.Find(p => p.Mod.Folder == selected) ?? partners[0];
    }

    private void Pick(object sender, SelectionChangedEventArgs e)
    {
        if (_row != null)
            Assets.Show((Partners.SelectedItem as Partner)?.Pair, _row.Text);
    }

    private void Jump(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && Partners.ContainerFromElement((DependencyObject)e.OriginalSource) is ListBoxItem { DataContext: Partner partner })
            Navigate?.Invoke(partner.Mod.Folder);
    }

    private void JumpKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Partners.SelectedItem is Partner partner)
        {
            e.Handled = true;
            Navigate?.Invoke(partner.Mod.Folder);
        }
    }

    private void OpenOverview(object sender, RoutedEventArgs e) => Overview?.Invoke();
}
