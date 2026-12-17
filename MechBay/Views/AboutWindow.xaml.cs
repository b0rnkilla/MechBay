using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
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

    private void OpenLink(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        _browse(((Hyperlink)sender).NavigateUri.AbsoluteUri);
    }

    /// <summary> Die Nutzungsbedingungen sind auch in der einzelnen EXE offline verfügbar. </summary>
    internal static string ReadLicenses()
    {
        static string Read(string name)
        {
            using var stream = typeof(AboutWindow).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        return Read("MechBay.License") + "\n\n" + Read("MechBay.Notices");
    }

    private void ShowLicenses(object sender, RoutedEventArgs e)
    {
        var text = (Texts)DataContext;
        var sheet = new Sheet(this, text["Licenses"], text["Close"], 760);
        sheet.Add(new TextBox
        {
            Text = ReadLicenses(), IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
            Height = Math.Min(480, SystemParameters.WorkArea.Height * 0.6),
            VerticalContentAlignment = VerticalAlignment.Top, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        });
        sheet.ShowDialog();
    }
}
