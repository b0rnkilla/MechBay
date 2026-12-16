using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace MechBay;

/// <summary> Zeigt einen festen Platzhalter über dem leeren Eingabefeld. Der gespeicherte Schlüssel bleibt außerhalb des Dialogs. </summary>
internal sealed class ApiKeyField : Grid
{
    /// <summary> Enthält ausschließlich die neue Eingabe. </summary>
    public PasswordBox Input { get; } = new();

    /// <summary> Eine Löschung erfordert eine ausdrückliche Auswahl und die Übernahme der Einstellungen. </summary>
    public CheckBox Forget { get; } = new();

    /// <summary> Null behält den Schlüssel bei, die leere Zeichenfolge löscht ihn. </summary>
    public string? Change => Forget.IsChecked == true ? "" : Input.Password.Trim() is { Length: > 0 } key ? key : null;

    public ApiKeyField(Texts text, bool saved)
    {
        Children.Add(Input);
        AutomationProperties.SetName(Input, text["Api"]);
        Forget.Content = text["Forget"];
        Forget.Visibility = saved ? Visibility.Visible : Visibility.Collapsed;
        if (!saved)
            return;

        var mask = new TextBlock
        {
            Text = "••••••••••••     " + text["KeySaved"],
            Margin = new(11, 0, 0, 0), IsHitTestVisible = false, Style = (Style)FindResource("Muted")
        };
        Children.Add(mask);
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
