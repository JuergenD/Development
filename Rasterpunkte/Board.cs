namespace Rasterpunkte;

/// <summary>Ein Gitterpunkt: Spalte C, Zeile R (beide 0-basiert, Zeile 0 = oben).</summary>
public readonly record struct Cell(int C, int R);

/// <summary>
/// Eine Linie über genau 5 Gitterpunkte: Startpunkt (C, R), Richtung D (Index in Board.Dirs), Farbe Ci.
/// </summary>
public readonly record struct GridLine(int C, int R, int D, int Ci)
{
    public Cell Start => new(C, R);
    public Cell End => new(C + 4 * Board.Dirs[D].Dc, R + 4 * Board.Dirs[D].Dr);

    public IEnumerable<Cell> Cells()
    {
        var (dc, dr) = Board.Dirs[D];
        for (int i = 0; i < 5; i++) yield return new Cell(C + i * dc, R + i * dr);
    }
}

public sealed record Snapshot(Dictionary<Cell, int> Points, List<GridLine> Lines);

/// <summary>Spielfeld: Punkte, Linien, Regeln und Verlauf (Rückgängig/Wiederholen).</summary>
public sealed class Board
{
    /// <summary>Waagrecht, senkrecht, diagonal fallend, diagonal steigend.</summary>
    public static readonly (int Dc, int Dr)[] Dirs = [(1, 0), (0, 1), (1, 1), (1, -1)];

    public const int MaxSize = 300;

    int _cols = 30, _rows = 20;
    bool _noOverlap;
    Dictionary<Cell, List<GridLine>>? _moves;
    readonly List<Snapshot> _undo = [], _redo = [];

    public int Cols { get => _cols; set { _cols = Math.Clamp(value, 1, MaxSize); Invalidate(); } }
    public int Rows { get => _rows; set { _rows = Math.Clamp(value, 1, MaxSize); Invalidate(); } }

    /// <summary>Wenn true, dürfen sich zwei Linien derselben Richtung höchstens in einem Endpunkt berühren.</summary>
    public bool NoOverlap { get => _noOverlap; set { _noOverlap = value; Invalidate(); } }

    public Dictionary<Cell, int> Points { get; private set; } = [];
    public List<GridLine> Lines { get; private set; } = [];

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public void Invalidate() => _moves = null;

    public bool InRange(Cell p) => p.C >= 0 && p.R >= 0 && p.C < _cols && p.R < _rows;
    public bool LineVisible(GridLine l) => InRange(l.Start) && InRange(l.End);

    public IEnumerable<KeyValuePair<Cell, int>> VisiblePoints() => Points.Where(kv => InRange(kv.Key));
    public int VisibleLineCount => Lines.Count(LineVisible);

    // ---------- Ändern ----------

    public void SetPoint(Cell p, int color) { Points[p] = color; Invalidate(); }

    /// <summary>Entfernt einen Punkt und alle Linien, die durch ihn laufen.</summary>
    public bool RemovePoint(Cell p)
    {
        if (!Points.Remove(p)) return false;
        Lines.RemoveAll(l => l.Cells().Contains(p));
        Invalidate();
        return true;
    }

    public void AddLine(GridLine l) { Lines.Add(l); Invalidate(); }

    public void ClearAll() { Points.Clear(); Lines.Clear(); Invalidate(); }

    public void Replace(Dictionary<Cell, int> points, List<GridLine> lines)
    {
        Points = points; Lines = lines; Invalidate();
    }

    /// <summary>Setzt die klassische Startfigur (Kreuz aus 36 Punkten) in die Mitte.</summary>
    public bool StartCross(int color)
    {
        if (_cols < 10 || _rows < 10) return false;
        (int X, int Y)[] v = [(3, 0), (6, 0), (6, 3), (9, 3), (9, 6), (6, 6), (6, 9), (3, 9), (3, 6), (0, 6), (0, 3), (3, 3)];
        int oc = (_cols - 10) / 2, orow = (_rows - 10) / 2;
        for (int i = 0; i < v.Length; i++)
        {
            var a = v[i];
            var b = v[(i + 1) % v.Length];
            int dc = Math.Sign(b.X - a.X), dr = Math.Sign(b.Y - a.Y);
            for (int s = 0; s < 3; s++) Points[new Cell(oc + a.X + s * dc, orow + a.Y + s * dr)] = color;
        }
        Invalidate();
        return true;
    }

    // ---------- Verlauf ----------

    public Snapshot Snap() => new(new Dictionary<Cell, int>(Points), new List<GridLine>(Lines));

    public void Restore(Snapshot s) => Replace(new Dictionary<Cell, int>(s.Points), new List<GridLine>(s.Lines));

    public void PushUndo(Snapshot? before = null)
    {
        _undo.Add(before ?? Snap());
        if (_undo.Count > 200) _undo.RemoveAt(0);
        _redo.Clear();
    }

    public bool Undo()
    {
        if (_undo.Count == 0) return false;
        _redo.Add(Snap());
        Restore(Pop(_undo));
        return true;
    }

    public bool Redo()
    {
        if (_redo.Count == 0) return false;
        _undo.Add(Snap());
        Restore(Pop(_redo));
        return true;
    }

    static Snapshot Pop(List<Snapshot> list)
    {
        var s = list[^1];
        list.RemoveAt(list.Count - 1);
        return s;
    }

    // ---------- Spielregeln ----------

    HashSet<(int C, int R, int D)> Segments()
    {
        var set = new HashSet<(int C, int R, int D)>();
        foreach (var l in Lines)
        {
            var (dc, dr) = Dirs[l.D];
            for (int i = 0; i < 4; i++) set.Add((l.C + i * dc, l.R + i * dr, l.D));
        }
        return set;
    }

    /// <summary>
    /// Alle Linien, die durch Setzen von p entstehen könnten: p ist leer und liegt in einer Reihe
    /// aus 5 aufeinanderfolgenden Gitterpunkten, von denen die anderen 4 gesetzt sind.
    /// </summary>
    public List<GridLine> CandidatesFor(Cell p, HashSet<(int C, int R, int D)> segments)
    {
        var result = new List<GridLine>();
        if (!InRange(p) || Points.ContainsKey(p)) return result;

        for (int d = 0; d < Dirs.Length; d++)
        {
            var (dc, dr) = Dirs[d];
            for (int k = 0; k < 5; k++) // k = Position von p innerhalb der Fünferreihe
            {
                int sc = p.C - k * dc, sr = p.R - k * dr;
                bool ok = true;
                for (int i = 0; i < 5 && ok; i++)
                {
                    var q = new Cell(sc + i * dc, sr + i * dr);
                    if (!InRange(q) || (i != k && !Points.ContainsKey(q))) ok = false;
                }
                if (ok && _noOverlap)
                    for (int i = 0; i < 4 && ok; i++)
                        if (segments.Contains((sc + i * dc, sr + i * dr, d))) ok = false;
                if (ok) result.Add(new GridLine(sc, sr, d, 0));
            }
        }
        return result;
    }

    /// <summary>Alle aktuell erlaubten Züge (zwischengespeichert, bis sich etwas ändert).</summary>
    public IReadOnlyDictionary<Cell, List<GridLine>> AllMoves()
    {
        if (_moves is not null) return _moves;
        var segments = Segments();
        var seen = new HashSet<Cell>();
        var moves = new Dictionary<Cell, List<GridLine>>();
        foreach (var p in Points.Keys)
        {
            if (!InRange(p)) continue;
            foreach (var (dc, dr) in Dirs)
                for (int o = -4; o <= 4; o++)
                {
                    var q = new Cell(p.C + o * dc, p.R + o * dr);
                    if (!seen.Add(q)) continue;
                    var options = CandidatesFor(q, segments);
                    if (options.Count > 0) moves[q] = options;
                }
        }
        return _moves = moves;
    }
}
