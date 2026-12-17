using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MechBay;

/// <summary> Gemeinsame, durchsuchbare Pfadliste für Seitenleiste und Gesamtansicht. </summary>
internal partial class ConflictAssets : UserControl
{
    private IReadOnlyList<AssetConflict> _assets = [];

    public ConflictAssets() => InitializeComponent();

    /// <summary> Bei einem neuen Modpaar mit allen geteilten Pfaden beginnen. </summary>
    public void Show(ConflictPair? pair, Texts text)
    {
        CopyPath.Header = text["CopyAsset"];
        CopyPath.IsEnabled = true;
        _assets = pair?.Assets ?? [];
        if (Query.Text.Length == 0)
            Filter();
        else
            Query.Clear();
    }

    private void Search(object sender, TextChangedEventArgs e) => Filter();

    private void Filter()
    {
        var query = Query.Text.Trim();
        Paths.ItemsSource = query.Length == 0 ? _assets : _assets.Where(a => a.Path.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        Hint.Visibility = Query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Count.Text = query.Length == 0 ? $"{_assets.Count}" : $"{Paths.Items.Count} / {_assets.Count}";
        Empty.Visibility = Paths.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (Paths.Items.Count > 0)
            Paths.ScrollIntoView(Paths.Items[0]);
    }

    private void Pick(object sender, MouseButtonEventArgs e)
    {
        var item = Paths.ContainerFromElement((DependencyObject)e.OriginalSource) as ListBoxItem;
        Paths.SelectedItem = item?.DataContext;
        CopyPath.IsEnabled = item != null;
    }

    private void CopyKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
        {
            Copy();
            e.Handled = true;
        }
    }

    private void CopyClick(object sender, RoutedEventArgs e) => Copy();

    private void Copy()
    {
        if (Paths.SelectedItem is not AssetConflict asset)
            return;
        try { Clipboard.SetText(asset.Path); }
        catch (ExternalException)
        {
            MessageBox.Show(Window.GetWindow(this), ((MainViewModel)DataContext).Text["CopyFailed"], "MechBay");
        }
    }
}
