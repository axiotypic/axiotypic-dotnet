// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Plot;

/// <summary>Says how a panel places values along one side. An axis never changes, and threads can share one.</summary>
/// <remarks>
/// <para>
/// By default, a continuous axis adds 5% of the data range at each end. Use <see cref="WithMargin"/> to change it.
/// Bars, counts, histograms and areas have no margin beyond an outermost baseline. Fixed limits, categories and single
/// values ignore the margin setting.
/// </para>
/// <para>
/// Two axes are equal when they have the same kind, direction, title, margin, tick settings, tick format, grid lines and typed
/// limits. Tick settings and grid lines include the minor ones.
/// </para>
/// </remarks>
public sealed class Axis
{
    private static readonly Axis _linear = new(null, null);

    private Axis(Domain? domain, string? title, AxisKind kind = AxisKind.Linear)
    {
        Domain = domain;
        Title = title;
        Kind = kind;
    }

    /// <summary>Copies every setting, so that a method can change one and keep the rest.</summary>
    private Axis(Axis source)
    {
        Domain = source.Domain;
        Title = source.Title;
        Kind = source.Kind;
        IsReversed = source.IsReversed;
        ExactMargin = source.ExactMargin;
        Ticks = source.Ticks;
        MinorTicks = source.MinorTicks;
        HasGridLines = source.HasGridLines;
        HasMinorGridLines = source.HasMinorGridLines;
        Format = source.Format;
    }

    /// <summary>Gets how the axis places values.</summary>
    public AxisKind Kind { get; }

    /// <summary>Gets the title that <see cref="WithTitle"/> set, or null when there is none.</summary>
    /// <remarks>
    /// An axis without a title can take one from the names of its columns when the figure is prepared. An empty title shows none.
    /// </remarks>
    public string? Title { get; private init; }

    /// <summary>Gets whether <see cref="Reverse"/> has reversed the direction. Two calls cancel out.</summary>
    public bool IsReversed { get; private init; }

    /// <summary>Gets the margin that <see cref="WithMargin"/> set, or null when there is none.</summary>
    /// <remarks>
    /// Limits that come from the data then use the margin of a panel that shares the axis, or else the default, which is 0.05 in a
    /// panel. So null differs from a margin of 0.05 that the caller set. Either way, some axes get no margin, such as one with fixed
    /// limits. See <see cref="WithMargin"/> for the rules.
    /// </remarks>
    public double? Margin => ExactMargin?.ToDouble();

    /// <summary>Gets whether <see cref="WithGridLines"/> showed or hid the lines at major ticks, or null when it was not called.</summary>
    /// <remarks>Null draws the same as false, which says that the caller chose to hide the lines.</remarks>
    public bool? HasGridLines { get; private init; }

    /// <summary>Gets whether <see cref="WithMinorGridLines"/> showed or hid the lines at minor ticks, or null when it was not called.</summary>
    /// <remarks>
    /// Null draws the same as false, which says that the caller chose to hide the lines. It can be true for an axis without minor
    /// ticks, which then shows no such lines.
    /// </remarks>
    public bool? HasMinorGridLines { get; private init; }

    /// <summary>Gets the scale that preparation starts with. Ordered categories can later make it <see cref="ScaleKind.Ordinal"/>.</summary>
    internal ScaleKind Scale => Kind switch
    {
        AxisKind.Log10 => ScaleKind.Log10,
        AxisKind.SquareRoot => ScaleKind.SquareRoot,
        AxisKind.Utc => ScaleKind.Utc,
        AxisKind.Category => ScaleKind.Category,
        _ => ScaleKind.Linear,
    };

    internal bool Categorical => Kind == AxisKind.Category;

    /// <summary>Makes an axis with one equally spaced position per category, in declared or first appearance order.</summary>
    /// <remarks>
    /// A number without a value label or a declared category shows no trailing zeros after the decimal point and no sign on
    /// a zero, so equal numbers of one type have the same text. To choose the text, give the series value labels.
    /// </remarks>
    public static Axis Category() => new(null, null, AxisKind.Category);

    /// <summary>Makes a UTC time axis with calendar ticks and limits from the data.</summary>
    /// <remarks>Use DateTimeOffset, DateTime of kind Utc or DateTime64. Equal instants share a position.</remarks>
    public static Axis Utc() => new(null, null, AxisKind.Utc);

    /// <summary>Makes a UTC time axis with fixed inclusive limits. Use <see cref="Reverse"/> to reverse its direction.</summary>
    /// <remarks>Each limit can be a DateTimeOffset, a DateTime of kind Utc or a DateTime64.</remarks>
    /// <exception cref="ArgumentException">A limit is not an instant or the end does not follow the start.</exception>
    public static Axis Utc<TStart, TEnd>(TStart start, TEnd end)
        where TStart : struct
        where TEnd : struct
        => UtcBetween(start, end, nameof(end));

    // F# calls the second parameter "finish".
    internal static Axis UtcBetween<TStart, TEnd>(TStart start, TEnd end, string endParameter)
        where TStart : struct
        where TEnd : struct
    {
        // Infer the two types independently. Otherwise a mixed pair can silently convert a wall time
        // to DateTimeOffset with the local machine's offset before we have a chance to reject it.
        var first = UtcInstant.Ticks(start, nameof(start));
        var last = UtcInstant.Ticks(end, endParameter);
        if (last <= first)
        {
            throw new ArgumentException("The end of a UTC axis must be later than its start.", endParameter);
        }

        return new(new Domain<long>(new(first, last)), null, AxisKind.Utc);
    }

    /// <summary>Returns the axis with its direction reversed. Applying this twice restores the original direction.</summary>
    /// <remarks>
    /// The vertical axis of a heat map has its first category at the top, and reversing it moves that category to the bottom. The same
    /// is true of every panel that shares the axis. Any other axis starts at the left or the bottom.
    /// </remarks>
    public Axis Reverse() => new(this) { IsReversed = !IsReversed };

    internal TickRequest? Ticks { get; private init; }

    /// <summary>Gets the minor ticks, or null for none. A request always has a position.</summary>
    internal TickRequest? MinorTicks { get; private init; }

    /// <summary>Gets the format that the caller chose, or null for the automatic one.</summary>
    internal TickFormat? Format { get; private init; }

    internal Axis WithTicksFrom(Axis source) => new(this) { Ticks = source.Ticks, MinorTicks = source.MinorTicks };

    /// <summary>Gets the limits, or null when they come from the data.</summary>
    internal Domain? Domain { get; }

    /// <summary>Gets the margin that the caller set, as its shortest decimal text, or null for the default.</summary>
    internal ExactNumber? ExactMargin { get; private init; }

    /// <summary>Makes a linear axis that takes its limits from the data.</summary>
    public static Axis Linear()
    {
        return _linear;
    }

    /// <summary>Makes a linear axis with fixed limits.</summary>
    /// <typeparam name="T">The type of the limits.</typeparam>
    /// <exception cref="ArgumentException"><paramref name="domain"/> is empty or has an infinite limit.</exception>
    public static Axis Linear<T>(Range<T> domain)
        where T : INumber<T>, IMinMaxValue<T>
    {
        return new(Domain.Create(domain, nameof(domain)), null);
    }

    /// <summary>Makes the linear axis whose limits a color scale uses. Colors have no margin.</summary>
    internal static Axis ForColors(string? title, Domain? limits) => new(limits, title) { ExactMargin = ExactNumber.FromInteger(0) };

    /// <summary>Makes a base-10 logarithmic axis that takes its limits from positive data.</summary>
    public static Axis Log10() => new(null, null, AxisKind.Log10);

    /// <summary>Makes a base-10 logarithmic axis. Preparation checks that the limits and data are positive.</summary>
    /// <typeparam name="T">The type of the limits.</typeparam>
    /// <exception cref="ArgumentException"><paramref name="domain"/> is empty or has an infinite limit.</exception>
    public static Axis Log10<T>(Range<T> domain)
        where T : INumber<T>, IMinMaxValue<T>
    {
        return new(Domain.Create(domain, nameof(domain)), null, AxisKind.Log10);
    }

    /// <summary>Makes a square-root axis that takes its limits from nonnegative data.</summary>
    public static Axis SquareRoot() => new(null, null, AxisKind.SquareRoot);

    /// <summary>Makes a square-root axis. Preparation checks that the limits and data are nonnegative.</summary>
    /// <typeparam name="T">The type of the limits.</typeparam>
    /// <exception cref="ArgumentException"><paramref name="domain"/> is empty or has an infinite limit.</exception>
    public static Axis SquareRoot<T>(Range<T> domain)
        where T : INumber<T>, IMinMaxValue<T>
    {
        return new(Domain.Create(domain, nameof(domain)), null, AxisKind.SquareRoot);
    }

    /// <summary>Returns an axis with this title and the same limits.</summary>
    /// <remarks>
    /// An axis with no title takes the name of its columns, if all those with a name have the same one. Give it an empty title
    /// to show none.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="title"/> is null.</exception>
    public Axis WithTitle(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        return new(this) { Title = title };
    }

    /// <summary>Returns an axis that leaves this margin at each end of limits that come from the data.</summary>
    /// <remarks>
    /// <para>
    /// The margin is a share of the distance between the outermost values, measured along the drawn scale. The default is 0.05.
    /// With zero, the limits are the outermost values. The number counts as its shortest decimal text, so 0.05 is exactly a
    /// twentieth.
    /// </para>
    /// <para>
    /// The setting has no effect on fixed limits, on a category axis or on data with a single value. There is no margin beyond the
    /// baseline of bars, counts, histograms and areas when that baseline is the outermost value. A square-root axis never goes below
    /// zero, and a UTC axis never leaves the years 1 through 9999.
    /// </para>
    /// <para>
    /// Panels that share an axis can set the margin on one of them. If several set it, they must agree.
    /// </para>
    /// </remarks>
    /// <param name="margin">The share to add at each end, from 0 to 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="margin"/> is NaN, negative or above 1.</exception>
    public Axis WithMargin(double margin)
    {
        // The upper bound keeps the size of a logarithmic limit in proportion to the data. NaN fails both comparisons.
        return margin is >= 0 and <= 1
            ? new(this) { ExactMargin = ExactNumber.FromShortestText(margin) }
            : throw new ArgumentOutOfRangeException(nameof(margin), margin, "The margin of an axis must be from 0 to 1.");
    }

    /// <summary>Places major ticks at the given numeric values and writes their labels in the layout culture.</summary>
    /// <remarks>
    /// Use increasing values in the original units, even on a reversed, logarithmic or square-root axis. Preparation checks
    /// the axis kind and the domain of every value. Ticks do not change limits. Only ticks inside the final limits appear.
    /// An empty array hides the ticks. Panels sharing an axis must agree on any tick settings they supply.
    /// </remarks>
    /// <param name="values">The positions to copy.</param>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is null.</exception>
    /// <exception cref="ArgumentException">The type is unsupported, a value is missing or infinite, or the values do not increase.</exception>
    public Axis WithTicks<T>(T[] values)
        where T : INumber<T>
    {
        return new(this) { Ticks = TickRequest.Create(values, null, utc: false) };
    }

    /// <summary>Places ticks as <see cref="WithTicks{T}(T[])"/> does, with a literal label for each value.</summary>
    /// <remarks>Layout keeps each label as supplied. If they cannot fit, it reports <see cref="PlotDiagnosticCode.NotEnoughSpace"/>.</remarks>
    /// <param name="values">The increasing numeric positions to copy.</param>
    /// <param name="labels">The corresponding labels to copy.</param>
    /// <exception cref="ArgumentNullException">An array is null.</exception>
    /// <exception cref="ArgumentException">The positions are invalid, the lengths differ or a label is blank or repeated.</exception>
    public Axis WithTicks<T>(T[] values, string[] labels)
        where T : INumber<T>
    {
        ArgumentNullException.ThrowIfNull(labels);
        return new(this) { Ticks = TickRequest.Create(values, labels, utc: false) };
    }

    /// <summary>Places major ticks at the given instants on a UTC axis. Layout writes calendar labels in UTC.</summary>
    /// <remarks>
    /// Give increasing instants even on a reversed axis. Equal instants with different offsets count as duplicates.
    /// Ticks never change limits. Only positions inside the final limits appear. An empty array hides the ticks.
    /// </remarks>
    /// <param name="values">The array of DateTimeOffset, UTC DateTime or DateTime64 values to copy.</param>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is null.</exception>
    /// <exception cref="ArgumentException">The values are not supported instants or do not increase in UTC.</exception>
    public Axis WithUtcTicks<T>(T[] values)
        where T : struct
    {
        return new(this) { Ticks = TickRequest.Create(values, null, utc: true) };
    }

    /// <summary>Places ticks as <see cref="WithUtcTicks{T}(T[])"/> does, with a literal label for each instant.</summary>
    /// <param name="values">The increasing instants to copy.</param>
    /// <param name="labels">The corresponding labels to copy. Layout keeps the text as supplied.</param>
    /// <exception cref="ArgumentNullException">An array is null.</exception>
    /// <exception cref="ArgumentException">The instants are invalid, the lengths differ or a label is blank or repeated.</exception>
    public Axis WithUtcTicks<T>(T[] values, string[] labels)
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(labels);
        return new(this) { Ticks = TickRequest.Create(values, labels, utc: true) };
    }

    /// <summary>Clears this axis's request for major ticks. A shared axis can still take its ticks from another panel.</summary>
    /// <remarks>Any minor ticks stay. Give <see cref="WithMinorTicks{T}(T[])"/> an empty array to remove those.</remarks>
    public Axis WithAutomaticTicks() => new(this) { Ticks = null };

    /// <summary>Adds minor ticks, which are shorter marks without labels, at the given numeric values.</summary>
    /// <remarks>
    /// <para>
    /// Use increasing values in the original units on a linear, logarithmic or square-root axis. Preparation checks the axis kind
    /// and the domain of every value. It also reports a value that <see cref="WithTicks{T}(T[])"/> places as a major tick. Where a
    /// minor tick meets an automatic major tick, only the major tick shows.
    /// </para>
    /// <para>
    /// Minor ticks change no limits, labels, margins or major ticks. Only those inside the final limits appear. An axis has none by
    /// default, and an empty array removes them. Panels that share an axis can set them on one of them. If several set them, they
    /// must agree.
    /// </para>
    /// </remarks>
    /// <param name="values">The positions to copy.</param>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is null.</exception>
    /// <exception cref="ArgumentException">The type is unsupported, a value is missing or infinite, or the values do not increase.</exception>
    public Axis WithMinorTicks<T>(T[] values)
        where T : INumber<T>
    {
        var request = TickRequest.Create(values, null, utc: false) with { IsMinor = true };
        return new(this) { MinorTicks = request.Entries.IsEmpty ? null : request };
    }

    /// <summary>Returns an axis that writes its generated tick labels in this format.</summary>
    /// <remarks>
    /// <para>
    /// A number format is for a linear, logarithmic or square-root axis, and a date or time format is for a UTC axis. Neither can go
    /// with literal labels. Preparation reports any other use.
    /// Panels that share an axis can set the format on one of them. If several set it, they must agree.
    /// </para>
    /// <para>
    /// Automatic ticks go only where the format does not have to round a number or cut a date short, and times alone stay within
    /// 24 hours. If there are no such places, layout reports <see cref="PlotDiagnosticCode.InvalidData"/>. Chosen ticks all stay.
    /// Their numbers are rounded, with halves away from zero, and their dates are cut short, so that any instant in 2024 reads
    /// 2024 as a year. Layout reports the same code if two of those in view read alike.
    /// </para>
    /// </remarks>
    /// <param name="format">The format, or <see cref="TickFormat.Automatic"/> to restore the default.</param>
    /// <exception cref="ArgumentNullException"><paramref name="format"/> is null.</exception>
    public Axis WithTickFormat(TickFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        return new(this) { Format = format.Equals(TickFormat.Automatic) ? null : format };
    }

    /// <summary>Draws a faint line across the plot area at each major tick, or hides the lines when <paramref name="show"/> is false.</summary>
    /// <remarks>
    /// A horizontal axis has vertical lines, and a vertical axis has horizontal ones. They lie behind the axes and every layer.
    /// An axis has no lines by default. The setting changes neither the limits nor the ticks. Panels that share an axis choose
    /// separately.
    /// </remarks>
    /// <param name="show">Whether to draw the lines.</param>
    public Axis WithGridLines(bool show = true) => new(this) { HasGridLines = show };

    /// <summary>Draws a faint line across the plot area at each minor tick, or hides the lines when <paramref name="show"/> is false.</summary>
    /// <remarks>
    /// The lines look like those of <see cref="WithGridLines"/>, which has no effect on them. Use both methods to draw a line at
    /// every tick. Without <see cref="WithMinorTicks{T}(T[])"/> there are none.
    /// </remarks>
    /// <param name="show">Whether to draw the lines.</param>
    public Axis WithMinorGridLines(bool show = true) => new(this) { HasMinorGridLines = show };

    /// <summary>Says whether another axis has the same kind, direction, title, margin, typed limits, tick format, ticks and grid lines.</summary>
    /// <remarks>A margin of 0.05 or hidden grid lines that the caller set differ from no choice, though they can draw the same.</remarks>
    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj)
            || (obj is Axis other && IsReversed == other.IsReversed && Kind == other.Kind
                && Title == other.Title && ExactMargin == other.ExactMargin && Equals(Domain, other.Domain) && Ticks == other.Ticks
                && MinorTicks == other.MinorTicks && HasGridLines == other.HasGridLines && HasMinorGridLines == other.HasMinorGridLines
                && Equals(Format, other.Format));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(Title, Domain, (IsReversed, HasGridLines, HasMinorGridLines), Kind, ExactMargin, Ticks, MinorTicks, Format);
    }
}
