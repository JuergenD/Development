using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Rasterpunkte;

/// <summary>Automatisches Speichern unter ~/Library/Application Support/Rasterpunkte/state.json.</summary>
public static class Storage
{
    public sealed class SaveData
    {
        public int Cols { get; set; } = 30;
        public int Rows { get; set; } = 20;
        public bool NoOverlap { get; set; }
        public bool Play { get; set; }
        public bool NodeMode { get; set; }
        public double CellSize { get; set; } = 26;
        public int Color { get; set; }
        public bool OriginBottomLeft { get; set; }
        public double LineWeight { get; set; } = 1;
        public bool ShowMoves { get; set; } = true;
        public List<int[]> Points { get; set; } = [];   // [c, r, farbe]
        public List<int[]> Lines { get; set; } = [];    // [c, r, richtung, farbe]
    }

    static string Dir => OperatingSystem.IsMacOS()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "Rasterpunkte")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Rasterpunkte");

    static string FilePath => Path.Combine(Dir, "state.json");

    public static bool Load(Board b, Settings s)
    {
        try
        {
            if (!File.Exists(FilePath)) return false;
            var d = JsonSerializer.Deserialize<SaveData>(File.ReadAllText(FilePath));
            if (d is null) return false;
            b.Cols = d.Cols; b.Rows = d.Rows; b.NoOverlap = d.NoOverlap;
            s.Play = d.Play; s.NodeMode = d.NodeMode; s.CellSize = Math.Clamp(d.CellSize, 8, 64);
            s.Color = d.Color; s.OriginBottomLeft = d.OriginBottomLeft; s.LineWeight = d.LineWeight; s.ShowMoves = d.ShowMoves;
            var pts = new Dictionary<Cell, int>();
            foreach (var p in d.Points) if (p.Length >= 3) pts[new Cell(p[0], p[1])] = p[2];
            var lines = new List<GridLine>();
            foreach (var l in d.Lines) if (l.Length >= 4 && l[2] is >= 0 and < 4) lines.Add(new GridLine(l[0], l[1], l[2], l[3]));
            b.Replace(pts, lines);
            return true;
        }
        catch { return false; }
    }

    public static void Save(Board b, Settings s)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var d = new SaveData
            {
                Cols = b.Cols, Rows = b.Rows, NoOverlap = b.NoOverlap,
                Play = s.Play, NodeMode = s.NodeMode, CellSize = s.CellSize, Color = s.Color,
                OriginBottomLeft = s.OriginBottomLeft, LineWeight = s.LineWeight, ShowMoves = s.ShowMoves,
                Points = b.Points.Select(kv => new[] { kv.Key.C, kv.Key.R, kv.Value }).ToList(),
                Lines = b.Lines.Select(l => new[] { l.C, l.R, l.D, l.Ci }).ToList(),
            };
            File.WriteAllText(FilePath, JsonSerializer.Serialize(d));
        }
        catch { /* Speichern ist Komfort – ein Fehler darf die App nicht stören. */ }
    }
}

/// <summary>Export als JSON/CSV und Import aus JSON/CSV (Koordinaten 1-basiert, wie angezeigt).</summary>
public static class Exchange
{
    static readonly JsonSerializerOptions Pretty = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    static int DispY(Board b, Settings s, int r) => s.OriginBottomLeft ? b.Rows - r : r + 1;
    static int FromDispY(Board b, Settings s, int y) => s.OriginBottomLeft ? b.Rows - y : y - 1;

    static IEnumerable<(int X, int Y, int Ci)> SortedPoints(Board b, Settings s) =>
        b.VisiblePoints()
         .Select(kv => (X: kv.Key.C + 1, Y: DispY(b, s, kv.Key.R), Ci: kv.Value))
         .OrderBy(p => p.Y).ThenBy(p => p.X);

    public static string ToJson(Board b, Settings s)
    {
        var data = new
        {
            spalten = b.Cols,
            zeilen = b.Rows,
            ursprung = s.OriginBottomLeft ? "unten links" : "oben links",
            punkte = SortedPoints(b, s).Select(p => new { x = p.X, y = p.Y, farbe = Palette.Name(p.Ci) }).ToList(),
            linien = b.Lines.Where(b.LineVisible).Select(l => new
            {
                von = new { x = l.Start.C + 1, y = DispY(b, s, l.Start.R) },
                bis = new { x = l.End.C + 1, y = DispY(b, s, l.End.R) },
                farbe = Palette.Name(l.Ci),
            }).ToList(),
        };
        return JsonSerializer.Serialize(data, Pretty);
    }

    public static string ToCsv(Board b, Settings s) =>
        "x,y,farbe\n" + string.Join("\n", SortedPoints(b, s).Select(p => $"{p.X},{p.Y},{Palette.Name(p.Ci)}"));

    public sealed record Parsed(int? Cols, int? Rows,
        List<(int X, int Y, string? Color)> Points,
        List<(int X1, int Y1, int X2, int Y2, string? Color)> Lines);

    public static Parsed Parse(string text)
    {
        var pts = new List<(int, int, string?)>();
        var lines = new List<(int, int, int, int, string?)>();
        int? cols = null, rows = null;
        text = text.Trim();

        try
        {
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            JsonElement arr = root;
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("spalten", out var sp) && sp.TryGetInt32(out var c)) cols = c;
                if (root.TryGetProperty("zeilen", out var ze) && ze.TryGetInt32(out var r)) rows = r;
                root.TryGetProperty("punkte", out arr);
                if (root.TryGetProperty("linien", out var li) && li.ValueKind == JsonValueKind.Array)
                    foreach (var l in li.EnumerateArray())
                        if (l.TryGetProperty("von", out var v) && l.TryGetProperty("bis", out var bi)
                            && TryXY(v, out var x1, out var y1) && TryXY(bi, out var x2, out var y2))
                            lines.Add((x1, y1, x2, y2, Str(l, "farbe")));
            }
            if (arr.ValueKind == JsonValueKind.Array)
                foreach (var p in arr.EnumerateArray())
                    if (TryXY(p, out var x, out var y)) pts.Add((x, y, Str(p, "farbe")));
            return new Parsed(cols, rows, pts, lines);
        }
        catch (JsonException) { /* kein JSON – als CSV versuchen */ }

        foreach (var raw in text.Split('\n'))
        {
            var parts = raw.Split([',', ';', '\t', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length >= 2
                && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
                pts.Add(((int)Math.Round(x), (int)Math.Round(y), parts.Length > 2 ? parts[2] : null));
        }
        return new Parsed(null, null, pts, lines);
    }

    static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static bool TryXY(JsonElement e, out int x, out int y)
    {
        x = y = 0;
        if (e.ValueKind != JsonValueKind.Object) return false;
        if (!e.TryGetProperty("x", out var ex) || !e.TryGetProperty("y", out var ey)) return false;
        if (!ex.TryGetDouble(out var dx) || !ey.TryGetDouble(out var dy)) return false;
        x = (int)Math.Round(dx); y = (int)Math.Round(dy);
        return true;
    }

    /// <summary>Übernimmt geparste Daten ins Board. Gibt die Zahl der übernommenen Punkte zurück.</summary>
    public static int Apply(Parsed p, Board b, Settings s, int defaultColor)
    {
        if (p.Cols is int c) b.Cols = c;
        if (p.Rows is int r) b.Rows = r;
        int Color(string? name) { int i = Palette.IndexOf(name); return i < 0 ? defaultColor : i; }

        int n = 0;
        foreach (var (x, y, col) in p.Points)
        {
            var cell = new Cell(x - 1, FromDispY(b, s, y));
            if (!b.InRange(cell)) continue;
            b.SetPoint(cell, Color(col));
            n++;
        }
        foreach (var (x1, y1, x2, y2, col) in p.Lines)
        {
            var a = new Cell(x1 - 1, FromDispY(b, s, y1));
            var e = new Cell(x2 - 1, FromDispY(b, s, y2));
            int dc = Math.Sign(e.C - a.C), dr = Math.Sign(e.R - a.R);
            int d = Array.IndexOf(Board.Dirs, (dc, dr));
            int d2 = Array.IndexOf(Board.Dirs, (-dc, -dr));
            if (d >= 0) b.AddLine(new GridLine(a.C, a.R, d, Color(col)));
            else if (d2 >= 0) b.AddLine(new GridLine(e.C, e.R, d2, Color(col)));
        }
        return n;
    }
}
