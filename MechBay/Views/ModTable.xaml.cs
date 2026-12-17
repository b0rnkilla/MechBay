using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MechBay;

/// <summary> Spalten werden von WPF verschoben. Nur ein Ziehen aus einer installierten Modzeile ändert die Vorschau. </summary>
internal partial class ModTable : DataGrid
{
    private sealed record ColumnLayout(string Id, double Width);

    private readonly double[] _defaults;
    private double[] _automatic = [];
    private ColumnLayout[] _saved = [];
    private readonly DispatcherTimer _scroll = new() { Interval = TimeSpan.FromMilliseconds(110) };
    private Point _origin;
    private Point _pointer;
    private Row? _candidate;
    private Row? _moving;
    private DataGridRow? _marked;
    private Row? _destination;
    private bool _after;

    public ModTable()
    {
        InitializeComponent();
        _defaults = Columns.Select(c => c.Width.Value).ToArray();
        SizeChanged += (_, e) =>
        {
            if (e.WidthChanged && AutomaticWidth)
                FitColumns();
        };
        _scroll.Tick += (_, _) => ScrollAtEdge();
    }

    #region Columns

    /// <summary> Sprachneutrale Kennungen bleiben auch nach dem Verschieben an der Spalte. </summary>
    public void SetHeaders(Texts text)
    {
        foreach (var column in Columns)
            column.Header = column.SortMemberPath is "LO" or "oLO" ? column.SortMemberPath : text[column.SortMemberPath];
    }

    private bool AutomaticWidth => _automatic.Length == 0 || Columns.Select(c => c.Width.Value).SequenceEqual(_automatic);

    /// <summary> Nur die Standardansicht passt sich der Fensterbreite an. Manuell gewählte Breiten bleiben exakt erhalten. </summary>
    private void FitColumns()
    {
        double extra = Math.Max(-104, Math.Floor(ActualWidth - SystemParameters.VerticalScrollBarWidth - 1) - _defaults.Sum());
        for (int i = 0; i < Columns.Count; i++)
        {
            double add = Columns[i].SortMemberPath switch
            {
                "ModName" => Math.Round(extra * .55),
                "FolderName" => extra - Math.Round(extra * .55),
                _ => 0
            };
            Columns[i].Width = new DataGridLength(_defaults[i] + add);
        }
        _automatic = Columns.Select(c => c.Width.Value).ToArray();
    }

    public void ResetLayout()
    {
        for (int i = 0; i < Columns.Count; i++)
            Columns[i].DisplayIndex = i;
        FitColumns();
        Viewer?.ScrollToLeftEnd();
    }

    private ColumnLayout[] Layout()
    {
        bool automatic = AutomaticWidth;
        return Columns.OrderBy(c => c.DisplayIndex)
            .Select(c => new ColumnLayout(c.SortMemberPath, automatic ? 0 : c.Width.IsAbsolute ? c.Width.Value : c.ActualWidth)).ToArray();
    }

    /// <summary> Ungültige Layouts dürfen den Anwendungsstart nicht verhindern. </summary>
    public void RestoreLayout(string path)
    {
        _saved = Layout();
        ColumnLayout[] saved;
        try { saved = Storage.Read<ColumnLayout[]>(path, []); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) { return; }
        // Layouts vor Version 0.2.0 behalten ihre Reihenfolge und Breiten.
        if (saved.Length == Columns.Count - 1 && saved.All(c => c != null && c.Id != "Conflicts"))
        {
            var expanded = saved.ToList();
            double width = saved.All(c => c.Width == 0) ? 0 : Columns.Single(c => c.SortMemberPath == "Conflicts").Width.Value;
            expanded.Insert(expanded.FindIndex(c => c.Id == "State") + 1, new("Conflicts", width));
            saved = expanded.ToArray();
        }
        if (saved.Length != Columns.Count || saved.Any(c => c == null || !Columns.Any(col => col.SortMemberPath == c.Id)) ||
            saved.Select(c => c.Id).Distinct().Count() != Columns.Count)
            return;
        bool automatic = saved.All(c => c.Width == 0);
        if (!automatic && saved.Any(c => !double.IsFinite(c.Width) || c.Width < MinColumnWidth || c.Width > MaxColumnWidth))
            return;

        if (!automatic)
            _automatic = _defaults;
        for (int i = 0; i < saved.Length; i++)
        {
            var column = Columns.Single(c => c.SortMemberPath == saved[i].Id);
            column.DisplayIndex = i;
            if (!automatic)
                column.Width = new DataGridLength(saved[i].Width);
        }
        _saved = Layout();
    }

    public void SaveLayout(string path)
    {
        var next = Layout();
        if (!_saved.SequenceEqual(next))
        {
            Storage.Write(path, next);
            _saved = next;
        }
    }

    #endregion

    #region Load order

    private ScrollViewer? Viewer => Template?.FindName("DG_ScrollViewer", this) as ScrollViewer;

    private void StartMove(object sender, MouseButtonEventArgs e)
    {
        _candidate = null;
        _origin = e.GetPosition(this);
        if (DataContext is not MainViewModel { CanWrite: true, Busy: false } ||
            Target(_origin, out _)?.Item is not Row row)
            return;
        _candidate = row;
    }

    private void EndMove(object sender, MouseButtonEventArgs e) => _candidate = null;

    private void TryDrag(object sender, MouseEventArgs e)
    {
        if (_candidate == null || e.LeftButton != MouseButtonState.Pressed ||
            DataContext is not MainViewModel { CanWrite: true, Busy: false } model)
            return;
        var distance = e.GetPosition(this) - _origin;
        if (Math.Abs(distance.Y) < SystemParameters.MinimumVerticalDragDistance &&
            Math.Abs(distance.X) < SystemParameters.MinimumHorizontalDragDistance)
            return;

        e.Handled = true;
        var source = _candidate;
        _candidate = null;
        _moving = source;
        _destination = null;
        Mouse.Capture(null);
        try
        {
            // Der Inhalt bleibt im Fenster. Andere Anwendungen erhalten weder Dateipfade noch Moddaten.
            var result = DragDrop.DoDragDrop(this, new DataObject("MechBay.LoadOrder", "move"), DragDropEffects.Move);
            if (result == DragDropEffects.Move && _destination != null)
            {
                double offset = Viewer?.VerticalOffset ?? 0;
                if (model.MoveMod(source, _destination, _after))
                {
                    UpdateLayout();
                    Viewer?.ScrollToVerticalOffset(offset);
                    if (model.Selected != null)
                        ScrollIntoView(model.Selected);
                }
            }
        }
        finally
        {
            ClearMarker();
            _moving = _destination = null;
        }
    }

    /// <summary> Die obere bzw. untere Zeilenhälfte legt die Einfügekante fest. </summary>
    internal DataGridRow? Target(Point point, out bool after)
    {
        after = false;
        if (point.Y < ColumnHeaderHeight || point.Y >= ActualHeight || point.X < 0 || point.X >= ActualWidth ||
            VisualTreeHelper.HitTest(this, point)?.VisualHit is not { } hit || ContainerFromElement(hit) is not DataGridRow { Item: Row row } container ||
            row.Data.Local == null || row == _moving)
            return null;
        after = TranslatePoint(point, container).Y >= container.ActualHeight / 2;
        return container;
    }

    private void Mark()
    {
        var target = Target(_pointer, out bool after);
        if (_marked != null && target != _marked)
            _marked.ClearValue(TagProperty);
        _marked = target;
        if (_marked != null)
            _marked.Tag = after ? "After" : "Before";
    }

    private void ClearMarker()
    {
        _scroll.Stop();
        _marked?.ClearValue(TagProperty);
        _marked = null;
    }

    private void Hover(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        if (_moving == null)
            return;
        _pointer = e.GetPosition(this);
        Mark();
        if (_marked != null)
            e.Effects = DragDropEffects.Move;
        if (_pointer.Y < ColumnHeaderHeight + 24 || _pointer.Y > ActualHeight - 28)
            _scroll.Start();
        else
            _scroll.Stop();
    }

    private void ScrollAtEdge()
    {
        if (Viewer is not { } viewer)
            return;
        if (_pointer.Y < ColumnHeaderHeight + 24)
            viewer.LineUp();
        else
            viewer.LineDown();
        viewer.UpdateLayout();
        Mark();
    }

    private void Leave(object sender, DragEventArgs e) => ClearMarker();

    private void DropRow(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        if (_moving != null && Target(e.GetPosition(this), out _after)?.Item is Row row)
        {
            _destination = row;
            e.Effects = DragDropEffects.Move;
        }
        ClearMarker();
    }

    #endregion
}
