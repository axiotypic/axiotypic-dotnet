// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

public static partial class Plots
{
    /// <summary>Copies the observations for a panel with one empirical cumulative distribution.</summary>
    public static Panel Ecdf<T>(T[] values)
        where T : notnull
    {
        return Panel.Create(Mark.Ecdf(values));
    }

    /// <summary>Makes a panel with the empirical cumulative distribution of a column.</summary>
    public static Panel Ecdf<T>(Column<T> values, MissingObservationHandling missing = MissingObservationHandling.Reject)
        where T : notnull
    {
        return Panel.Create(Mark.Ecdf(values, missing));
    }
}
