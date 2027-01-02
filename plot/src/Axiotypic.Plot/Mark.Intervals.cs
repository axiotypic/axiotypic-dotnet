// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Plot;

public static partial class Mark
{
    /// <summary>Copies categories and heights. Bars start at zero unless stacked. A category with two heights fails preparation.</summary>
    /// <exception cref="ArgumentNullException">An array is null.</exception>
    /// <exception cref="ArgumentException">The arrays have different lengths.</exception>
    public static Layer Bars<T, THeight>(T[] categories, THeight[] heights)
        where T : notnull
        where THeight : notnull
    {
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(heights);
        CheckBarLengths(categories.Length, heights.Length);
        return new(new PairData<T, THeight>(MarkKind.Bars, Column.Copy(categories), Column.Copy(heights)));
    }

    /// <summary>Draws a bar for each complete row. A category with two heights fails preparation.</summary>
    /// <exception cref="ArgumentNullException">A column is null.</exception>
    /// <exception cref="ArgumentException">The columns have different lengths.</exception>
    public static Layer Bars<T, THeight>(Column<T> categories, Column<THeight> heights)
        where T : notnull
        where THeight : notnull
    {
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(heights);
        CheckBarLengths(categories.Values.Length, heights.Values.Length);
        return new(new PairData<T, THeight>(MarkKind.Bars, categories, heights));
    }

    /// <summary>Copies the values and counts each distinct one, in order of first appearance. Missing values fail preparation.</summary>
    /// <remarks>To omit missing values or include unused categories, pass a column.</remarks>
    /// <exception cref="ArgumentNullException">The array is null.</exception>
    public static Layer Counts<T>(T[] values)
        where T : notnull
    {
        return Counts(Column.Copy(values));
    }

    /// <summary>Copies the series and counts each category, including unused levels. Missing rows fail preparation.</summary>
    public static Layer Counts<T>(IReadOnlySeries<T> values)
        where T : IEquatable<T>
    {
        return Counts(Column.FromSeries(values));
    }

    /// <summary>Counts each category. By default a missing value fails preparation.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The missing value policy is unknown.</exception>
    public static Layer Counts<T>(Column<T> values, MissingValues missing = MissingValues.Reject)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(values);
        CheckMissing(missing);
        return new(new CountData<T>(values, missing));
    }

    /// <summary>Copies the observations. Missing rows fail preparation.</summary>
    public static Layer Histogram(ReadOnlySpan<double> values, Bins bins, HistogramScale scale)
    {
        return Histogram(Column.Copy(values), bins, scale);
    }

    /// <summary>Copies the observations, preserving their type. Missing rows fail preparation.</summary>
    public static Layer Histogram<T>(T[] values, Bins bins, HistogramScale scale)
        where T : notnull
    {
        return Histogram(Column.Copy(values), bins, scale);
    }

    /// <summary>Groups numeric observations by exact edges. By default a missing value fails preparation.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The scale or the missing value policy is unknown.</exception>
    public static Layer Histogram<T>(
        Column<T> values, Bins bins, HistogramScale scale, MissingValues missing = MissingValues.Reject)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(bins);
        if (!Enum.IsDefined(scale))
        {
            throw new ArgumentOutOfRangeException(nameof(scale));
        }

        CheckMissing(missing);
        return new(new HistogramData<T>(values, bins, scale, missing));
    }

    /// <summary>Draws a vertical rule across the panel at a finite horizontal coordinate.</summary>
    /// <remarks>Without a title it is a solid line in the color of the axes, and not a series. With one it is a series.</remarks>
    public static Layer RuleX<T>(T value)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(new RuleData<T>(MarkKind.RuleX, Column.Share<T>([value])));
    }

    /// <summary>Draws a horizontal rule across the panel at a finite vertical coordinate.</summary>
    /// <remarks>Without a title it is a solid line in the color of the axes, and not a series. With one it is a series.</remarks>
    public static Layer RuleY<T>(T value)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(new RuleData<T>(MarkKind.RuleY, Column.Share<T>([value])));
    }

    /// <summary>Copies two opposite corners per row. Omits a rectangle if any coordinate is missing.</summary>
    /// <exception cref="ArgumentException">The four columns have different lengths.</exception>
    public static Layer Rectangles<TX, TY>(TX[] x0, TX[] x1, TY[] y0, TY[] y1)
        where TX : notnull
        where TY : notnull
    {
        ArgumentNullException.ThrowIfNull(x0);
        ArgumentNullException.ThrowIfNull(x1);
        ArgumentNullException.ThrowIfNull(y0);
        ArgumentNullException.ThrowIfNull(y1);
        CheckLength(x0.Length, x1.Length, nameof(x1));
        CheckLength(x0.Length, y0.Length, nameof(y0));
        CheckLength(x0.Length, y1.Length, nameof(y1));
        return new(new RectangleData<TX, TY>(Column.Copy(x0), Column.Copy(x1), Column.Copy(y0), Column.Copy(y1)));
    }

    private static void CheckBarLengths(int categories, int heights)
    {
        if (categories != heights)
        {
            throw new ArgumentException(
                $"Give one height per category. The number of categories is {categories} and the number of heights is {heights}.",
                nameof(heights));
        }
    }

    // Names the first column that differs from the first one.
    private static void CheckLength(int expected, int actual, string parameter)
    {
        if (actual != expected)
        {
            throw new ArgumentException($"Each column needs the same length. The first has {expected} values and this one has {actual}.", parameter);
        }
    }

    private static void CheckMissing(MissingValues missing)
    {
        if (!Enum.IsDefined(missing))
        {
            throw new ArgumentOutOfRangeException(nameof(missing));
        }
    }
}

internal sealed record CountData<T>(Column<T> Values, MissingValues Missing) : MarkData
    where T : notnull
{
    public override LayerKind LayerKind => LayerKind.Counts;

    public override bool IsCount => true;

    public override bool SupportsPattern => true;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel) => panel.Counts(layer, this);
}

internal sealed record HistogramData<T>(Column<T> Values, Bins Bins, HistogramScale Scale, MissingValues Missing) : MarkData
    where T : notnull
{
    public override LayerKind LayerKind => LayerKind.Histogram;

    public override bool IsCount => Scale == HistogramScale.Count;

    public override bool SupportsPattern => true;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel) => panel.Histogram(layer, this);
}

internal sealed record RuleData<T>(MarkKind Kind, Column<T> Coordinate) : MarkData
    where T : notnull
{
    public override LayerKind LayerKind => Kind == MarkKind.RuleX ? LayerKind.RuleX : LayerKind.RuleY;

    public override bool SupportsStroke => true;

    public override bool IsRule => true;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel) => panel.Rule(layer, this);
}

internal sealed record RectangleData<TX, TY>(Column<TX> X0, Column<TX> X1, Column<TY> Y0, Column<TY> Y1) : MarkData
    where TX : notnull
    where TY : notnull
{
    public override LayerKind LayerKind => LayerKind.Rectangles;

    public override bool SupportsPattern => true;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel) => panel.Rectangles(layer, this);
}
