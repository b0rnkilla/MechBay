using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MechBay;

/// <summary> Einheitlicher modaler Rahmen für die kleinen Eingabe- und Vergleichsdialoge. </summary>
internal sealed class Sheet : Window
{
    private readonly StackPanel _content = new();
    private readonly WrapPanel _actions = new() { HorizontalAlignment = HorizontalAlignment.Right };

    public Sheet(Window owner, string title, string cancel, double width = 620, string? info = null)
    {
        Owner = owner;
        Title = "MechBay – " + title;
        Width = width;
        MaxHeight = Math.Min(760, SystemParameters.WorkArea.Height - 30);
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Style = (Style)FindResource("WindowStyle");
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        var panel = new DockPanel { Margin = new(23) };
        DockPanel.SetDock(_actions, Dock.Bottom);
        panel.Children.Add(_actions);
        panel.Children.Add(new ScrollViewer { Content = _content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = panel;
        var heading = Add(new DockPanel { Margin = new(0, 0, 0, 12) });
        if (info != null)
        {
            var detail = new TextBlock { Text = info, Style = (Style)FindResource("Muted"), Margin = new(10, 0, 0, 0) };
            DockPanel.SetDock(detail, Dock.Right);
            heading.Children.Add(detail);
        }
        heading.Children.Add(new TextBlock { Text = title, FontSize = 23, FontWeight = FontWeights.SemiBold });
        Action(cancel, () => DialogResult = false).IsCancel = true;
    }

    /// <summary> Fügt ein Feld mit optionaler Beschriftung ein. </summary>
    public T Add<T>(T field, string? caption = null) where T : FrameworkElement
    {
        if (caption != null)
            Note(caption);
        _content.Children.Add(field);
        return field;
    }

    public TextBlock Note(string text) => Add(new TextBlock
    {
        Text = text, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Soft"), Margin = new(0, 8, 0, 8)
    });

    public Button Action(string caption, Action handler, bool primary = false)
    {
        var button = new Button { Content = caption, Margin = new(7, 18, 0, 0) };
        if (primary)
            button.Style = (Style)FindResource("Primary");
        button.Click += (_, _) => handler();
        _actions.Children.Add(button);
        return button;
    }

    public bool Confirm(string caption)
    {
        Action(caption, () => DialogResult = true, true).IsDefault = true;
        return ShowDialog() == true;
    }
}
