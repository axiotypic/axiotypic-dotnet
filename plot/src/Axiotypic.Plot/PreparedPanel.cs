// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using Axiotypic.Numerics;
using Axiotypic.Statistics;

namespace Axiotypic.Plot;

/// <summary>A checked panel, with everything that a reader needs to draw it. No reader goes back to the figure.</summary>
/// <remarks>A figure with a fault has no prepared panel, so nothing here reports one.</remarks>
/// <param name="Key">The key of the panel, such as <c>panel-1</c> for the first cell.</param>
/// <param name="X">The horizontal scale.</param>
/// <param name="Y">The vertical scale.</param>
/// <param name="Layers">The layers in paint order.</param>
internal sealed record PreparedPanel(string Key, PreparedScale X, PreparedScale Y, ImmutableArray<PreparedLayer> Layers)
{
    /// <summary>Gets whether one unit has the same length on both axes, which are then linear.</summary>
    public bool EqualUnits { get; init; }

    /// <summary>Gets the color bar of the panel, or null if no layer takes colors from numbers. A grid can draw one bar for all its panels instead.</summary>
    public PreparedColorBar? ColorBar { get; init; }
}

/// <summary>How a scale turns a value into a position.</summary>
internal enum ScaleKind
{
    Linear,
    Log10,
    SquareRoot,
    Utc,
    Category,
    Ordinal,
}

/// <summary>One side of a panel.</summary>
/// <param name="Kind">How a value becomes a position.</param>
/// <param name="Title">The caller's title, or else the name that the columns share, or null.</param>
/// <param name="Domain">
/// The limits, or null when the axis has none and no row is drawn. Preparation never makes up limits for a panel with no data.
/// </param>
internal sealed record PreparedScale(ScaleKind Kind, string? Title, PreparedDomain? Domain)
{
    public bool Reversed { get; init; }

    public ImmutableArray<string> Categories { get; init; } = [];

    /// <summary>Gets the keys of the categories in the caller's type and in the same order, or null if there are none.</summary>
    public PreparedColumn? CategoryKeys { get; init; }

    /// <summary>Gets whether a layer places <see cref="float"/> values on the axis.</summary>
    public bool HasSingles { get; init; }

    /// <summary>Gets whether automatic ticks must be whole numbers because every layer on the axis shows counts.</summary>
    public bool WholeNumbers { get; init; }

    /// <summary>Null asks layout to choose ticks. An empty array draws none.</summary>
    public ImmutableArray<TickPosition>? RequestedTicks { get; init; }

    /// <summary>Gets every tick that the caller chose, also those outside the limits, so that a view can show them. Null if there are none.</summary>
    public TickRequest? TickRequest { get; init; }

    public bool LiteralTickLabels { get; init; }

    /// <summary>Gets the format of generated labels, or null for the automatic one.</summary>
    public TickFormat? TickFormat { get; init; }

    /// <summary>Gets the minor ticks inside the limits, in increasing order. Layout leaves out any that meets a major tick.</summary>
    public ImmutableArray<TickPosition> MinorTicks { get; init; } = [];

    /// <summary>Gets every minor tick, also those outside the limits, so that a view can show them. Null if there are none.</summary>
    public TickRequest? MinorTickRequest { get; init; }

    /// <summary>Gets whether this panel draws a line at each major tick. Panels that share the scale can differ.</summary>
    public bool GridLines { get; init; }

    /// <summary>Gets whether this panel draws a line at each minor tick.</summary>
    public bool MinorGridLines { get; init; }

    /// <summary>Gets whether the title is the name of a column, because the caller set none.</summary>
    public bool HasColumnTitle { get; init; }
}

/// <summary>The exact limits of a scale. The start is always less than the end.</summary>
/// <remarks>Two domains with the same limits are equal, whatever types the limits came from.</remarks>
internal sealed record PreparedDomain(ExactNumber Start, ExactNumber End)
{
    /// <summary>Gets whether the start is a double, or was calculated from one. Its value alone does not show this.</summary>
    public bool StartFromDouble { get; init; }

    /// <summary>Gets whether the end is a double, or was calculated from one.</summary>
    public bool EndFromDouble { get; init; }

    /// <summary>Gets the limits to write for a reader, or null to write these. They differ by less than anyone can see.</summary>
    public PreparedDomain? Shown { get; init; }

    public bool Equals(PreparedDomain? other) => other is not null && Start == other.Start && End == other.End;

    public override int GetHashCode() => HashCode.Combine(Start, End);

    /// <summary>
    /// Rounds a calculated limit to a decimal that keeps at least six significant digits of a smaller number. It also finds the
    /// double nearest to that decimal, or null if no double keeps those digits.
    /// </summary>
    /// <param name="limit">The limit.</param>
    /// <param name="detail">A positive number that the limit must still show, such as its distance from another limit.</param>
    public static (ExactNumber Rounded, ExactNumber? Double) Round(ExactNumber limit, ExactNumber detail)
    {
        var unit = ExactNumber.PowerOfTen(detail.FloorLog10() - 5);
        var rounded = Nearest(limit);
        var number = rounded.ToDouble();
        return (rounded, double.IsFinite(number) && Nearest(ExactNumber.FromDouble(number)) == rounded ? ExactNumber.FromDouble(number) : null);

        ExactNumber Nearest(ExactNumber value) => ExactNumber.FromInteger((value / unit).RoundToInteger()) * unit;
    }

    /// <summary>Writes the limits for a reader, such as "1.2 to 3".</summary>
    /// <remarks>
    /// Shorten a double only when the two numbers still read in increasing order.
    /// </remarks>
    public string Describe()
    {
        if (Shown is { } shownLimits)
        {
            return shownLimits.Describe();
        }

        if (!StartFromDouble && !EndFromDouble)
        {
            return $"{Start} to {End}";
        }

        var (start, end) = (Start.ToDouble(), End.ToDouble());
        if (start == end && double.IsFinite(start))
        {
            // The shortest decimal can lie on the other side of an exact limit that rounds to the same double.
            var shown = ExactNumber.FromShortestText(start);
            if ((StartFromDouble ? shown : Start).CompareTo(EndFromDouble ? shown : End) >= 0)
            {
                return $"{Start} to {End}";
            }
        }

        return $"{Write(Start, start, StartFromDouble)} to {Write(End, end, EndFromDouble)}";

        static string Write(ExactNumber limit, double rounded, bool fromDouble)
        {
            return fromDouble && CanShorten(limit, rounded) ? rounded.ToString("R", CultureInfo.InvariantCulture) : limit.ToString();
        }
    }

    /// <summary>Returns the number that the text for a reader stands for. It differs from the exact one only for a double.</summary>
    public static ExactNumber Shorten(ExactNumber number, bool fromDouble) =>
        fromDouble && number.ToDouble() is var rounded && CanShorten(number, rounded) ? ExactNumber.FromShortestText(rounded) : number;

    // A calculated limit can be outside the range of a double. Infinity or zero would then be wrong.
    private static bool CanShorten(ExactNumber number, double rounded) => double.IsFinite(rounded) && (rounded != 0 || number.IsZero);
}

/// <summary>A layer with its values, and where they come from.</summary>
/// <param name="Key">The key of the layer within its panel.</param>
/// <param name="Kind">What the layer draws.</param>
/// <param name="Title">The caller's title, or null.</param>
/// <param name="Channels">
/// Position columns in paint order. Ranges and bands have a position first, then the lower and upper bounds.
/// A filled area has a position, the curve height and the baseline. Stacked bars have a position, a start and an end.
/// A heat map has one position for each column of cells, then one for each row of cells.
/// </param>
/// <param name="Runs">
/// The rows to draw, in order. A row with a missing value in any channel is in none of them. A line joins the rows of one
/// run and leaves a gap before the next.
/// </param>
/// <param name="Source">Where the rows of the channels come from.</param>
/// <param name="Table">The values behind the layer, or null if the layer has no table.</param>
internal sealed record PreparedLayer(
    string Key,
    MarkKind Kind,
    string? Title,
    ImmutableArray<PreparedColumn> Channels,
    ImmutableArray<RowRun> Runs,
    SourceMap Source,
    PreparedTable? Table)
{
    /// <summary>
    /// How many values a run of a box plot has before its outliers: the lower whisker, lower quartile, median, upper quartile and
    /// upper whisker.
    /// </summary>
    public const int BoxSummaryLength = 5;

    /// <summary>
    /// Gets the place of the layer in the figure or panel, which chooses its color. The layers of one series share a place. It is
    /// null for text, for a heat map and for a rule without a title, which are part of the frame and not a series.
    /// </summary>
    public int? Series { get; init; }

    /// <summary>
    /// Gets the number of the default marker, dashes and fill pattern, from 0 to 5. It is 0 for a layer without a title: a disc, a
    /// solid line and a plain fill.
    /// </summary>
    public int Look { get; init; }

    public LayerStyle Style { get; init; } = LayerStyle.Default;

    /// <summary>Gets the numbers that give each point or cell its color, or null if the whole layer has one color.</summary>
    public PointColors? Colors { get; init; }

    public bool Caps { get; init; }

    public BarGroup? Group { get; init; }

    public bool IsStacked { get; init; }

    /// <summary>Gets whether the rectangles are the bins of a histogram, from left to right.</summary>
    public bool IsHistogram => Kind == MarkKind.Rectangles && Source is GroupSource;

    public bool IsRange => Kind is MarkKind.RangeX or MarkKind.RangeY;

    public bool UsesFill => Kind is MarkKind.Bars or MarkKind.Rectangles or MarkKind.Band
        || (Source is ViolinSource violins && (violins.Outlines.IsEmpty || violins.Outlines.Any(outline => outline is not null)));

    public bool UsesPoints => Kind == MarkKind.Points
        || (Kind == MarkKind.BoxPlot && Table!.OutlierRows.Any(rows => !rows.IsEmpty))
        || (Source is ViolinSource violins && violins.Outlines.Any(outline => outline is null));

    public bool UsesStroke => IsRange || Kind is MarkKind.Line or MarkKind.Ecdf or MarkKind.RuleX or MarkKind.RuleY or MarkKind.BoxPlot;

    /// <summary>
    /// Gets the number that a drawing gives to the mark of a row: the caller's row, or the place of a category or bin if the
    /// caller has no such row. It tells the marks of a layer apart, and does not depend on which of them are drawn.
    /// </summary>
    /// <remarks>A cell of a heat map always has its own place, because some cells can have no row in the caller's data.</remarks>
    public int ItemAt(int row) => Source is HeatMapSource ? row : FindSourceRow(row) ?? row;

    /// <summary>
    /// Finds the caller's row for a row of the channels. It returns the first of several rows with an equal value, and null for a
    /// calculated value such as a quartile, a count or an end of a fitted line.
    /// </summary>
    public int? FindSourceRow(int row)
    {
        return (Source, Kind) switch
        {
            (RowSource or ResidualSource or AreaSource or StepSource or TextSource, _) => row,
            (QuantileSource, _) or (_, MarkKind.Ecdf) => Table!.SourceRows[row][0],
            (_, MarkKind.BoxPlot) => FindOutlier(),
            (ViolinSource violins, _) => FindPoint(violins),
            (HeatMapSource cells, _) => cells.FindRow(row),
            _ => null,
        };

        int? FindPoint(ViolinSource violins)
        {
            var category = FindRun();
            return violins.Outlines[category] is null ? Table!.SourceRows[category][row - Runs[category].Start] : null;
        }

        int FindRun()
        {
            var run = 0;
            while (row >= Runs[run].Start + Runs[run].Length)
            {
                run++;
            }

            return run;
        }

        int? FindOutlier()
        {
            var box = FindRun();
            var outlier = row - Runs[box].Start - BoxSummaryLength;
            return outlier < 0 ? null : Table!.OutlierRows[box][outlier];
        }
    }
}

/// <summary>Neighboring rows of a layer.</summary>
internal readonly record struct RowRun(int Start, int Length);

/// <summary>A named column of typed values or exact fractions.</summary>
internal abstract record PreparedColumn(string Name)
{
    /// <summary>Gets the type in which a caller reads the values.</summary>
    public abstract Type ValueType { get; }

    public abstract bool IsNumeric { get; }

    public virtual bool IsBinaryFloat => false;

    public abstract int Length { get; }

    /// <summary>Gets whether the values are the keys of categories, which can be numbers.</summary>
    public bool IsCategory { get; init; }

    /// <summary>Says whether a row has a value. Every row in a run has a position, but its color can be missing.</summary>
    public virtual bool IsPresent(int row) => true;

    /// <summary>Gets a value for a table that a person reads. The writer chooses the culture and the digits of a number.</summary>
    /// <remarks>A missing number is NaN, whatever the caller stored in its place.</remarks>
    public abstract object Display(int row);

    /// <summary>Reads the value of a row that is in a run, without rounding it. It adds nothing to the values themselves.</summary>
    public abstract ExactNumber ReadExact(int row);

    /// <summary>Reads the short forms of the same value, which are much faster to place.</summary>
    public abstract ShortNumber ReadShort(int row);
}

/// <summary>A named column in the caller's own type, with its missing rows still in place.</summary>
internal sealed record PreparedColumn<T>(string Name, Column<T> Values) : PreparedColumn(Name)
    where T : notnull
{
    private static readonly NumberReader<T>? _reader = NumberReader.Find<T>();

    public override Type ValueType => typeof(T);

    public override int Length => Values.Values.Length;

    public override bool IsNumeric => _reader is not null;

    public override bool IsBinaryFloat => _reader?.IsBinaryFloat == true;

    public override bool IsPresent(int row) => Values.IsValid(row);

    /// <inheritdoc/>
    public override object Display(int row)
    {
        if (IsNumeric && !IsPresent(row))
        {
            return double.NaN;
        }

        var value = Values.Values[row];
        return IsCategory ? Values.Label(value) : DisplayValue(value);
    }

    internal static object DisplayValue(T value)
    {
        return (object)value switch
        {
            // A writer does not know that these types are numbers.
            BFloat16 number => (float)number,
            NFloat number => (double)number,
            NaFloat<Half> number => (Half)number,
            NaFloat<BFloat16> number => (float)(BFloat16)number,
            NaFloat<float> number => (float)number,
            NaFloat<double> number => (double)number,
            NaFloat<NFloat> number => (double)(NFloat)number,
            { } other when _reader is { IsInteger: true } => _reader.ToExact(value).RoundToInteger(),
            { } other => other,
        };
    }

    /// <inheritdoc/>
    public override ExactNumber ReadExact(int row)
    {
        var value = Values.Values[row];
        return _reader is null ? ExactNumber.FromInteger(UtcInstant.Ticks(value, nameof(row))) : _reader.ToExact(value);
    }

    /// <inheritdoc/>
    public override ShortNumber ReadShort(int row)
    {
        var value = Values.Values[row];
        return _reader is null ? new(null, (Int128)UtcInstant.Ticks(value, nameof(row)) * ShortNumber.One) : _reader.ToShort(value);
    }
}

/// <summary>Exact calculations such as histogram densities and interpolated quartiles.</summary>
internal sealed record FractionColumn(string Name, ImmutableArray<ExactNumber> Values) : PreparedColumn(Name)
{
    public override Type ValueType => typeof(double);

    public override bool IsNumeric => true;

    public override int Length => Values.Length;

    /// <inheritdoc/>
    /// <remarks>It is the nearest double, unless that would change a whole number or lose the value to zero or infinity.</remarks>
    public override object Display(int row)
    {
        var value = Values[row];
        var rounded = value.ToDouble();
        return !double.IsFinite(rounded) || (rounded == 0 && !value.IsZero) ? value.ToString()
            : value.IsInteger && ExactNumber.FromDouble(rounded) != value ? value.RoundToInteger()
            : rounded;
    }

    public override ExactNumber ReadExact(int row) => Values[row];

    public bool Equals(FractionColumn? other) => base.Equals(other) && Values.AsSpan().SequenceEqual(other.Values.AsSpan());

    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Values.Length);

    public override ShortNumber ReadShort(int row) => Values[row].ToShort();
}

/// <summary>Where the rows of a layer come from.</summary>
internal abstract record SourceMap;

/// <summary>The table holds the membership of each group.</summary>
internal sealed record GroupSource : SourceMap;

/// <summary>Each row of the channels is the row at the same place in the caller's data.</summary>
internal sealed record RowSource : SourceMap;

/// <summary>A rule has a single coordinate and no observation.</summary>
internal sealed record RuleSource : SourceMap;

/// <summary>The rows come from a fit, so none of them is an observation. A fit does not say which rows it used.</summary>
internal sealed record FitSource(LinearRegressionResult Fit) : SourceMap;
