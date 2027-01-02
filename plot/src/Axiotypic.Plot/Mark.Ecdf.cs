// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

public static partial class Mark
{
    /// <summary>Copies the observations for a right-continuous empirical cumulative distribution.</summary>
    /// <remarks>Equal observations give one jump. Missing values fail preparation.</remarks>
    public static Layer Ecdf<T>(T[] values)
        where T : notnull
    {
        return Ecdf(Column.Copy(values));
    }

    /// <summary>Draws the fraction of the sample at or below each value. An empty sample has no steps.</summary>
    /// <remarks>The prepared table gives the value, count and cumulative probability at each jump.</remarks>
    public static Layer Ecdf<T>(Column<T> values, MissingValues missing = MissingValues.Reject)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(values);
        CheckMissing(missing);
        return new(new EcdfData<T>(values, missing));
    }
}

internal sealed record EcdfData<T>(Column<T> Values, MissingValues Missing) : MarkData
    where T : notnull
{
    public override LayerKind LayerKind => LayerKind.Ecdf;

    public override bool SupportsStroke => true;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel)
    {
        return panel.Ecdf(layer, this);
    }
}
