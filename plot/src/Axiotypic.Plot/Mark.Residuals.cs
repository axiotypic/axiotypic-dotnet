// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Plot;

public static partial class Mark
{
    /// <summary>Draws residuals against fitted values, using the residuals that the solver computed.</summary>
    /// <exception cref="ArgumentNullException">The fit is null.</exception>
    public static Layer Residuals(LeastSquaresResult fit)
    {
        ArgumentNullException.ThrowIfNull(fit);
        return Residuals(fit.FittedValues, fit.Residuals);
    }

    /// <summary>Copies fitted values and signed residuals (observed minus fitted) in observation order.</summary>
    /// <remarks>A NaN in either coordinate omits the whole pair. Complete pairs must be finite.</remarks>
    /// <exception cref="ArgumentException">The lengths differ.</exception>
    public static Layer Residuals(ReadOnlySpan<double> fitted, ReadOnlySpan<double> residuals)
    {
        if (fitted.Length != residuals.Length)
        {
            throw new ArgumentException("Supply one residual per fitted value.", nameof(residuals));
        }

        return new(new ResidualData(Column.Copy(fitted), Column.Copy(residuals)));
    }
}

internal sealed record ResidualData(Column<double> Fitted, Column<double> Residuals) : MarkData
{
    public override LayerKind LayerKind => LayerKind.Residuals;

    public override bool SupportsMarker => true;

    public override PreparedLayer Prepare(Layer layer, PanelPreparation panel) => panel.Residuals(layer, this);
}
