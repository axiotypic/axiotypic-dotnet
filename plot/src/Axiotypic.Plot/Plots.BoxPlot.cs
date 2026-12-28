// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

public static partial class Plots
{
    /// <inheritdoc cref="Mark.BoxPlot{T}(T[])"/>
    public static Panel BoxPlot<T>(T[] values)
        where T : notnull
    {
        return Panel.Create(Mark.BoxPlot(values));
    }

    /// <inheritdoc cref="Mark.BoxPlot{T}(Column{T})"/>
    public static Panel BoxPlot<T>(Column<T> values)
        where T : notnull
    {
        return Panel.Create(Mark.BoxPlot(values));
    }

    /// <inheritdoc cref="Mark.BoxPlot{T}(Column{T}, MissingValues)"/>
    public static Panel BoxPlot<T>(Column<T> values, MissingValues missing)
        where T : notnull
    {
        return Panel.Create(Mark.BoxPlot(values, missing));
    }

    /// <inheritdoc cref="Mark.BoxPlot{TKey, T}(TKey[], T[])"/>
    public static Panel BoxPlot<TKey, T>(TKey[] categories, T[] values)
        where TKey : notnull
        where T : notnull
    {
        return Panel.Create(Mark.BoxPlot(categories, values));
    }

    /// <inheritdoc cref="Mark.BoxPlot{TKey, T}(Column{TKey}, Column{T}, MissingValues)"/>
    public static Panel BoxPlot<TKey, T>(Column<TKey> categories, Column<T> values, MissingValues missing = MissingValues.Reject)
        where TKey : notnull
        where T : notnull
    {
        return Panel.Create(Mark.BoxPlot(categories, values, missing));
    }
}
