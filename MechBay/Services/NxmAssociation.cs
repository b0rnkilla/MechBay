using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace MechBay;

/// <summary> Die Registrierung als verfügbare App ist von der tatsächlichen Windows-Auswahl getrennt. </summary>
internal sealed record NxmStatus(bool Active, bool Registered, string? Handler);

/// <summary> Verwaltet nur die eigenen Einträge im Benutzerkonto. Windows entscheidet über die Standard-App. </summary>
internal sealed class NxmAssociation(RegistryKey user, RegistryKey classes, string executable, Func<string?> defaultProgram, Action notify)
{
    private const string NAME = "MechBay";
    private const string PROG_ID = "MechBay.Nxm";
    private const string TITLE = "URL:MechBay MW5 Mod Manager";
    private const string SCHEME = @"Software\Classes\nxm";
    private const string PROGRAM = @"Software\Classes\" + PROG_ID;
    private const string COMMAND = @"\shell\open\command";
    private const string CAPABILITIES = @"Software\MechBay\Capabilities";
    private const string APPS = @"Software\RegisteredApplications";
    private const string CHOICE = @"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\nxm\UserChoice";
    private const uint ASSOCF_IS_PROTOCOL = 0x1000;
    private const uint ASSOCSTR_EXECUTABLE = 2;
    private const uint SHCNE_ASSOCCHANGED = 0x08000000;

    /// <summary> Öffnet auf unterstützten Windows-Versionen direkt den Eintrag für MechBay. </summary>
    public const string SETTINGS = "ms-settings:defaultapps?registeredAppUser=" + NAME;

    /// <summary> Die zusammengeführte Klassenansicht wird nur zum Lesen verwendet. </summary>
    public static NxmAssociation Windows { get; } = new(Registry.CurrentUser, Registry.ClassesRoot,
        Environment.ProcessPath!, DefaultProgram, () => SHChangeNotify(SHCNE_ASSOCCHANGED, 0, 0, 0));

    private string Command => $"\"{executable}\" \"%1\"";

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int AssocQueryStringW(uint flags, uint type, string name, string? extra, StringBuilder output, ref uint length);

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(uint change, uint flags, nint first, nint second);

    private static string? DefaultProgram()
    {
        var path = new StringBuilder(32768);
        uint size = (uint)path.Capacity;
        return AssocQueryStringW(ASSOCF_IS_PROTOCOL, ASSOCSTR_EXECUTABLE, "nxm", null, path, ref size) == 0 && path.Length > 0
            ? path.ToString() : null;
    }

    private static string? Read(RegistryKey root, string path, string name = "")
    {
        using var key = root.OpenSubKey(path);
        return key?.GetValue(name) as string;
    }

    private static bool Exists(RegistryKey root, string path)
    {
        using var key = root.OpenSubKey(path);
        return key != null;
    }

    private static bool Same(string? left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    /// <summary> Auch die bisherige direkte Registrierung erkennen. Ein fremder Befehl darf nie automatisch ersetzt werden. </summary>
    private bool Owns(string path)
    {
        if (Read(user, path) != TITLE)
            return false;
        string? command = Read(user, path + COMMAND);
        string? owner = Read(user, path, "MechBayPath");
        if (owner != null)
            return Same(command, $"\"{owner}\" \"%1\"");
        return path == SCHEME && command != null && Regex.IsMatch(command, "^\"[^\"]+\\\\MechBay\\.exe\" \"%1\"$", RegexOptions.IgnoreCase);
    }

    /// <summary> Die Shell kennt die effektive Auswahl. Bei verwaisten Einträgen bleibt oft nur der alte Startbefehl. </summary>
    public NxmStatus Inspect()
    {
        string? program = defaultProgram();
        string? choice = Read(user, CHOICE, "ProgId");
        string id = string.IsNullOrEmpty(choice) ? "nxm" : choice;
        string? command = Read(classes, id + COMMAND);
        if (string.IsNullOrEmpty(program) && command != null)
        {
            var match = Regex.Match(command, "^\\s*\"?([^\"]+?\\.exe)\"?(?:\\s|$)", RegexOptions.IgnoreCase);
            if (match.Success)
                program = match.Groups[1].Value;
        }

        bool registered = Owns(PROGRAM) || Owns(SCHEME);
        bool active = registered && Same(program, executable);
        string? handler = program != null ? Path.GetFileName(program) : choice ?? (Exists(classes, "nxm") ? "nxm" : null);
        return new(active, registered, handler);
    }

    /// <summary> Bei eingeschränkten Windows-Rechten bleibt der manuelle Archivimport verfügbar. </summary>
    public NxmStatus? TryInspect()
    {
        try { return Inspect(); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return null;
        }
    }

    private void WriteHandler(string path)
    {
        using var handler = user.CreateSubKey(path);
        handler.SetValue("", TITLE);
        handler.SetValue("URL Protocol", "");
        handler.SetValue("MechBayPath", executable);
        using var icon = handler.CreateSubKey("DefaultIcon");
        icon.SetValue("", $"\"{executable}\",0");
        using var command = handler.CreateSubKey(@"shell\open\command");
        command.SetValue("", Command);
    }

    /// <summary> Bei einem Konflikt registriert sich MechBay erst nach Zustimmung als Alternative. Die Auswahl erfolgt in Windows. </summary>
    public void Connect(Func<NxmStatus, bool> confirm, Action<string> openSettings)
    {
        var status = Inspect();
        if (status.Active)
            return;
        if (!status.Registered || !Owns(PROGRAM) || !Same(Read(user, APPS, NAME), CAPABILITIES))
        {
            if (!confirm(status))
                return;
            Register();
        }
        if (!Inspect().Active)
            openSettings(SETTINGS);
    }

    private void Register()
    {
        if ((Exists(user, PROGRAM) && !Owns(PROGRAM)) ||
            (Read(user, APPS, NAME) is { } existing && !Same(existing, CAPABILITIES)) ||
            (Exists(user, CAPABILITIES) && Read(user, CAPABILITIES + @"\URLAssociations", "nxm") != PROG_ID))
            throw new InvalidOperationException(PROG_ID);

        bool free = Inspect().Handler == null && !Exists(classes, "nxm") && !Exists(user, SCHEME);
        WriteHandler(PROGRAM);
        using var caps = user.CreateSubKey(CAPABILITIES);
        caps.SetValue("ApplicationName", NAME);
        caps.SetValue("ApplicationDescription", "MechBay – MW5 Mod Manager");
        using var protocols = caps.CreateSubKey("URLAssociations");
        protocols.SetValue("nxm", PROG_ID);
        using var apps = user.CreateSubKey(APPS);
        apps.SetValue(NAME, CAPABILITIES);
        if (free || Owns(SCHEME))
            WriteHandler(SCHEME);
        notify();
    }

    /// <summary> Nach einem Ordnerwechsel nur bereits eingerichtete MechBay-Befehle aktualisieren. </summary>
    public void RefreshPath()
    {
        bool changed = false;
        foreach (string path in new[] { PROGRAM, SCHEME })
        {
            if (!Owns(path) || Same(Read(user, path + COMMAND), Command))
                continue;
            WriteHandler(path);
            changed = true;
        }
        if (changed)
            notify();
    }

    /// <summary> Andere Programme können unter dem gemeinsamen Protokoll weitere Verben hinterlegen. </summary>
    private void RemoveValues(string path, params string[] names)
    {
        using (var key = user.OpenSubKey(path, true))
        {
            if (key == null)
                return;
            foreach (string name in names)
                key.DeleteValue(name, false);
            if (key.SubKeyCount != 0 || key.ValueCount != 0)
                return;
        }
        user.DeleteSubKey(path, false);
    }

    private void RemoveHandler(string path)
    {
        RemoveValues(path + COMMAND, "");
        RemoveValues(path + @"\shell\open");
        RemoveValues(path + @"\shell");
        if (Read(user, path, "MechBayPath") is { } owner && Same(Read(user, path + @"\DefaultIcon"), $"\"{owner}\",0"))
            RemoveValues(path + @"\DefaultIcon", "");
        RemoveValues(path, "", "URL Protocol", "MechBayPath");
    }

    /// <summary> Entfernt ausschließlich MechBay-Registrierungen. Die geschützte Windows-Auswahl bleibt unangetastet. </summary>
    public void Unregister()
    {
        if (Owns(SCHEME))
            RemoveHandler(SCHEME);
        if (Owns(PROGRAM))
        {
            if (Same(Read(user, APPS, NAME), CAPABILITIES))
            {
                using var apps = user.OpenSubKey(APPS, true);
                apps?.DeleteValue(NAME, false);
            }
            if (Read(user, CAPABILITIES + @"\URLAssociations", "nxm") == PROG_ID)
            {
                RemoveValues(CAPABILITIES + @"\URLAssociations", "nxm");
                RemoveValues(CAPABILITIES, "ApplicationName", "ApplicationDescription");
            }
            RemoveHandler(PROGRAM);
        }
        notify();
    }
}
