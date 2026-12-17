using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;

namespace MechBay.Tests;

/// <summary> Alle Schreibtests arbeiten in einem jeweils eigenen temporären Verzeichnis. </summary>
public sealed class ManagerTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("mechbay-tests-").FullName;

    [Theory]
    [InlineData(" https://www.nexusmods.com/mechwarrior5mercenaries/mods/178?tab=files&file_id=14698 ", 14698)]
    [InlineData("https://nexusmods.com/mechwarrior5mercenaries/mods/178/?tab=description", 0)]
    public void NormalizesNexusPages(string input, int fileId)
    {
        Assert.True(Nexus.TryParse(input, out int id, out int selected));
        Assert.Equal(178, id);
        Assert.Equal(fileId, selected);
        Assert.Equal("https://www.nexusmods.com/mechwarrior5mercenaries/mods/178", Nexus.Page(id));
    }

    [Theory]
    [InlineData("https://www.nexusmods.com/mechwarrior5mercenaries/mods/139")]
    [InlineData(" https://nexusmods.com/mechwarrior5mercenaries/mods/139/?tab=description#top ")]
    [InlineData("https://www.nexusmods.com/mechwarrior5mercenaries/mods/139?tab=files&file_id=1234")]
    public void BrowserOpensFileListWithoutSelectingADownload(string input)
    {
        Assert.True(Nexus.TryParse(input, out int id, out _));
        Assert.Equal("https://www.nexusmods.com/mechwarrior5mercenaries/mods/139?tab=files", Nexus.FilesPage(id));
    }

    [Theory]
    [InlineData("https://www.nexusmods.com/skyrim/mods/178")]
    [InlineData("https://www.nexusmods.com.invalid/mechwarrior5mercenaries/mods/178")]
    [InlineData("https://www.nexusmods.com/mechwarrior5mercenaries/mods/0")]
    [InlineData("https://example.com@www.nexusmods.com/mechwarrior5mercenaries/mods/178")]
    [InlineData("file:///C:/test")]
    public void RejectsUnrelatedUrls(string input) => Assert.False(Nexus.TryParse(input, out _, out _));

    [Fact]
    public void JsonBackupContainsPreviousValue()
    {
        var path = Path.Combine(_root, "settings.json");
        Storage.Write(path, new Settings());
        Storage.Write(path, new Settings("en"));
        Assert.Equal("en", Storage.Read(path, new Settings()).Language);
        Assert.Equal("de", Storage.Read(path + ".bak", new Settings("en")).Language);
    }

    [Fact]
    public void ExecutableAndPastedPathKeepTheSameGameDirectory()
    {
        string game = TestGame.Prepare(Path.Combine(_root, "Game With Spaces"));
        string executable = Path.Combine(game, "MechWarrior.exe");
        Assert.False(Game.Exists(Game.RootFromInput(executable)));
        File.WriteAllText(executable, "");
        var before = Tree(game);
        Assert.Equal(game, Game.RootFromInput(executable));
        Assert.Equal(game, Game.RootFromInput($"  \"{executable}\"  "));
        Assert.Equal(game, Game.RootFromInput(Path.Combine(game, "MECHWARRIOR.EXE")));
        Assert.Equal(game, Game.RootFromInput(game));
        Assert.True(Game.Exists(Game.RootFromInput(executable)));
        Assert.False(Game.Exists(Game.RootFromInput(Path.Combine(game, "Other.exe"))));
        Assert.False(Game.Exists(Game.RootFromInput("MechWarrior.exe")));
        Assert.Equal(before, Tree(game));
    }

    [Fact]
    public void NoWritesWhenOpeningGame()
    {
        string game = TestGame.Prepare(_root);
        File.WriteAllText(Path.Combine(game, "MechWarrior.exe"), "");
        string mods = Game.DirectoryFor(game);
        Directory.CreateDirectory(Path.Combine(mods, "UEVR"));
        File.WriteAllText(Path.Combine(mods, "Bad.json"), "not a mod");
        var before = Tree(game);
        var vm = new MainViewModel(Path.Combine(_root, "local"));
        vm.Open(new Settings(GameDirectory: game), false);
        Assert.Equal(before, Tree(game));
        Assert.False(vm.CanWrite);
        Assert.Equal(14, vm.Rows.Count);
        Assert.Equal(4, vm.Rows.Count(r => r.Data.Local!.Workshop));
        Assert.Equal(35d, vm.Find("YetAnotherMechlab")!.Local!.Order);
        Assert.Equal(11, vm.Rows.Count(r => r.Data.Local!.Enabled));
        Assert.False(Directory.Exists(Path.Combine(game, "MW5Mercs", ".MechBay")));
    }

    private static string[] Tree(string directory) => Directory.GetFiles(directory, "*", SearchOption.AllDirectories)
        .Select(p => $"{p}|{File.GetLastWriteTimeUtc(p).Ticks}|{File.ReadAllText(p)}").Order().ToArray();

    [Fact]
    public async Task ReadOnlySessionAllowsLinkingAndCheckingWithoutChangingGameFiles()
    {
        string game = TestGame.Prepare(_root);
        File.WriteAllText(Path.Combine(game, Game.EXECUTABLE), "");
        var before = Tree(game);
        var settings = new Settings(GameDirectory: game);
        new MainViewModel(_root).Open(settings, true);
        using var client = new HttpClient(new FakeApi());
        var vm = new MainViewModel(_root, new Nexus(client, "test"));
        vm.Open(Storage.Read(Path.Combine(_root, "settings.json"), new Settings()), false);
        Assert.False(vm.CanWrite);
        var original = new Release(178, "11", "21", 14697, "A", "alpha", "optional", 1, 4);
        vm.Bind(original, new History("11", DateTimeOffset.UtcNow, [original]), vm.Find("Better_AO")!.Local, true);
        Assert.Equal("Current", vm.Find("Better_AO")!.State);
        var steps = new List<string>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.Step))
                steps.Add(vm.Step);
        };
        await vm.CheckAsync(default);
        Assert.Contains("1 / 1   ·   A", steps);
        Assert.Empty(vm.Activity);
        Assert.Equal("Geprüfte Dateireihen · 1     Hinweise · 0", vm.Footer);
        Assert.Equal("Update", vm.Find("Better_AO")!.State);
        Assert.Equal(before, Tree(game));
        Assert.False(Directory.Exists(Path.Combine(game, "MW5Mercs", ".MechBay")));
    }

    [Fact]
    public void SupportsMultipleFilesOnOnePage()
    {
        var vm = new MainViewModel(_root);
        vm.Open(TestGame.CreateSettings(_root), false);
        var light = TestGame.Catalog[2];
        var ao = TestGame.Catalog[3];
        vm.Bind(light.Latest!, light, vm.Find("Cockpit_light")!.Local, true);
        vm.Bind(ao.Latest!, ao, vm.Find("Better_AO")!.Local, false);
        Assert.Equal("Current", vm.Find("Cockpit_light")!.State);
        Assert.Equal("Pending", vm.Find("Better_AO")!.State);
        Assert.Equal(2, vm.Rows.Count(r => r.Data.Source?.ModId == 178));
        Assert.Equal("Update", vm.Find("YetAnotherMechlab")!.State);
        vm.SwitchLanguage("en");
        Assert.Equal("Check updates", vm.Text["Check"]);
        Assert.Throws<InvalidOperationException>(() => vm.Bind(ao.Latest!, ao, null, false));
    }

    [Fact]
    public async Task QueuedLocalModStaysPendingUntilInstalledThenBecomesCurrent()
    {
        const string FOLDER = "UltraVisualAndWeatherV3";
        var settings = TestGame.CreateSettings(_root);
        var vm = new MainViewModel(_root);
        vm.Open(settings, false);
        var original = Tree(vm.Mods);
        var group = TestGame.Catalog[1];
        var file = group.Latest!;
        vm.Bind(file, group, vm.Find(FOLDER)!.Local, false);
        Assert.Equal("Pending", vm.Find(FOLDER)!.State);
        Assert.Contains(vm.Queue, row => row.Data.Folder == FOLDER);
        Assert.Equal(original, Tree(vm.Mods));

        vm.Open(settings, true);
        var entry = vm.Find(FOLDER)!;
        Assert.Equal("Pending", entry.State);
        Assert.Equal(file.VersionId, entry.Download!.VersionId);
        string archive = TestGame.Package(_root, file);
        using (var cancelled = new Installer(vm.Mods, _ => false))
            await cancelled.PrepareAsync(archive, file, null, default);
        Assert.Equal(original, Tree(vm.Mods));
        Assert.Equal("Pending", vm.Find(FOLDER)!.State);

        using var stage = new Installer(vm.Mods, _ => false);
        await stage.PrepareAsync(archive, file, null, default);
        string backup = await vm.InstallAsync(stage, entry, file);
        Assert.Matches(@"^Backup-\d{4}-\d{2}-\d{2}-\d{6}$", Path.GetFileName(backup));
        Assert.True(File.Exists(Path.Combine(backup, "modlist.json")));
        Assert.True(File.Exists(archive));
        Assert.True(File.Exists(Path.Combine(backup, FOLDER, "mod.json")));
        Assert.Equal("Current", vm.Find(FOLDER)!.State);
        Assert.DoesNotContain(vm.Queue, row => row.Data.Folder == FOLDER);
        vm.Open(settings, false);
        var installed = vm.Find(FOLDER)!;
        Assert.Equal("Current", installed.State);
        Assert.Equal(file.Version, installed.Version);
        Assert.Equal(entry.Local!.Order, installed.Local!.Order);
        Assert.False(installed.Local.Enabled);
    }

    [Fact]
    public async Task InstallPreservesConfigOrderAndMetadata()
    {
        var vm = new MainViewModel(_root);
        vm.Open(TestGame.CreateSettings(_root), true);
        var entry = vm.Find("YetAnotherMechlab")!;
        var mod = Path.Combine(vm.Mods, entry.Folder);
        string config = Path.Combine(mod, "Config", "Settings.cfg");
        Directory.CreateDirectory(Path.GetDirectoryName(config)!);
        File.WriteAllText(config, "setting = 47");
        File.WriteAllText(Path.Combine(mod, "Paks", "stale.pak"), "old");
        var file = entry.Download!;
        using var stage = new Installer(vm.Mods, _ => false);
        await stage.PrepareAsync(TestGame.Package(_root, file), file, null, default);
        string backup = await vm.InstallAsync(stage, entry, file);
        Assert.True(File.Exists(Path.Combine(backup, entry.Folder, "Paks", "stale.pak")));
        Assert.False(File.Exists(Path.Combine(mod, "Paks", "stale.pak")));
        Assert.Equal("setting = 47", File.ReadAllText(config));
        Assert.Equal(35, Storage.Object(Path.Combine(mod, "mod.json"))["defaultLoadOrder"]!.GetValue<double>());
        Assert.Equal("Current", vm.Find(entry.Folder)!.State);
        Assert.True(vm.Find(entry.Folder)!.Local!.Enabled);
        Assert.Equal("1.16.405", vm.GameVersion);
        Assert.Empty(vm.Queue);
    }

    [Fact]
    public async Task CommitFailureRestoresOriginalInstallation()
    {
        string mods = Game.DirectoryFor(TestGame.Prepare(_root));
        string[] before = Tree(mods);
        var release = TestGame.Catalog[0].Latest!;
        using var stage = new Installer(mods, _ => false);
        await stage.PrepareAsync(TestGame.Package(_root, release), release, null, default);
        var original = Game.Scan(mods).Mods.Single(m => m.Folder == stage.Folder);
        var error = Assert.Throws<IOException>(() => stage.Commit(original, () => throw new IOException("test")));
        Assert.Equal("test", error.Message);
        Assert.Equal(before, Tree(mods));
    }

    [Theory]
    [InlineData("MechWarrior")]
    [InlineData("MechWarrior-Win64-Shipping")]
    public void RunningProgramsBlockBothInstallationAndLoadOrderChanges(string process)
    {
        string mods = Game.DirectoryFor(TestGame.Prepare(_root));
        var before = Tree(mods);
        using var installer = new Installer(mods, name => name == process);
        Assert.Equal(process, Assert.Throws<IOException>(() => installer.Apply([])).Message);
        Assert.Equal(process, Assert.Throws<IOException>(() => installer.Commit(null, () => { })).Message);
        Assert.Equal(before, Tree(mods));
    }

    [Theory]
    [InlineData("")]
    [InlineData("MW5Mercs/Mods/")]
    [InlineData("TTRulez3_Beta0_8/")]
    public async Task InstallsOnlyTheModFolderWithAllItsResources(string prefix)
    {
        const string FOLDER = "TTRulezAIMod3";
        const string README = "TTRulez3_README.txt";
        var settings = TestGame.CreateSettings(_root);
        string mods = Game.DirectoryFor(settings.GameDirectory);
        string destination = Path.Combine(mods, FOLDER);
        Directory.CreateDirectory(destination);
        Storage.Write(Path.Combine(destination, "mod.json"), new { displayName = FOLDER, defaultLoadOrder = 6 });
        var vm = new MainViewModel(_root);
        vm.Open(settings, true);

        string path = Path.Combine(_root, "sample.zip");
        string[] files = ["Paks/TTRulezAIMod3.pak", "Resources/Icon128.png", "Resources/gui_config.ini",
            "Resources/mechs.json", "Resources/Readme.md", "Resources/ChangeLog_ReadMe/notes.txt"];
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            void Add(string name, string content)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(content);
            }
            Add(README, "Documentation");
            string folder = prefix + FOLDER + "/";
            Add(folder + "mod.json", """{"displayName":"TTRulezAIMod3","version":"0.8","defaultLoadOrder":9}""");
            foreach (string file in files)
                Add(folder + file, file);
            if (prefix.Length > 0)
                Add(prefix + "Changelog.txt", "Documentation alongside the mod");
        }

        var fileInfo = new Release(269, "2691", "90007", 90007, "TTRulez3_Beta0_8", "0.8", "main", 1, new FileInfo(path).Length);
        vm.Bind(fileInfo, new History(fileInfo.GroupId, DateTimeOffset.UtcNow, [fileInfo]), vm.Find(FOLDER)!.Local, false);
        using (var installer = new Installer(mods, _ => false))
        {
            await installer.PrepareAsync(path, fileInfo, null, default);
            Assert.Equal(FOLDER, installer.Folder);
            Assert.Equal("Pending", vm.Find(FOLDER)!.State);
            await vm.InstallAsync(installer, vm.Find(FOLDER)!, fileInfo);
        }
        Assert.Equal("Current", vm.Find(FOLDER)!.State);
        Assert.Equal("6", vm.Find(FOLDER)!.Priority);
        foreach (string file in files)
            Assert.Equal(file, File.ReadAllText(Path.Combine(destination, file)));
        Assert.Empty(Directory.GetFiles(settings.GameDirectory, README, SearchOption.AllDirectories));
        Assert.Empty(Directory.GetFiles(settings.GameDirectory, "Changelog.txt", SearchOption.AllDirectories));
        using var original = ZipFile.OpenRead(path);
        Assert.NotNull(original.GetEntry(README));
    }

    [Theory]
    [InlineData("../bad.txt")]
    [InlineData(@"..\bad.txt")]
    [InlineData("C:/absolute.txt")]
    [InlineData("CoolMod/extra.exe")]
    [InlineData("CoolMod/extra.dll")]
    [InlineData("README.txt.exe")]
    [InlineData("mod.json")]
    [InlineData("Other/mod.json")]
    [InlineData("CoolMod/file.txt:hidden")]
    [InlineData("CoolMod/. /trick")]
    public async Task RejectsUnsafeOrAmbiguousArchives(string extra)
    {
        string mods = Game.DirectoryFor(TestGame.Prepare(_root));
        string path = Path.Combine(_root, "mod.zip");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            foreach (string key in new[] { "CoolMod/mod.json", "CoolMod/Paks/Content.pak", extra })
            {
                using var writer = new StreamWriter(zip.CreateEntry(key).Open());
                writer.Write("""{"displayName":"Example"}""");
            }
        var original = Tree(mods);
        using var stage = new Installer(mods);
        await Assert.ThrowsAsync<InvalidDataException>(() => stage.PrepareAsync(path, null, null, default));
        Assert.Equal(original, Tree(mods));
    }

    [Fact]
    public async Task RejectsDigestMismatchAndCancelledInstall()
    {
        string mods = Game.DirectoryFor(TestGame.Prepare(_root));
        string path = TestGame.Package(_root, TestGame.Catalog[0].Latest!);
        using var stage = new Installer(mods);
        await Assert.ThrowsAsync<InvalidDataException>(() => stage.PrepareAsync(path, null, "ABCD", default));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stage.PrepareAsync(path, null, null, new(true)));
    }

    [Fact]
    public void ProfileDoesNotClaimUnknownFilesMatch()
    {
        var vm = new MainViewModel(_root);
        vm.Open(TestGame.CreateSettings(_root), false);
        var file = Path.Combine(_root, "Coop.mw5profile");
        Storage.Write(file, Profiles.Create("Coop", vm.GameVersion, vm.Rows.Select(r => r.Data)));
        Assert.DoesNotContain(_root, File.ReadAllText(file));
        var profile = Profiles.Load(file);
        Assert.Equal(11, profile.Mods.Length);
        var item = profile.Mods.Single(m => m.Folder == "YetAnotherMechlab");
        Assert.Equal("0.98.5", item.File!.Version);
        Assert.Equal("Verify", Profiles.Compare(item with { File = null }, vm.Find(item.Folder)));
        Assert.Equal("Match", Profiles.Compare(item, vm.Find(item.Folder)));
        Assert.Equal("Order", Profiles.Compare(item with { Order = 15 }, vm.Find(item.Folder)));
        Assert.Equal("Different", Profiles.Compare(item with { File = TestGame.Catalog[0].Latest }, vm.Find(item.Folder)));
        Storage.Write(file, profile with { Mods = [item with { Folder = @"..\Bad" }] });
        Assert.Throws<InvalidDataException>(() => Profiles.Load(file));
    }

    [Fact]
    public void ApplyPersistsBothPriorityValues()
    {
        var mods = Game.DirectoryFor(TestGame.Prepare(_root));
        var local = Game.Scan(mods).Mods.First(m => m.Folder == "Better_AO");
        using var installer = new Installer(mods, _ => false);
        installer.Apply([local with { Enabled = false, Order = 48 }]);
        var read = Game.Scan(mods).Mods.Single(m => m.Folder == local.Folder);
        Assert.False(read.Enabled);
        Assert.Equal(48, read.Order);
        Assert.Equal(48, Storage.Object(Path.Combine(mods, local.Folder, "mod.json"))["defaultLoadOrder"]!.GetValue<double>());
    }

    [Fact]
    public async Task ReadsNexusV3IdsPositionsAndUploadDates()
    {
        using var client = new HttpClient(new FakeApi());
        var api = new Nexus(client, "test");
        var result = await api.LookupAsync(178, default);
        Assert.Null(result.LastDownload);
        var history = Assert.Single(result.Groups);
        Assert.Equal("22", history.Latest!.VersionId);
        Assert.Equal(14698, history.Latest.FileId);
        Assert.Contains("file_id=14698", history.Latest.Url);
        Assert.Equal(new DateTimeOffset(2026, 12, 6, 21, 22, 0, TimeSpan.Zero), history.Latest.UploadedAt);
        Assert.Null(history.Versions[1].UploadedAt);
        Assert.Null(history.Versions[2].UploadedAt);
    }

    [Fact]
    public async Task ReadsLastDownloadForTheModOnlyWhenRequested()
    {
        using var client = new HttpClient(new FakeApi("""{"data":{"mod":{"viewerDownloaded":"2026-06-27T10:10:00+02:00"}}}"""));
        var result = await new Nexus(client, "test").LookupAsync(178, default, includeLastDownload: true);
        Assert.Equal(new DateTimeOffset(2026, 6, 27, 8, 10, 0, TimeSpan.Zero), result.LastDownload);
        var history = Assert.Single(result.Groups);
        Assert.True(history.Latest!.UploadedAt > result.LastDownload);
        Assert.DoesNotContain("2026-06-27", JsonSerializer.Serialize(history, Storage.Options));
    }

    [Theory]
    [InlineData("""{"data":{"mod":{"viewerDownloaded":null}}}""", HttpStatusCode.OK)]
    [InlineData("""{"data":{"mod":{"viewerDownloaded":"unknown"}}}""", HttpStatusCode.OK)]
    [InlineData("""{"errors":[{"message":"Unavailable"}],"data":null}""", HttpStatusCode.OK)]
    [InlineData("invalid", HttpStatusCode.OK)]
    [InlineData("", HttpStatusCode.Forbidden)]
    [InlineData("", HttpStatusCode.TooManyRequests)]
    public async Task UnavailablePersonalHistoryDoesNotBlockFileSelection(string json, HttpStatusCode status)
    {
        using var client = new HttpClient(new FakeApi(json, status));
        var result = await new Nexus(client, "test").LookupAsync(178, default, includeLastDownload: true);
        Assert.Null(result.LastDownload);
        Assert.Equal(14698, Assert.Single(result.Groups).Latest!.FileId);
    }

    [Fact]
    public void KeepsOnlyTheLastDownloadPerVersionOutsideProfiles()
    {
        var first = TestGame.Catalog[0].Versions[1];
        var second = TestGame.Catalog[0].Latest! with { Version = first.Version };
        var time = new DateTimeOffset(2026, 12, 9, 9, 15, 0, TimeSpan.Zero);
        var vm = new MainViewModel(_root);
        vm.Open(TestGame.CreateSettings(_root), false);
        Assert.Null(vm.Downloads.Last(first));
        vm.Downloads.Record(first, time);
        vm.Downloads.Record(first, time.AddHours(1));
        Assert.Null(vm.Downloads.Last(second));
        vm.Downloads.Record(second, time.AddDays(1));
        vm.Open(vm.Config, false);
        Assert.Equal(time.AddHours(1), vm.Downloads.Last(first));
        Assert.Equal(time.AddDays(1), vm.Downloads.Last(second));
        Assert.Null(vm.Downloads.Last(TestGame.Catalog[1].Latest!));
        Assert.Null(new DownloadHistory(_root).Last(first));
        var profile = Profiles.Create("Coop", vm.GameVersion, vm.Rows.Select(row => row.Data));
        Assert.DoesNotContain("2026-12-09", JsonSerializer.Serialize(profile, Storage.Options));
    }

    [Fact]
    public async Task MappingAndRejectedDownloadsLeaveHistoryEmpty()
    {
        string game = TestGame.Prepare(_root);
        File.WriteAllText(Path.Combine(game, "MechWarrior.exe"), "");
        using var client = new HttpClient(new FakeApi());
        var vm = new MainViewModel(_root, new Nexus(client, "test"));
        vm.Open(new Settings(GameDirectory: game), true);
        var group = TestGame.Catalog[0];
        var file = group.Latest!;
        vm.Bind(file, group, vm.Find("YetAnotherMechlab")!.Local, true);
        Assert.Null(vm.Downloads.Last(file));
        long expiry = DateTimeOffset.UtcNow.AddMinutes(2).ToUnixTimeSeconds();
        var wrong = Nxm.Parse($"nxm://mechwarrior5mercenaries/mods/459/files/123?key=example&expires={expiry}");
        Assert.NotNull(wrong);
        await Assert.ThrowsAsync<InvalidDataException>(() => vm.DownloadAsync(wrong, file, new Progress<long>(), default));
        Assert.Null(vm.Downloads.Last(file));
        Assert.False(File.Exists(Path.Combine(vm.Area, "downloads.json")));
    }

    [Fact]
    public void DamagedDownloadHistoryIsPreserved()
    {
        string path = Path.Combine(_root, "downloads.json");
        File.WriteAllText(path, "{");
        var history = new DownloadHistory(_root);
        Assert.False(history.Available);
        var file = TestGame.Catalog[0].Latest!;
        history.Record(file, DateTimeOffset.UtcNow);
        Assert.Null(history.Last(file));
        Assert.Equal("{", File.ReadAllText(path));
    }

    [Fact]
    public void FormatsFileTimesInLocalTimeAndHandlesMissingValues()
    {
        var local = new DateTimeOffset(2026, 12, 9, 9, 15, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 9, 9, 15, 0)));
        Assert.Equal("09.12.2026 09:15", new Texts("de").FileDate(local.ToUniversalTime()));
        Assert.Equal("2026-12-09 09:15", new Texts("en").FileDate(local.ToUniversalTime()));
        Assert.Equal("—", new Texts("de").FileDate(null));
    }

    [Fact]
    public void AcceptsOnlyValidAndUnexpiredMw5Links()
    {
        long expiry = DateTimeOffset.UtcNow.AddMinutes(2).ToUnixTimeSeconds();
        string url = $"nxm://mechwarrior5mercenaries/mods/178/files/14698?key=example&expires={expiry}&user_id=23";
        var ticket = Nxm.Parse(url);
        Assert.NotNull(ticket);
        Assert.Equal(178, ticket.ModId);
        Assert.Equal(14698, ticket.FileId);
        Assert.Null(Nxm.Parse(url.Replace("mechwarrior5mercenaries", "anothergame")));
        Assert.Null(Nxm.Parse(url.Replace(expiry.ToString(), "1")));
        Assert.Null(Nxm.Parse(url.Replace("key=", "other=")));
    }

    [Fact]
    public async Task DeniesWrongBrowserConfirmationBeforeRequest()
    {
        string url = $"nxm://mechwarrior5mercenaries/mods/178/files/123?key=sample&expires={DateTimeOffset.UtcNow.AddMinutes(1).ToUnixTimeSeconds()}";
        using var client = new HttpClient(new FakeApi());
        var api = new Nexus(client, "test");
        await Assert.ThrowsAsync<InvalidDataException>(() => api.DownloadAsync(Nxm.Parse(url)!, TestGame.Catalog[0].Latest!,
            Path.Combine(_root, "wrong"), new Progress<long>(), default));
        Assert.Empty(Directory.GetFiles(_root));
    }

    [Fact]
    public async Task DownloadStoreSeparatesRetriesAndRemovesIncompleteFiles()
    {
        var file = TestGame.Catalog[0].Latest! with { Bytes = 6, Name = "../outside" };
        byte[] bytes = [0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C];
        string first = await DownloadStore.ReceiveAsync(_root, file, path => File.WriteAllBytesAsync(path, bytes));
        string second = await DownloadStore.ReceiveAsync(_root, file, path => File.WriteAllBytesAsync(path, bytes));
        Assert.EndsWith(".7z", first);
        Assert.NotEqual(first, second);
        Assert.Equal(_root, Path.GetDirectoryName(first));
        Assert.Equal(bytes, File.ReadAllBytes(first));
        await Assert.ThrowsAsync<InvalidDataException>(() => DownloadStore.ReceiveAsync(_root, file, path => File.WriteAllBytesAsync(path, [1])));
        await Assert.ThrowsAsync<OperationCanceledException>(() => DownloadStore.ReceiveAsync(_root, file, async path =>
        {
            await File.WriteAllBytesAsync(path, [1, 2]);
            throw new OperationCanceledException();
        }));
        Assert.Empty(Directory.GetFiles(_root, "*.part"));
        Assert.Equal(2, Directory.GetFiles(_root).Length);
    }

    [Fact]
    public async Task CancellingLocalScanKeepsTheOriginalSnapshot()
    {
        var vm = new MainViewModel(_root);
        vm.Open(TestGame.CreateSettings(_root), false);
        var before = vm.Rows;
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => vm.RescanAsync(stop.Token));
        Assert.Same(before, vm.Rows);
        Assert.Empty(vm.Activity);
    }

    [Fact]
    public async Task BrowserTicketDownloadsPendingCockpitGlassAndWaitsForInstall()
    {
        const string FOLDER = "CockpitGlass";
        var file = new Release(256, "2561", "90006", 90006, "Cockpit Glass", "pre-0.99b", "main", 2);
        byte[] zip = File.ReadAllBytes(TestGame.Package(_root, file));
        file = file with { Bytes = zip.Length };
        long expiry = DateTimeOffset.UtcNow.AddMinutes(2).ToUnixTimeSeconds();
        using var client = new HttpClient(new FakeApi());
        using var cdn = new HttpClient(new FakeDownload(zip));
        var vm = new MainViewModel(_root, new Nexus(client, "test", cdn));
        var settings = TestGame.CreateSettings(_root);
        vm.Open(settings, false);
        var original = Tree(vm.Mods);
        vm.Bind(file, new History(file.GroupId, DateTimeOffset.UtcNow, [file]), vm.Find(FOLDER)!.Local, false);
        var ticket = Nxm.Parse($"nxm://mechwarrior5mercenaries/mods/256/files/90006?key=test%2Bvalue&expires={expiry}");
        Assert.NotNull(ticket);
        await Assert.ThrowsAsync<InvalidOperationException>(() => vm.DownloadAsync(ticket, file, new Progress<long>(), default));
        Assert.False(Directory.Exists(vm.DownloadDirectory));

        vm.Open(settings, true);
        string archive = await vm.DownloadAsync(ticket, file, new Progress<long>(), default);
        Assert.EndsWith(".zip", archive);
        Assert.Equal(vm.DownloadDirectory, Path.GetDirectoryName(archive));
        Assert.NotNull(vm.Downloads.Last(file));
        Assert.Equal(zip, File.ReadAllBytes(archive));
        using var stage = new Installer(vm.Mods, _ => false);
        await stage.PrepareAsync(archive, file, null, default);
        Assert.Equal(FOLDER, stage.Folder);
        Assert.Equal(original, Tree(vm.Mods));
        var entry = vm.Find(FOLDER)!;
        Assert.Equal("Pending", entry.State);
        string backup = await vm.InstallAsync(stage, entry, file);
        Assert.True(File.Exists(Path.Combine(backup, FOLDER, "mod.json")));
        var updated = vm.Find(FOLDER)!;
        Assert.Equal("Current", updated.State);
        Assert.True(updated.Local!.Enabled);
        Assert.Equal(entry.Local!.Order, updated.Local.Order);
        Assert.DoesNotContain(vm.Queue, row => row.Data.Folder == FOLDER);
    }

    [Fact]
    public async Task InstallsWrappedArchiveAsDisabledNewMod()
    {
        var vm = new MainViewModel(_root);
        vm.Open(TestGame.CreateSettings(_root), true);
        var history = TestGame.Catalog[2];
        var release = history.Latest!;
        vm.Bind(release, history, null, false);
        string file = Path.Combine(_root, "new.zip");
        using (var zip = ZipFile.Open(file, ZipArchiveMode.Create))
            foreach (string key in new[] { "MW5Mercs/Mods/Example/mod.json", "MW5Mercs/Mods/Example/Paks/New.pak" })
            {
                using var writer = new StreamWriter(zip.CreateEntry(key).Open());
                writer.Write("""{"displayName":"Example","defaultLoadOrder":7}""");
            }
        using var installer = new Installer(vm.Mods, _ => false);
        await installer.PrepareAsync(file, release, null, default);
        await vm.InstallAsync(installer, vm.Find("Nexus-178-1782")!, release);
        Assert.Null(vm.Downloads.Last(release));
        var row = vm.Find("Example")!;
        Assert.False(row.Local!.Enabled);
        Assert.Equal(7, row.Local.Order);
        Assert.Equal("Current", row.State);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ProfileInstallationRestoresOnlyTheRequestedMod(bool missing, bool sameGame)
    {
        const string FOLDER = "Better_AO";
        var settings = TestGame.CreateSettings(_root);
        var archive = TestGame.Package(_root, TestGame.Catalog[3].Latest!);
        using var client = new HttpClient(new FakeApi(latestBytes: new FileInfo(archive).Length));
        var vm = new MainViewModel(_root, new Nexus(client, "test"));
        vm.Open(settings, false);
        var file = new Release(178, "11", "22", 14698, "A", "beta", "optional", 2);
        var item = new ProfileItem(FOLDER, "Better AO", 25, file, null, false);
        vm.Bind(file, new("11", DateTimeOffset.UtcNow, [file]), vm.Find(FOLDER)!.Local, true);
        if (missing)
            Directory.Move(Path.Combine(vm.Mods, FOLDER), Path.Combine(_root, "held"));
        else
            Storage.Write(Path.Combine(vm.Mods, FOLDER, "mod.json"), new { displayName = "Better AO", version = "0.9" });
        vm.Open(settings, false);
        var before = Tree(vm.Mods);
        Assert.Equal(missing ? "Missing" : "Different", Profiles.Compare(item, vm.Find(FOLDER)));
        var profile = new Profile(1, "Coop", sameGame ? vm.GameVersion : "other", [item]);
        Assert.Equal(0, await vm.PlanAsync(profile, default));
        Assert.Equal(before, Tree(vm.Mods));

        vm.Open(settings, true);
        var entry = vm.Find(FOLDER)!;
        Assert.Equal("Pending", entry.State);
        if (missing)
            Assert.Equal("25", entry.Priority);
        Assert.False(entry.Source!.Pinned);
        using var stage = new Installer(vm.Mods, _ => false);
        await stage.PrepareAsync(archive, entry.Download!, null, default);
        await vm.InstallAsync(stage, entry, entry.Download!);
        vm.Open(settings, false);
        var result = vm.Find(FOLDER)!;
        Assert.Equal("Current", result.State);
        Assert.Null(result.Source!.Placement);
        Assert.False(result.Source.Pinned);
        Assert.Equal(sameGame, result.Local!.Enabled);
        Assert.Equal(sameGame ? 25 : 5, result.Local.Order);
        Assert.Equal(sameGame ? 5d : (double?)null, result.Local.OriginalOrder);
        Assert.Equal(result.Local.Order, Storage.Object(Path.Combine(vm.Mods, FOLDER, "mod.json"))["defaultLoadOrder"]!.GetValue<double>());
        Assert.Equal(sameGame ? "Match" : "Order", Profiles.Compare(item, result));
        Assert.True(vm.Find("CockpitGlass")!.Local!.Enabled);
        Assert.Equal(18, vm.Find("CockpitGlass")!.Local!.Order);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StartupChecksLocalCockpitVersionBeforeTrustingCachedRelease(bool legacy)
    {
        var settings = TestGame.CreateSettings(_root);
        using var client = new HttpClient(new FakeApi(cockpit: true));
        var api = new Nexus(client, "test");
        var vm = new MainViewModel(_root, api);
        vm.Open(settings, false);
        var history = await api.VersionsAsync(178, "11", default);
        var latest = history.Latest!;
        const string FOLDER = "CockpitGlass";
        string manifest = Path.Combine(vm.Mods, FOLDER, "mod.json");
        var mod = Storage.Object(manifest);
        mod["version"] = latest.Version;
        Storage.Write(manifest, mod);
        vm.Refresh();
        vm.Bind(latest, history, vm.Find(FOLDER)!.Local, true);
        var original = vm.Find(FOLDER)!;
        vm.SetLink(FOLDER, original.Source! with { Stamp = legacy ? null : original.Source.Stamp, Digest = new string('A', 64) });
        var item = Profiles.Create("Coop", vm.GameVersion, [vm.Find(FOLDER)!]).Mods.Single();
        mod["version"] = "0.96c";
        Storage.Write(manifest, mod);
        vm.Open(settings, false);
        Assert.Equal("Update", vm.Find(FOLDER)!.State);
        await vm.CheckAsync(default);
        var changed = vm.Find(FOLDER)!;
        Assert.Equal("Update", changed.State);
        Assert.Equal(latest, changed.Download);
        Assert.Equal("Different", Profiles.Compare(item, changed));
        var export = Profiles.Create("Coop", vm.GameVersion, [changed]).Mods.Single();
        Assert.Null(export.File);
        Assert.Null(export.Digest);
        Assert.Equal(0, await vm.PlanAsync(new(1, "Coop", vm.GameVersion, [item]), default));
        Assert.Equal("Pending", vm.Find(FOLDER)!.State);
    }

    [Fact]
    public void ChangedBuildInvalidatesConfirmationWithoutGuessingAnUpdate()
    {
        var settings = TestGame.CreateSettings(_root);
        var vm = new MainViewModel(_root);
        vm.Open(settings, false);
        var history = TestGame.Catalog[3];
        const string FOLDER = "Better_AO";
        vm.Bind(history.Latest!, history, vm.Find(FOLDER)!.Local, true);
        vm.Open(settings, false);
        Assert.Equal("Current", vm.Find(FOLDER)!.State);
        var path = Path.Combine(vm.Mods, FOLDER, "mod.json");
        var mod = Storage.Object(path);
        mod["buildNumber"] = 42;
        Storage.Write(path, mod);
        vm.Open(settings, false);
        Assert.Equal("Verify", vm.Find(FOLDER)!.State);
        Assert.Null(vm.Find(FOLDER)!.Installed);
    }

    [Fact]
    public void OlderFileIsNotPinnedAndOnlyExplicitPinSurvivesRestart()
    {
        var vm = new MainViewModel(_root);
        var settings = TestGame.CreateSettings(_root);
        vm.Open(settings, false);
        var history = TestGame.Catalog[0];
        const string FOLDER = "YetAnotherMechlab";
        vm.Bind(history.Versions[1], history, vm.Find(FOLDER)!.Local, true);
        Assert.Equal("Update", vm.Find(FOLDER)!.State);
        vm.SetLink(FOLDER, vm.Find(FOLDER)!.Source! with { Pinned = true });
        vm.Open(settings, false);
        Assert.Equal("Pinned", vm.Find(FOLDER)!.State);
        Assert.Equal(history.Versions[1], vm.Find(FOLDER)!.Download);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LegacyPinIsOnlyClearedWhenPreviousQueueProvesAutomaticPin(bool automatic)
    {
        var settings = TestGame.CreateSettings(_root);
        var vm = new MainViewModel(_root);
        var release = TestGame.Catalog[3].Latest!;
        var link = new Link("Better_AO", release.ModId, release.GroupId, release.Name, release, Pinned: true);
        string file = Path.Combine(Storage.Area(settings, _root), "mods.json");
        Storage.Write(file, new[] { automatic ? link with { Installed = null, Target = release } : link with { Pinned = false } });
        Storage.Write(file, new[] { link });
        vm.Open(settings, false);
        vm.Open(settings, false);
        Assert.Equal(automatic ? "Current" : "Pinned", vm.Find(link.Folder)!.State);
    }

    [Fact]
    public async Task ProfilePlansExactOldFileAndVerifiesChecksum()
    {
        using var client = new HttpClient(new FakeApi());
        var vm = new MainViewModel(_root, new Nexus(client, "test"));
        vm.Open(TestGame.CreateSettings(_root), false);
        var file = new Release(178, "11", "21", 14697, "A", "alpha", "old_version", 1, 4);
        var item = new ProfileItem("Better_AO", "A", 27, file, new string('A', 64), false);
        Assert.Equal(0, await vm.PlanAsync(new(1, "Test", "1.16.405", [item]), default));
        var entry = vm.Find(item.Folder)!;
        Assert.Equal(item.Digest, entry.Source!.ExpectedDigest);
        Assert.Equal(item.File, entry.Download);
        Assert.False(entry.Source.Pinned);
        Assert.Equal(27, entry.ProfileOrder(vm.GameVersion));
        var unavailable = item with { File = item.File! with { FileId = 999 } };
        Assert.Equal(1, await vm.PlanAsync(new(1, "Test", "1.16.405", [unavailable]), default));
    }

    [Fact]
    public async Task TestsOptionalExternalArchiveSamples()
    {
        if (Environment.GetEnvironmentVariable("MECHBAY_ARCHIVE_SAMPLES") is not { } directory)
            return;
        var mods = Game.DirectoryFor(TestGame.Prepare(_root));
        foreach (var ext in new[] { "rar", "7z" })
        {
            using var stage = new Installer(mods);
            await stage.PrepareAsync(Path.Combine(directory, "probe." + ext), null, null, default);
            Assert.Equal("Probe", stage.Folder);
            Assert.Equal("Probe", stage.Name);
        }
    }

    /// <summary> Die Archivanforderung darf weder API-Key noch Browserfreigabe an den Dateiserver weiterreichen. </summary>
    internal sealed class FakeDownload(byte[] archive) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("https://test.nexus-cdn.com/archive", request.RequestUri!.AbsoluteUri);
            Assert.False(request.Headers.Contains("apikey"));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(archive) });
        }
    }

    internal sealed class FakeApi(string? graphReply = null, HttpStatusCode graphStatus = HttpStatusCode.OK,
        long latestBytes = 6, bool cockpit = false) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("api.nexusmods.com", request.RequestUri!.Host);
            Assert.Equal("test", request.Headers.GetValues("apikey").Single());
            Assert.Equal(typeof(Nexus).Assembly.GetName().Version!.ToString(3), request.Headers.GetValues("Application-Version").Single());
            if (request.RequestUri.AbsolutePath == "/v2/graphql")
            {
                Assert.NotNull(graphReply);
                Assert.Equal(HttpMethod.Post, request.Method);
                Assert.Empty(request.RequestUri.Query);
                using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
                Assert.Contains("viewerDownloaded", body.RootElement.GetProperty("query").GetString());
                var ids = body.RootElement.GetProperty("variables");
                Assert.Equal(3099, ids.GetProperty("gameId").GetInt32());
                Assert.Equal(178, ids.GetProperty("modId").GetInt32());
                return new HttpResponseMessage(graphStatus) { Content = new StringContent(graphReply, Encoding.UTF8, "application/json") };
            }
            Assert.Equal(HttpMethod.Get, request.Method);
            if (request.RequestUri.AbsolutePath.EndsWith("/download-link"))
                Assert.Matches(@"^\?key=test%2Bvalue&expires=\d+$", request.RequestUri.Query);
            string json = request.RequestUri.AbsolutePath switch
            {
                "/v3/games/mechwarrior5mercenaries/mod-file-versions/90006/download-link" =>
                    """{"data":{"links":[{"url":"https://test.nexus-cdn.com/archive"}]}}""",
                "/v3/games/mechwarrior5mercenaries/mods/178" => """{"data":{"id":"888","game_id":"3099","name":"Example"}}""",
                "/v3/mods/888/files" => """{"data":{"mod_files":[{"id":"11","is_active":true}]}}""",
                "/v3/mod-files/11/versions" => """
                    {"data":{"versions":[
                        {"id":"21","game_scoped_id":"14697","file":{"id":"11"},"position":"1.0","category":"old_version","name":"A","version":"alpha","size_in_bytes":4,"supports_mod_managers":true},
                        {"id":"22","game_scoped_id":"14698","file":{"id":"11"},"position":"2.0","category":"optional","name":"A","version":"beta","size_in_bytes":6,"supports_mod_managers":true,"uploaded_at":"2026-12-06T22:22:00+01:00"},
                        {"id":"20","game_scoped_id":"14696","file":{"id":"11"},"position":"0.0","category":"old_version","name":"A","version":"alpha","size_in_bytes":3,"supports_mod_managers":true,"uploaded_at":null}
                    ]}}
                    """,
                _ => throw new InvalidDataException()
            };
            json = json.Replace("\"size_in_bytes\":6", $"\"size_in_bytes\":{latestBytes}");
            if (cockpit)
                json = json.Replace("alpha", "0.96c").Replace("beta", "pre-0.99b");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    public void Dispose() => Directory.Delete(_root, true);
}
