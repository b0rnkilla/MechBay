using System.Windows;
using System.Windows.Navigation;

namespace MechBay;

/// <summary> Zeigt die installierte Version und öffnet das Projekt auf Wunsch im Standardbrowser. </summary>
internal partial class AboutWindow : Window
{
    private readonly Action<string> _browse;

    public AboutWindow(Texts text, Action<string> browse)
    {
        _browse = browse;
        InitializeComponent();
        DataContext = text;
        Title = $"MechBay – {text["About"]}";
        VersionLabel.Text = $"{text["Version"]} {App.Version}";
    }

    private void OpenRepository(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        _browse(Repository.NavigateUri.AbsoluteUri);
    }
}
