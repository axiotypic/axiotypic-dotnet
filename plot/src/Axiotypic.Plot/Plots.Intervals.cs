// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Plot;

public static partial class Plots
{
    /// <inheritdoc cref="Mark.Counts{T}(T[])"/>
    public static Panel Counts<T>(T[] values)
        where T : notnull
    {
        return Panel.Create(Mark.Counts(values));
    }

    /// <inheritdoc cref="Mark.Counts{T}(Column{T}, MissingObservationHandling)"/>
    public static Panel Counts<T>(Column<T> values, MissingObservationHandling missing = MissingObservationHandling.Reject)
        where T : notnull
    {
        return Panel.Create(Mark.Counts(values, missing));
    }

    /// <summary>Copies a series and counts its categories. Missing rows fail preparation.</summary>
    public static Panel Counts<T>(IReadOnlySeries<T> values)
        where T : IEquatable<T>
    {
        return Panel.Create(Mark.Counts(values));
    }

    /// <summary>Copies categories and heights and draws a bar from zero for each complete row.</summary>
    /// <exception cref="ArgumentNullException">An array is null.</exception>
    /// <exception cref="ArgumentException">The arrays have different lengths.</exception>
    public static Panel Bars<T, THeight>(T[] categories, THeight[] heights)
        where T : notnull
        where THeight : notnull
    {
        return Panel.Create(Mark.Bars(categories, heights));
    }

    /// <inheritdoc cref="Mark.Bars{T, THeight}(Column{T}, Column{THeight})"/>
    public static Panel Bars<T, THeight>(Column<T> categories, Column<THeight> heights)
        where T : notnull
        where THeight : notnull
    {
        return Panel.Create(Mark.Bars(categories, heights));
    }

    /// <inheritdoc cref="Mark.Histogram{T}(T[], Bins, HistogramScale)"/>
    public static Panel Histogram<T>(T[] values, Bins bins, HistogramScale scale)
        where T : notnull
    {
        return Panel.Create(Mark.Histogram(values, bins, scale));
    }

    /// <inheritdoc cref="Mark.Histogram{T}(Column{T}, Bins, HistogramScale, MissingObservationHandling)"/>
    public static Panel Histogram<T>(
        Column<T> values, Bins bins, HistogramScale scale, MissingObservationHandling missing = MissingObservationHandling.Reject)
        where T : notnull
    {
        return Panel.Create(Mark.Histogram(values, bins, scale, missing));
    }
}
