using System.Text.Json.Nodes;

namespace MechBay.Tests;

/// <summary> Prüft die Manifestanalyse und die Loadorder-Vorschau ohne Spielinstallation oder Nexus-Zugriff. </summary>
public sealed class ConflictTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("mechbay-conflicts-").FullName;

    private MainViewModel Open(bool writable = false)
    {
        var settings = TestGame.CreateSettings(_root);
        TestGame.AddManifests(Game.DirectoryFor(settings.GameDirectory));
        var vm = new MainViewModel(_root);
        vm.Open(settings, writable);
        return vm;
    }

    [Fact]
    public void NormalizesSeparatorsCasingAndDuplicatePaths()
    {
        var paths = ConflictAnalyzer.ReadPaths(new JsonArray(" /Game/FX//Ash.uasset ", @"game\fx\Ash.UASSET"), default);
        Assert.Equal("/Game/FX/Ash.uasset", Assert.Single(paths));
        Assert.Throws<OperationCanceledException>(() => ConflictAnalyzer.ReadPaths(new JsonArray("/A"), new(true)));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("[null]")]
    [InlineData("""["/Game/A", 0]""")]
    [InlineData("""[" "]""")]
    public void UnusableManifestCannotClaimFullCoverage(string data)
    {
        Assert.Empty(ConflictAnalyzer.ReadPaths(JsonNode.Parse(data), default));
    }

    [Fact]
    public void LargeManifestRetainsOnlySharedPathsAndUsesFullPathsForComparison()
    {
        var large = Enumerable.Range(0, 25000).Select(i => $"/Game/Models/{i}.uasset").ToHashSet();
        var index = ConflictAnalyzer.Index(new()
        {
            ["Large"] = large,
            ["Small"] = ["/Game/Other/45.uasset", "/game/models/999.UASSET"]
        }, default);
        Assert.Equal(25000, index.Totals["Large"]);
        Assert.Equal(2, index.Totals["Small"]);
        Assert.Equal("/game/models/999.UASSET", Assert.Single(index.Shared).Path, ignoreCase: true);
    }

    [Fact]
    public void CountsUniquePairsAndPathsAndLooksBeyondTheSelectedPair()
    {
        var vm = Open();
        var report = vm.Report;
        Assert.Equal(5, report.Pairs.Count);
        Assert.DoesNotContain("MechWarriorVR", report.Mods.Keys);
        Assert.True(report.Mods["Better_AO"].FullyOverridden);
        Assert.Equal(1, report.Mods["Better_AO"].Total);
        var glass = report.Mods["CockpitGlass"];
        Assert.Equal(2, glass.Overridden);
        Assert.Equal(1, glass.Shared);
        Assert.Equal(1, glass.Lost);
        Assert.False(glass.FullyOverridden);
        var pair = glass.Pairs.Single(p => p.First.Folder == "vonMissions");
        Assert.Equal("YetAnotherMechlab", Assert.Single(pair.Assets).Winner!.Folder);
        Assert.Equal(2, report.Mods["vonMissions"].Shared);
        Assert.Equal(1, report.Mods["vonMissions"].Overrides);
        Assert.Equal(2, report.Mods["vonMissions"].Overridden);
        Assert.Equal(0, report.Mods["Cockpit_light"].Total);
        Assert.Equal(0, report.Mods["BurningAshes"].Shared);
    }

    [Fact]
    public void EqualPrioritiesDoNotInventWinnerAndDisabledModsAreIgnored()
    {
        var index = new ManifestIndex();
        foreach (var folder in new[] { "A", "B", "C", "D" })
            index.Totals.Add(folder, 2);
        index.Shared.Add(("/Asset", ["B", "C", "A", "D"]));
        index.Shared.Add(("/Other", ["A", "B", "C"]));
        LocalMod Mod(string folder, double order, bool enabled = true) => new(folder, folder, "1", "", "", order, enabled);
        var report = ConflictAnalyzer.Analyze(index, [Mod("A", 3.5), Mod("B", 3.5), Mod("C", 3), Mod("D", 10, false)]);
        Assert.Equal(3, report.Pairs.Count);
        var tie = Assert.Single(report.Pairs, pair => pair.Tied);
        Assert.Equal(2, tie.Assets.Count);
        Assert.All(tie.Assets, asset => Assert.Null(asset.Winner));
        Assert.Equal(1, report.Mods["A"].Ties);
        Assert.Equal(0, report.Mods["B"].Lost);
        Assert.True(report.Mods["C"].FullyOverridden);
        Assert.Equal(2, report.Mods["C"].Lost);
    }

    [Fact]
    public void EmptyAndMissingManifestsLookLikeUncontestedMods()
    {
        var vm = Open();
        Row Row(string folder) => vm.Rows.Single(r => r.FolderName == folder);
        var neutral = Row("BurningAshes");
        Assert.Equal("#EDF1F5", neutral.NameColor);
        foreach (var row in new[] { Row("Cockpit_light"), Row("3703998520") })
        {
            Assert.Equal(neutral.NameColor, row.NameColor);
            Assert.Equal("–", row.ConflictCounts);
            Assert.Equal(neutral.ConflictStatus, row.ConflictStatus);
            Assert.False(row.Disabled);
        }
        Assert.True(Row("MechWarriorVR").Disabled);
        Assert.NotEqual(neutral.NameColor, Row("MechWarriorVR").NameColor);
    }

    [Theory]
    [InlineData(5, 5)]
    [InlineData(6, 3)]
    [InlineData(7, 3)]
    [InlineData(8, 1)]
    public void FiltersAreIndependentOfNexusAndLeaveFullReportIntact(int filter, int count)
    {
        var vm = Open();
        vm.Filter = filter;
        vm.ApplyFilter();
        Assert.Equal(count, vm.Visible.Count());
        Assert.Equal(5, vm.Report.Pairs.Count);
        Assert.False(vm.CanWrite);
        if (filter == 8)
            Assert.Equal("Better_AO", vm.Selected?.FolderName);
    }

    [Fact]
    public void DraftRecomputesConflictsFromMemoryAndRevertsOrCommits()
    {
        var vm = Open(true);
        Row Row(string folder) => vm.Rows.Single(r => r.FolderName == folder);
        var file = Path.Combine(vm.Mods, "Better_AO", "mod.json");
        var before = File.ReadAllText(file);
        Assert.True(Row("Better_AO").Conflicts!.FullyOverridden);
        using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.True(vm.MoveMod(Row("Better_AO"), Row("vonBiomes"), false));
            Assert.Equal(1, Row("Better_AO").Conflicts!.Overrides);
            Assert.Equal(1, Row("vonBiomes").Conflicts!.Lost);
            vm.DiscardOrder();
            Assert.True(Row("Better_AO").Conflicts!.FullyOverridden);
        }
        Assert.Equal(before, File.ReadAllText(file));
        Assert.True(vm.MoveMod(Row("Better_AO"), Row("vonBiomes"), false));
        vm.SaveOrder(_ => false);
        Assert.Equal(1, Row("Better_AO").Conflicts!.Overrides);
        Assert.False(vm.HasOrderChanges);
        using var installer = new Installer(vm.Mods, _ => false);
        installer.Apply([Row("vonBiomes").Data.Local! with { Enabled = false }]);
        vm.Refresh();
        Assert.Empty(Row("Better_AO").Conflicts!.Pairs);
    }

    public void Dispose() => Directory.Delete(_root, true);
}
