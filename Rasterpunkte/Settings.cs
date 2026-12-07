using Avalonia.Media;

namespace Rasterpunkte;

/// <summary>Darstellungs- und Moduseinstellungen.</summary>
public sealed class Settings
{
    public bool Play { get; set; }
    public bool NodeMode { get; set; }
    public double CellSize { get; set; } = 26;
    public int Color { get; set; }
    public bool OriginBottomLeft { get; set; }
    public double LineWeight { get; set; } = 1;
    public bool ShowMoves { get; set; } = true;
}

public static class Palette
{
    public static readonly (string Name, Color Color)[] Items =
    [
        ("Rot", Color.Parse("#e6261f")),
        ("Blau", Color.Parse("#0a5cff")),
        ("Grün", Color.Parse("#00a05a")),
        ("Gelb", Color.Parse("#ffb400")),
        ("Schwarz", Color.Parse("#10223a")),
    ];

    static readonly IBrush[] Brushes = Items.Select(i => (IBrush)new SolidColorBrush(i.Color)).ToArray();

    static int Safe(int i) => (uint)i < (uint)Items.Length ? i : 0;

    public static IBrush Brush(int i) => Brushes[Safe(i)];
    public static string Name(int i) => Items[Safe(i)].Name;

    public static IBrush WithAlpha(int i, byte alpha)
    {
        var c = Items[Safe(i)].Color;
        return new SolidColorBrush(Avalonia.Media.Color.FromArgb(alpha, c.R, c.G, c.B));
    }

    /// <summary>Farbindex zu einem Namen, oder -1.</summary>
    public static int IndexOf(string? name) =>
        Array.FindIndex(Items, i => string.Equals(i.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase));
}
