using System.Text.RegularExpressions;

namespace MechBay;

/// <summary> Profile enthalten nur die aktiven Mods. Die Quelle einer fehlenden Installation muss überprüfbar sein. </summary>
internal static class Profiles
{
    /// <summary> Die tatsächlich installierte und nicht die verfügbare Version exportieren. </summary>
    public static Profile Create(string name, string game, IEnumerable<Entry> rows) =>
        new(1, name, game, rows.Where(e => e.Local?.Enabled == true).Select(e =>
            new ProfileItem(e.Folder, e.Name, e.Local!.Order, e.Installed, e.Installed == null ? null : e.Source?.Digest, e.Local.Workshop)).ToArray());

    /// <summary> Untrusted Profildaten dürfen weder Pfade noch Download-Adressen vorgeben. </summary>
    public static Profile Load(string file)
    {
        if (new FileInfo(file).Length > 4_000_000)
            throw new InvalidDataException("Profile");
        var profile = Storage.Read<Profile?>(file, null);
        if (profile is not { FormatVersion: 1, Mods.Length: <= 2000 } || string.IsNullOrWhiteSpace(profile.Name))
            throw new InvalidDataException("Profile");

        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in profile.Mods)
        {
            if (item == null || !Game.ValidName(item.Folder) || !folders.Add(item.Folder) || !double.IsFinite(item.Order) || string.IsNullOrWhiteSpace(item.Name) ||
                item.Digest != null && !Regex.IsMatch(item.Digest, @"^[A-Fa-f0-9]{64}$"))
                throw new InvalidDataException("Profile");
            if (item.File is { } r && (r.FileId <= 0 || r.ModId <= 0 || item.Workshop || !Regex.IsMatch(r.GroupId ?? "", @"^[0-9]{1,24}$") ||
                !Regex.IsMatch(r.VersionId ?? "", @"^[0-9]{1,24}$") || r.Bytes < 0 || string.IsNullOrWhiteSpace(r.Name)))
                throw new InvalidDataException("Profile");
        }
        return profile;
    }

    /// <summary> Ein bloßer Namens- oder Versionstextvergleich bestätigt keine Übereinstimmung. </summary>
    public static string Compare(ProfileItem desired, Entry? present)
    {
        if (desired.File == null || desired.Workshop || present?.Local?.Workshop == true)
            return "Verify";
        if (present?.Local == null)
            return "Missing";
        var file = present.Installed;
        if (file == null || file.FileId != desired.File.FileId || file.VersionId != desired.File.VersionId || file.GroupId != desired.File.GroupId || file.ModId != desired.File.ModId ||
            desired.Digest != null && !string.Equals(present.Source?.Digest, desired.Digest, StringComparison.OrdinalIgnoreCase))
            return "Different";
        if (!present.Local.Enabled || present.Local.Order != desired.Order)
            return "Order";
        return "Match";
    }
}
