// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Plot;

public static partial class Mark
{
    /// <summary>Copies the categories and heights of bars that start at zero. Repeated categories fail preparation.</summary>
    /// <exception cref="ArgumentException">The arrays have different lengths.</exception>
    public static Layer Bars<T, THeight>(T[] categories, THeight[] heights)
        where T : notnull
        where THeight : notnull
    {
        return Bars(Column.Copy(categories), Column.Copy(heights));
    }

    /// <summary>Draws a bar from zero for each complete row. Repeated categories fail preparation.</summary>
    /// <exception cref="ArgumentException">The columns have different lengths.</exception>
    public static Layer Bars<T, THeight>(Column<T> categories, Column<THeight> heights)
        where T : notnull
        where THeight : notnull
    {
        return Pair(MarkKind.Bars, categories, heights);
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
    public static Layer RuleX<T>(T value)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(new RuleData<T>(MarkKind.RuleX, value));
    }

    /// <summary>Draws a horizontal rule across the panel at a finite vertical coordinate.</summary>
    public static Layer RuleY<T>(T value)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(new RuleData<T>(MarkKind.RuleY, value));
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
        if (x0.Length != x1.Length || x0.Length != y0.Length || x0.Length != y1.Length)
        {
            throw new ArgumentException("Supply four coordinates for each rectangle.");
        }

        return new(new RectangleData<TX, TY>(Column.Copy(x0), Column.Copy(x1), Column.Copy(y0), Column.Copy(y1)));
    }

    private static void CheckMissing(MissingValues missing)
    {
        if (!Enum.IsDefined(missing))
        {
            throw new ArgumentOutOfRangeException(nameof(missing));
        }
    }
}

public static partial class Plots
{
    /// <summary>Copies a series and counts its categories. Missing rows fail preparation.</summary>
    public static Panel Counts<T>(IReadOnlySeries<T> values)
        where T : IEquatable<T>
    {
        return Panel.Create(Mark.Counts(values));
    }

    /// <summary>Copies categories and heights and draws a bar from zero for each complete row.</summary>
    public static Panel Bars<T, THeight>(T[] categories, THeight[] heights)
        where T : notnull
        where THeight : notnull
    {
        return Panel.Create(Mark.Bars(categories, heights));
    }
}

internal sealed record CountData<T>(Column<T> Values, MissingValues Missing) : MarkData
    where T : notnull
{
    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel) => panel.Counts(layer, this);
}

internal sealed record HistogramData<T>(Column<T> Values, Bins Bins, HistogramScale Scale, MissingValues Missing) : MarkData
    where T : notnull
{
    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel) => panel.Histogram(layer, this);
}

internal sealed record RuleData<T>(MarkKind Kind, T Value) : MarkData
    where T : notnull
{
    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel) => panel.Rule(layer, this);
}

internal sealed record RectangleData<TX, TY>(Column<TX> X0, Column<TX> X1, Column<TY> Y0, Column<TY> Y1) : MarkData
    where TX : notnull
    where TY : notnull
{
    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel) => panel.Rectangles(layer, this);
}
