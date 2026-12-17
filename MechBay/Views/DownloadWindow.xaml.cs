using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MechBay;

/// <summary> Ein Dialog begleitet Übertragung, Archivprüfung, ausdrückliche Freigabe und Ergebnis. </summary>
internal partial class DownloadWindow : Window
{
    private readonly MainWindow _owner;
    private readonly MainViewModel _vm;
    private readonly Entry _entry;
    private readonly Release _file;
    private readonly Nxm? _ticket;
    private readonly CancellationTokenSource _stop;
    private readonly TaskCompletionSource _confirmed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private string? _archive;
    private bool _transferring;
    private bool _installing;
    private bool _finished;
    private Texts T => _vm.Text;

    public DownloadWindow(MainWindow owner, MainViewModel model, Entry entry, Release file, Nxm? ticket, string? manual, CancellationToken token)
    {
        _owner = owner;
        _vm = model;
        _entry = entry;
        _file = file;
        _ticket = ticket;
        _archive = manual;
        _stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        InitializeComponent();
        DataContext = T;
        Title = $"MechBay – {T["DownloadHeading"]}";
        ModName.Text = file.Name;
        Versions.Text = $"{entry.Version}  →  {file.Version}     ·     Nexus #{file.ModId}     ·     {T["File"]} #{file.FileId}";
        ShowTransfer(0);
        ContentRendered += Start;
        Closing += (_, args) =>
        {
            if (_finished)
                return;
            args.Cancel = true;
            Cancel();
        };
        Closed += (_, _) => _stop.Dispose();
    }

    private async void Start(object? sender, EventArgs e)
    {
        ContentRendered -= Start;
        await ProcessAsync();
    }

    private static void Note(TextBlock label, string? value)
    {
        label.Text = value ?? "";
        label.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
    }

    internal void ShowTransfer(long bytes)
    {
        Phase.Text = T["Transferring"];
        Bar.Value = _file.Bytes > 0 ? 100d * bytes / _file.Bytes : 0;
        Percent.Text = $"{(int)Bar.Value} %";
        Amount.Text = $"{T.FileSize(bytes)} / {T.FileSize(_file.Bytes)}";
    }

    private void Cancel()
    {
        if (_installing)
            return;
        _stop.Cancel();
        Dismiss.IsEnabled = Install.IsEnabled = false;
    }

    private void DismissClick(object sender, RoutedEventArgs e)
    {
        if (_finished)
            Close();
        else
            Cancel();
    }

    private void InstallClick(object sender, RoutedEventArgs e) => _confirmed.TrySetResult();

    private void OpenFolderClick(object sender, RoutedEventArgs e)
    {
        if (_archive == null)
            return;
        try { MainWindow.Browse(Path.GetDirectoryName(_archive)!); }
        catch (Exception ex) { Note(Advice, _owner.ErrorText(ex)); }
    }

    /// <summary> Der Abschluss bleibt sichtbar, auch wenn ein kleiner Download keinen Zwischenstand zeigt. </summary>
    internal async Task ProcessAsync(Func<string, bool>? isRunning = null)
    {
        var token = _stop.Token;
        bool preparing = false;
        try
        {
            if (_ticket != null)
            {
                _transferring = true;
                var progress = new Progress<long>(n => { if (_transferring) ShowTransfer(n); });
                _archive = await _vm.DownloadAsync(_ticket, _file, progress, token);
                _transferring = false;
                ShowTransfer(_file.Bytes);
                BrowserHint.Visibility = Visibility.Visible;
            }
            else
            {
                Bar.Visibility = Percent.Visibility = Visibility.Collapsed;
                Amount.Text = Path.GetFileName(_archive);
            }

            token.ThrowIfCancellationRequested();
            Phase.Text = T["Preparing"];
            using var installer = isRunning == null ? new Installer(_vm.Mods) : new Installer(_vm.Mods, isRunning);
            preparing = true;
            await Task.Run(() => installer.PrepareAsync(_archive!, _file, _entry.Source?.ExpectedDigest, token), token);
            if (_entry.Local != null && !installer.Folder.Equals(_entry.Local.Folder, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("FolderMismatch");
            preparing = false;

            Phase.Text = T["Confirm"];
            string description = $"{installer.Name}   ·   {installer.Folder}";
            if (_entry.ProfileOrder(_vm.GameVersion) is { } order)
                description += "\n" + string.Format(T["ProfileInstall"], order);
            else if (_entry.Source?.Placement != null)
                description += "\n" + T["ProfileMismatch"];
            Note(Description, description);
            Note(Advice, T["Sure"] + "\n" + T["Readme"]);
            Install.Visibility = Visibility.Visible;
            await _confirmed.Task.WaitAsync(token);
            token.ThrowIfCancellationRequested();

            _installing = true;
            Dismiss.IsEnabled = false;
            Install.Visibility = Visibility.Collapsed;
            Phase.Text = T["Installing"];
            Note(Advice, null);
            await _vm.InstallAsync(installer, _entry, _file);
            Phase.Text = T["Success"];
            Phase.Foreground = Bar.Foreground = Brushes.MediumAquamarine;
            if (_ticket != null)
            {
                try { File.Delete(_archive!); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowArchive(T["CleanupFailed"]); }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            Phase.Text = T["Declined"];
            Note(Description, null);
            Note(Advice, null);
            ShowArchive(null);
        }
        catch (Exception ex)
        {
            Phase.Text = T["Error"];
            Phase.Foreground = Brushes.LightSalmon;
            Note(Description, preparing ? ArchiveError(ex) : _owner.ErrorText(ex));
            Note(Advice, null);
            bool structural = preparing && ex is InvalidDataException { Message: "ArchiveFolder" or "MissingPak" or "mod.json" or "FolderMismatch" };
            ShowArchive(structural ? T["ManualAdvice"] : preparing ? T["UnsafeArchive"] : T["RetryArchive"]);
        }
        finally
        {
            _transferring = false;
            _finished = true;
            Install.Visibility = Visibility.Collapsed;
            Dismiss.IsEnabled = true;
            Dismiss.Content = T["Close"];
        }
    }

    private string ArchiveError(Exception ex) => ex switch
    {
        InvalidDataException { Message: "DigestMismatch" or "ArchiveFolder" or "MissingPak" or "FolderMismatch" } => T[ex.Message],
        InvalidDataException { Message: "Archive size" } => T["SizeMismatch"],
        IOException or UnauthorizedAccessException => _owner.ErrorText(ex),
        _ => T["WrongArchive"]
    };

    private void ShowArchive(string? advice)
    {
        if (!File.Exists(_archive))
        {
            if (_ticket != null && _archive == null)
                Note(Advice, T["Incomplete"]);
            return;
        }
        Note(Advice, advice);
        Note(SavedFile, _archive);
        OpenFolder.Visibility = Visibility.Visible;
    }
}
