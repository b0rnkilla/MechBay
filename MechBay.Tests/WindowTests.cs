using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Collections.Concurrent;
using System.IO.Compression;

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
                TestGame.AddManifests(vm.Mods);
                vm.Refresh();
                var window = new MainWindow(vm);
                CheckLegacyLayout(temp.FullName);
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
                    Assert.Equal(new object[] { "LO", vm.Text["ModName"], vm.Text["Version"], vm.Text["State"], vm.Text["Conflicts"], vm.Text["Size"], vm.Text["FolderName"], "oLO" }, names);
                    Assert.Contains(vm.Text["OpenMods"], Labels(visual));
                    Assert.Contains(vm.Text["HighPriority"], Labels(visual));
                    Assert.Contains(vm.Text["LowPriority"], Labels(visual));
                    Assert.False(window.ModList.AllowDrop);
                    Render(visual, language, w, h);
                    CheckDialogs(vm, window, language);
                    CheckProfile(window, vm.Text, language);
                    CheckAbout(window, vm.Text, language);
                    CheckConflicts(vm, window, visual, language);
                }
                CheckTable(window, vm, visual);
                CheckTransfers(window, temp.FullName);
                window.Close();
                var reopened = new MainWindow(vm);
                Assert.Equal(0, reopened.ModList.Columns[6].DisplayIndex);
                Assert.Equal(218, reopened.ModList.Columns[2].Width.Value);
                reopened.ModList.ResetLayout();
                reopened.Close();
                var reset = new MainWindow(vm);
                Assert.Equal(6, reset.ModList.Columns[6].DisplayIndex);
                Assert.Equal(128, reset.ModList.Columns[2].Width.Value);
                reset.Close();
                RenderReadme(temp.FullName);
                app.Shutdown();
            }
            catch (Exception ex) { error = ex; }
            finally { temp.Delete(true); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(35)));
        Assert.Null(error);
    }

    /// <summary> Öffentliche Vorschau mit fiktiven Dateigrößen und Zuordnungen ohne Konto oder Benutzerpfade. </summary>
    private static void RenderReadme(string root)
    {
        var home = Path.Combine(root, "preview");
        var settings = TestGame.CreateSettings(home);
        string mods = Game.DirectoryFor(settings.GameDirectory);
        TestGame.AddManifests(mods);
        var snapshot = Game.Scan(mods);
        var vm = new MainViewModel(home);
        var examples = snapshot.Mods.Select(m => m.Workshop ? m : m with
        {
            Bytes = m.Folder switch
            {
                "YetAnotherMechlab" => 7300000000L, "vonBiomes" => 21600000000L, "vonMissions" => 5100000000L,
                "Cockpit_light" => 691200, "Better_AO" => 448000, _ => (long)m.Order * 437000
            }
        }).ToList();
        vm.Open(settings, false, snapshot with { Mods = examples });
        int id = 91000;
        foreach (var mod in examples.Where(m => !m.Workshop && vm.Find(m.Folder)?.Source == null))
        {
            id++;
            var file = new Release(id, id.ToString(), id.ToString(), id, mod.Name, mod.Version, "main", 1);
            vm.Bind(file, new History(file.GroupId, DateTimeOffset.UtcNow, [file]), mod, true);
        }
        var window = new MainWindow(vm);
        window.ConflictTab.IsChecked = true;
        var visual = (FrameworkElement)window.Content;
        foreach (var (language, button, name) in new[]
        {
            ("de", window.GermanButton, "readme"),
            ("en", window.BritishButton, "readme-en")
        })
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.SelectPartner("Better_AO");
            visual.Measure(new(1450, 900));
            visual.Arrange(new Rect(0, 0, 1450, 900));
            visual.UpdateLayout();
            Assert.Equal(language, vm.Config.Language);
            Assert.Contains(vm.Text["AllLost"], Labels(visual));
            Assert.Contains(vm.Text["OffBadge"], Labels(visual));
            Render(visual, name, 1450, 900);
        }
        window.Close();
    }

    private static void CheckLegacyLayout(string root)
    {
        string path = Path.Combine(root, "legacy.json");
        string[] old = ["LO", "oLO", "ModName", "Version", "State", "Size", "FolderName"];
        Storage.Write(path, old.Select(id => new { id, width = id == "ModName" ? 260 : 98 }));
        var table = new ModTable();
        table.RestoreLayout(path);
        var columns = table.Columns.OrderBy(c => c.DisplayIndex).ToArray();
        Assert.Equal(new[] { "LO", "oLO", "ModName", "Version", "State", "Conflicts", "Size", "FolderName" },
            columns.Select(c => c.SortMemberPath));
        Assert.Equal(260, columns[2].Width.Value);
        Assert.Equal(106, columns[5].Width.Value);
    }

    private static void CheckConflicts(MainViewModel vm, MainWindow window, FrameworkElement visual, string language)
    {
        Assert.Equal(vm.ConflictCount, window.ShowPairs.Content);
        window.ConflictTab.IsChecked = true;
        window.Filter.SelectedIndex = 8;
        visual.UpdateLayout();
        Assert.Equal("Better_AO", vm.Selected?.FolderName);
        var panel = window.ConflictDetails;
        Assert.Single(panel.Partners.Items.Cast<object>());
        Assert.Contains(vm.Text["AllLost"], Labels(panel));
        Assert.Equal("1 / 1", panel.Shared.Text);
        Assert.Equal("WeatherAndSky.uasset", ((AssetConflict)panel.Assets.Paths.Items[0]).Name);
        panel.Assets.Query.Text = "not-in-the-path";
        Assert.Empty(panel.Assets.Paths.Items.Cast<object>());
        panel.Assets.Query.Text = "LIGHTING";
        Assert.Single(panel.Assets.Paths.Items.Cast<object>());
        window.SelectPartner("vonBiomes");
        Assert.Equal(0, window.Filter.SelectedIndex);
        Assert.True(window.ConflictTab.IsChecked);
        window.SelectPartner("Better_AO");
        visual.Measure(new(1450, 900));
        visual.Arrange(new Rect(0, 0, 1450, 900));
        visual.UpdateLayout();
        Assert.Equal(Visibility.Visible, panel.Relations.Visibility);
        Render(visual, "conflicts-" + language, 1450, 900);

        var overview = new ConflictWindow(vm);
        var frame = (FrameworkElement)overview.Content;
        var border = new Border { Background = overview.Background, DataContext = vm };
        overview.Content = null;
        border.Child = frame;
        TextElement.SetForeground(border, overview.Foreground);
        TextElement.SetFontSize(border, overview.FontSize);
        TextElement.SetFontFamily(border, overview.FontFamily);
        border.Measure(new(970, 568));
        border.Arrange(new Rect(0, 0, 970, 568));
        border.UpdateLayout();
        Assert.Equal(5, overview.Pairs.Items.Count);
        Assert.Single(overview.Assets.Paths.Items.Cast<object>());
        Render(border, "pairs-" + language, 970, 568);
        overview.Close();
        Assert.Contains(vm.Text["OffBadge"], Labels(visual));
        window.SelectPartner("Cockpit_light");
        Assert.Equal(Visibility.Collapsed, panel.Relations.Visibility);
        Assert.Equal(Visibility.Collapsed, panel.Coverage.Visibility);
        Assert.Equal(vm.Text["NoOverlap"], vm.Selected?.ConflictStatus);
        window.DetailTab.IsChecked = true;
        window.SelectPartner("YetAnotherMechlab");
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
        vm.Activity = vm.Text["Checking"];
        vm.Step = "10 / 14   ·   Cockpit Glass";
        Preview("update-check", 1140, 770);
        Assert.Contains(vm.Step, Labels(visual));
        Assert.Contains("Spielversion: 1.16.405", Labels(visual));
        vm.FinishActivity();
        Preview("modliste", 1450, 900);
        Assert.True(table.AllowDrop && table.CanUserReorderColumns && table.CanUserResizeColumns);
        Assert.False(table.CanUserSortColumns);
        var viewer = Assert.IsType<ScrollViewer>(table.Template.FindName("DG_ScrollViewer", table));
        Assert.Equal(0, viewer.ScrollableWidth);
        Assert.Equal(vm.Mods, window.OpenMods.ToolTip);
        var headers = Assert.IsType<DataGridColumnHeadersPresenter>(viewer.Template.FindName("PART_ColumnHeadersPresenter", viewer));
        var original = Assert.IsType<DataGridColumnHeader>(headers.ItemContainerGenerator.ContainerFromIndex(7));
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

        table.Columns[6].DisplayIndex = 0;
        table.Columns[2].Width = new DataGridLength(218);
        window.BritishButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal("Folder name", table.Columns.Single(c => c.DisplayIndex == 0).Header);
    }

    /// <summary> Führt das Downloadfenster auf dem WPF-Thread mit lokalen Antworten und ohne sichtbare Oberfläche aus. </summary>
    private static void CheckTransfers(MainWindow owner, string root)
    {
        var previous = SynchronizationContext.Current;
        using var context = new TransferContext();
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            foreach (string scenario in new[] { "error", "cancel", "success", "manual" })
            {
                string home = Path.Combine(root, scenario);
                var config = TestGame.CreateSettings(home);
                var release = new Release(256, "2561", "90006", 90006, "Cockpit Glass", "pre-0.99b", "main", 2);
                string archive = TestGame.Package(home, release);
                if (scenario == "error")
                {
                    using var package = ZipFile.Open(archive, ZipArchiveMode.Update);
                    package.GetEntry("CockpitGlass/Paks/Test.pak")!.Delete();
                }
                byte[] zip = File.ReadAllBytes(archive);
                release = release with { Bytes = zip.Length };
                using var client = new HttpClient(new ManagerTests.FakeApi());
                using var cdn = new HttpClient(new ManagerTests.FakeDownload(zip));
                var vm = new MainViewModel(home, new Nexus(client, "test", cdn));
                vm.Open(config, true);
                vm.Bind(release, new History(release.GroupId, DateTimeOffset.UtcNow, [release]), vm.Find("CockpitGlass")!.Local, false);
                var entry = vm.Find("CockpitGlass")!;
                long expires = DateTimeOffset.UtcNow.AddMinutes(2).ToUnixTimeSeconds();
                var ticket = Nxm.Parse($"nxm://mechwarrior5mercenaries/mods/256/files/90006?key=test%2Bvalue&expires={expires}");
                bool manual = scenario == "manual";
                var dialog = new DownloadWindow(owner, vm, entry, release, manual ? null : ticket, manual ? archive : null, default);
                void Preview(string name)
                {
                    var frame = (FrameworkElement)dialog.Content;
                    frame.Measure(new Size(610, double.PositiveInfinity));
                    int h = (int)Math.Ceiling(frame.DesiredSize.Height);
                    frame.Arrange(new Rect(0, 0, 610, h));
                    frame.UpdateLayout();
                    Render(frame, "download-" + name, 610, h);
                }
                string footer = vm.Footer;
                var task = dialog.ProcessAsync(_ => false);
                context.PumpUntil(() => task.IsCompleted || dialog.Install.Visibility == Visibility.Visible);
                if (scenario != "error")
                {
                    Assert.False(task.IsCompleted);
                    Assert.Equal(vm.Text["Confirm"], dialog.Phase.Text);
                    Assert.Equal("Pending", vm.Find("CockpitGlass")!.State);
                    if (scenario == "success")
                        Preview("confirm");
                    var action = scenario == "cancel" ? dialog.Dismiss : dialog.Install;
                    action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    context.PumpUntil(() => task.IsCompleted);
                }
                task.GetAwaiter().GetResult();
                Assert.Equal(footer, vm.Footer);
                Assert.Equal(vm.Text["Close"], dialog.Dismiss.Content);
                Assert.Equal(manual ? Visibility.Collapsed : Visibility.Visible, dialog.BrowserHint.Visibility);
                Assert.True(File.Exists(archive));
                if (scenario == "error" || scenario == "cancel")
                {
                    Assert.Equal("Pending", vm.Find("CockpitGlass")!.State);
                    Assert.Equal(Visibility.Visible, dialog.OpenFolder.Visibility);
                    Assert.Equal(zip, File.ReadAllBytes(dialog.SavedFile.Text));
                    if (scenario == "error")
                    {
                        Assert.Equal(vm.Text["MissingPak"], dialog.Description.Text);
                        Assert.Equal(vm.Text["ManualAdvice"], dialog.Advice.Text);
                        Preview("error");
                    }
                }
                else
                {
                    Assert.Equal(vm.Text["Success"], dialog.Phase.Text);
                    Assert.Equal("Current", vm.Find("CockpitGlass")!.State);
                    Assert.Equal(Visibility.Collapsed, dialog.OpenFolder.Visibility);
                    if (!manual)
                    {
                        Assert.Empty(Directory.GetFiles(vm.DownloadDirectory));
                        Preview("success");
                    }
                }
                dialog.Close();
            }
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    /// <summary> Nur Fortsetzungen des Tests zulassen. Der WPF-Dispatcher darf keine echte App starten. </summary>
    private sealed class TransferContext : SynchronizationContext, IDisposable
    {
        private readonly BlockingCollection<Action> _callbacks = new();

        public override void Post(SendOrPostCallback callback, object? state) => _callbacks.Add(() => callback(state));

        public void PumpUntil(Func<bool> ready)
        {
            while (!ready())
            {
                Assert.True(_callbacks.TryTake(out var action, TimeSpan.FromSeconds(5)));
                action();
            }
        }

        public void Dispose() => _callbacks.Dispose();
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

    private static void CheckAbout(MainWindow main, Texts text, string language)
    {
        Assert.Equal(text["About"], main.AboutButton.Content);
        string? opened = null;
        var about = new AboutWindow(text, url => opened = url);
        var frame = (FrameworkElement)about.Content;
        TextElement.SetForeground(frame, about.Foreground);
        TextElement.SetFontSize(frame, about.FontSize);
        TextElement.SetFontFamily(frame, about.FontFamily);
        frame.Measure(new(364, double.PositiveInfinity));
        frame.UpdateLayout();
        frame.Measure(new(364, double.PositiveInfinity));
        int height = (int)Math.Ceiling(frame.DesiredSize.Height);
        frame.Arrange(new Rect(0, 0, 364, height));
        frame.UpdateLayout();
        var labels = Labels(frame).ToList();
        Assert.Contains("MechBay", labels);
        Assert.Contains($"{text["Version"]} {App.Version}", labels);
        Assert.Contains(text["CreatedBy"], labels);
        Assert.Contains(text["IssueLink"], labels);
        Assert.Contains(text["CoffeeLink"], labels);
        Assert.Contains(text["Licenses"], labels);
        Assert.Contains(text["Close"], labels);
        Assert.Null(opened);
        Render(frame, "about-" + language, 364, height);
        void CheckLink(Hyperlink link, string target)
        {
            opened = null;
            var request = new RequestNavigateEventArgs(link.NavigateUri, "") { RoutedEvent = Hyperlink.RequestNavigateEvent };
            link.RaiseEvent(request);
            Assert.True(request.Handled);
            Assert.Equal(target, opened);
        }
        CheckLink(about.Repository, "https://github.com/b0rnkilla/MechBay");
        CheckLink(about.Issues, "https://github.com/b0rnkilla/MechBay/issues");
        CheckLink(about.Coffee, "https://www.paypal.com/paypalme/b0rnkillafpv");
        var licenses = AboutWindow.ReadLicenses();
        Assert.Contains("MechBay Personal Use License", licenses);
        Assert.Contains("SharpCompress", licenses);
        Assert.Contains("CommunityToolkit.Mvvm", licenses);
        about.Close();
    }

    private static void CheckProfile(MainWindow owner, Texts text, string language)
    {
        var list = new ListBox();
        foreach (var (state, name, version, order, color) in new[]
        {
            ("Match", "vonMissions", "9.1", 26, "#FF76D8AC"),
            ("Missing", "Better_AO", "1.1", 25, "#FFFF8980"),
            ("Order", "ColorHeatGaugeAlternative", "1.0", 24, "#FFFFD166"),
            ("Different", "Cockpit Glass", "pre-0.99b", 23, "#FFFFD166")
        })
        {
            var row = owner.ProfileRow(state, name, version, order);
            var label = (TextBlock)row.Children[0];
            Assert.Equal(text[state], label.Text);
            Assert.Equal(color, label.Foreground.ToString());
            Assert.Equal(state == "Match" ? FontWeights.Normal : FontWeights.Bold, label.FontWeight);
            list.Items.Add(row);
        }
        list.Measure(new(718, 180));
        list.Arrange(new Rect(0, 0, 718, 180));
        list.UpdateLayout();
        Render(list, "profile-" + language, 718, 180);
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
