namespace MechBay.Tests;

/// <summary> Jeder Reihenfolgetest besitzt eine eigene kleine MW5-Installation. </summary>
public sealed class LoadOrderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("mechbay-order-").FullName;
    private readonly MainViewModel _vm;

    public LoadOrderTests()
    {
        _vm = new MainViewModel(_root);
        _vm.Open(TestGame.CreateSettings(_root), true);
    }

    private Row Row(string folder) => _vm.Rows.Single(r => r.Data.Folder == folder);
    private string Manifest(string folder) => Path.Combine(_vm.Mods, folder, "mod.json");
    private string[] State() => Directory.EnumerateFiles(_vm.Mods, "*", SearchOption.AllDirectories)
        .Select(p => $"{p}|{File.GetLastWriteTimeUtc(p).Ticks}|{File.ReadAllText(p)}").Order().ToArray();

    [Fact]
    public void ReadsInstalledSizeFolderAndOriginalOrder()
    {
        const string FOLDER = "CockpitGlass";
        string path = Path.Combine(_vm.Mods, FOLDER);
        var nested = Directory.CreateDirectory(Path.Combine(path, "Config", "Extra"));
        File.WriteAllBytes(Path.Combine(nested.FullName, "data.bin"), new byte[1536]);
        _vm.Refresh();
        var row = Row(FOLDER);
        Assert.Equal("Cockpit Glass", row.Data.Name);
        Assert.Equal("CockpitGlass", row.FolderName);
        long total = 1536 + new FileInfo(Manifest(FOLDER)).Length + new FileInfo(Path.Combine(path, "Paks", "Test.pak")).Length;
        Assert.Equal(total, row.Data.Local!.Bytes);
        Assert.Equal("0", row.OriginalOrder);
        Assert.Equal("1001", Row("RealisticHud3").OriginalOrder);
        Assert.Equal("–", Row("Better_AO").OriginalOrder);
        Assert.Equal("–", Row("3703998520").Size);
        Assert.Equal("1,5 KB", new Texts("de").FileSize(1536));
        Assert.Equal("1.5 GB", new Texts("en").FileSize(1536L * 1024 * 1024));
    }

    [Fact]
    public void RejectsDragWithoutSessionPermissionOrDuringBusyOperation()
    {
        var before = State();
        _vm.Open(_vm.Config, false);
        Assert.False(_vm.MoveMod(Row("CockpitGlass"), Row("Better_AO"), false));
        Assert.Throws<InvalidOperationException>(() => _vm.SaveOrder(_ => false));
        _vm.Open(_vm.Config, true);
        _vm.Busy = true;
        Assert.False(_vm.MoveMod(Row("CockpitGlass"), Row("Better_AO"), false));
        Assert.False(_vm.HasOrderChanges);
        Assert.Equal(before, State());
    }

    [Fact]
    public void MultipleMovesCanBeReversedOrDiscardedWithoutWriting()
    {
        var before = State();
        var folders = _vm.Rows.Select(r => r.FolderName).ToArray();
        Assert.False(_vm.MoveMod(Row("CockpitGlass"), Row("Cockpit_light"), false));
        Assert.True(_vm.MoveMod(Row("CockpitGlass"), Row("Better_AO"), false));
        Assert.True(_vm.MoveMod(Row("Better_AO"), Row("CockpitGlass"), false));
        Assert.False(_vm.HasOrderChanges);
        Assert.True(_vm.MoveMod(Row("CockpitGlass"), _vm.Rows.First(), false));
        Assert.True(_vm.MoveMod(Row("Better_AO"), _vm.Rows.Last(), true));
        Assert.Equal("CockpitGlass", _vm.Rows.First().FolderName);
        Assert.Equal("Better_AO", _vm.Rows.Last().FolderName);
        Assert.True(_vm.HasOrderChanges);
        _vm.DiscardOrder();
        Assert.False(_vm.HasOrderChanges);
        Assert.Equal(folders, _vm.Rows.Select(r => r.FolderName));
        Assert.Equal(before, State());
        Assert.False(Directory.Exists(Path.Combine(_vm.Config.GameDirectory, "MW5Mercs", ".MechBay")));
    }

    [Fact]
    public void FilteredMoveKeepsHiddenModsInSequenceAndAppliesWithOneBackup()
    {
        _vm.Search = "Cockpit";
        _vm.ApplyFilter();
        Assert.Equal(2, _vm.Visible.Count());
        string other = File.ReadAllText(Manifest("Better_AO"));
        string original = File.ReadAllText(Manifest("CockpitGlass"));
        Assert.True(_vm.MoveMod(Row("CockpitGlass"), Row("Cockpit_light"), true));
        Assert.Equal("17", Row("CockpitGlass").Data.Priority);
        Assert.Equal("18", Row("Cockpit_light").Data.Priority);
        Assert.Equal(original, File.ReadAllText(Manifest("CockpitGlass")));
        _vm.SaveOrder(_ => false);
        Assert.True(_vm.CanManage);
        Assert.Equal("17", Row("CockpitGlass").Data.Priority);
        Assert.Equal("0", Row("CockpitGlass").OriginalOrder);
        Assert.True(Row("CockpitGlass").Data.Local!.Enabled);
        Assert.Equal(17, Storage.Object(Manifest("CockpitGlass"))["defaultLoadOrder"]!.GetValue<double>());
        Assert.Equal(other, File.ReadAllText(Manifest("Better_AO")));
        string backup = Assert.Single(Directory.GetDirectories(Path.Combine(_vm.Config.GameDirectory, "MW5Mercs", ".MechBay"), "Order-*"));
        Assert.Equal(original, File.ReadAllText(Path.Combine(backup, "CockpitGlass", "mod.json")));
        Assert.True(File.Exists(Path.Combine(backup, "modlist.json")));
        Assert.False(Directory.Exists(Path.Combine(backup, "Better_AO")));
    }

    [Fact]
    public void BreaksTiesAndKeepsOriginalOrderWhenRepeatingMoves()
    {
        var status = Path.Combine(_vm.Mods, "modlist.json");
        var list = Storage.Object(status);
        list["modStatus"]!["Better_AO"]!["defaultLoadOrder"] = 18;
        Storage.Write(status, list, false);
        _vm.Refresh();
        Assert.True(_vm.MoveMod(Row("Better_AO"), Row("Cockpit_light"), true));
        Assert.Equal(_vm.Rows.Count, _vm.Rows.Select(r => r.Data.Local!.Order).Distinct().Count());
        _vm.SaveOrder(_ => false);
        Assert.Equal("27", Row("Better_AO").OriginalOrder);
        Assert.True(_vm.MoveMod(Row("Better_AO"), Row("RealisticHud3"), false));
        _vm.SaveOrder(_ => false);
        Assert.Equal("27", Row("Better_AO").OriginalOrder);
        Assert.False(Row("RealisticHud3").Data.Local!.Enabled);
    }

    [Fact]
    public void StopsForRunningGameAndExternalChangesWithoutLosingPreview()
    {
        var before = State();
        Assert.True(_vm.MoveMod(Row("CockpitGlass"), Row("Better_AO"), false));
        Assert.Throws<IOException>(() => _vm.SaveOrder(_ => true));
        Assert.Equal(before, State());
        string list = Path.Combine(_vm.Mods, "modlist.json");
        var external = Storage.Object(list);
        external["modStatus"]!["CockpitGlass"]!["bEnabled"] = false;
        Storage.Write(list, external, false);
        var changed = State();
        Assert.Throws<InvalidOperationException>(() => _vm.SaveOrder(_ => false));
        Assert.True(_vm.HasOrderChanges);
        Assert.Equal(changed, State());
    }

    public void Dispose() => Directory.Delete(_root, true);
}
