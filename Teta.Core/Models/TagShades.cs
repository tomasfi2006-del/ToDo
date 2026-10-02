namespace Teta.Models;

/// <summary>A colour as red, green and blue, with the sums needed to keep text readable.</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static readonly Rgb Black = new(0, 0, 0);
    public static readonly Rgb White = new(255, 255, 255);

    /// <summary>This colour moved <paramref name="amount"/> (0 to 1) of the way to <paramref name="other"/>.</summary>
    public Rgb Mix(Rgb other, double amount) =>
        new(Step(R, other.R, amount), Step(G, other.G, amount), Step(B, other.B, amount));

    /// <summary>What this colour looks like at <paramref name="alpha"/> over <paramref name="background"/>.</summary>
    public Rgb Over(Rgb background, double alpha) => background.Mix(this, alpha);

    /// <summary>The relative luminance, as WCAG defines it: 0 for black, 1 for white.</summary>
    public double Luminance => 0.2126 * Linear(R) + 0.7152 * Linear(G) + 0.0722 * Linear(B);

    /// <summary>The WCAG contrast ratio between two colours, from 1 to 21.</summary>
    public static double Contrast(Rgb a, Rgb b)
    {
        var (x, y) = (a.Luminance, b.Luminance);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";

    private static byte Step(byte from, byte to, double amount) => (byte)Math.Round(from + (to - from) * amount);

    private static double Linear(byte channel)
    {
        var c = channel / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }
}

/// <summary>How a tag is drawn.</summary>
public enum TagLook
{
    /// <summary>A faint wash of its colour behind the name, as on rows and in the editor.</summary>
    Tinted,

    /// <summary>Only a thin neutral border: a filter not in use.</summary>
    Outline,

    /// <summary>A stronger wash and a border in its full colour: the filter in use.</summary>
    Active,
}

/// <summary>What a tag is drawn with: a fill and a border at some opacity, and the colour of its name.</summary>
public readonly record struct TagPaint(Rgb Fill, double FillAlpha, Rgb Stroke, double StrokeAlpha, Rgb Text);

/// <summary>
/// The shades a tag is drawn with in each theme. Its name is in a shade of its colour, darker on
/// the light theme and lighter on the dark one, found once so it reads (at least
/// <see cref="MinContrast"/>) on every fill over every background the app has.
/// </summary>
public static class TagShades
{
    /// <summary>The WCAG minimum for small text.</summary>
    public const double MinContrast = 4.5;

    private static readonly Rgb[] LightText = TagColors.Palette.Select(c => Readable(c, dark: false)).ToArray();
    private static readonly Rgb[] DarkText = TagColors.Palette.Select(c => Readable(c, dark: true)).ToArray();

    /// <summary>What tags sit on: the window and a card (the composer, the details pane).</summary>
    public static IReadOnlyList<Rgb> Backgrounds(bool dark) =>
        dark ? [new(0x20, 0x20, 0x20), new(0x2C, 0x2C, 0x2C)] : [new(0xF3, 0xF3, 0xF3), new(0xFB, 0xFB, 0xFB)];

    /// <summary>How much of its colour a tag shows behind its name.</summary>
    public static double FillAlpha(TagLook look, bool dark) => look switch
    {
        TagLook.Tinted => dark ? 0.18 : 0.14,
        TagLook.Active => dark ? 0.30 : 0.24,
        _ => 0,
    };

    public static TagPaint For(int color, TagLook look, bool dark)
    {
        var tone = TagColors.Palette[TagColors.Clamp(color)];
        var text = Text(color, dark);
        var fill = FillAlpha(look, dark);
        return look switch
        {
            TagLook.Tinted => new(tone, fill, tone, dark ? 0.40 : 0.32, text),
            TagLook.Active => new(tone, fill, tone, 1, text),
            _ => new(tone, fill, dark ? Rgb.White : Rgb.Black, 0.16, text),
        };
    }

    /// <summary>The colour of a tag's name.</summary>
    public static Rgb Text(int color, bool dark) => (dark ? DarkText : LightText)[TagColors.Clamp(color)];

    // Moves the colour towards black (light theme) or white (dark theme) in small steps, until it
    // reads on each look's fill over each background.
    private static Rgb Readable(Rgb color, bool dark)
    {
        var toward = dark ? Rgb.White : Rgb.Black;
        var behind = Backgrounds(dark)
            .SelectMany(background => Enum.GetValues<TagLook>().Select(look => color.Over(background, FillAlpha(look, dark))))
            .ToList();
        for (var step = 0; step <= 20; step++)
        {
            var shade = color.Mix(toward, step * 0.05);
            if (behind.All(b => Rgb.Contrast(shade, b) >= MinContrast))
                return shade;
        }
        return toward;
    }
}
