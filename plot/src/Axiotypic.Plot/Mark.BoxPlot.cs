// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

public static partial class Mark
{
    /// <summary>Copies a numeric sample for one vertical box plot. Missing values fail preparation.</summary>
    public static Layer BoxPlot<T>(T[] values)
        where T : notnull
    {
        return BoxPlot(Column.Copy(values));
    }

    /// <summary>Draws a box for a numeric sample. Missing values fail preparation.</summary>
    public static Layer BoxPlot<T>(Column<T> values)
        where T : notnull
    {
        return BoxPlot(values, MissingObservationHandling.Reject);
    }

    /// <summary>Draws one box with linear quartiles and whiskers to the last observations within 1.5 interquartile ranges.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The missing value policy is unknown.</exception>
    public static Layer BoxPlot<T>(Column<T> values, MissingObservationHandling missing)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(values);
        return BoxPlot(Column.Share<string>([.. Enumerable.Repeat("Sample", values.Values.Length)]), values, missing);
    }

    /// <summary>Copies numeric observations for a vertical box plot per category. Missing rows fail preparation.</summary>
    /// <exception cref="ArgumentNullException">An array is null.</exception>
    /// <exception cref="ArgumentException">The arrays have different lengths.</exception>
    public static Layer BoxPlot<TKey, T>(TKey[] categories, T[] values)
        where TKey : notnull
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(values);
        CheckSampleLengths(categories.Length, values.Length);
        return new(new BoxPlotData<TKey, T>(Column.Copy(categories), Column.Copy(values), MissingObservationHandling.Reject));
    }

    /// <summary>Draws a box per observed category, with linear quartiles and points beyond the whiskers.</summary>
    /// <remarks>A row needs both a category and a value. By default a missing row fails preparation.</remarks>
    /// <exception cref="ArgumentException">The columns have different lengths.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The missing value policy is unknown.</exception>
    public static Layer BoxPlot<TKey, T>(Column<TKey> categories, Column<T> values, MissingObservationHandling missing = MissingObservationHandling.Reject)
        where TKey : notnull
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(values);
        CheckMissing(missing);
        CheckSampleLengths(categories.Values.Length, values.Values.Length);
        return new(new BoxPlotData<TKey, T>(categories, values, missing));
    }

    private static void CheckSampleLengths(int categories, int values)
    {
        if (categories != values)
        {
            throw new ArgumentException("Give a category for every observation.", nameof(categories));
        }
    }
}

internal sealed record BoxPlotData<TKey, T>(Column<TKey> Categories, Column<T> Values, MissingObservationHandling Missing) : MarkData
    where TKey : notnull
    where T : notnull
{
    public override bool SupportsStroke => true;

    public override bool SupportsMarker => true;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel) => panel.BoxPlot(layer, this);
}
