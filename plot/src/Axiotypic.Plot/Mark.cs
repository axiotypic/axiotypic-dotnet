// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>Makes the layers of a panel.</summary>
/// <remarks>A method here only describes a layer. It calculates nothing from the data.</remarks>
public static class Mark
{
    /// <summary>Draws a point for each row of two columns.</summary>
    /// <typeparam name="TX">The type of the horizontal positions.</typeparam>
    /// <typeparam name="TY">The type of the vertical positions.</typeparam>
    /// <exception cref="ArgumentNullException">A column is null.</exception>
    /// <exception cref="ArgumentException">The columns have different lengths.</exception>
    public static Layer Points<TX, TY>(Column<TX> x, Column<TY> y)
        where TX : notnull
        where TY : notnull
    {
        return Pair(MarkKind.Points, x, y);
    }

    /// <summary>Joins the rows of two columns with a line, in row order.</summary>
    /// <typeparam name="TX">The type of the horizontal positions.</typeparam>
    /// <typeparam name="TY">The type of the vertical positions.</typeparam>
    /// <exception cref="ArgumentNullException">A column is null.</exception>
    /// <exception cref="ArgumentException">The columns have different lengths.</exception>
    public static Layer Line<TX, TY>(Column<TX> x, Column<TY> y)
        where TX : notnull
        where TY : notnull
    {
        return Pair(MarkKind.Line, x, y);
    }

    /// <summary>Draws the straight line of a fit that the caller already has.</summary>
    /// <typeparam name="T">The type of the horizontal limits.</typeparam>
    /// <param name="fit">The fit. The layer never fits again, so hiding the points cannot change the line.</param>
    /// <param name="domain">Where the line starts and ends on the horizontal axis.</param>
    /// <exception cref="ArgumentException"><paramref name="domain"/> is empty or has an infinite limit.</exception>
    public static Layer FittedLine<T>(LinearRegressionResult fit, Range<T> domain)
        where T : INumber<T>, IMinMaxValue<T>
    {
        return new(new FittedLineData(fit, Domain.Create(domain, nameof(domain))));
    }

    /// <summary>Draws a bar for each row, from zero to a height that the caller already has.</summary>
    /// <remarks>
    /// The bars stand on a category axis, which is what the panel has when no other is set. To count rows, use
    /// <see cref="Counts{T}(Column{T})"/>. If two rows have the same category, <see cref="Figure.Prepare"/> reports it, because nothing
    /// says how to combine them.
    /// </remarks>
    /// <typeparam name="TX">The type of the categories.</typeparam>
    /// <typeparam name="TY">The type of the heights.</typeparam>
    /// <exception cref="ArgumentNullException">A column is null.</exception>
    /// <exception cref="ArgumentException">The columns have different lengths.</exception>
    public static Layer Bars<TX, TY>(Column<TX> categories, Column<TY> heights)
        where TX : notnull
        where TY : notnull
    {
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(heights);
        CheckLength(categories, heights, "categories", "heights", nameof(heights));
        return new(new BarData<TX, TY>(categories, heights));
    }

    /// <summary>Draws a bar for each category, as high as the number of rows that have it.</summary>
    /// <remarks>
    /// The bars are in the order of the declared categories, and one with no rows keeps its place. If the column declares none,
    /// each distinct value is a category, in the order in which they first appear. A missing value is not counted, unless the
    /// declared categories list it.
    /// </remarks>
    /// <typeparam name="T">The type of the categories.</typeparam>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is null.</exception>
    public static Layer Counts<T>(Column<T> values)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(values);
        return new(new CountData<T>(values));
    }

    /// <summary>Counts the values in each bin, and draws a bar over each one. Copies the values, and none can be missing.</summary>
    /// <inheritdoc cref="Histogram{T}(Column{T}, Bins, HistogramScale, MissingValues)"/>
    public static Layer Histogram<T>(T[] values, Bins bins, HistogramScale scale)
        where T : notnull
    {
        return Histogram(values, bins, scale, MissingValues.Reject);
    }

    /// <summary>Counts the values in each bin, and draws a bar over each one. Copies the values.</summary>
    /// <inheritdoc cref="Histogram{T}(Column{T}, Bins, HistogramScale, MissingValues)"/>
    public static Layer Histogram<T>(T[] values, Bins bins, HistogramScale scale, MissingValues missing)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(values);
        return Histogram(Column.Copy(values), bins, scale, missing);
    }

    /// <summary>Counts the values in each bin, and draws a bar over each one. No value can be missing.</summary>
    /// <inheritdoc cref="Histogram{T}(Column{T}, Bins, HistogramScale, MissingValues)"/>
    public static Layer Histogram<T>(Column<T> values, Bins bins, HistogramScale scale)
        where T : notnull
    {
        return Histogram(values, bins, scale, MissingValues.Reject);
    }

    /// <summary>Counts the values in each bin, and draws a bar over each one.</summary>
    /// <remarks>
    /// A bin includes its left edge, and the last one also includes its right edge. Values and edges are compared without rounding,
    /// even when they have different types. Values outside the edges are in no bar and in no density. The
    /// <see cref="PreparedTable"/> of the layer says how many there are. It does not count missing values among them.
    /// <see cref="Figure.Prepare"/> reports each infinite value.
    /// </remarks>
    /// <typeparam name="T">The type of the values.</typeparam>
    /// <param name="values">The values to count.</param>
    /// <param name="bins">The edges of the bins.</param>
    /// <param name="scale">What the height of a bar means.</param>
    /// <param name="missing">What to do with a missing value.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="scale"/> or <paramref name="missing"/> is not a named value.</exception>
    public static Layer Histogram<T>(Column<T> values, Bins bins, HistogramScale scale, MissingValues missing)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(bins);
        if (!Enum.IsDefined(scale))
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "Choose a count or a density.");
        }

        return Enum.IsDefined(missing)
            ? new(new HistogramData<T>(values, bins, scale, missing))
            : throw new ArgumentOutOfRangeException(nameof(missing), missing, "Choose to reject or to omit missing values.");
    }

    /// <summary>Fills a rectangle for each row. The rectangles of a layer are one shape, so two that meet show no line between them.</summary>
    /// <remarks>Both axes must be linear. <see cref="Figure.Prepare"/> reports a row whose left is above its right, or whose bottom
    /// is above its top.</remarks>
    /// <typeparam name="TX">The type of the horizontal limits.</typeparam>
    /// <typeparam name="TY">The type of the vertical limits.</typeparam>
    /// <exception cref="ArgumentNullException">A column is null.</exception>
    /// <exception cref="ArgumentException">The columns have different lengths.</exception>
    public static Layer Rectangles<TX, TY>(Column<TX> left, Column<TX> right, Column<TY> bottom, Column<TY> top)
        where TX : notnull
        where TY : notnull
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        ArgumentNullException.ThrowIfNull(bottom);
        ArgumentNullException.ThrowIfNull(top);
        CheckLength(left, right, "left", "right", nameof(right));
        CheckLength(left, bottom, "left", "bottom", nameof(bottom));
        CheckLength(left, top, "left", "top", nameof(top));
        return new(new RectangleData<TX, TY>(left, right, bottom, top));
    }

    /// <summary>Draws a vertical line across the whole panel. The limits of the horizontal axis include its value.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">Where the line crosses the horizontal axis.</param>
    /// <exception cref="ArgumentException"><paramref name="value"/> is missing or infinite.</exception>
    public static Layer RuleX<T>(T value)
        where T : INumber<T>
    {
        return Rule(value, isVertical: true);
    }

    /// <summary>Draws a level line across the whole panel. The limits of the vertical axis include its value.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">Where the line crosses the vertical axis.</param>
    /// <exception cref="ArgumentException"><paramref name="value"/> is missing or infinite.</exception>
    public static Layer RuleY<T>(T value)
        where T : INumber<T>
    {
        return Rule(value, isVertical: false);
    }

    private static Layer Rule<T>(T value, bool isVertical)
        where T : INumber<T>
    {
        ArgumentNullException.ThrowIfNull(value);
        return T.IsFinite(value)
            ? new(new RuleData<T>(value, isVertical))
            : throw new ArgumentException("A rule needs a finite value.", nameof(value));
    }

    private static void CheckLength<T1, T2>(
        Column<T1> first, Column<T2> second, string firstName, string secondName, string parameter)
        where T1 : notnull
        where T2 : notnull
    {
        if (first.Values.Length != second.Values.Length)
        {
            throw new ArgumentException(
                $"The columns need the same length, but {firstName} has {first.Values.Length} values and {secondName} has {second.Values.Length}.",
                parameter);
        }
    }

    private static Layer Pair<TX, TY>(MarkKind kind, Column<TX> x, Column<TY> y)
        where TX : notnull
        where TY : notnull
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        CheckLength(x, y, "x", "y", nameof(y));
        return new(new PairData<TX, TY>(kind, x, y));
    }
}
