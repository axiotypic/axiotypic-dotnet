// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>A mark and its data. Make one with a method of <see cref="Mark"/>.</summary>
/// <remarks>
/// A layer never changes, and threads can share one. Two layers are equal when they draw the same kind of mark from equal
/// data, with the same style, title and key, and the caller chose both keys or neither. A panel can replace a key that it chose.
/// </remarks>
public sealed class Layer
{
    // Says that a panel chose the key. Another panel can then choose its own.
    private readonly bool _hasDefaultKey;

    internal Layer(MarkData data)
        : this(data, null, null, false, LayerStyle.Default)
    {
    }

    private Layer(MarkData data, string? title, string? key, bool hasDefaultKey, LayerStyle style)
    {
        Data = data;
        Title = title;
        Key = key;
        _hasDefaultKey = hasDefaultKey;
        Style = style;
    }

    /// <summary>Gets the key that names the layer within its panel, or null when it has none yet.</summary>
    /// <remarks>
    /// Every layer in <see cref="Panel.Layers"/> has a key. A panel gives a layer without one a default key.
    /// </remarks>
    public string? Key { get; }

    internal MarkData Data { get; }

    internal string? Title { get; }

    internal LayerStyle Style { get; }

    /// <summary>Gets whether the caller chose the key.</summary>
    internal bool HasOwnKey => Key is not null && !_hasDefaultKey;

    /// <summary>Returns a layer with this title and the same data.</summary>
    /// <param name="title">The text that describes the layer to a reader. It can change without changing the key.</param>
    /// <remarks>
    /// A layer with a title is a series. It has an entry in the legend, and its place among the series chooses its marker, dashes
    /// and fill pattern. A layer without one is drawn with discs, solid lines and plain fills, unless the caller sets them.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="title"/> is null.</exception>
    public Layer WithTitle(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        return new(Data, title, Key, _hasDefaultKey, Style);
    }

    /// <summary>Returns a layer with this stroke or fill color in both themes.</summary>
    /// <param name="color">
    /// An sRGB color with straight alpha. By default the theme chooses a series color, or the color of the axes for text and for a
    /// rule without a title.
    /// </param>
    public Layer WithColor(Rgba32 color) => WithStyle(Style with { Color = (color.R, color.G, color.B, color.A) });

    /// <summary>Returns a layer with this opacity for each stroke and fill, including patterns and point outlines.</summary>
    /// <param name="opacity">A factor from 0 to 1 inclusive. It multiplies the color's alpha and defaults to 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="opacity"/> is outside this range or not finite.</exception>
    public Layer WithOpacity(double opacity)
    {
        if (opacity is not (>= 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(opacity), opacity, "Use an opacity from 0 to 1.");
        }

        return WithStyle(Style with { Opacity = opacity });
    }

    /// <summary>Sets the stroke width of a line, step line, fitted line, sampled function, contour, empirical distribution, range, box plot or rule.</summary>
    /// <param name="width">The width in logical units, greater than 0 and at most 8. The default is 2.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is outside this range or not finite.</exception>
    /// <exception cref="InvalidOperationException">The layer has no configurable stroke.</exception>
    public Layer WithLineWidth(double width)
    {
        // A round cap can extend into the four-unit gap between a legend sample and its label.
        if (width is not (> 0 and <= 8))
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, "Use a width greater than 0 and at most 8.");
        }

        if (!Data.SupportsStroke)
        {
            throw new InvalidOperationException("This layer has no configurable stroke width.");
        }

        return WithStyle(Style with { LineWidth = width });
    }

    /// <summary>Sets the dashes of a line, step line, fitted line, sampled function, contour, empirical distribution, range, box plot or rule.</summary>
    /// <param name="dashes">
    /// The dashes, or <see cref="LineDashes.Solid"/> for none. By default the place of the series chooses them, and a layer without
    /// a title is solid. The caps of a range and the crossbars of a box plot are always solid.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="dashes"/> is unknown.</exception>
    /// <exception cref="InvalidOperationException">The layer has no configurable stroke.</exception>
    public Layer WithDashes(LineDashes dashes)
    {
        if (!Enum.IsDefined(dashes))
        {
            throw new ArgumentOutOfRangeException(nameof(dashes), dashes, "Choose known dashes.");
        }

        if (!Data.SupportsStroke)
        {
            throw new InvalidOperationException("This layer has no stroke to dash.");
        }

        return WithStyle(Style with { Dashes = dashes });
    }

    /// <summary>Sets the shape of points, residuals, the points of a Q–Q plot or the outliers of a box plot.</summary>
    /// <param name="shape">The shape. By default the place of the series chooses it, and a layer without a title has discs.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="shape"/> is unknown.</exception>
    /// <exception cref="InvalidOperationException">The layer has no configurable marker.</exception>
    public Layer WithMarker(MarkerShape shape)
    {
        if (!Enum.IsDefined(shape))
        {
            throw new ArgumentOutOfRangeException(nameof(shape), shape, "Choose a known marker shape.");
        }

        CheckMarker();
        return WithStyle(Style with { Marker = shape });
    }

    /// <summary>Sets the size of points, residuals, the points of a Q–Q plot or the outliers of a box plot.</summary>
    /// <param name="diameter">
    /// The diameter in logical units of the disc with the same area as the marker, greater than 0 and at most 16. The default is 6.
    /// It leaves out the outline of a titled point, which is always 1.5 units wide.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="diameter"/> is outside this range or not finite.</exception>
    /// <exception cref="InvalidOperationException">The layer has no configurable marker.</exception>
    public Layer WithMarkerSize(double diameter)
    {
        // The widest marker of this size fits inside a legend sample with its outline.
        if (diameter is not (> 0 and <= 16))
        {
            throw new ArgumentOutOfRangeException(nameof(diameter), diameter, "Use a diameter greater than 0 and at most 16.");
        }

        CheckMarker();
        return WithStyle(Style with { MarkerSize = diameter });
    }

    /// <summary>Sets the pattern over bars, counts, the bins of a histogram or rectangles.</summary>
    /// <param name="pattern">
    /// The pattern, or <see cref="FillPattern.Plain"/> for none. By default the place of the series chooses it, and a layer without
    /// a title is plain.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pattern"/> is unknown.</exception>
    /// <exception cref="InvalidOperationException">The layer has no configurable fill pattern.</exception>
    public Layer WithFillPattern(FillPattern pattern)
    {
        if (!Enum.IsDefined(pattern))
        {
            throw new ArgumentOutOfRangeException(nameof(pattern), pattern, "Choose a known fill pattern.");
        }

        if (!Data.SupportsPattern)
        {
            throw new InvalidOperationException("This layer has no configurable fill pattern.");
        }

        return WithStyle(Style with { Pattern = pattern });
    }

    /// <summary>Sets where the labels of a text layer sit around their positions.</summary>
    /// <param name="placement">The side of the position, as seen on the page. The default is above it.</param>
    /// <param name="distance">
    /// The distance in logical units from the position to the nearest edge of the text, not less than 0. The default is 6. The height
    /// of the text includes the room that its font keeps above and below the letters. A centered label ignores the distance.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="placement"/> is unknown, or <paramref name="distance"/> is negative or not finite.
    /// </exception>
    /// <exception cref="InvalidOperationException">The layer has no text.</exception>
    public Layer WithTextPlacement(TextPlacement placement, double distance = FigureLayout.DefaultTextDistance)
    {
        if (!Enum.IsDefined(placement))
        {
            throw new ArgumentOutOfRangeException(nameof(placement), placement, "Choose a known placement.");
        }

        if (!double.IsFinite(distance) || distance < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(distance), distance, "Use a finite distance of at least 0.");
        }

        if (!Data.IsText)
        {
            throw new InvalidOperationException("This layer has no text to place.");
        }

        return WithStyle(Style with { TextPlacement = placement, TextDistance = distance });
    }

    /// <summary>Returns a layer with this key and the same data.</summary>
    /// <param name="key">
    /// The name to find the layer by. Each layer in a panel needs its own. Keys that differ only in case are different.
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="key"/> is null, empty or only white space.</exception>
    public Layer WithKey(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return new(Data, Title, key, false, Style);
    }

    /// <summary>Says whether another layer draws the same mark from equal data, with the same style, title and key.</summary>
    /// <remarks>
    /// A key that the caller chose differs from the same key when a panel chose it, because another panel keeps only the
    /// first.
    /// </remarks>
    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj)
            || (obj is Layer other
                && Key == other.Key
                && _hasDefaultKey == other._hasDefaultKey
                && Title == other.Title
                && Style == other.Style
                && Data.Equals(other.Data));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(Key, _hasDefaultKey, Title, Style, Data);
    }

    internal Layer WithDefaultKey(string key)
    {
        return new(Data, Title, key, true, Style);
    }

    /// <summary>Returns this layer with the key of the layer that it replaces.</summary>
    internal Layer WithKeyOf(Layer replaced)
    {
        return new(Data, Title, replaced.Key, replaced._hasDefaultKey, Style);
    }

    private Layer WithStyle(LayerStyle style) => new(Data, Title, Key, _hasDefaultKey, style);

    private void CheckMarker()
    {
        if (!Data.SupportsMarker)
        {
            throw new InvalidOperationException("This layer has no configurable marker.");
        }
    }
}

/// <summary>The caller's choices for a layer. A null color leaves the choice to the theme. Any other null leaves it to the series.</summary>
internal readonly record struct LayerStyle((byte R, byte G, byte B, byte A)? Color, double Opacity, double LineWidth)
{
    public static LayerStyle Default => new(null, 1, 2);

    public MarkerShape? Marker { get; init; }

    /// <summary>Gets the diameter of the disc with the area of the marker, or null for the default.</summary>
    public double? MarkerSize { get; init; }

    public LineDashes? Dashes { get; init; }

    public FillPattern? Pattern { get; init; }

    public TextPlacement? TextPlacement { get; init; }

    /// <summary>Gets the distance from a position to its label, or null for the default.</summary>
    public double? TextDistance { get; init; }

    /// <summary>Returns the choices that must agree in every layer of a legend entry, whatever its mark can use.</summary>
    /// <remarks>This is not a property, because the text of a record includes each of its properties and would never end.</remarks>
    public LayerStyle TakeCommon() => Default with { Color = Color, Opacity = Opacity };
}
