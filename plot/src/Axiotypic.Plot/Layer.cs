// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;

namespace Axiotypic.Plot;

/// <summary>A mark and its data. Make one with a method of <see cref="Mark"/>.</summary>
/// <remarks>
/// A layer never changes, and threads can share one. Two layers are equal when they draw the same kind of mark from equal
/// data, with the same color values, style, title and key, and the caller chose both keys or neither. A panel can replace a key
/// that it chose.
/// </remarks>
public sealed class Layer
{
    // Says that a panel chose the key. Another panel can then choose its own.
    private readonly bool _hasDefaultKey;

    internal Layer(MarkData data)
        : this(data, null, null, false, default, null)
    {
    }

    private Layer(MarkData data, string? title, string? key, bool hasDefaultKey, LayerStyle style, RowValues? colorValues)
    {
        Data = data;
        Title = title;
        Key = key;
        _hasDefaultKey = hasDefaultKey;
        Style = style;
        ColorValues = colorValues;
    }

    /// <summary>Gets the key that names the layer within its panel, or null when it has none yet.</summary>
    /// <remarks>
    /// Every layer in <see cref="Panel.Layers"/> has a key. A panel gives a layer without one a default key.
    /// </remarks>
    public string? Key { get; }

    /// <summary>Gets which method of <see cref="Mark"/> made the layer.</summary>
    public LayerKind Kind => Data.LayerKind;

    /// <summary>Gets the title that <see cref="WithTitle"/> set, or null when there is none.</summary>
    public string? Title { get; }

    /// <summary>Gets the color that <see cref="WithColor"/> set, or null when there is none.</summary>
    /// <remarks>The theme, or the color values of the layer, then choose the colors when the figure is drawn.</remarks>
    public Rgba32? Color => Style.Color is { } color ? new(color.R, color.G, color.B, color.A) : null;

    /// <summary>Gets the opacity that <see cref="WithOpacity"/> set, or null when there is none. The layer then has an opacity of 1.</summary>
    public double? Opacity => Style.Opacity;

    /// <summary>Gets the stroke width that <see cref="WithLineWidth"/> set, or null when there is none.</summary>
    /// <remarks>A stroke without a width of its own is 2 logical units wide. It is always null for a layer without a configurable stroke.</remarks>
    public double? LineWidth => Style.LineWidth;

    /// <summary>Gets the dashes that <see cref="WithDashes"/> set, or null when there are none.</summary>
    /// <remarks>
    /// The place of the series then chooses them, so null differs from <see cref="LineDashes.Solid"/>. It is always null for a layer
    /// without a configurable stroke.
    /// </remarks>
    public LineDashes? Dashes => Style.Dashes;

    /// <summary>Gets the shape that <see cref="WithMarker"/> set, or null when there is none.</summary>
    /// <remarks>
    /// The place of the series then chooses it, so null differs from <see cref="MarkerShape.Disc"/>. It is always null for a layer
    /// without a configurable marker.
    /// </remarks>
    public MarkerShape? Marker => Style.Marker;

    /// <summary>Gets the diameter that <see cref="WithMarkerSize"/> set, or null when there is none.</summary>
    /// <remarks>
    /// A marker without a size of its own has a diameter of 6 logical units. It is always null for a layer without a configurable
    /// marker.
    /// </remarks>
    public double? MarkerSize => Style.MarkerSize;

    /// <summary>Gets the pattern that <see cref="WithFillPattern"/> set, or null when there is none.</summary>
    /// <remarks>
    /// The place of the series then chooses it, so null differs from <see cref="Plot.FillPattern.Plain"/>. It is always null for a layer
    /// without a configurable pattern.
    /// </remarks>
    public FillPattern? FillPattern => Style.Pattern;

    /// <summary>Gets the side of each position that <see cref="WithTextPlacement"/> chose, or null when there is none.</summary>
    /// <remarks>Labels then sit above their positions. It is always null for a layer without text.</remarks>
    public TextPlacement? TextPlacement => Style.TextPlacement;

    /// <summary>Gets the distance that <see cref="WithTextPlacement"/> set, or null when that method was not called.</summary>
    /// <remarks>The distance is then 6 logical units. A call that leaves out the distance sets 6.</remarks>
    public double? TextDistance => Style.TextDistance;

    /// <summary>Gets the format that <see cref="WithCellLabels"/> set, or null when the layer writes no numbers in its cells.</summary>
    /// <remarks>It is <see cref="TickFormat.Automatic"/> after a call without a format, and always null for a layer that is not a heat map.</remarks>
    public TickFormat? CellLabels => Style.CellLabels;

    internal MarkData Data { get; }

    internal LayerStyle Style { get; }

    /// <summary>Gets the numbers that give each point its color, or null if the whole layer has one color.</summary>
    internal RowValues? ColorValues { get; }

    /// <summary>Gets whether the caller chose the key.</summary>
    internal bool HasOwnKey => Key is not null && !_hasDefaultKey;

    /// <summary>Returns a layer with this title and the same data.</summary>
    /// <param name="title">The text that describes the layer to a reader. It can change without changing the key.</param>
    /// <remarks>
    /// A nonblank title gives a layer a legend entry unless it is a text layer. Its place among the titled series chooses its
    /// default marker, dashes and fill pattern. An untitled layer defaults to discs, solid lines and plain fills.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="title"/> is null.</exception>
    public Layer WithTitle(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        return new(Data, title, Key, _hasDefaultKey, Style, ColorValues);
    }

    /// <summary>Returns a layer with this stroke or fill color in both themes.</summary>
    /// <param name="color">
    /// An sRGB color with straight alpha. By default the theme chooses a series color, or the color of the axes for text and for a
    /// rule without a title.
    /// </param>
    /// <exception cref="InvalidOperationException">The layer is a heat map, whose cells take their colors from their numbers.</exception>
    /// <remarks>
    /// Preparation reports <see cref="PlotDiagnosticCode.InvalidData"/> for a layer that also has color values, whichever call came
    /// first.
    /// </remarks>
    public Layer WithColor(Rgba32 color)
    {
        return Data.IsHeatMap
            ? throw new InvalidOperationException("The cells of a heat map take their colors from their numbers.")
            : WithStyle(Style with { Color = (color.R, color.G, color.B, color.A) });
    }

    /// <summary>Copies an array and gives each point the color of its number.</summary>
    /// <remarks><inheritdoc cref="WithColorValues{T}(Column{T})" path="/remarks"/></remarks>
    /// <typeparam name="T">The type of the numbers.</typeparam>
    /// <param name="values">One number for each row of the layer, in the same order.</param>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is null.</exception>
    /// <exception cref="ArgumentException">There are not as many numbers as points.</exception>
    /// <exception cref="InvalidOperationException">The layer does not come from <see cref="Mark.Points{TX, TY}(TX[], TY[])"/>.</exception>
    public Layer WithColorValues<T>(T[] values)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(values);
        return WithColorValues(Column.Copy(values));
    }

    /// <summary>Gives each point the color of its number in a column.</summary>
    /// <remarks>
    /// <para>
    /// The numbers measure an amount. A number for a group, such as a route, is a name and not an amount. The
    /// <see cref="ColorScale"/> of the panel turns them into colors, and a color bar shows what they mean.
    /// </para>
    /// <para>
    /// Row 7 here belongs to row 7 of the positions. A row without a position is not drawn and does not count for the scale. A row with
    /// a position and no number keeps its point, which has no fill. The layer gets a table with the columns <c>x</c>, <c>y</c> and
    /// <c>color</c>, so a reader does not need the colors to find the numbers.
    /// </para>
    /// <para>
    /// A point with an opacity below 1 mixes with what is behind it, so it no longer matches the bar. In a legend, the marker of the
    /// layer has the color of the axes.
    /// </para>
    /// </remarks>
    /// <typeparam name="T">The type of the numbers.</typeparam>
    /// <param name="values">One number for each row of the layer, in the same order.</param>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is null.</exception>
    /// <exception cref="ArgumentException">There are not as many numbers as points.</exception>
    /// <exception cref="InvalidOperationException">The layer does not come from <see cref="Mark.Points{TX, TY}(Column{TX}, Column{TY})"/>.</exception>
    public Layer WithColorValues<T>(Column<T> values)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(values);
        if (Data.ColorRows is not { } rows)
        {
            throw new InvalidOperationException("Only a layer of points can take its colors from numbers.");
        }

        return values.Values.Length == rows
            ? new(Data, Title, Key, _hasDefaultKey, Style, RowValues.Create(values))
            : throw new ArgumentException(
                $"Each point needs one color value, but the layer has {rows} rows and the column has {values.Values.Length} values.",
                nameof(values));
    }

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

    /// <summary>Writes the number in each cell of a heat map.</summary>
    /// <remarks>
    /// <para>
    /// Each number is black or white, whichever contrasts more with its cell, and it is opaque. The layout culture supplies the signs
    /// and the decimal separator. The table of the layer keeps the original numbers.
    /// </para>
    /// <para>
    /// The color of a translucent cell includes the heat maps behind it. If other marks or numbers are behind it, a plain background
    /// hides them around the number. A later layer can cover the number.
    /// </para>
    /// <para>
    /// A cell without a number gets no label. Neither does a cell that is too small for its label, and the layout then reports
    /// <see cref="PlotDiagnosticCode.NotEnoughSpace"/> once for the layer.
    /// </para>
    /// </remarks>
    /// <param name="format">
    /// How to write the numbers. Null or <see cref="TickFormat.Automatic"/> gives all of them the same number of decimal places. That is as
    /// many as they need, but no more than show three digits of the number furthest from zero. If that takes more than 28 places, the
    /// numbers have exponents, such as 1.25e-32.
    /// </param>
    /// <exception cref="ArgumentException">The format is for dates or times.</exception>
    /// <exception cref="InvalidOperationException">The layer is not a heat map.</exception>
    public Layer WithCellLabels(TickFormat? format = null)
    {
        if (format?.IsUtc == true)
        {
            throw new ArgumentException("The cells of a heat map have numbers. Use a number format.", nameof(format));
        }

        return Data.IsHeatMap
            ? WithStyle(Style with { CellLabels = format ?? TickFormat.Automatic })
            : throw new InvalidOperationException("Only a heat map has cells to label.");
    }

    /// <summary>Returns a layer with this key and the same data.</summary>
    /// <param name="key">
    /// The name to find the layer by. Each layer in a panel needs its own. Keys that differ only in case are different.
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="key"/> is null, empty or only white space.</exception>
    public Layer WithKey(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return new(Data, Title, key, false, Style, ColorValues);
    }

    /// <summary>Says whether another layer draws the same mark from equal data, with the same color values, style, title and key.</summary>
    /// <remarks>
    /// A key that the caller chose differs from the same key when a panel chose it, because another panel keeps only the
    /// first. A style that the caller set to its default, such as an opacity of 1, differs from one that the caller did not set.
    /// </remarks>
    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj)
            || (obj is Layer other
                && Key == other.Key
                && _hasDefaultKey == other._hasDefaultKey
                && Title == other.Title
                && Style == other.Style
                && Equals(ColorValues, other.ColorValues)
                && Data.Equals(other.Data));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(Key, _hasDefaultKey, Title, Style, Data, ColorValues);
    }

    internal Layer WithDefaultKey(string key)
    {
        return new(Data, Title, key, true, Style, ColorValues);
    }

    /// <summary>Returns this layer with the key of the layer that it replaces.</summary>
    internal Layer WithKeyOf(Layer replaced)
    {
        return new(Data, Title, replaced.Key, replaced._hasDefaultKey, Style, ColorValues);
    }

    private Layer WithStyle(LayerStyle style) => new(Data, Title, Key, _hasDefaultKey, style, ColorValues);

    private void CheckMarker()
    {
        if (!Data.SupportsMarker)
        {
            throw new InvalidOperationException("This layer has no configurable marker.");
        }
    }
}

/// <summary>
/// The caller's choices for a layer. A null means that the caller chose nothing. The theme, the place of the series or a constant then
/// supplies the value when the layer is drawn.
/// </summary>
internal readonly record struct LayerStyle
{
    public (byte R, byte G, byte B, byte A)? Color { get; init; }

    /// <summary>Gets the opacity. See <see cref="PanelPainter.Opacity(LayerStyle)"/> for the default.</summary>
    public double? Opacity { get; init; }

    /// <summary>Gets the width of the stroke. See <see cref="PanelPainter.LineWidth(LayerStyle)"/> for the default.</summary>
    public double? LineWidth { get; init; }

    public MarkerShape? Marker { get; init; }

    /// <summary>Gets the diameter of the disc with the area of the marker, or null for the default.</summary>
    public double? MarkerSize { get; init; }

    public LineDashes? Dashes { get; init; }

    public FillPattern? Pattern { get; init; }

    public TextPlacement? TextPlacement { get; init; }

    /// <summary>Gets the distance from a position to its label, or null for the default.</summary>
    public double? TextDistance { get; init; }

    /// <summary>Gets how the cells of a heat map show their numbers, or null if they do not.</summary>
    public TickFormat? CellLabels { get; init; }

    /// <summary>Returns the choices that must agree in every layer of a legend entry, whatever its mark can use.</summary>
    /// <remarks>
    /// The opacity is the one that is drawn, so a choice that repeats the default agrees with no choice. This is not a property, because
    /// the text of a record includes each of its properties and would never end.
    /// </remarks>
    public LayerStyle TakeCommon() => new() { Color = Color, Opacity = PanelPainter.Opacity(this) };
}
