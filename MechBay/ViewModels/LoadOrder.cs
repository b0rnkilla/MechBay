namespace MechBay;

/// <summary> Die Vorschau arbeitet auf einer Kopie. Erst Übernehmen schreibt den gesamten Entwurf mit einer Sicherung. </summary>
internal sealed partial class MainViewModel
{
    private List<LocalMod>? _draft;

    public bool CanManage => _draft == null;
    public bool HasOrderChanges => _draft != null;
    public string DragHelp => Text[CanWrite ? "DragHint" : "DragLocked"];
    public string OrderCaption => string.Format(Text["PendingOrder"], Changes().Count);

    private List<LocalMod> Changes()
    {
        if (_draft == null)
            return [];
        var previous = _snapshot.Mods.ToDictionary(m => m.Folder);
        return _draft.Where(m => m.Order != previous[m.Folder].Order).ToList();
    }

    /// <summary> Auch in gefilterten Ansichten bezieht sich eine Einfügeposition auf die vollständige Liste. </summary>
    public bool MoveMod(Row source, Row target, bool after)
    {
        if (!CanWrite || Busy || source.Data.Local == null || target.Data.Local == null || source == target ||
            !Rows.Contains(source) || !Rows.Contains(target))
            return false;

        var original = _snapshot.Mods.OrderByDescending(m => m.Order).ToList();
        var next = new List<LocalMod>(_draft ?? original);
        int start = next.IndexOf(source.Data.Local);
        next.RemoveAt(start);
        int end = next.IndexOf(target.Data.Local) + (after ? 1 : 0);
        if (start == end)
            return false;
        next.Insert(end, source.Data.Local);

        if (next.Select(m => m.Folder).SequenceEqual(original.Select(m => m.Folder)))
            _draft = null;
        else
        {
            // Vorhandene Prioritätsplätze erhalten. Gleichstände von unten auflösen, damit die Reihenfolge eindeutig bleibt.
            for (int i = next.Count - 1; i >= 0; i--)
            {
                double order = original[i].Order;
                if (i + 1 < next.Count && order <= next[i + 1].Order)
                    order = next[i + 1].Order + 1;
                next[i] = next[i] with { Order = order };
            }
            _draft = next;
        }
        ShowOrder(source.Data.Folder);
        return true;
    }

    private void ShowOrder(string? folder)
    {
        Rebuild(folder);
        OnPropertyChanged(nameof(CanManage));
        OnPropertyChanged(nameof(HasOrderChanges));
        OnPropertyChanged(nameof(OrderCaption));
    }

    /// <summary> Die letzte eingelesene Reihenfolge wieder anzeigen. </summary>
    public void DiscardOrder()
    {
        _draft = null;
        ShowOrder(Selected?.Data.Folder);
    }

    /// <summary> Externe Änderungen erfordern ein erneutes Einlesen, damit keine Aktivierung überschrieben wird. </summary>
    public void SaveOrder(Func<string, bool>? isRunning = null)
    {
        if (!CanWrite || Busy || _draft == null)
            throw new InvalidOperationException(Text["NoWrite"]);

        var current = Game.Scan(Mods);
        var previous = _snapshot.Mods.OrderBy(m => m.Folder, StringComparer.Ordinal);
        if (!current.Mods.OrderBy(m => m.Folder, StringComparer.Ordinal).SequenceEqual(previous))
            throw new InvalidOperationException(Text["OrderChanged"]);

        using var installer = isRunning == null ? new Installer(Mods) : new Installer(Mods, isRunning);
        string backup = installer.Apply(Changes());
        _draft = null;
        _snapshot = Game.Scan(Mods);
        ShowOrder(Selected?.Data.Folder);
        Message = Text["Backup"] + " · " + backup;
    }
}
