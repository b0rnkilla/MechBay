using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace MechBay;

/// <summary> Führt zur Schlüsselverwaltung bei Nexus. Der gespeicherte Schlüssel bleibt außerhalb des Dialogs. </summary>
internal sealed class ApiKeyField : StackPanel
{
    /// <summary> Enthält ausschließlich die neue Eingabe. </summary>
    public PasswordBox Input { get; } = new();

    /// <summary> Eine Löschung erfordert eine ausdrückliche Auswahl und die Übernahme der Einstellungen. </summary>
    public CheckBox Forget { get; } = new();

    /// <summary> Null behält den Schlüssel bei, die leere Zeichenfolge löscht ihn. </summary>
    public string? Change => Forget.IsChecked == true ? "" : Input.Password.Trim() is { Length: > 0 } key ? key : null;

    public ApiKeyField(Texts text, bool saved, Action<string> openPage)
    {
        var entry = new Grid();
        entry.Children.Add(Input);
        Children.Add(entry);
        AutomationProperties.SetName(Input, text["Api"]);
        var access = new Button
        {
            Content = text["GetKey"], ToolTip = Nexus.API_KEYS_PAGE,
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 7, 0, 7)
        };
        access.Click += (_, _) => openPage(Nexus.API_KEYS_PAGE);
        Children.Add(access);
        Children.Add(new TextBlock
        {
            Text = text[saved ? "KeyStoredHelp" : "KeyHelp"],
            Style = (Style)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.None
        });
        Forget.Content = text["Forget"];
        Forget.Visibility = saved ? Visibility.Visible : Visibility.Collapsed;
        Children.Add(Forget);
        if (!saved)
            return;

        var mask = new TextBlock
        {
            Text = "••••••••••••     " + text["KeySaved"],
            Margin = new(11, 0, 0, 0), IsHitTestVisible = false, Style = (Style)FindResource("Muted")
        };
        entry.Children.Add(mask);
        AutomationProperties.SetHelpText(Input, text["KeySaved"]);
        void Refresh()
        {
            using var password = Input.SecurePassword;
            mask.Visibility = Input.IsEnabled && !Input.IsKeyboardFocusWithin && password.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        Input.IsKeyboardFocusWithinChanged += (_, _) => Refresh();
        Input.PasswordChanged += (_, _) => Refresh();
        Forget.Checked += (_, _) => { Input.IsEnabled = false; Refresh(); };
        Forget.Unchecked += (_, _) => { Input.IsEnabled = true; Refresh(); };
    }
}
