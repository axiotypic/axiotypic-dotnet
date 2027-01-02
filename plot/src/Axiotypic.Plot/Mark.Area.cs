// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

public static partial class Mark
{
    /// <summary>Fills between the curve and a horizontal baseline. Values can cross the baseline.</summary>
    /// <remarks>Copies the arrays. Complete x values must increase, even across gaps. An incomplete pair breaks the curve.</remarks>
    /// <exception cref="ArgumentNullException">An array is null.</exception>
    /// <exception cref="ArgumentException">The two columns have different lengths, or the baseline is not a supported finite number.</exception>
    public static Layer Area<TX, TY>(TX[] x, TY[] y, TY baseline)
        where TX : notnull
        where TY : notnull
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Area(Column.Copy(x), Column.Copy(y), baseline);
    }

    /// <summary>Fills between the curve and a horizontal baseline. Values can cross the baseline.</summary>
    /// <remarks>Complete x values must increase, even across gaps. An incomplete pair breaks the curve.</remarks>
    /// <exception cref="ArgumentNullException">A column is null.</exception>
    /// <exception cref="ArgumentException">The two columns have different lengths, or the baseline is not a supported finite number.</exception>
    public static Layer Area<TX, TY>(Column<TX> x, Column<TY> y, TY baseline)
        where TX : notnull
        where TY : notnull
    {
        CheckPair(x, y);
        if (NumberReader.Find<TY>()?.IsFinite(baseline) != true)
        {
            throw new ArgumentException("Supply a finite numeric baseline.", nameof(baseline));
        }

        return new(new AreaData<TX, TY>(x, y, baseline));
    }
}

internal sealed record AreaData<TX, TY>(Column<TX> X, Column<TY> Y, TY Baseline) : MarkData
    where TX : notnull
    where TY : notnull
{
    public override LayerKind LayerKind => LayerKind.Area;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel) => panel.Area(layer, this);
}
