using Microsoft.Win32;

namespace MechBay.Tests;

/// <summary> Alle Schlüssel einschließlich der simulierten Windows-Auswahl liegen in einem eigenen, kurzlebigen Testzweig. </summary>
public sealed class NxmAssociationTests : IDisposable
{
    private const string FIRST = @"C:\Test Apps\0.1.7\MechBay.exe";
    private const string NEXT = @"D:\New Folder\MechBay.exe";
    private const string SCHEME = @"Software\Classes\nxm";
    private const string PROGRAM = @"Software\Classes\MechBay.Nxm";
    private const string COMMAND = @"\shell\open\command";
    private const string CHOICE = @"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\nxm\UserChoice";
    private const string OTHER = "\"C:\\Test Apps\\Vortex.exe\" --download \"%1\"";
    private readonly string _branch = @"Software\MechBay.Tests." + Guid.NewGuid().ToString("N");
    private readonly RegistryKey _user;
    private readonly RegistryKey _classes;
    private string? _effective;
    private string? _opened;
    private int _changes;

    public NxmAssociationTests()
    {
        _user = Registry.CurrentUser.CreateSubKey(_branch);
        _classes = _user.CreateSubKey(@"Software\Classes");
    }

    private NxmAssociation Create(string path = FIRST) => new(_user, _classes, path, () => _effective, () => _changes++);

    private void Set(string path, string name, string value)
    {
        using var key = _user.CreateSubKey(path);
        key.SetValue(name, value);
    }

    private string? Read(string path, string name = "")
    {
        using var key = _user.OpenSubKey(path);
        return key?.GetValue(name) as string;
    }

    [Fact]
    public void RestrictedWindowsAccountCanFallBackToManualImport()
    {
        var protocol = new NxmAssociation(_user, _classes, FIRST, () => throw new UnauthorizedAccessException(), () => _changes++);
        Assert.Null(protocol.TryInspect());
        Assert.Equal(0, _changes);
    }

    [Fact]
    public void DecliningLeavesTheOtherProgramAndWindowsSettingsAlone()
    {
        Set(SCHEME + COMMAND, "", OTHER);
        var protocol = Create();
        protocol.RefreshPath();
        protocol.Connect(status =>
        {
            Assert.Equal("Vortex.exe", status.Handler);
            return false;
        }, uri => _opened = uri);
        Assert.Null(_opened);
        Assert.Equal(0, _changes);
        Assert.Equal(OTHER, Read(SCHEME + COMMAND));
        Assert.Null(Read(PROGRAM));
        Assert.Null(Read(@"Software\RegisteredApplications", "MechBay"));
    }

    [Fact]
    public void ForeignHandlerRemainsUntilWindowsSelectsMechBay()
    {
        Set(SCHEME, "", "URL:nxm");
        Set(SCHEME + COMMAND, "", OTHER);
        var protocol = Create();
        protocol.Connect(_ => true, uri => _opened = uri);
        Assert.Equal("ms-settings:defaultapps?registeredAppUser=MechBay", _opened);
        Assert.Equal(@"Software\MechBay\Capabilities", Read(@"Software\RegisteredApplications", "MechBay"));
        Assert.Equal("MechBay.Nxm", Read(@"Software\MechBay\Capabilities\URLAssociations", "nxm"));
        Assert.Equal($"\"{FIRST}\" \"%1\"", Read(PROGRAM + COMMAND));
        Assert.Equal(OTHER, Read(SCHEME + COMMAND));
        Assert.Equal(new NxmStatus(false, true, "Vortex.exe"), protocol.Inspect());
        Assert.Null(Read(CHOICE, "ProgId"));
        Set(CHOICE, "ProgId", "MechBay.Nxm");
        Assert.True(protocol.Inspect().Active);

        var moved = Create(NEXT);
        moved.RefreshPath();
        Assert.True(moved.Inspect().Active);
        Assert.Equal($"\"{NEXT}\" \"%1\"", Read(PROGRAM + COMMAND));
        Assert.Equal(OTHER, Read(SCHEME + COMMAND));
        Assert.Equal(2, _changes);
        moved.RefreshPath();
        Assert.Equal(2, _changes);

        _effective = @"C:\Other\Manager.exe";
        Assert.False(moved.Inspect().Active);
        moved.Unregister();
        Assert.Equal("MechBay.Nxm", Read(CHOICE, "ProgId"));
        Assert.Equal(OTHER, Read(SCHEME + COMMAND));
        Assert.Null(Read(PROGRAM));
        Assert.Null(Read(@"Software\RegisteredApplications", "MechBay"));
    }

    [Fact]
    public void ExistingWindowsChoiceHasPriorityEvenWithoutASchemeKey()
    {
        Set(CHOICE, "ProgId", "Other.Manager");
        Set(@"Software\Classes\Other.Manager" + COMMAND, "", OTHER);
        var protocol = Create();
        protocol.Connect(_ => true, uri => _opened = uri);
        Assert.Equal(NxmAssociation.SETTINGS, _opened);
        Assert.Null(Read(SCHEME + COMMAND));
        Assert.False(protocol.Inspect().Active);
        Assert.Equal("Other.Manager", Read(CHOICE, "ProgId"));
        Assert.Equal(OTHER, Read(@"Software\Classes\Other.Manager" + COMMAND));
    }

    [Fact]
    public void FreeProtocolFollowsTheExecutableAndRetainsOtherProgramsValues()
    {
        var protocol = Create();
        protocol.Connect(_ => true, uri => _opened = uri);
        Assert.True(protocol.Inspect().Active);
        Assert.Null(_opened);
        Assert.Equal("", Read(SCHEME, "URL Protocol"));
        Assert.Equal($"\"{FIRST}\" \"%1\"", Read(SCHEME + COMMAND));
        Set(SCHEME + @"\shell\extra", "", "Other verb");
        var moved = Create(NEXT);
        moved.RefreshPath();
        Assert.True(moved.Inspect().Active);
        Assert.Equal($"\"{NEXT}\" \"%1\"", Read(SCHEME + COMMAND));
        moved.Unregister();
        Assert.Equal("Other verb", Read(SCHEME + @"\shell\extra"));
        Assert.Null(Read(SCHEME + COMMAND));
        Assert.Null(Read(PROGRAM + COMMAND));
        Assert.False(moved.Inspect().Registered);
    }

    [Fact]
    public void RecognizesLegacyMechBayButDoesNotReclaimForeignCommands()
    {
        Set(SCHEME, "", "URL:MechBay MW5 Mod Manager");
        Set(SCHEME + COMMAND, "", $"\"{FIRST}\" \"%1\"");
        var moved = Create(NEXT);
        moved.RefreshPath();
        Assert.True(moved.Inspect().Active);
        Assert.Equal($"\"{NEXT}\" \"%1\"", Read(SCHEME + COMMAND));
        Set(SCHEME + COMMAND, "", OTHER);
        moved.RefreshPath();
        moved.Unregister();
        Assert.Equal(OTHER, Read(SCHEME + COMMAND));
        Assert.False(moved.Inspect().Active);
    }

    [Fact]
    public void DoesNotModifyAnotherApplicationsRegistrationWithTheSameName()
    {
        Set(@"Software\RegisteredApplications", "MechBay", @"Software\Other\Settings");
        var protocol = Create();
        Assert.Throws<InvalidOperationException>(() => protocol.Connect(_ => true, uri => _opened = uri));
        Assert.Equal(@"Software\Other\Settings", Read(@"Software\RegisteredApplications", "MechBay"));
        Assert.Null(Read(PROGRAM));
        Assert.Null(Read(SCHEME));
        Assert.Null(_opened);
    }

    public void Dispose()
    {
        _classes.Dispose();
        _user.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_branch, false);
    }
}
