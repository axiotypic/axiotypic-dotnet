// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Plot;

public static partial class Plots
{
    /// <inheritdoc cref="Mark.QqPlot{T}(T[], ContinuousDistribution)"/>
    public static Panel QqPlot<T>(T[] values, ContinuousDistribution distribution)
        where T : notnull
    {
        return Panel.Create(Mark.QqPlot(values, distribution));
    }

    /// <inheritdoc cref="Mark.QqPlot{T}(Column{T}, ContinuousDistribution, MissingValues)"/>
    public static Panel QqPlot<T>(Column<T> values, ContinuousDistribution distribution, MissingValues missing = MissingValues.Reject)
        where T : notnull
    {
        return Panel.Create(Mark.QqPlot(values, distribution, missing));
    }
}
