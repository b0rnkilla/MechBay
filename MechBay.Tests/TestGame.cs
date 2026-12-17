using System.IO.Compression;
using System.Text.Json.Nodes;

namespace MechBay.Tests;

/// <summary> Rein synthetische Dateien, getrennt von Steam und den Nutzerdaten des Spiels. </summary>
internal static class TestGame
{
    /// <summary> Beispieldateien mit künstlichen IDs, ohne Netzverkehr. </summary>
    public static readonly History[] Catalog =
    [
        new("4591", DateTimeOffset.UtcNow, [
            new(459,"4591","90002",90002,"YetAnotherMechlab","0.99.4.3","main",2, UploadedAt: new(2026,12,8,12,0,0,TimeSpan.Zero)),
            new(459,"4591","90001",90001,"YetAnotherMechlab","0.98.5","old_version",1, UploadedAt: new(2026,8,16,14,30,0,TimeSpan.Zero))]),
        new("1781", DateTimeOffset.UtcNow, [new(178,"1781","90003",90003,"Ultra Visual and Weather 2","2.7.6","main",3, UploadedAt: new(2026,12,6,21,22,0,TimeSpan.Zero))]),
        new("1782", DateTimeOffset.UtcNow, [new(178,"1782","90004",90004,"Cockpit Light","1.1","optional",1, UploadedAt: new(2023,2,26,18,30,0,TimeSpan.Zero))]),
        new("1783", DateTimeOffset.UtcNow, [new(178,"1783","90005",90005,"Better AO","1.1","optional",1, UploadedAt: new(2022,6,12,10,39,0,TimeSpan.Zero))])
    ];

    /// <summary> Hinterlegt eine verknüpfte Mod und den letzten Abfragestand nur im temporären Testordner. </summary>
    public static Settings CreateSettings(string home)
    {
        string game = Prepare(home);
        File.WriteAllText(Path.Combine(game, Game.EXECUTABLE), "");
        var settings = new Settings(GameDirectory: game);
        string area = Storage.Area(settings, home);
        var file = Catalog[0].Versions[1];
        Storage.Write(Path.Combine(area, "mods.json"), new Link[] { new("YetAnotherMechlab", 459, file.GroupId, file.Name, file) });
        Storage.Write(Path.Combine(area, "nexus-cache.json"), Catalog);
        return settings;
    }

    /// <summary> Erstellt einmalig eine kleine, beschreibbare Testinstallation ohne Spieldaten. </summary>
    public static string Prepare(string area)
    {
        string root = Path.Combine(area, "Sandbox");
        string path = Game.DirectoryFor(root);
        string list = Path.Combine(path, "modlist.json");
        if (File.Exists(list))
            return root;

        var status = new JsonObject();
        var rows = new (string Folder, string Name, string Version, int Order, bool Active)[]
        {
            ("3703998520","Garrisons Revamp","1.9",255,true), ("2847720734","vonHUD","1.0",99,true),
            ("RealisticHud3","RealisticHud","1.0",37,false), ("MechWarriorVR","MechWarriorVR","2.51",36,false),
            ("YetAnotherMechlab","Yet Another Mechlab","0.98.5",35,true), ("3599419127","UW Mech Screen Fix","1.0",34,true),
            ("3509992002","Mod Options","1.2.2",33,true), ("vonBiomes","vonBiomes","27.5 RC2",31,true),
            ("vonMissions","vonMissions","7.0 DLC8-Ready RC1",30,true), ("UltraVisualAndWeatherV3","Ultra Visual and Weather 2","1.0",28,false),
            ("Better_AO","Better AO","1.0",27,true), ("CockpitGlass","Cockpit Glass","pre-0.98",18,true),
            ("Cockpit_light","Cockpit Light","1.0",17,true), ("BurningAshes","Burning Ashes","1.0",3,true)
        };
        foreach (var row in rows)
        {
            bool workshop = ulong.TryParse(row.Folder, out _);
            string prefix = workshop ? "Test/Workshop/content/784080/" : "../../../MW5Mercs/Mods/";
            status[row.Folder] = new JsonObject
            {
                ["bEnabled"] = row.Active, ["defaultLoadOrder"] = row.Order,
                ["cachedPakPaths"] = new JsonArray($"{prefix}{row.Folder}/Paks/Test.pak")
            };
            if (workshop)
                continue;

            string mod = Path.Combine(path, row.Folder);
            Directory.CreateDirectory(Path.Combine(mod, "Paks"));
            var manifest = new JsonObject
            {
                ["displayName"] = row.Name, ["version"] = row.Version, ["author"] = "Test", ["defaultLoadOrder"] = row.Order
            };
            if (row.Folder != "Better_AO")
                manifest["locOriginalLoadOrder"] = row.Folder switch
                {
                    "YetAnotherMechlab" => 5.0, "CockpitGlass" => 0.0, "RealisticHud3" => 1001.0, _ => row.Order
                };
            Storage.Write(Path.Combine(mod, "mod.json"), manifest);
            File.WriteAllText(Path.Combine(mod, "Paks", "Test.pak"), "MechBay Test " + row.Version);
        }

        Storage.Write(list, new { gameVersion = "1.16.405", modStatus = status });
        return root;
    }

    /// <summary> Fiktive Asset-Belegungen mit Mehrfachtreffer, Überschreibung und leerem Manifest. </summary>
    public static void AddManifests(string mods)
    {
        void Write(string folder, params string[] paths)
        {
            string file = Path.Combine(mods, folder, "mod.json");
            var mod = Storage.Object(file);
            mod["manifest"] = System.Text.Json.JsonSerializer.SerializeToNode(paths);
            Storage.Write(file, mod, false);
        }

        const string SKY = "/Game/Levels/Lighting/WeatherAndSky.uasset";
        const string FOG = "/Game/Levels/Lighting/Fog.uasset";
        const string HUD = "/Game/Widgets/HUD.uasset";
        Write("Better_AO", SKY, SKY.ToUpperInvariant());
        Write("vonBiomes", SKY, FOG, "/Game/Levels/River.uasset");
        Write("vonMissions", FOG, HUD, "/Game/Maps/Intro.uasset");
        Write("YetAnotherMechlab", HUD, "/Game/Mechs/Armor.uasset");
        Write("CockpitGlass", HUD, "/Game/Models/Glass.uasset");
        Write("MechWarriorVR", SKY);
        Write("Cockpit_light");
        Write("BurningAshes", "/Game/FX/Ash.uasset");
    }

    /// <summary> Erzeugt ein winziges Beispielarchiv für den echten Installationspfad. </summary>
    public static string Package(string area, Release version)
    {
        string path = Path.Combine(area, $"Test-{Guid.NewGuid():N}.zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        string folder = version.GroupId switch
        {
            "4591" => "YetAnotherMechlab", "1781" => "UltraVisualAndWeatherV3", "1782" => "Cockpit_light", "1783" => "Better_AO",
            "2561" => "CockpitGlass",
            _ => throw new InvalidDataException()
        };
        using (var stream = zip.CreateEntry(folder + "/mod.json").Open())
            System.Text.Json.JsonSerializer.Serialize(stream, new { displayName = version.Name, version = version.Version, author = "Test", defaultLoadOrder = 5 });
        using (var stream = new StreamWriter(zip.CreateEntry(folder + "/Paks/Test.pak").Open()))
            stream.Write("MechBay Test " + version.Version);
        return path;
    }
}
