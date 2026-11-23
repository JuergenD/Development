using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace Rasterpunkte;

public sealed class MainWindow : Window
{
    const string RuleEdit = "Jeder Punkt kann frei gesetzt und gelöscht werden.";
    const string RulePlay = "Nur setzen, nie löschen. Ein Punkt ist erlaubt, wenn er eine Reihe aus 5 aufeinanderfolgenden " +
                            "Gitterpunkten vervollständigt, von denen genau 4 gesetzt sind – waagrecht, senkrecht oder " +
                            "diagonal. Die Reihe wird mit einer Linie verbunden.";

    static readonly double[] Weights = [1, 1.8, 2.6];
    static IBrush B(string hex) => new SolidColorBrush(Color.Parse(hex));
    static readonly IBrush Ink = B("#10223a"), Muted = B("#5a6b80"), Edge = B("#dbe5f0"),
        SoftBg = B("#f1f6fc"), PaperBg = B("#fbfdff"), Red = B("#e6261f");

    readonly Board _b = new();
    readonly Settings _s = new();
    readonly GridCanvas _canvas;

    NumericUpDown _cols = null!, _rows = null!;
    ToggleButton _mEdit = null!, _mPlay = null!, _mCell = null!, _mNode = null!;
    Slider _zoom = null!;
    ComboBox _lw = null!;
    CheckBox _origin = null!, _noOverlap = null!, _showMoves = null!;
    Button _undo = null!, _redo = null!, _clear = null!, _cross = null!;
    readonly List<Button> _swatches = [];
    TextBlock _sub = null!, _rule = null!, _pos = null!, _count = null!, _lcount = null!, _mcount = null!,
        _hint = null!, _msg = null!, _helpEdit = null!, _helpPlay = null!;
    Control _playOpts = null!, _mcountBox = null!;
    ListBox _list = null!;
    TextBox _imp = null!;

    IDisposable? _hintTimer, _clearTimer;
    bool _clearArmed, _sync;

    public MainWindow()
    {
        Title = "Rasterpunkte";
        Width = 1280; Height = 840; MinWidth = 760; MinHeight = 520;

        bool loaded = Storage.Load(_b, _s);
        if (!loaded) _b.StartCross(0);

        _canvas = new GridCanvas(_b, _s);
        Content = Build();
        Wire();
        SyncControls();
        Refresh();
        if (!loaded) Msg("Beispiel: Startkreuz gesetzt. Wechsle zu „Spiel“ und probiere es aus.");
    }

    // ---------------- Aufbau ----------------

    static TextBlock Lbl(string t) => new() { Text = t, Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, FontSize = 13 };
    static TextBlock Val() => new() { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    static TextBlock H2(string t) => new() { Text = t, FontSize = 17, FontWeight = FontWeight.Bold, Margin = new Thickness(0, 6, 0, 0) };
    static TextBlock Small(string t) => new() { Text = t, Foreground = Muted, FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
    static ToggleButton Toggle(string t) => new() { Content = t, MinWidth = 96, Height = 36, HorizontalContentAlignment = HorizontalAlignment.Center };
    static Button Btn(string t) => new() { Content = t, Height = 36 };

    static StackPanel Row(params Control[] items)
    {
        var sp = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Margin = new Thickness(0, 4, 22, 4), VerticalAlignment = VerticalAlignment.Center,
        };
        foreach (var c in items) sp.Children.Add(c);
        return sp;
    }

    static WrapPanel Wrap(params Control[] items)
    {
        var wp = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var c in items) wp.Children.Add(c);
        return wp;
    }

    Control Build()
    {
        // Kopf
        _sub = new TextBlock { Foreground = Muted, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(18, 0, 0, 5) };
        var header = new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(20, 14, 20, 6),
            Children = { new TextBlock { Text = "Rasterpunkte", FontSize = 30, FontWeight = FontWeight.Bold, Foreground = Ink }, _sub },
        };

        // Moduszeile
        _mEdit = Toggle("Bearbeiten"); _mEdit.MinWidth = 120;
        _mPlay = Toggle("Spiel"); _mPlay.MinWidth = 120;
        _rule = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 560, Foreground = Muted, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 22, 4) };
        _noOverlap = new CheckBox { Content = "Linien dürfen sich nicht überlappen" };
        _showMoves = new CheckBox { Content = "Mögliche Züge zeigen" };
        _playOpts = Row(_noOverlap, _showMoves);
        var modes = new Border
        {
            Background = SoftBg, BorderBrush = Edge, BorderThickness = new Thickness(0, 1, 0, 1),
            Padding = new Thickness(20, 6),
            Child = Wrap(Row(_mEdit, _mPlay), _rule, _playOpts),
        };

        // Werkzeugleiste
        _cols = new NumericUpDown { Minimum = 1, Maximum = Board.MaxSize, Increment = 1, FormatString = "0", Width = 130 };
        _rows = new NumericUpDown { Minimum = 1, Maximum = Board.MaxSize, Increment = 1, FormatString = "0", Width = 130 };
        _mCell = Toggle("Kästchen");
        _mNode = Toggle("Kreuzungspunkte");
        for (int i = 0; i < Palette.Items.Length; i++)
        {
            int idx = i;
            var btn = new Button
            {
                Width = 40, Height = 40, Padding = new Thickness(0), Background = Brushes.White,
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
                Content = new Avalonia.Controls.Shapes.Ellipse { Width = 20, Height = 20, Fill = Palette.Brush(i) },
            };
            ToolTip.SetTip(btn, $"{Palette.Items[i].Name} (Taste {i + 1})");
            btn.Click += (_, _) => { _s.Color = idx; Refresh(); };
            _swatches.Add(btn);
        }
        _zoom = new Slider { Minimum = 8, Maximum = 64, Width = 140, VerticalAlignment = VerticalAlignment.Center };
        _lw = new ComboBox { ItemsSource = new[] { "Normal", "Kräftig", "Sehr kräftig" }, Width = 140 };
        _origin = new CheckBox { Content = "Ursprung unten links" };
        _undo = Btn("Rückgängig"); ToolTip.SetTip(_undo, "⌘Z");
        _redo = Btn("Wiederholen"); ToolTip.SetTip(_redo, "⇧⌘Z");
        _clear = Btn("Alles löschen");
        _cross = Btn("Startkreuz"); ToolTip.SetTip(_cross, "Setzt die klassische Startfigur aus 36 Punkten");

        var bar = new Border
        {
            BorderBrush = Edge, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(20, 6),
            Child = Wrap(
                Row(Lbl("Spalten"), _cols, Lbl("Zeilen"), _rows),
                Row(_mCell, _mNode),
                Row(_swatches.Cast<Control>().ToArray()),
                Row(Lbl("Zoom"), _zoom),
                Row(Lbl("Rasterlinien"), _lw),
                Row(_origin),
                Row(_undo, _redo, _clear, _cross)),
        };

        // Raster + Statuszeile
        var scroller = new ScrollViewer
        {
            Content = _canvas, Background = PaperBg,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        _pos = Val(); _count = Val(); _lcount = Val(); _mcount = Val();
        _hint = new TextBlock { Foreground = Red, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _mcountBox = Row(Lbl("Mögliche Züge"), _mcount);
        var status = new Border
        {
            BorderBrush = Edge, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(14, 2), Background = Brushes.White,
            Child = Wrap(Row(Lbl("Position"), _pos), Row(Lbl("Punkte"), _count), Row(Lbl("Linien"), _lcount), _mcountBox, Row(_hint)),
        };
        var center = new DockPanel();
        DockPanel.SetDock(status, Dock.Bottom);
        center.Children.Add(status);
        center.Children.Add(scroller);

        // Seitenleiste
        _list = new ListBox { MinHeight = 80, MaxHeight = 260, FontFamily = new FontFamily("Menlo, Consolas, monospace"), FontSize = 13 };
        _imp = new TextBox
        {
            AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 110,
            FontFamily = new FontFamily("Menlo, Consolas, monospace"), FontSize = 13,
            Watermark = "JSON oder CSV einfügen, z. B.\nx,y\n3,5\n4,5",
        };
        var cpJson = Btn("JSON kopieren");
        var cpCsv = Btn("CSV kopieren");
        var svJson = Btn("JSON speichern …");
        var svCsv = Btn("CSV speichern …");
        var svPng = Btn("Bild (PNG) speichern …");
        var open = Btn("Datei öffnen …");
        var doImp = Btn("Eingefügtes übernehmen");
        _msg = new TextBlock { Foreground = Muted, FontSize = 13, TextWrapping = TextWrapping.Wrap, MinHeight = 18 };
        _helpEdit = Small("⌥-Klick, ctrl-Klick oder Rechtsklick radiert · Pinch oder ⌘+Scrollen zoomt · ⌘Z / ⇧⌘Z · Tasten 1–5 wählen die Farbe. Löschst du einen Punkt, verschwinden auch seine Linien.");
        _helpPlay = Small("Passen mehrere Reihen, erscheinen sie nummeriert: Klicke auf die gewünschte Linie oder drücke ihre Zahl, Esc bricht ab. Rückgängig gibt es nur im Bearbeiten-Modus.");

        var side = new StackPanel
        {
            Spacing = 8, Margin = new Thickness(18, 12, 18, 24),
            Children =
            {
                H2("Markierte Punkte"), _list,
                H2("Exportieren"), Wrap(Row(cpJson, cpCsv)), Wrap(Row(svJson, svCsv)), Wrap(Row(svPng)),
                H2("Importieren"), Wrap(Row(open)), _imp, Wrap(Row(doImp)),
                _msg, _helpEdit, _helpPlay,
                Small("Alles wird automatisch gespeichert (~/Library/Application Support/Rasterpunkte)."),
            },
        };
        var sideBox = new Border
        {
            Width = 340, BorderBrush = Edge, BorderThickness = new Thickness(1, 0, 0, 0),
            Child = new ScrollViewer { Content = side },
        };

        cpJson.Click += async (_, _) => await CopyText(Exchange.ToJson(_b, _s), "JSON");
        cpCsv.Click += async (_, _) => await CopyText(Exchange.ToCsv(_b, _s), "CSV");
        svJson.Click += async (_, _) => await SaveText("rasterpunkte.json", "json", "JSON", Exchange.ToJson(_b, _s));
        svCsv.Click += async (_, _) => await SaveText("rasterpunkte.csv", "csv", "CSV", Exchange.ToCsv(_b, _s));
        svPng.Click += async (_, _) => await SavePng();
        open.Click += async (_, _) => await OpenFile();
        doImp.Click += (_, _) => Import(_imp.Text ?? "");

        var root = new DockPanel { Background = Brushes.White };
        foreach (var top in new Control[] { header, modes, bar })
        {
            DockPanel.SetDock(top, Dock.Top);
            root.Children.Add(top);
        }
        DockPanel.SetDock(sideBox, Dock.Right);
        root.Children.Add(sideBox);
        root.Children.Add(center);
        return root;
    }

    void Wire()
    {
        _mEdit.Click += (_, _) => { _s.Play = false; _canvas.CancelChoice(); Refresh(); Msg(""); };
        _mPlay.Click += (_, _) =>
        {
            _s.Play = true; _canvas.CancelChoice(); Refresh();
            Msg(_b.AllMoves().Count > 0 ? "" : "Noch kein Zug möglich – setze im Bearbeiten-Modus Startpunkte, z. B. mit „Startkreuz“.");
        };
        _mCell.Click += (_, _) => { _s.NodeMode = false; Refresh(); };
        _mNode.Click += (_, _) => { _s.NodeMode = true; Refresh(); };

        _cols.ValueChanged += (_, e) => { if (!_sync && e.NewValue is decimal v) { _b.Cols = (int)v; _canvas.CancelChoice(); Refresh(); } };
        _rows.ValueChanged += (_, e) => { if (!_sync && e.NewValue is decimal v) { _b.Rows = (int)v; _canvas.CancelChoice(); Refresh(); } };
        _zoom.PropertyChanged += (_, e) => { if (!_sync && e.Property == RangeBase.ValueProperty) SetZoom(_zoom.Value); };
        _lw.SelectionChanged += (_, _) => { if (!_sync && _lw.SelectedIndex >= 0) { _s.LineWeight = Weights[_lw.SelectedIndex]; Refresh(); } };
        _origin.Click += (_, _) => { _s.OriginBottomLeft = _origin.IsChecked == true; Refresh(); };
        _noOverlap.Click += (_, _) => { _b.NoOverlap = _noOverlap.IsChecked == true; _canvas.CancelChoice(); Refresh(); };
        _showMoves.Click += (_, _) => { _s.ShowMoves = _showMoves.IsChecked == true; Refresh(); };

        _undo.Click += (_, _) => { if (!_s.Play && _b.Undo()) Refresh(); };
        _redo.Click += (_, _) => { if (!_s.Play && _b.Redo()) Refresh(); };
        _clear.Click += (_, _) => ClearClicked();
        _cross.Click += (_, _) =>
        {
            if (_b.Cols < 10 || _b.Rows < 10) { Msg("Das Startkreuz braucht mindestens 10 × 10 Punkte."); return; }
            _b.PushUndo();
            _b.StartCross(_s.Color);
            Refresh();
            Msg("Startkreuz mit 36 Punkten gesetzt. Wechsle jetzt zu „Spiel“.");
        };

        _canvas.StateChanged += Refresh;
        _canvas.Hint += ShowHint;
        _canvas.ZoomRequested += SetZoom;
        _canvas.HoverChanged += c => _pos.Text = c is { } p ? $"x {p.C + 1}, y {_canvas.DispY(p.R)}" : "–";
    }

    // ---------------- Zustand → Oberfläche ----------------

    void SyncControls()
    {
        _sync = true;
        _cols.Value = _b.Cols;
        _rows.Value = _b.Rows;
        _origin.IsChecked = _s.OriginBottomLeft;
        _noOverlap.IsChecked = _b.NoOverlap;
        _showMoves.IsChecked = _s.ShowMoves;
        int w = Array.IndexOf(Weights, _s.LineWeight);
        _lw.SelectedIndex = w < 0 ? 0 : w;
        _sync = false;
    }

    void Refresh()
    {
        _sync = true;
        _mEdit.IsChecked = !_s.Play;
        _mPlay.IsChecked = _s.Play;
        _mCell.IsChecked = !_s.NodeMode;
        _mNode.IsChecked = _s.NodeMode;
        _zoom.Value = _s.CellSize;
        _sync = false;

        for (int i = 0; i < _swatches.Count; i++)
        {
            bool on = i == _s.Color;
            _swatches[i].BorderBrush = on ? Ink : Edge;
            _swatches[i].BorderThickness = new Thickness(on ? 3 : 1);
        }

        _sub.Text = _s.Play
            ? "Spiel: Setze Punkte, die eine Fünferreihe vervollständigen."
            : "Bearbeiten: Klicken setzt oder entfernt einen Punkt, Ziehen malt eine Spur.";
        _rule.Text = _s.Play ? RulePlay : RuleEdit;
        _playOpts.IsVisible = _s.Play;
        _mcountBox.IsVisible = _s.Play;
        _helpEdit.IsVisible = !_s.Play;
        _helpPlay.IsVisible = _s.Play;
        _cross.IsVisible = !_s.Play;
        _undo.IsEnabled = !_s.Play && _b.CanUndo;
        _redo.IsEnabled = !_s.Play && _b.CanRedo;
        _clear.IsEnabled = !_s.Play;

        var pts = _b.VisiblePoints()
            .Select(kv => (X: kv.Key.C + 1, Y: _canvas.DispY(kv.Key.R), Ci: kv.Value))
            .OrderBy(p => p.Y).ThenBy(p => p.X)
            .ToList();
        _list.ItemsSource = pts.Count == 0
            ? new List<string> { "Noch keine Punkte – klicke ins Raster." }
            : pts.Select(p => $"{Palette.Name(p.Ci),-8} x {p.X,3}   y {p.Y,3}").ToList();
        _count.Text = pts.Count.ToString();
        _lcount.Text = _b.VisibleLineCount.ToString();
        int moves = _s.Play ? _b.AllMoves().Count : 0;
        _mcount.Text = moves.ToString();
        if (_s.Play && pts.Count > 0 && moves == 0) ShowHint("Kein Zug mehr möglich.");

        _canvas.InvalidateMeasure();
        _canvas.InvalidateVisual();
        Storage.Save(_b, _s);
    }

    void SetZoom(double v)
    {
        double size = Math.Clamp(Math.Round(v), 8, 64);
        if (size == _s.CellSize) return;
        _s.CellSize = size;
        Refresh();
    }

    void ShowHint(string text)
    {
        _hint.Text = text;
        _hintTimer?.Dispose();
        _hintTimer = DispatcherTimer.RunOnce(() => _hint.Text = "", TimeSpan.FromSeconds(2.5));
    }

    void Msg(string text) => _msg.Text = text;

    void ClearClicked()
    {
        if (_s.Play || (_b.Points.Count == 0 && _b.Lines.Count == 0)) return;
        if (!_clearArmed)
        {
            _clearArmed = true;
            _clear.Content = "Wirklich löschen?";
            _clearTimer?.Dispose();
            _clearTimer = DispatcherTimer.RunOnce(() => { _clearArmed = false; _clear.Content = "Alles löschen"; }, TimeSpan.FromSeconds(3));
            return;
        }
        _clearTimer?.Dispose();
        _clearArmed = false;
        _clear.Content = "Alles löschen";
        _b.PushUndo();
        _b.ClearAll();
        Refresh();
        Msg("Alles gelöscht – mit Rückgängig wiederherstellbar.");
    }

    // ---------------- Tastatur ----------------

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Source is TextBox) { base.OnKeyDown(e); return; }
        if (_canvas.HandleChoiceKey(e.Key)) { e.Handled = true; return; }

        bool cmd = e.KeyModifiers.HasFlag(KeyModifiers.Meta) || e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (cmd && e.Key == Key.Z)
        {
            e.Handled = true;
            if (_s.Play) { ShowHint("Im Spiel kann nichts zurückgenommen werden."); return; }
            bool done = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? _b.Redo() : _b.Undo();
            if (done) Refresh();
            return;
        }
        if (!cmd && e.Key >= Key.D1 && e.Key < Key.D1 + Palette.Items.Length)
        {
            _s.Color = e.Key - Key.D1;
            Refresh();
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    // ---------------- Export / Import ----------------

    async Task CopyText(string text, string label)
    {
        try
        {
            if (Clipboard is null) { Msg("Zwischenablage nicht verfügbar."); return; }
            await Clipboard.SetTextAsync(text);
            Msg($"{label} in die Zwischenablage kopiert.");
        }
        catch (Exception ex) { Msg("Kopieren fehlgeschlagen: " + ex.Message); }
    }

    async Task<Stream?> PickSave(string name, string ext, string typeName)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Speichern",
            SuggestedFileName = name,
            DefaultExtension = ext,
            FileTypeChoices = [new FilePickerFileType(typeName) { Patterns = [$"*.{ext}"] }],
        });
        if (file is null) return null;
        var stream = await file.OpenWriteAsync();
        if (stream.CanSeek) stream.SetLength(0);
        Msg($"Gespeichert: {file.Name}");
        return stream;
    }

    async Task SaveText(string name, string ext, string typeName, string text)
    {
        try
        {
            await using var stream = await PickSave(name, ext, typeName);
            if (stream is null) return;
            var bytes = new UTF8Encoding(false).GetBytes(text);
            await stream.WriteAsync(bytes);
        }
        catch (Exception ex) { Msg("Speichern fehlgeschlagen: " + ex.Message); }
    }

    async Task SavePng()
    {
        try
        {
            await using var stream = await PickSave("rasterpunkte.png", "png", "PNG-Bild");
            if (stream is null) return;
            const double scale = 2; // Retina-Auflösung
            var size = _canvas.ContentSize;
            var pixels = new PixelSize((int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale));
            using var bitmap = new RenderTargetBitmap(pixels, new Vector(96, 96));
            _canvas.SuppressOverlays = true;
            try
            {
                using var dc = bitmap.CreateDrawingContext();
                using (dc.PushTransform(Matrix.CreateScale(scale, scale)))
                    _canvas.Render(dc);
            }
            finally { _canvas.SuppressOverlays = false; }
            bitmap.Save(stream);
        }
        catch (Exception ex) { Msg("Bild speichern fehlgeschlagen: " + ex.Message); }
    }

    async Task OpenFile()
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Punkte öffnen",
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("JSON oder CSV") { Patterns = ["*.json", "*.csv", "*.txt"] }],
            });
            if (files.Count == 0) return;
            await using var stream = await files[0].OpenReadAsync();
            using var reader = new StreamReader(stream);
            Import(await reader.ReadToEndAsync());
        }
        catch (Exception ex) { Msg("Öffnen fehlgeschlagen: " + ex.Message); }
    }

    void Import(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) { Msg("Bitte zuerst JSON oder CSV einfügen."); return; }
        var parsed = Exchange.Parse(text);
        if (parsed.Points.Count == 0) { Msg("Keine Punkte erkannt. Format: x,y pro Zeile."); return; }
        _b.PushUndo();
        int n = Exchange.Apply(parsed, _b, _s, _s.Color);
        _canvas.CancelChoice();
        SyncControls();
        Refresh();
        Msg($"{n} Punkte übernommen.");
    }
}
