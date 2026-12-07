using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering;

namespace Rasterpunkte;

/// <summary>Zeichenfläche: zeichnet das Raster und verarbeitet Maus/Trackpad.</summary>
public sealed class GridCanvas : Control, ICustomHitTest
{
    public const double Pad = 34;

    readonly Board _b;
    readonly Settings _s;
    Cell? _hover;
    Stroke? _stroke;
    Choice? _choice;

    /// <summary>Hover, Vorschau und Auswahl ausblenden (für den Bildexport).</summary>
    public bool SuppressOverlays { get; set; }

    public event Action? StateChanged;
    public event Action<string>? Hint;
    public event Action<Cell?>? HoverChanged;
    public event Action<double>? ZoomRequested;

    sealed class Stroke
    {
        public bool Erase;
        public Cell Last;
        public required Snapshot Before;
        public bool Changed;
    }

    sealed record Choice(Cell At, List<GridLine> Options);

    static IBrush B(string hex) => new SolidColorBrush(Color.Parse(hex));
    static readonly IBrush Paper = B("#fbfdff"), LineBrush = B("#8fb0d6"), MajorBrush = B("#2f63a8"),
        Muted = B("#5a6b80"), Soft = B("#e3edf9"), Bad = B("#1fe6261f"), Accent = B("#e6261f"),
        Shine = B("#59ffffff"), White = Brushes.White;

    readonly Cursor _cross = new(StandardCursorType.Cross), _hand = new(StandardCursorType.Hand),
        _no = new(StandardCursorType.No), _arrow = new(StandardCursorType.Arrow);

    public GridCanvas(Board board, Settings settings)
    {
        _b = board;
        _s = settings;
        ClipToBounds = true;
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
        Cursor = _cross;
        // Zwei-Finger-Pinch auf dem MacBook-Trackpad
        AddHandler(Gestures.PointerTouchPadGestureMagnifyEvent, OnMagnify);
    }

    public bool HitTest(Point point) => true;

    public Size ContentSize => new(Pad + _b.Cols * _s.CellSize + 12, Pad + _b.Rows * _s.CellSize + 40);

    protected override Size MeasureOverride(Size availableSize) => ContentSize;

    public int DispY(int r) => _s.OriginBottomLeft ? _b.Rows - r : r + 1;

    Point Center(Cell p) => new(Pad + p.C * _s.CellSize + _s.CellSize / 2, Pad + p.R * _s.CellSize + _s.CellSize / 2);

    Cell CellAt(Point p) => new((int)Math.Floor((p.X - Pad) / _s.CellSize), (int)Math.Floor((p.Y - Pad) / _s.CellSize));

    public void CancelChoice()
    {
        _choice = null;
        InvalidateVisual();
    }

    // ---------------- Zeichnen ----------------

    static FormattedText Text(string s, double size, IBrush brush, FontWeight weight = FontWeight.Normal) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, FontStyle.Normal, weight), size, brush);

    void DrawSeg(DrawingContext ctx, GridLine l, IPen pen) => ctx.DrawLine(pen, Center(l.Start), Center(l.End));

    public override void Render(DrawingContext ctx)
    {
        double cs = _s.CellSize;
        bool node = _s.NodeMode;
        double off = node ? cs / 2 : 0;
        int extra = node ? 0 : 1; // Kästchen haben eine Linie mehr als Spalten/Zeilen
        var size = ContentSize;
        ctx.DrawRectangle(Paper, null, new Rect(0, 0, Math.Max(size.Width, Bounds.Width), Math.Max(size.Height, Bounds.Height)));

        // Rasterlinien – jede fünfte kräftiger
        double x0 = Pad + off, y0 = Pad + off;
        double x1 = Pad + (node ? _b.Cols - 0.5 : _b.Cols) * cs, y1 = Pad + (node ? _b.Rows - 0.5 : _b.Rows) * cs;
        var thin = new Pen(LineBrush, _s.LineWeight);
        var thick = new Pen(MajorBrush, 1.6 * _s.LineWeight);
        for (int i = 0; i < _b.Cols + extra; i++)
        {
            double x = Math.Round(x0 + i * cs) + 0.5;
            bool major = node ? (i + 1) % 5 == 0 : i % 5 == 0;
            ctx.DrawLine(major ? thick : thin, new Point(x, y0), new Point(x, y1));
        }
        for (int j = 0; j < _b.Rows + extra; j++)
        {
            double y = Math.Round(y0 + j * cs) + 0.5;
            bool major = node ? DispY(j) % 5 == 0 : (_s.OriginBottomLeft ? (_b.Rows - j) % 5 == 0 : j % 5 == 0);
            ctx.DrawLine(major ? thick : thin, new Point(x0, y), new Point(x1, y));
        }

        // Achsenbeschriftung
        int step = cs < 14 ? 10 : 5;
        for (int c = 0; c < _b.Cols; c++)
            if ((c + 1) % step == 0 || c == 0)
            {
                var t = Text((c + 1).ToString(), 12, Muted);
                ctx.DrawText(t, new Point(Pad + c * cs + cs / 2 - t.Width / 2, Pad / 2 - t.Height / 2));
            }
        for (int r = 0; r < _b.Rows; r++)
        {
            int v = DispY(r);
            if (v % step == 0 || v == 1)
            {
                var t = Text(v.ToString(), 12, Muted);
                ctx.DrawText(t, new Point(Pad - 6 - t.Width, Pad + r * cs + cs / 2 - t.Height / 2));
            }
        }

        var moves = _s.Play ? _b.AllMoves() : null;
        bool overlays = !SuppressOverlays;

        // Hover-Markierung
        if (overlays && _hover is { } h && _b.InRange(h) && _choice is null)
        {
            bool ok = moves is null || moves.ContainsKey(h);
            var brush = ok ? Soft : Bad;
            if (node) ctx.DrawEllipse(brush, null, Center(h), cs * 0.42, cs * 0.42);
            else ctx.DrawRectangle(brush, null, new Rect(Pad + h.C * cs + 1, Pad + h.R * cs + 1, cs - 1, cs - 1));
        }

        // Punkte
        double rad = Math.Max(3, cs * (node ? 0.26 : 0.30));
        foreach (var (p, ci) in _b.Points)
        {
            if (!_b.InRange(p)) continue;
            var c = Center(p);
            ctx.DrawEllipse(Palette.Brush(ci), null, c, rad, rad);
            ctx.DrawEllipse(Shine, null, new Point(c.X - rad * 0.3, c.Y - rad * 0.3), rad * 0.35, rad * 0.35);
        }

        // Linien
        double lw = Math.Max(2, cs * 0.11);
        foreach (var l in _b.Lines)
            if (_b.LineVisible(l))
                DrawSeg(ctx, l, new Pen(Palette.Brush(l.Ci), lw, null, PenLineCap.Round));

        if (!overlays) return;

        // Mögliche Züge als Ringe
        if (moves is not null && _s.ShowMoves && _choice is null)
        {
            var ring = new Pen(MajorBrush, 1.5);
            foreach (var k in moves.Keys) ctx.DrawEllipse(null, ring, Center(k), rad * 0.75, rad * 0.75);
        }

        // Vorschau der Linie unter dem Zeiger
        if (moves is not null && _choice is null && _hover is { } hv && moves.TryGetValue(hv, out var preview))
        {
            var dash = new Pen(Palette.WithAlpha(_s.Color, 0x99), lw, new DashStyle([2, 1.6], 0), PenLineCap.Round);
            foreach (var l in preview) DrawSeg(ctx, l, dash);
        }

        // Auswahl zwischen mehreren möglichen Linien
        if (_choice is { } ch)
        {
            ctx.DrawEllipse(Palette.WithAlpha(_s.Color, 0x66), null, Center(ch.At), rad, rad);
            var dash = new Pen(Accent, lw, new DashStyle([2, 1.6], 0), PenLineCap.Round);
            for (int i = 0; i < ch.Options.Count; i++)
            {
                var l = ch.Options[i];
                DrawSeg(ctx, l, dash);
                Point a = Center(l.Start), e = Center(l.End);
                double dx = e.X - a.X, dy = e.Y - a.Y, len = Math.Max(1, Math.Sqrt(dx * dx + dy * dy));
                var m = new Point((a.X + e.X) / 2 - dy / len * cs * 0.45, (a.Y + e.Y) / 2 + dx / len * cs * 0.45);
                ctx.DrawEllipse(Accent, null, m, 10, 10);
                var t = Text((i + 1).ToString(), 12, White, FontWeight.SemiBold);
                ctx.DrawText(t, new Point(m.X - t.Width / 2, m.Y - t.Height / 2));
            }
        }
    }

    // ---------------- Eingabe ----------------

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var pt = e.GetCurrentPoint(this);
        var pos = pt.Position;
        var cell = CellAt(pos);

        if (_s.Play)
        {
            if (pt.Properties.IsLeftButtonPressed && !e.KeyModifiers.HasFlag(KeyModifiers.Control))
                PlayClick(cell, pos);
            e.Handled = true;
            return;
        }

        if (!_b.InRange(cell)) return;
        e.Pointer.Capture(this);
        bool force = pt.Properties.IsRightButtonPressed
                     || e.KeyModifiers.HasFlag(KeyModifiers.Alt)
                     || e.KeyModifiers.HasFlag(KeyModifiers.Control);
        bool sameColor = _b.Points.TryGetValue(cell, out var ci) && ci == _s.Color;
        _stroke = new Stroke { Erase = force || sameColor, Last = cell, Before = _b.Snap() };
        Apply(cell);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var cell = CellAt(e.GetPosition(this));
        bool moved = _hover != cell;
        _hover = cell;
        if (moved) HoverChanged?.Invoke(_b.InRange(cell) ? cell : null);

        Cursor = !_s.Play ? _cross
            : _choice is not null ? _hand
            : _b.AllMoves().ContainsKey(cell) ? _hand
            : _b.InRange(cell) ? _no : _arrow;

        if (_stroke is not null && cell != _stroke.Last)
        {
            ApplyLine(_stroke.Last, cell);
            _stroke.Last = cell;
        }
        if (moved || _stroke is not null) InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        EndStroke();
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndStroke();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_stroke is not null) return;
        _hover = null;
        HoverChanged?.Invoke(null);
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        // ⌘ + Scrollen (oder ctrl) zoomt, sonst normal scrollen
        if ((e.KeyModifiers & (KeyModifiers.Meta | KeyModifiers.Control)) != 0)
        {
            ZoomRequested?.Invoke(_s.CellSize * (1 + e.Delta.Y * 0.1));
            e.Handled = true;
            return;
        }
        base.OnPointerWheelChanged(e);
    }

    void OnMagnify(object? sender, PointerDeltaEventArgs e)
    {
        ZoomRequested?.Invoke(_s.CellSize * (1 + e.Delta.X));
        e.Handled = true;
    }

    // ---------- Bearbeiten-Modus ----------

    void Apply(Cell p)
    {
        if (_stroke is null || !_b.InRange(p)) return;
        if (_stroke.Erase)
        {
            if (_b.RemovePoint(p)) _stroke.Changed = true;
        }
        else if (!_b.Points.TryGetValue(p, out var ci) || ci != _s.Color)
        {
            _b.SetPoint(p, _s.Color);
            _stroke.Changed = true;
        }
    }

    /// <summary>Füllt alle Punkte zwischen zwei Zeigerpositionen, damit schnelles Ziehen keine Lücken lässt.</summary>
    void ApplyLine(Cell a, Cell b)
    {
        int n = Math.Max(Math.Abs(b.C - a.C), Math.Abs(b.R - a.R));
        for (int i = 0; i <= n; i++)
        {
            double t = n == 0 ? 0 : (double)i / n;
            Apply(new Cell((int)Math.Round(a.C + (b.C - a.C) * t), (int)Math.Round(a.R + (b.R - a.R) * t)));
        }
    }

    void EndStroke()
    {
        if (_stroke is null) return;
        if (_stroke.Changed) _b.PushUndo(_stroke.Before);
        _stroke = null;
        StateChanged?.Invoke();
    }

    // ---------- Spiel-Modus ----------

    void PlayClick(Cell cell, Point pos)
    {
        if (_choice is { } ch)
        {
            if (Dist(pos, Center(ch.At)) < _s.CellSize * 0.5)
            {
                Hint?.Invoke("Wähle eine der nummerierten Linien.");
                return;
            }
            int best = -1;
            double bestDist = double.MaxValue;
            for (int i = 0; i < ch.Options.Count; i++)
            {
                double d = DistToSegment(pos, Center(ch.Options[i].Start), Center(ch.Options[i].End));
                if (d < bestDist) { bestDist = d; best = i; }
            }
            if (bestDist < _s.CellSize * 0.6) Commit(ch.At, ch.Options[best]);
            else { CancelChoice(); Hint?.Invoke("Auswahl abgebrochen."); }
            return;
        }

        if (!_b.InRange(cell)) return;
        if (_b.Points.ContainsKey(cell))
        {
            Hint?.Invoke("Punkt ist schon gesetzt – im Spiel wird nichts gelöscht.");
            return;
        }
        if (!_b.AllMoves().TryGetValue(cell, out var options))
        {
            Hint?.Invoke("Nicht erlaubt: keine Fünferreihe mit genau 4 gesetzten Punkten.");
            return;
        }
        if (options.Count == 1) Commit(cell, options[0]);
        else
        {
            _choice = new Choice(cell, options);
            InvalidateVisual();
            Hint?.Invoke($"{options.Count} mögliche Linien – bitte wählen (Klick oder Zahl, Esc bricht ab).");
        }
    }

    void Commit(Cell at, GridLine line)
    {
        _b.PushUndo();
        _b.SetPoint(at, _s.Color);
        _b.AddLine(line with { Ci = _s.Color });
        _choice = null;
        StateChanged?.Invoke();
    }

    /// <summary>Tastatur während einer Linienauswahl: 1–9 wählt, Esc bricht ab.</summary>
    public bool HandleChoiceKey(Key key)
    {
        if (_choice is null) return false;
        if (key == Key.Escape)
        {
            CancelChoice();
            Hint?.Invoke("Auswahl abgebrochen.");
            return true;
        }
        int n = key >= Key.D1 && key <= Key.D9 ? key - Key.D1 + 1
              : key >= Key.NumPad1 && key <= Key.NumPad9 ? key - Key.NumPad1 + 1
              : 0;
        if (n >= 1 && n <= _choice.Options.Count) Commit(_choice.At, _choice.Options[n - 1]);
        return true;
    }

    static double Dist(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    static double DistToSegment(Point p, Point a, Point b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        double t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / (dx * dx + dy * dy), 0, 1);
        return Dist(p, new Point(a.X + t * dx, a.Y + t * dy));
    }
}
