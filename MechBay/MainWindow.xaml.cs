using System.Diagnostics;
using System.Net;
using System.Windows;
using System.Windows.Controls;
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
        DataContext = _vm;
        Loaded += Start;
        RefreshLabels();
        Closing += (_, args) =>
        {
            if (_vm.Busy)
            {
                _pending?.Cancel();
                args.Cancel = true;
            }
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

    private static void Browse(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    private void RenderRow()
    {
        var entry = _vm.Selected?.Data;
        Details.Visibility = ShowIf(entry != null);
        Empty.Visibility = ShowIf(!_vm.Visible.Any());
        if (entry == null)
            return;

        Action.Content = T[entry.Local?.Workshop == true ? "Workshop" : entry.Source == null ? "Mapping" :
            entry.Download == null ? "Check" : _vm.Config.Demo ? "Try" : "Queue"];
        Pin.Content = T[entry.Source?.Pinned == true ? "Unpin" : "Pin"];
        Pin.Visibility = ShowIf(entry.Source is { Installed: not null, Target: null });
        Unlink.Visibility = ShowIf(entry.Source != null);
        Rebind.Visibility = ShowIf(entry.Source != null && entry.Local != null);
        Edit.Visibility = ShowIf(entry.Local is { Workshop: false } && _vm.CanWrite);
    }

    private void RefreshLabels()
    {
        _ready = false;
        LanguageButton.Content = _vm.Config.Language == "de" ? "DE  /  en" : "de  /  EN";
        Filter.ItemsSource = new[] { T["All"], T["Updates"], T["Workshop"], T["Unlinked"], T["Off"] };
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
            _vm.Message = T["NxmMismatch"];
    }

    private void Report(Exception ex)
    {
        string message = ex switch
        {
            HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden } => T["AuthError"],
            HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests } => T["RateLimit"],
            InvalidDataException => $"{T["Error"]} · {ex.Message}",
            _ => ex.Message
        };
        _vm.Message = message;
        MessageBox.Show(this, message, T["Error"], MessageBoxButton.OK, MessageBoxImage.Warning);
    }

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
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            _vm.Message = T["Declined"];
        }
        catch (Exception ex)
        {
            Report(ex);
        }
        finally
        {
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

    private void Configure(Settings current, bool first)
    {
        var lang = new Texts(current.Language);
        var sheet = new Sheet(this, lang[first ? "Welcome" : "Settings"], lang["Cancel"], 660, $"MechBay v{App.Version}");
        var languages = sheet.Add(new ComboBox { ItemsSource = new[] { "Deutsch", "English" }, SelectedIndex = current.Language == "en" ? 1 : 0 });
        sheet.Note(lang["Intro"]);
        var folder = sheet.Add(new TextBox { Text = current.GameDirectory });
        var browse = sheet.Add(new Button { Content = lang["Choose"], Margin = new(0, 7, 0, 8), HorizontalAlignment = HorizontalAlignment.Left });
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

        bool saved = Storage.HasKey;
        var key = sheet.Add(new ApiKeyField(lang, saved), lang["Api"]);
        sheet.Note(lang[saved ? "KeyStoredHelp" : "KeyHelp"]);
        var access = sheet.Add(new Button { Content = lang["GetKey"], HorizontalAlignment = HorizontalAlignment.Left });
        access.Click += (_, _) => Guard(() => Browse("https://www.nexusmods.com/users/myaccount?tab=api%20access"));
        sheet.Add(key.Forget);
        var automatic = sheet.Add(new CheckBox { Content = lang["Auto"], IsChecked = current.CheckOnStartup });
        var write = sheet.Add(new CheckBox { Content = lang["Unlock"], IsChecked = !first && !current.Demo && _vm.CanWrite });
        folder.TextChanged += (_, _) => write.IsChecked = false;
        sheet.Note(lang["UnlockInfo"]);
        if (!first && !current.Demo)
        {
            var protocol = sheet.Add(new Button { Content = lang[Nxm.Registered() ? "DisconnectNxm" : "ConnectNxm"], HorizontalAlignment = HorizontalAlignment.Left });
            protocol.Click += (_, _) => Guard(() =>
            {
                if (Nxm.Registered())
                    Nxm.Unregister();
                else if (MessageBox.Show(sheet, lang["NxmInfo"], "MechBay", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes && !Nxm.Register())
                    MessageBox.Show(sheet, lang["NxmTaken"]);
                protocol.Content = lang[Nxm.Registered() ? "DisconnectNxm" : "ConnectNxm"];
            });
        }
        sheet.Note(lang["DemoHint"]);
        bool demo = false;
        sheet.Action(lang["Demo"], () => { demo = true; sheet.DialogResult = true; });
        var save = sheet.Action(lang["Save"], () => sheet.DialogResult = true, true);
        void Validate() => save.IsEnabled = Game.Exists(Game.RootFromInput(folder.Text));
        folder.TextChanged += (_, _) => Validate();
        Validate();
        bool accepted = sheet.ShowDialog() == true;
        string? change = accepted && !demo ? key.Change : null;
        key.Input.Clear();
        if (!accepted)
        {
            if (first)
                Close();
            return;
        }

        string path = Game.RootFromInput(folder.Text);
        if (!demo && !Game.Exists(path))
            throw new InvalidOperationException(lang["WrongPath"]);
        if (change != null)
            Storage.SetKey(change);
        var config = new Settings(languages.SelectedIndex == 1 ? "en" : "de", path, automatic.IsChecked == true, demo);
        _vm.Open(config, !demo && write.IsChecked == true);
        RefreshLabels();
        ScheduleCheck();
    }

    private void ScheduleCheck()
    {
        if (_vm.Config.CheckOnStartup && !_vm.Config.Demo && _vm.Rows.Any(r => r.Data.Source != null))
            Dispatcher.InvokeAsync(() => RunAsync(_vm.CheckAsync), DispatcherPriority.Background);
    }

    private async Task AddAsync(Entry? current, CancellationToken token)
    {
        var sheet = new Sheet(this, T["Add"], T["Cancel"]);
        int id = current?.Source?.ModId ?? Game.Suggestion(current?.Folder ?? "");
        if (_vm.Config.Demo && id is not (178 or 459))
            id = 178;
        var input = sheet.Add(new TextBox { Text = id == 0 ? "" : Nexus.Page(id) }, "Nexus URL");
        if (_vm.Config.Demo)
            sheet.Note(T["DemoOnly"]);
        var error = sheet.Note("");
        int mod = 0, requested = 0;
        var browser = sheet.Action(T["OpenInBrowser"], () => Guard(() => Browse(Nexus.FilesPage(mod))));

        void ValidateUrl()
        {
            browser.IsEnabled = Nexus.TryParse(input.Text, out mod, out _);
            error.Text = "";
        }

        input.TextChanged += (_, _) => ValidateUrl();
        ValidateUrl();
        sheet.Action(T["Lookup"], () =>
        {
            if (!Nexus.TryParse(input.Text, out mod, out requested))
            {
                error.Text = T["BadUrl"];
                return;
            }
            sheet.DialogResult = true;
        }, true).IsDefault = true;
        if (sheet.ShowDialog() != true)
            return;

        _vm.Message = T["Loading"];
        var (title, groups, lastDownload) = await _vm.LookupAsync(mod, token, includeLastDownload: true);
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
        _vm.Message = title;
        if (picker.ShowDialog() != true || fileList.Selected is not Release selected)
            return;
        _vm.Bind(selected, groups.Single(g => g.GroupId == selected.GroupId), local.SelectedIndex > 0 ? locals[local.SelectedIndex - 1] : null, installed.IsChecked == true);
        _vm.Message = T["Saved"] + " · " + selected.Name;
    }

    private async Task DownloadAsync(Entry entry, CancellationToken token)
    {
        var release = entry.Download ?? throw new InvalidOperationException(T["NoDownload"]);
        string archive;
        Nxm? ticket = null;
        if (_vm.Config.Demo)
        {
            archive = Demo.Package(_vm.Area, release);
        }
        else
        {
            var prompt = new Sheet(this, release.Name, T["Cancel"]);
            prompt.Note(release.Label);
            prompt.Note(T["QueueInfo"]);
            if (!_vm.CanWrite)
                prompt.Note(T["NoWrite"]);
            prompt.Action(T["Browser"], () => Guard(() => Browse(release.Url)));
            prompt.Action(T["Archive"], () => prompt.DialogResult = true, true).IsEnabled = _vm.CanWrite;
            if (Nxm.Registered() && release.SupportsManager && _vm.CanWrite)
            {
                var info = prompt.Note(T["NxmWait"]);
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
                archive = open.FileName;
            }
            else
                archive = Path.Combine(_vm.Area, $"{Guid.NewGuid():N}.download");
        }
        try
        {
            _vm.Message = T["Loading"] + "  " + release.Name;
            if (ticket != null)
                await _vm.DownloadAsync(ticket, release, archive, token);
            using var installer = new Installer(_vm.Mods);
            try
            {
                await Task.Run(() => installer.PrepareAsync(archive, release, entry.Source?.ExpectedDigest, token), token);
            }
            catch (InvalidDataException ex)
            {
                throw new InvalidDataException(T["WrongArchive"] + " · " + ex.Message, ex);
            }
            if (entry.Local != null && !installer.Folder.Equals(entry.Local.Folder, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(T["WrongArchive"]);
            var confirm = new Sheet(this, T["Confirm"], T["Cancel"]);
            confirm.Note($"{installer.Name}   ·   {installer.Folder}");
            confirm.Note($"{entry.Version}  →  {release.Version}   ·   Nexus #{release.ModId}   ·   {release.FileId}");
            confirm.Note("SHA-256   " + installer.Digest);
            confirm.Note(T["Sure"]);
            confirm.Note(T["Readme"]);
            if (!confirm.Confirm(T["Install"]))
            {
                _vm.Message = T["Declined"];
                return;
            }
            token.ThrowIfCancellationRequested();
            string backup = _vm.Install(installer, entry, release);
            _vm.Message = T["Success"] + "   ·   " + T["Backup"] + "   " + backup;
        }
        finally
        {
            if (_vm.Config.Demo || ticket != null)
                File.Delete(archive);
        }
    }

    private void Apply(IEnumerable<LocalMod> items)
    {
        if (!_vm.CanWrite)
            throw new InvalidOperationException(T["NoWrite"]);
        using var installer = new Installer(_vm.Mods);
        string backup = installer.Apply(items);
        _vm.Refresh();
        _vm.Message = T["Backup"] + " · " + backup;
    }

    private async Task ProfilesAsync(CancellationToken token)
    {
        var sheet = new Sheet(this, T["Profiles"], T["Close"]);
        sheet.Note(T["ProfileIntro"]);
        var name = sheet.Add(new TextBox { Text = _vm.Title }, T["ProfileName"]);
        int unresolved = _vm.Rows.Count(r => r.Data.Local?.Enabled == true && r.Data.Source?.Installed == null);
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
                _vm.Message = T["Saved"] + " · " + save.FileName;
            }
            return;
        }

        var open = new OpenFileDialog { Filter = FILTER };
        if (open.ShowDialog(this) != true)
            return;
        var profile = Profiles.Load(open.FileName);
        var comparison = new Sheet(this, T["Compare"], T["Close"], 780);
        comparison.Note($"{profile.Name}   ·   {T["GameVersion"]}   {_vm.GameVersion} / {profile.GameVersion}");
        var differences = new List<string>();
        var changes = new List<LocalMod>();
        bool applicable = _vm.CanWrite && profile.Mods.Length > 0 && profile.GameVersion == _vm.GameVersion;
        foreach (var item in profile.Mods)
        {
            var present = _vm.Find(item.Folder);
            string state = Profiles.Compare(item, present);
            differences.Add($"{T[state]}   ·   {item.Name}   ·   {item.File?.Version ?? "–"}    LO {item.Order}");
            if (state == "Order" && present?.Local != null)
                changes.Add(present.Local with { Enabled = true, Order = item.Order });
            else if (state != "Match")
                applicable = false;
        }
        foreach (var row in _vm.Rows.Where(r => r.Data.Local?.Enabled == true && !profile.Mods.Any(m => m.Folder.Equals(r.Data.Folder, StringComparison.OrdinalIgnoreCase))))
        {
            differences.Add($"{T["Extra"]}   ·   {row.Data.Name}");
            changes.Add(row.Data.Local! with { Enabled = false });
        }
        comparison.Add(new ListBox { ItemsSource = differences, Height = 290 });
        comparison.Note(T["ProfilePlan"]);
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
        int count = await _vm.PlanAsync(profile, token);
        _vm.Message = $"{T["Queue"]} · {_vm.Queue.Count()}    {T["ProfileMissing"]} · {count}";
    }

    #endregion

    #region Events

    private void Start(object sender, RoutedEventArgs e)
    {
        var settings = new Settings();
        try
        {
            settings = Storage.Read(Path.Combine(Storage.Home, "settings.json"), settings);
            if (Environment.GetCommandLineArgs().Skip(1).Contains("--demo"))
                settings = settings with { Demo = true };
            if (!settings.Demo && !Game.Exists(settings.GameDirectory))
            {
                Configure(settings, true);
                return;
            }
            _vm.Open(settings, false);
            RefreshLabels();
            ScheduleCheck();
        }
        catch (Exception ex)
        {
            Report(ex);
            Close();
        }
    }

    private void Preferences(object sender, RoutedEventArgs e) => Guard(() => Configure(_vm.Config, false));
    private void Cancel(object sender, RoutedEventArgs e) => _pending?.Cancel();
    private void ToggleLanguage(object sender, RoutedEventArgs e) => Guard(() =>
    {
        _vm.SwitchLanguage(_vm.Config.Language == "de" ? "en" : "de");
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
    private void Rescan(object sender, RoutedEventArgs e) => Guard(() => _vm.Refresh());
    private async void Check(object sender, RoutedEventArgs e) => await RunAsync(_vm.CheckAsync);
    private async void Add(object sender, RoutedEventArgs e) => await RunAsync(ct => AddAsync(null, ct));
    private async void ChangeLink(object sender, RoutedEventArgs e) => await RunAsync(ct => AddAsync(_vm.Selected?.Data, ct));
    private async void OpenProfiles(object sender, RoutedEventArgs e) => await RunAsync(ProfilesAsync);

    private async void RowAction(object sender, RoutedEventArgs e) => await RunAsync(async ct =>
    {
        if (_vm.Selected?.Data is not { } entry)
            return;
        if (entry.Local?.Workshop == true && ulong.TryParse(entry.Folder, out ulong id))
        {
            if (_vm.Config.Demo)
                _vm.Message = T["DemoHint"];
            else
                Browse("https://steamcommunity.com/sharedfiles/filedetails/?id=" + id);
        }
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
            sheet.Note(items.Count == 0 ? T["EmptyQueue"] : T[_vm.Config.Demo ? "DemoHint" : "QueueInfo"]);
            if (items.Count == 0)
            {
                sheet.ShowDialog();
                return;
            }
            var list = sheet.Add(new ListBox { ItemsSource = items.Select(r => r.Data.Download!.Label).ToList(), SelectedIndex = 0, Height = 220 });
            if (!sheet.Confirm(T[_vm.Config.Demo ? "Try" : "Waiting"]) || list.SelectedIndex < 0)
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

    private void EditMod(object sender, RoutedEventArgs e) => Guard(() =>
    {
        if (_vm.Selected?.Data.Local is not { Workshop: false } local || !_vm.CanWrite)
            return;
        var sheet = new Sheet(this, local.Name, T["Cancel"]);
        var enabled = sheet.Add(new CheckBox { IsChecked = local.Enabled, Content = T["Enabled"] });
        var order = sheet.Add(new TextBox { Text = local.Order.ToString() }, "Loadorder");
        sheet.Note(T["Readme"]);
        if (sheet.Confirm(T["Save"]) && double.TryParse(order.Text, out double n) && double.IsFinite(n))
            Apply([local with { Enabled = enabled.IsChecked == true, Order = n }]);
    });

    #endregion
}
