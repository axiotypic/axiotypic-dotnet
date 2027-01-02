// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

public static partial class Mark
{
    /// <summary>Joins successive observations with a step that changes at the chosen end of each interval.</summary>
    /// <remarks>Copies the arrays. Complete x values must increase, even across gaps. An incomplete pair breaks the curve.</remarks>
    /// <exception cref="ArgumentNullException">An array is null.</exception>
    /// <exception cref="ArgumentException">The two columns have different lengths.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The step position is unknown.</exception>
    public static Layer Step<TX, TY>(TX[] x, TY[] y, StepPosition position)
        where TX : notnull
        where TY : notnull
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Step(Column.Copy(x), Column.Copy(y), position);
    }

    /// <summary>Joins successive observations with a step that changes at the chosen end of each interval.</summary>
    /// <remarks>Complete x values must increase, even across gaps. An incomplete pair breaks the curve.</remarks>
    /// <exception cref="ArgumentNullException">A column is null.</exception>
    /// <exception cref="ArgumentException">The two columns have different lengths.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The step position is unknown.</exception>
    public static Layer Step<TX, TY>(Column<TX> x, Column<TY> y, StepPosition position)
        where TX : notnull
        where TY : notnull
    {
        CheckPair(x, y);
        if (!Enum.IsDefined(position))
        {
            throw new ArgumentOutOfRangeException(nameof(position), position, "Choose the start or end of each interval.");
        }

        return new(new StepData<TX, TY>(x, y, position));
    }
}

internal sealed record StepData<TX, TY>(Column<TX> X, Column<TY> Y, StepPosition Position) : MarkData
    where TX : notnull
    where TY : notnull
{
    public override LayerKind LayerKind => LayerKind.Step;

    public override bool SupportsStroke => true;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel) => panel.Step(layer, this);
}
