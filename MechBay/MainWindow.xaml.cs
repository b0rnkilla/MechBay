using System.Diagnostics;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace MechBay;

/// <summary> Fenster, Dateiauswahl und Bestätigungen. Dateioperationen erfolgen über die Dienste. </summary>
public partial class MainWindow : Window
{
    #region Fields

    private readonly MainViewModel _vm;
    private CancellationTokenSource? _pending;
    private bool _ready;
    private Action<Nxm>? _accept;

    #endregion

    #region Properties

    private Texts T => _vm.Text;

    #endregion

    #region Constructor

    public MainWindow() : this(new MainViewModel()) { }

    internal MainWindow(MainViewModel model)
    {
        _vm = model;
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        DataContext = _vm;
        ModList.RestoreLayout(_vm.ColumnFile);
        ConflictDetails.Navigate += SelectPartner;
        ConflictDetails.Overview += ShowConflicts;
        Loaded += Start;
        RefreshLabels();
        Closing += (_, args) =>
        {
            if (_vm.Busy)
            {
                _pending?.Cancel();
                args.Cancel = true;
            }
            else if (_vm.HasOrderChanges && MessageBox.Show(this, T["DiscardOrder"], "MechBay",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                args.Cancel = true;
            if (!args.Cancel)
                Guard(() => ModList.SaveLayout(_vm.ColumnFile));
        };
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(_vm.Selected) or nameof(_vm.Rows) or "")
                RenderRow();
        };
    }

    #endregion

    #region Methods

    private static Visibility ShowIf(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;

    internal static void Browse(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    private void RenderRow()
    {
        var entry = _vm.Selected?.Data;
        Details.Visibility = ShowIf(entry != null);
        ConflictDetails.Show(_vm.Selected);
        Empty.Visibility = ShowIf(!_vm.Visible.Any());
        if (entry == null)
            return;

        Action.Content = T[entry.Local?.Workshop == true ? "Workshop" : entry.Source == null ? "Mapping" :
            entry.Download == null ? "Check" : "Queue"];
        Pin.Content = T[entry.Source?.Pinned == true ? "Unpin" : "Pin"];
        Pin.Visibility = ShowIf(entry.Installed != null && entry.Source?.Target == null);
        Unlink.Visibility = ShowIf(entry.Source != null);
        Rebind.Visibility = ShowIf(entry.Source != null && entry.Local != null);
        Activation.Visibility = ShowIf(entry.Local is { Workshop: false } && _vm.CanWrite);
        Activation.Content = T[entry.Local?.Enabled == true ? "DisableMod" : "EnableMod"];
    }

    private void RefreshLabels()
    {
        _ready = false;
        ModList.SetHeaders(T);
        GermanFlag.Opacity = _vm.Config.Language == "de" ? 1 : 0.72;
        BritishFlag.Opacity = _vm.Config.Language == "en" ? 1 : 0.72;
        GermanMarker.Visibility = ShowIf(_vm.Config.Language == "de");
        BritishMarker.Visibility = ShowIf(_vm.Config.Language == "en");
        Filter.ItemsSource = new[] { T["All"], T["Updates"], T["Workshop"], T["Unlinked"], T["Off"],
            T["WithConflicts"], T["Overrides"], T["Overridden"], T["AllLost"], T["NoManifest"] };
        Filter.SelectedIndex = _vm.Filter;
        Search.Text = _vm.Search;
        Placeholder.Visibility = ShowIf(Search.Text.Length == 0);
        _ready = true;
        RenderRow();
    }

    /// <summary> Nur der aktuell geöffnete Nexus-Dialog kann Browser-Tickets entgegennehmen. </summary>
    internal void Accept(Nxm ticket)
    {
        if (_accept != null)
            _accept(ticket);
        else
            Report(new InvalidOperationException(T["NxmMismatch"]));
    }

    internal string ErrorText(Exception ex) => ex switch
    {
        HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden } => T["AuthError"],
        HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests } => T["RateLimit"],
        IOException { Message: "MechWarrior" or "MechWarrior-Win64-Shipping" } => T["Readme"],
        InvalidDataException { Message: "Archive size" } => T["SizeMismatch"],
        HttpRequestException => T["NetworkError"],
        _ => ex.Message
    };

    private void Report(Exception ex) =>
        MessageBox.Show(this, ErrorText(ex), T["Error"], MessageBoxButton.OK, MessageBoxImage.Warning);

    private async Task RunAsync(Func<CancellationToken, Task> work)
    {
        if (_vm.Busy)
            return;
        _vm.Busy = true;
        Workspace.IsEnabled = false;
        using var cts = new CancellationTokenSource();
        _pending = cts;
        try
        {
            await work(cts.Token);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Report(ex);
        }
        finally
        {
            _vm.FinishActivity();
            _pending = null;
            Workspace.IsEnabled = true;
            _vm.Busy = false;
            RenderRow();
        }
    }

    private void Guard(Action work)
    {
        try { work(); }
        catch (Exception ex) { Report(ex); }
    }

    private async Task ConfigureAsync(Settings current, bool first)
    {
        var lang = new Texts(current.Language);
        var sheet = new Sheet(this, lang[first ? "Welcome" : "Settings"], lang["Cancel"], 660);
        sheet.Note(lang["Intro"]);
        var folder = sheet.Add(new TextBox { Text = current.GameDirectory });
        var folders = sheet.Add(new WrapPanel { Margin = new(0, 7, 0, 8) });
        var browse = new Button { Content = lang["Choose"], Margin = new(0, 0, 8, 0) };
        folders.Children.Add(browse);
        if (!first)
        {
            void AddFolder(string key, string directory)
            {
                var button = new Button { Content = lang[key], ToolTip = directory, Margin = new(0, 0, 8, 0), Padding = new(9, 7, 9, 7) };
                button.Click += (_, _) =>
                {
                    if (Directory.Exists(directory))
                        Guard(() => Browse(directory));
                    else
                        MessageBox.Show(sheet, lang[key == "BackupsFolder" ? "NoBackups" : "NoArchives"], "MechBay");
                };
                folders.Children.Add(button);
            }
            AddFolder("BackupsFolder", Installer.BackupRoot(_vm.Mods));
            AddFolder("DownloadsFolder", _vm.DownloadDirectory);
        }
        browse.Click += (_, _) =>
        {
            string root = Game.RootFromInput(folder.Text);
            var dialog = new OpenFileDialog
            {
                Title = lang["Start"],
                Filter = $"{Game.EXECUTABLE}|{Game.EXECUTABLE}",
                InitialDirectory = Directory.Exists(root) ? root : "",
                CheckFileExists = true
            };
            dialog.FileOk += (_, args) =>
            {
                if (Path.GetFileName(dialog.FileName).Equals(Game.EXECUTABLE, StringComparison.OrdinalIgnoreCase) &&
                    Game.Exists(Game.RootFromInput(dialog.FileName)))
                    return;

                args.Cancel = true;
                MessageBox.Show(sheet, lang["WrongPath"], lang["Start"], MessageBoxButton.OK, MessageBoxImage.Warning);
            };
            if (dialog.ShowDialog(sheet) == true)
                folder.Text = Game.RootFromInput(dialog.FileName);
        };

        var key = sheet.Add(new ApiKeyField(lang, Storage.HasKey, url => Guard(() => Browse(url))), lang["Api"]);
        var automatic = sheet.Add(new CheckBox { Content = lang["Auto"], IsChecked = current.CheckOnStartup });
        var write = sheet.Add(new CheckBox { Content = lang["Unlock"], IsChecked = !first && _vm.CanWrite });
        folder.TextChanged += (_, _) => write.IsChecked = false;
        var accessHint = sheet.Note("");
        void ShowAccess() => accessHint.Text = lang[write.IsChecked == true ? "UnlockInfo" : "ReadOnly"];
        write.Checked += (_, _) => ShowAccess();
        write.Unchecked += (_, _) => ShowAccess();
        ShowAccess();
        if (!first)
            AddNxmControls(sheet, lang);
        var save = sheet.Action(lang["Save"], () => sheet.DialogResult = true, true);
        void Validate() => save.IsEnabled = Game.Exists(Game.RootFromInput(folder.Text));
        folder.TextChanged += (_, _) => Validate();
        Validate();
        bool accepted = sheet.ShowDialog() == true;
        string? change = accepted ? key.Change : null;
        key.Input.Clear();
        if (!accepted)
        {
            if (first)
                Close();
            return;
        }

        string path = Game.RootFromInput(folder.Text);
        if (!Game.Exists(path))
            throw new InvalidOperationException(lang["WrongPath"]);
        if (change != null)
            Storage.SetKey(change);
        var config = current with { GameDirectory = path, CheckOnStartup = automatic.IsChecked == true };
        await LoadAsync(config, write.IsChecked == true);
    }

    /// <summary> Nach Rückkehr aus den Windows-Einstellungen die tatsächliche Auswahl erneut prüfen. </summary>
    private void AddNxmControls(Sheet sheet, Texts lang)
    {
        var association = NxmAssociation.Windows;
        var buttons = sheet.Add(new WrapPanel());
        var connect = new Button { Margin = new(0, 0, 8, 0) };
        var disconnect = new Button { Content = lang["DisconnectNxm"] };
        buttons.Children.Add(connect);
        buttons.Children.Add(disconnect);
        var note = sheet.Note("");

        void Refresh()
        {
            if (association.TryInspect() is not { } status)
            {
                connect.Visibility = disconnect.Visibility = Visibility.Collapsed;
                note.Text = lang["NxmUnavailable"];
                return;
            }
            connect.Visibility = ShowIf(!status.Active);
            connect.Content = lang[status.Registered ? "ChooseNxm" : "ConnectNxm"];
            disconnect.Visibility = ShowIf(status.Registered);
            note.Text = lang[status.Active ? "NxmActive" : status.Registered ? "NxmChooseHelp" : "NxmHelp"];
        }

        connect.Click += (_, _) => Guard(() =>
        {
            association.Connect(status =>
            {
                var prompt = new Sheet(sheet, lang["NxmTitle"], lang["No"], 565);
                prompt.Note(status.Handler == null ? lang["NxmInfo"] : string.Format(lang["NxmTaken"], status.Handler));
                prompt.Note(lang["NxmScope"]);
                prompt.Action(lang["Yes"], () => prompt.DialogResult = true, true);
                return prompt.ShowDialog() == true;
            }, Browse);
            Refresh();
        });
        disconnect.Click += (_, _) => Guard(() =>
        {
            if (MessageBox.Show(sheet, lang["NxmRemove"], "MechBay", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
                association.Unregister();
            Refresh();
        });
        sheet.Activated += (_, _) => Refresh();
        Refresh();
    }

    /// <summary> Beim Öffnen nur einmal lokal einlesen und danach die eingerichteten Dateireihen abfragen. </summary>
    private async Task LoadAsync(Settings config, bool allowChanges)
    {
        await RunAsync(async token =>
        {
            // Eine entzogene Freigabe bleibt auch dann aus, wenn die anschließende Ordnerprüfung abgebrochen wird.
            if (!allowChanges || !string.Equals(config.GameDirectory, _vm.Config.GameDirectory, StringComparison.OrdinalIgnoreCase))
                _vm.RevokeChanges();
            var snapshot = await _vm.ScanAsync(config, token);
            _vm.Open(config, allowChanges, snapshot);
            RefreshLabels();
            if (config.CheckOnStartup && _vm.CanCheck)
                await _vm.CheckAsync(token, rescan: false);
        });
        if (_vm.Mods.Length == 0)
            Close();
    }

    /// <summary> Bei unbekannten lokalen Mods kann die ID direkt hinter dem letzten Schrägstrich ergänzt werden. </summary>
    internal static TextBox CreateNexusInput(Entry? current)
    {
        int id = current?.Source?.ModId ?? Game.Suggestion(current?.Folder ?? "");
        if (id > 0)
            return new TextBox { Text = Nexus.Page(id) };
        if (current?.Local is not { Workshop: false })
            return new TextBox();

        var input = new TextBox { Text = Nexus.MOD_PAGE_PREFIX, CaretIndex = Nexus.MOD_PAGE_PREFIX.Length };
        input.Loaded += (_, _) => input.Focus();
        DataObject.AddPastingHandler(input, (sender, args) =>
        {
            if (input.Text != Nexus.MOD_PAGE_PREFIX || args.DataObject.GetData(DataFormats.UnicodeText) is not string url ||
                !Nexus.TryParse(url, out _, out _))
                return;

            args.CancelCommand();
            input.Text = url.Trim();
            input.CaretIndex = input.Text.Length;
        });
        return input;
    }

    private async Task AddAsync(Entry? current, CancellationToken token)
    {
        var sheet = new Sheet(this, T["Add"], T["Cancel"]);
        var input = sheet.Add(CreateNexusInput(current), "Nexus URL");
        var error = sheet.Note(T["BadUrl"]);
        error.Visibility = Visibility.Collapsed;
        int mod = 0, requested = 0;
        input.TextChanged += (_, _) => error.Visibility = Visibility.Collapsed;
        sheet.Action(T["Lookup"], () =>
        {
            if (!Nexus.TryParse(input.Text, out mod, out requested))
            {
                error.Visibility = Visibility.Visible;
                return;
            }
            sheet.DialogResult = true;
        }, true).IsDefault = true;
        if (sheet.ShowDialog() != true)
            return;

        _vm.Activity = T["Lookup"];
        var (title, groups, lastDownload) = await _vm.LookupAsync(mod, token, includeLastDownload: true);
        _vm.FinishActivity();
        var versions = groups.SelectMany(g => g.Versions).Where(v => v.Category is not ("removed" or "archived")).ToList();
        if (versions.Count == 0)
            throw new InvalidOperationException(T["Unavailable"]);

        var picker = new Sheet(this, title, T["Cancel"], 832);
        picker.Note(T[mod == 178 ? "Extras" : "Group"]);
        var fileList = picker.Add(new FileList(T, _vm.Downloads, lastDownload));
        picker.Note(T[_vm.Downloads.Available ? "DateHelp" : "HistoryUnavailable"]);
        var old = picker.Add(new CheckBox { Content = T["Old"], IsChecked = versions.Any(v => v.FileId == requested && !v.Active) });
        var locals = _vm.Rows.Select(r => r.Data.Local).OfType<LocalMod>().Where(m => !m.Workshop).ToList();
        var local = picker.Add(new ComboBox { ItemsSource = new[] { T["New"] }.Concat(locals.Select(l => $"{l.Name}  ·  {l.Folder}")).ToArray() }, T["Assign"]);
        var installed = picker.Add(new CheckBox { Content = T["Already"] });
        picker.Action(T["OpenInBrowser"], () => Guard(() => Browse(Nexus.FilesPage(mod))));
        var confirm = picker.Action(T["Plan"], () => picker.DialogResult = true, true);
        void Update()
        {
            installed.IsEnabled = local.SelectedIndex > 0;
            confirm.IsEnabled = fileList.Selected != null;
            confirm.Content = T[installed.IsEnabled && installed.IsChecked == true ? "Link" : "Plan"];
        }
        local.SelectionChanged += (_, _) => { installed.IsChecked = false; Update(); };
        installed.Click += (_, _) => Update();
        fileList.Files.SelectionChanged += (_, _) =>
        {
            if (fileList.Selected is not Release r)
                return;
            string normalized = r.Name.Replace(" ", "").Replace("_", "");
            int suggestion = locals.FindIndex(m => current != null ? m.Folder == current.Folder :
                r.Name.Equals(m.Name, StringComparison.OrdinalIgnoreCase) || normalized.Equals(m.Folder.Replace("_", ""), StringComparison.OrdinalIgnoreCase));
            local.SelectedIndex = suggestion + 1;
            installed.IsChecked = false;
            Update();
        };
        void Fill()
        {
            var choices = versions.Where(v => old.IsChecked == true || v.Active).OrderBy(v => v.Category == "main" ? 0 : v.Category == "optional" ? 1 : 2).ToList();
            var preferred = choices.Find(v => v.FileId == requested) ?? choices.Find(v => v.GroupId == current?.Source?.GroupId)
                ?? choices.Find(v => current != null && v.Name.Replace(" ", "").Equals(current.Folder.Replace("_", ""), StringComparison.OrdinalIgnoreCase))
                ?? choices.FirstOrDefault();
            fileList.ShowFiles(choices, preferred);
            Update();
        }
        old.Click += (_, _) => Fill();
        Fill();
        if (picker.ShowDialog() != true || fileList.Selected is not Release selected)
            return;
        _vm.Bind(selected, groups.Single(g => g.GroupId == selected.GroupId), local.SelectedIndex > 0 ? locals[local.SelectedIndex - 1] : null, installed.IsChecked == true);
    }

    private async Task DownloadAsync(Entry entry, CancellationToken token)
    {
        var release = entry.Download ?? throw new InvalidOperationException(T["NoDownload"]);
        string? manual = null;
        Nxm? ticket = null;
        var prompt = new Sheet(this, release.Name, T["Cancel"]);
        prompt.Note(release.Label);
        bool manager = _vm.CanWrite && release.SupportsManager && NxmAssociation.Windows.TryInspect()?.Active == true;
        var info = prompt.Note(T[manager ? "NxmWait" : "ManualDownload"]);
        if (!_vm.CanWrite)
            prompt.Note(T["NoWrite"]);
        prompt.Action(T["Browser"], () => Guard(() => Browse(manager ? Nexus.FilesPage(release.ModId) : release.Url)), manager);
        prompt.Action(T["Archive"], () => prompt.DialogResult = true, !manager).IsEnabled = _vm.CanWrite;
        if (manager)
        {
            _accept = value =>
            {
                if (value.FileId != release.FileId || value.ModId != release.ModId)
                {
                    info.Text = T["NxmMismatch"];
                    return;
                }
                ticket = value;
                prompt.DialogResult = true;
            };
        }
        try
        {
            if (prompt.ShowDialog() != true)
                return;
        }
        finally { _accept = null; }
        if (ticket == null)
        {
            var open = new OpenFileDialog { Filter = "Mod (*.zip, *.rar, *.7z)|*.zip;*.rar;*.7z" };
            if (open.ShowDialog(this) != true)
                return;
            manual = open.FileName;
        }
        await Dispatcher.Yield(DispatcherPriority.Background);
        var download = new DownloadWindow(this, _vm, entry, release, ticket, manual, token) { Owner = this };
        download.ShowDialog();
    }

    private void Apply(IEnumerable<LocalMod> items)
    {
        if (!_vm.CanWrite)
            throw new InvalidOperationException(T["NoWrite"]);
        using var installer = new Installer(_vm.Mods);
        installer.Apply(items);
        _vm.Refresh();
    }

    /// <summary> Status, Modname, Version und Priorität im Profilvergleich bündig ausrichten. </summary>
    internal DockPanel ProfileRow(string state, string name, string version, double order)
    {
        var row = new DockPanel();
        var color = state switch
        {
            "Match" => Color.FromRgb(118, 216, 172),
            "Missing" => Color.FromRgb(255, 137, 128),
            _ => Color.FromRgb(255, 209, 102)
        };
        row.Children.Add(new TextBlock
        {
            Text = T[state], Width = 186, Foreground = new SolidColorBrush(color),
            FontWeight = state == "Match" ? FontWeights.Normal : FontWeights.Bold
        });
        var priority = new TextBlock { Text = $"LO {order:0.##}", Width = 72, TextAlignment = TextAlignment.Right };
        DockPanel.SetDock(priority, Dock.Right);
        row.Children.Add(priority);
        var label = new TextBlock { Text = version, ToolTip = version, Width = 142, TextTrimming = TextTrimming.CharacterEllipsis };
        DockPanel.SetDock(label, Dock.Right);
        row.Children.Add(label);
        row.Children.Add(new TextBlock { Text = name, ToolTip = name, Margin = new(0, 0, 12, 0), TextTrimming = TextTrimming.CharacterEllipsis });
        return row;
    }

    private async Task ProfilesAsync(CancellationToken token)
    {
        var sheet = new Sheet(this, T["Profiles"], T["Close"]);
        sheet.Note(T["ProfileIntro"]);
        var name = sheet.Add(new TextBox { Text = _vm.Title }, T["ProfileName"]);
        int unresolved = _vm.Rows.Count(r => r.Data.Local?.Enabled == true && r.Data.Installed == null);
        sheet.Note($"{T["Unresolved"]} · {unresolved}");
        bool import = false;
        sheet.Action(T["Export"], () => sheet.DialogResult = true);
        sheet.Action(T["Import"], () => { import = true; sheet.DialogResult = true; }, true);
        if (sheet.ShowDialog() != true)
            return;

        const string FILTER = "MechBay (*.mw5profile)|*.mw5profile";
        if (!import)
        {
            string title = string.IsNullOrWhiteSpace(name.Text) ? _vm.Title : name.Text.Trim();
            var save = new SaveFileDialog { FileName = Game.ValidName(title) ? title : "MechBay", DefaultExt = ".mw5profile", Filter = FILTER };
            if (save.ShowDialog(this) == true)
            {
                Storage.Write(save.FileName, Profiles.Create(title, _vm.GameVersion, _vm.Rows.Select(r => r.Data)));
            }
            return;
        }

        var open = new OpenFileDialog { Filter = FILTER };
        if (open.ShowDialog(this) != true)
            return;
        var profile = Profiles.Load(open.FileName);
        var comparison = new Sheet(this, T["Compare"], T["Close"], 780);
        comparison.Note($"{profile.Name}   ·   {T["GameVersion"]}   {_vm.GameVersion} / {profile.GameVersion}");
        var differences = new List<DockPanel>();
        var changes = new List<LocalMod>();
        bool sameGame = profile.GameVersion == _vm.GameVersion && _vm.GameVersion != "–";
        bool applicable = _vm.CanWrite && profile.Mods.Length > 0 && sameGame;
        foreach (var item in profile.Mods)
        {
            var present = _vm.Find(item.Folder);
            string state = Profiles.Compare(item, present);
            differences.Add(ProfileRow(state, item.Name, item.File?.Version ?? "–", item.Order));
            if (state == "Order" && present?.Local != null)
                changes.Add(present.Local with { Enabled = true, Order = item.Order });
            else if (state != "Match")
                applicable = false;
        }
        foreach (var row in _vm.Rows.Where(r => r.Data.Local?.Enabled == true && !profile.Mods.Any(m => m.Folder.Equals(r.Data.Folder, StringComparison.OrdinalIgnoreCase))))
        {
            differences.Add(ProfileRow("Extra", row.Data.Name, row.LocalVersion, row.Data.Local!.Order));
            changes.Add(row.Data.Local! with { Enabled = false });
        }
        comparison.Add(new ListBox { ItemsSource = differences, Height = 290 });
        comparison.Note(T[sameGame ? "ProfilePlan" : "ProfileMismatch"]);
        bool apply = false;
        comparison.Action(T["ProfilesStage"], () => comparison.DialogResult = true);
        comparison.Action(T["ApplyOrder"], () => { apply = true; comparison.DialogResult = true; }, true).IsEnabled = applicable && changes.Count > 0;
        if (comparison.ShowDialog() != true)
            return;

        if (apply)
        {
            if (MessageBox.Show(this, T["ConfirmOrder"], T["Profiles"], MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
                Apply(changes);
            return;
        }
        _vm.Activity = T["ProfilesStage"];
        int count = await _vm.PlanAsync(profile, token);
        _vm.FinishActivity();
        var result = new Sheet(this, T["Profiles"], T["Close"]);
        result.Note($"{T["Queue"]} · {_vm.Queue.Count()}    {T["ProfileMissing"]} · {count}");
        result.ShowDialog();
    }

    #endregion

    #region Events

    private async void Start(object sender, RoutedEventArgs e)
    {
        var settings = new Settings();
        try
        {
            if (Environment.GetCommandLineArgs().Length == 1)
                Guard(NxmAssociation.Windows.RefreshPath);
            settings = Storage.Read(Path.Combine(Storage.Home, "settings.json"), settings);
            if (!Game.Exists(settings.GameDirectory))
            {
                await ConfigureAsync(settings, true);
                return;
            }
            await LoadAsync(settings, false);
        }
        catch (Exception ex)
        {
            Report(ex);
            Close();
        }
    }

    private void OpenConflicts(object sender, RoutedEventArgs e) => ShowConflicts();

    private void ShowConflicts() => new ConflictWindow(_vm) { Owner = this }.ShowDialog();

    private void ToggleUnchecked(object sender, RoutedEventArgs e)
    {
        Search.Clear();
        Filter.SelectedIndex = Filter.SelectedIndex == 9 ? 0 : 9;
    }

    /// <summary> Nur wenn der gewünschte Partner ausgeblendet ist, die Filter zurücksetzen. </summary>
    internal void SelectPartner(string folder)
    {
        var partner = _vm.Rows.Find(r => r.Data.Folder == folder);
        if (partner == null)
            return;
        if (!_vm.Visible.Contains(partner))
        {
            Search.Clear();
            Filter.SelectedIndex = 0;
        }
        _vm.Selected = partner;
        ModList.ScrollIntoView(partner);
    }

    private void OpenAbout(object sender, RoutedEventArgs e)
    {
        var about = new AboutWindow(T, url => Guard(() => Browse(url))) { Owner = this };
        about.ShowDialog();
    }

    private async void Preferences(object sender, RoutedEventArgs e)
    {
        try { await ConfigureAsync(_vm.Config, false); }
        catch (Exception ex) { Report(ex); }
    }
    private void Cancel(object sender, RoutedEventArgs e) => _pending?.Cancel();
    private void SelectLanguage(object sender, RoutedEventArgs e) => Guard(() =>
    {
        if (sender is not Button { Tag: string language } || language == _vm.Config.Language)
            return;
        _vm.SwitchLanguage(language);
        RefreshLabels();
    });

    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (!_ready)
            return;
        _vm.Search = Search.Text;
        Placeholder.Visibility = ShowIf(Search.Text.Length == 0);
        _vm.ApplyFilter();
    }

    private void FilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready)
            return;
        _vm.Filter = Filter.SelectedIndex;
        _vm.ApplyFilter();
    }

    private void RowSelected(object sender, SelectionChangedEventArgs e) => Dispatcher.BeginInvoke(RenderRow);
    private async void Rescan(object sender, RoutedEventArgs e) => await RunAsync(_vm.RescanAsync);
    private async void Check(object sender, RoutedEventArgs e) => await RunAsync(token => _vm.CheckAsync(token));
    private async void Add(object sender, RoutedEventArgs e) => await RunAsync(ct => AddAsync(null, ct));
    private async void ChangeLink(object sender, RoutedEventArgs e) => await RunAsync(ct => AddAsync(_vm.Selected?.Data, ct));
    private async void OpenProfiles(object sender, RoutedEventArgs e) => await RunAsync(ProfilesAsync);

    private async void RowAction(object sender, RoutedEventArgs e) => await RunAsync(async ct =>
    {
        if (_vm.Selected?.Data is not { } entry)
            return;
        if (entry.Local?.Workshop == true && ulong.TryParse(entry.Folder, out ulong id))
            Browse("https://steamcommunity.com/sharedfiles/filedetails/?id=" + id);
        else if (entry.Source == null)
            await AddAsync(entry, ct);
        else if (entry.Download != null)
            await DownloadAsync(entry, ct);
        else
            await _vm.CheckAsync(ct);
    });

    private async void OpenQueue(object sender, RoutedEventArgs e) => await RunAsync(async ct =>
    {
        while (true)
        {
            var items = _vm.Queue.ToList();
            var sheet = new Sheet(this, T["Queue"], T["Close"], 730);
            sheet.Note(items.Count == 0 ? T["EmptyQueue"] : T["QueueInfo"]);
            if (items.Count == 0)
            {
                sheet.ShowDialog();
                return;
            }
            var list = sheet.Add(new ListBox { ItemsSource = items.Select(r => r.Data.Download!.Label).ToList(), SelectedIndex = 0, Height = 220 });
            if (!sheet.Confirm(T["Waiting"]) || list.SelectedIndex < 0)
                return;
            var entry = items[list.SelectedIndex].Data;
            await DownloadAsync(entry, ct);
            if (_vm.Queue.Count() >= items.Count || !_vm.Queue.Any())
                return;
        }
    });

    private void TogglePin(object sender, RoutedEventArgs e) => Guard(() =>
    {
        if (_vm.Selected?.Data.Source is { } link)
            _vm.SetLink(link.Folder, link with { Pinned = !link.Pinned });
    });

    private void RemoveLink(object sender, RoutedEventArgs e) => Guard(() =>
    {
        if (_vm.Selected?.Data.Source is { } link && MessageBox.Show(this, T["Unlink"] + "?", link.Name, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
            _vm.SetLink(link.Folder, null);
    });

    private void ResetColumns(object sender, RoutedEventArgs e) => ModList.ResetLayout();
    private void OpenModsFolder(object sender, RoutedEventArgs e) => Guard(() =>
    {
        if (!Directory.Exists(_vm.Mods))
            throw new DirectoryNotFoundException(_vm.Mods);
        Browse(_vm.Mods);
    });

    private void SaveOrder(object sender, RoutedEventArgs e) => Guard(() => _vm.SaveOrder());
    private void DiscardOrder(object sender, RoutedEventArgs e) => _vm.DiscardOrder();

    private void ToggleActivation(object sender, RoutedEventArgs e) => Guard(() =>
    {
        if (_vm.Selected?.Data.Local is not { Workshop: false } local || !_vm.CanWrite)
            return;
        var sheet = new Sheet(this, local.Name, T["Cancel"]);
        sheet.Note(T["Readme"]);
        if (sheet.Confirm(T[local.Enabled ? "DisableMod" : "EnableMod"]))
            Apply([local with { Enabled = !local.Enabled }]);
    });

    #endregion
}
