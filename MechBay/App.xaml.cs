using System.Windows;

namespace MechBay;

/// <summary> Startpunkt der Windows-Anwendung. </summary>
public partial class App : Application
{
    private readonly Mutex _instance = new(false, @"Local\MechBay.MW5.SingleInstance");
    private bool _owns;
    private readonly CancellationTokenSource _stop = new();

    /// <summary> Gemeinsame Versionsangabe für die Einstellungen und Nexus-Anfragen. </summary>
    internal static string Version { get; } = typeof(App).Assembly.GetName().Version!.ToString(3);

    protected override async void OnStartup(StartupEventArgs e)
    {
        try { _owns = _instance.WaitOne(0); }
        catch (AbandonedMutexException) { _owns = true; }
        if (!_owns)
        {
            if (e.Args.Length == 1 && Nxm.Parse(e.Args[0]) != null)
            {
                try { await Nxm.ForwardAsync(e.Args[0]); }
                catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException) { }
            }
            Shutdown();
            return;
        }
        base.OnStartup(e);
        MainWindow = new MainWindow();
        MainWindow.Show();
        _ = Nxm.ListenAsync(ticket =>
        {
            if (MainWindow is MechBay.MainWindow shell)
                shell.Accept(ticket);
        }, _stop.Token);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _stop.Cancel();
        if (_owns)
            _instance.ReleaseMutex();
        _instance.Dispose();
        base.OnExit(e);
    }
}
