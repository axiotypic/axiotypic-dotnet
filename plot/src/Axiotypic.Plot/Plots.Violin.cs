// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

public static partial class Plots
{
#pragma warning disable RS0026 // The types of the arguments separate these overloads, as in Mark.Violin.

    /// <inheritdoc cref="Mark.Violin{T}(T[], ViolinOptions?)"/>
    public static Panel Violin<T>(T[] values, ViolinOptions? options = null)
        where T : notnull
    {
        return Panel.Create(Mark.Violin(values, options));
    }

    /// <inheritdoc cref="Mark.Violin{T}(Column{T}, MissingObservationHandling, ViolinOptions?)"/>
    public static Panel Violin<T>(Column<T> values, MissingObservationHandling missing = MissingObservationHandling.Reject, ViolinOptions? options = null)
        where T : notnull
    {
        return Panel.Create(Mark.Violin(values, missing, options));
    }

    /// <inheritdoc cref="Mark.Violin{TKey, T}(TKey[], T[], ViolinOptions?)"/>
    public static Panel Violin<TKey, T>(TKey[] categories, T[] values, ViolinOptions? options = null)
        where TKey : notnull
        where T : notnull
    {
        return Panel.Create(Mark.Violin(categories, values, options));
    }

    /// <inheritdoc cref="Mark.Violin{TKey, T}(Column{TKey}, Column{T}, MissingObservationHandling, ViolinOptions?)"/>
    public static Panel Violin<TKey, T>(
        Column<TKey> categories, Column<T> values, MissingObservationHandling missing = MissingObservationHandling.Reject, ViolinOptions? options = null)
        where TKey : notnull
        where T : notnull
    {
        return Panel.Create(Mark.Violin(categories, values, missing, options));
    }

#pragma warning restore RS0026
}
