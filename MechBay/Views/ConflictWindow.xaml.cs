using System.Windows;
using System.Windows.Controls;

namespace MechBay;

/// <summary> Alle aktiven Konfliktpaare einschließlich der noch ungespeicherten Prioritäten. </summary>
internal partial class ConflictWindow : Window
{
    public ConflictWindow(MainViewModel model)
    {
        InitializeComponent();
        DataContext = model;
        Title = $"MechBay – {model.Text["Conflicts"]}";
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Pairs.ItemsSource = model.Report.Pairs;
        Empty.Visibility = Pairs.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Assets.Visibility = Pairs.Items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (Pairs.Items.Count > 0)
            Pairs.SelectedIndex = 0;
    }

    private void Pick(object sender, SelectionChangedEventArgs e) =>
        Assets.Show(Pairs.SelectedItem as ConflictPair, ((MainViewModel)DataContext).Text);
}
