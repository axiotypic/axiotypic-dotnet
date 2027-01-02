// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Plot;

public static partial class Mark
{
    /// <summary>Copies the sample for a Q–Q plot against a continuous distribution. Missing values fail preparation.</summary>
    public static Layer QqPlot<T>(T[] values, ContinuousDistribution distribution)
        where T : notnull
    {
        return QqPlot(Column.Copy(values), distribution);
    }

    /// <summary>Pairs each ordered observation on y with the theoretical quantile at its midpoint probability on x.</summary>
    /// <remarks>For zero-based rank i among n included observations the probability is (i + 0.5) / n. Ties keep input order.</remarks>
    public static Layer QqPlot<T>(Column<T> values, ContinuousDistribution distribution, MissingValues missing = MissingValues.Reject)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(distribution);
        CheckMissing(missing);
        return new(new QqPlotData<T>(values, distribution, missing));
    }
}

internal sealed record QqPlotData<T>(Column<T> Values, ContinuousDistribution Distribution, MissingValues Missing) : MarkData
    where T : notnull
{
    public override LayerKind LayerKind => LayerKind.QqPlot;

    public override bool SupportsMarker => true;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel) => panel.QqPlot(layer, this);
}
