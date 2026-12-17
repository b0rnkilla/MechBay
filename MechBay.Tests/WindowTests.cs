using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MechBay.Tests;

/// <summary> Rendert das echte WPF-Fenster ohne Spielzugriff, Benutzerprofil und sichtbare Fenster. </summary>
public sealed class WindowTests
{
    [Fact]
    public void RendersModListInBothLanguages()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            var temp = Directory.CreateTempSubdirectory("mechbay-wpf-");
            try
            {
                var app = new App();
                app.InitializeComponent();
                var vm = new MainViewModel(temp.FullName);
                vm.Open(TestGame.CreateSettings(temp.FullName), false);
                CheckNexusInput(vm);
                var window = new MainWindow(vm);
                var visual = (FrameworkElement)window.Content;
                foreach (string language in new[] { "de", "en" })
                {
                    var button = language == "de" ? window.GermanButton : window.BritishButton;
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Assert.Equal(language, vm.Config.Language);
                    Assert.Equal(language == "de" ? Visibility.Visible : Visibility.Collapsed, window.GermanMarker.Visibility);
                    Assert.Equal(language == "en" ? Visibility.Visible : Visibility.Collapsed, window.BritishMarker.Visibility);
                    int w = language == "de" ? 1140 : 920;
                    int h = language == "de" ? 770 : 620;
                    visual.Measure(new(w, h));
                    visual.Arrange(new Rect(0, 0, w, h));
                    visual.UpdateLayout();
                    Assert.Contains("MECHWARRIOR 5: MERCENARIES", Labels(visual));
                    Assert.DoesNotContain(vm.Text["KeySaved"], Labels(visual));
                    Assert.DoesNotContain(vm.Text["ReadOnly"], Labels(visual));
                    Assert.Equal(14, window.ModList.Items.Count);
                    Assert.Equal("Update", vm.Selected?.Data.State);
                    var names = window.ModList.Columns.Select(c => c.Header).ToArray();
                    Assert.Equal(new object[] { "LO", vm.Text["ModName"], vm.Text["Version"], vm.Text["State"], vm.Text["Size"], vm.Text["FolderName"], "oLO" }, names);
                    Assert.Contains(vm.Text["OpenMods"], Labels(visual));
                    Assert.Contains(vm.Text["HighPriority"], Labels(visual));
                    Assert.Contains(vm.Text["LowPriority"], Labels(visual));
                    Assert.False(window.ModList.AllowDrop);
                    Render(visual, language, w, h);
                    CheckDialogs(vm, window, language);
                }
                CheckTable(window, vm, visual);
                window.Close();
                var reopened = new MainWindow(vm);
                Assert.Equal(0, reopened.ModList.Columns[5].DisplayIndex);
                Assert.Equal(218, reopened.ModList.Columns[2].Width.Value);
                reopened.ModList.ResetLayout();
                reopened.Close();
                var reset = new MainWindow(vm);
                Assert.Equal(5, reset.ModList.Columns[5].DisplayIndex);
                Assert.Equal(128, reset.ModList.Columns[2].Width.Value);
                reset.Close();
                app.Shutdown();
            }
            catch (Exception ex) { error = ex; }
            finally { temp.Delete(true); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)));
        Assert.Null(error);
    }

    private static void CheckTable(MainWindow window, MainViewModel vm, FrameworkElement visual)
    {
        window.GermanButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        vm.Open(vm.Config, true);
        var table = window.ModList;
        void Preview(string name, int width, int height)
        {
            visual.Measure(new(width, height));
            visual.Arrange(new Rect(0, 0, width, height));
            visual.UpdateLayout();
            Render(visual, name, width, height);
        }
        Preview("modliste", 1450, 900);
        Assert.True(table.AllowDrop && table.CanUserReorderColumns && table.CanUserResizeColumns);
        Assert.False(table.CanUserSortColumns);
        var viewer = Assert.IsType<ScrollViewer>(table.Template.FindName("DG_ScrollViewer", table));
        Assert.Equal(0, viewer.ScrollableWidth);
        Assert.Equal(vm.Mods, window.OpenMods.ToolTip);
        var headers = Assert.IsType<DataGridColumnHeadersPresenter>(viewer.Template.FindName("PART_ColumnHeadersPresenter", viewer));
        var original = Assert.IsType<DataGridColumnHeader>(headers.ItemContainerGenerator.ContainerFromIndex(6));
        Assert.Equal(vm.Text["OriginalOrder"], original.ToolTip);
        Assert.IsType<Thumb>(original.Template.FindName("PART_RightHeaderGripper", original));
        var source = vm.Rows.Single(r => r.FolderName == "YetAnotherMechlab");
        var target = vm.Rows.Single(r => r.FolderName == "RealisticHud3");
        var row = Assert.IsType<DataGridRow>(table.ItemContainerGenerator.ContainerFromItem(target));
        var point = row.TranslatePoint(new Point(120, 6), table);
        Assert.Null(table.Target(new Point(120, 10), out _));
        Assert.Same(row, table.Target(point, out bool below));
        Assert.False(below);
        Assert.Same(row, table.Target(new Point(point.X, point.Y + 24), out bool lowerHalf));
        Assert.True(lowerHalf);
        Assert.True(vm.MoveMod(source, target, below));
        Assert.Equal(3, vm.Rows.Count(r => r.PriorityChanged));
        Preview("loadorder", 1450, 900);
        Preview("kompakt", 920, 620);
        Assert.True(viewer.ScrollableWidth > 0);
        Assert.Contains(vm.OrderCaption, Labels(visual));
        Assert.Equal("YetAnotherMechlab", ((Row)table.SelectedItem).FolderName);
        vm.DiscardOrder();

        table.Columns[5].DisplayIndex = 0;
        table.Columns[2].Width = new DataGridLength(218);
        window.BritishButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal("Folder name", table.Columns.Single(c => c.DisplayIndex == 0).Header);
    }

    private static void CheckNexusInput(MainViewModel vm)
    {
        var local = vm.Find("vonBiomes");
        var input = MainWindow.CreateNexusInput(local);
        Assert.Equal("https://www.nexusmods.com/mechwarrior5mercenaries/mods/", input.Text);
        Assert.Equal(input.Text.Length, input.CaretIndex);
        Assert.False(Nexus.TryParse(input.Text, out _, out _));
        input.SelectedText = "178";
        Assert.Equal(Nexus.Page(178), input.Text);

        var pasted = MainWindow.CreateNexusInput(local);
        string url = Nexus.FilesPage(139) + "&file_id=1234";
        var data = new DataObject(DataFormats.UnicodeText, $" {url} ");
        pasted.RaiseEvent(new DataObjectPastingEventArgs(data, false, DataFormats.UnicodeText));
        Assert.Equal(url, pasted.Text);
        Assert.True(Nexus.TryParse(pasted.Text, out int mod, out int file));
        Assert.Equal(139, mod);
        Assert.Equal(1234, file);
        Assert.Empty(MainWindow.CreateNexusInput(null).Text);
        Assert.Equal(Nexus.Page(1009), MainWindow.CreateNexusInput(vm.Find("MechWarriorVR")).Text);
        Assert.Equal(Nexus.Page(459), MainWindow.CreateNexusInput(vm.Find("YetAnotherMechlab")).Text);
    }

    private static void CheckDialogs(MainViewModel vm, Window owner, string language)
    {
        var text = vm.Text;
        string? opened = null;
        var empty = new ApiKeyField(text, false, url => opened = url);
        Assert.Null(empty.Change);
        Assert.Equal(Visibility.Collapsed, empty.Forget.Visibility);
        Assert.Single(((Grid)empty.Input.Parent).Children.Cast<UIElement>());

        var key = new ApiKeyField(text, true, url => opened = url);
        var mask = ((Grid)key.Input.Parent).Children.OfType<TextBlock>().Single();
        Assert.Equal(Visibility.Visible, mask.Visibility);
        Assert.Contains(text["KeySaved"], mask.Text);
        Assert.False(mask.IsHitTestVisible);
        Assert.Empty(key.Input.Password);
        Assert.Null(key.Change);
        key.Input.Password = "  example  ";
        Assert.Equal(Visibility.Collapsed, mask.Visibility);
        Assert.Equal("example", key.Change);
        key.Input.Password = "   ";
        Assert.Null(key.Change);
        key.Input.Clear();
        key.Forget.IsChecked = true;
        Assert.False(key.Input.IsEnabled);
        Assert.Equal(Visibility.Collapsed, mask.Visibility);
        Assert.Equal("", key.Change);
        key.Forget.IsChecked = false;
        Assert.True(key.Input.IsEnabled);
        Assert.Equal(Visibility.Visible, mask.Visibility);
        Assert.Null(key.Change);

        foreach (var field in new[] { empty, key })
        {
            var button = field.Children.OfType<Button>().Single();
            Assert.Equal(text["GetKey"], button.Content);
            Assert.Contains("Personal API Key", field.Children.OfType<TextBlock>().Single().Text);
            opened = null;
            field.Input.Password = "example";
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal("https://www.nexusmods.com/settings/api-keys", opened);
            Assert.Equal("example", field.Change);
            field.Input.Clear();
            Assert.Null(field.Change);
        }

        var prompt = new StackPanel();
        prompt.Children.Add(new TextBlock { Text = text["Api"], Margin = new(0, 0, 0, 8) });
        prompt.Children.Add(empty);
        var preview = new Border { Background = owner.Background, Padding = new(23), Child = prompt };
        TextElement.SetForeground(preview, owner.Foreground);
        TextElement.SetFontSize(preview, owner.FontSize);
        TextElement.SetFontFamily(preview, owner.FontFamily);
        preview.Measure(new(644, double.PositiveInfinity));
        int promptHeight = (int)Math.Ceiling(preview.DesiredSize.Height);
        preview.Arrange(new Rect(0, 0, 644, promptHeight));
        preview.UpdateLayout();
        Render(preview, "key-" + language, 644, promptHeight);

        var choices = TestGame.Catalog.Skip(1).SelectMany(group => group.Versions).ToList();
        var lastDownload = new DateTimeOffset(2026, 6, 27, 8, 10, 0, TimeSpan.Zero);
        vm.Downloads.Record(choices[1], lastDownload);
        var list = new FileList(text, vm.Downloads, lastDownload);
        list.ShowFiles(choices, choices[1]);
        Assert.Same(choices[1], list.Selected);
        var panel = new StackPanel { Margin = new(23) };
        panel.Children.Add(new TextBlock { Text = text["Api"], Margin = new(0, 0, 0, 8) });
        panel.Children.Add(key);
        panel.Children.Add(new TextBlock { Text = text["ChooseFile"], Margin = new(0, 20, 0, 8) });
        var files = new Border { Background = owner.Background, Child = list };
        TextElement.SetForeground(files, owner.Foreground);
        TextElement.SetFontFamily(files, owner.FontFamily);
        files.Measure(new(770, double.PositiveInfinity));
        int fileHeight = (int)Math.Ceiling(files.DesiredSize.Height);
        files.Arrange(new Rect(0, 0, 770, fileHeight));
        files.UpdateLayout();
        Render(files, "files-" + language, 770, fileHeight);
        panel.Children.Add(files);
        panel.Children.Add(new TextBlock { Text = text["DateHelp"], Margin = new(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap });
        var frame = new Border { Background = owner.Background, Child = panel };
        TextElement.SetForeground(frame, owner.Foreground);
        TextElement.SetFontSize(frame, owner.FontSize);
        TextElement.SetFontFamily(frame, owner.FontFamily);
        frame.Measure(new(816, double.PositiveInfinity));
        int height = (int)Math.Ceiling(frame.DesiredSize.Height);
        frame.Arrange(new Rect(0, 0, 816, height));
        frame.UpdateLayout();
        Render(frame, "dialogs-" + language, 816, height);
        var labels = Labels(list).ToList();
        Assert.Contains(text["ModDownload"], labels);
        Assert.Equal(text.FileDate(lastDownload), list.LastDownload.Text);
        Assert.Single(labels, label => label == text["UploadedLater"]);
        Assert.Contains(text["Uploaded"], labels);
        Assert.Contains(text["Downloaded"], labels);
        Assert.Contains(text.FileDate(choices[1].UploadedAt), labels);
        Assert.Contains(text.FileDate(vm.Downloads.Last(choices[1])), labels);
        Assert.Equal(2, labels.Count(label => label == "—"));
        list.ShowFiles([], null);
        Assert.Null(list.Selected);
        var unknown = new FileList(text, vm.Downloads, null);
        Assert.Equal(text["NoDownloadDate"], unknown.LastDownload.Text);
        foreach (var other in new[] { unknown, new FileList(text, vm.Downloads, choices[0].UploadedAt) })
        {
            other.ShowFiles(choices, choices[0]);
            other.Measure(new(770, 350));
            other.Arrange(new Rect(0, 0, 770, 350));
            other.UpdateLayout();
            Assert.Contains(text.FileDate(choices[0].UploadedAt), Labels(other));
            Assert.DoesNotContain(text["UploadedLater"], Labels(other));
        }
    }

    private static IEnumerable<string> Labels(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is TextBlock label)
            {
                if (label.Visibility == Visibility.Visible)
                    yield return label.Text;
            }
            else
                foreach (string value in Labels(child))
                    yield return value;
        }
    }

    private static void Render(FrameworkElement visual, string name, int w, int h)
    {
        var target = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        if (Environment.GetEnvironmentVariable("MECHBAY_PREVIEW") is not { } preview)
            return;

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(target));
        using var stream = File.Create(Path.Combine(preview, name + ".png"));
        encoder.Save(stream);
    }
}
