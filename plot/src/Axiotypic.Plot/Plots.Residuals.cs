// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Plot;

public static partial class Plots
{
    /// <summary>Plots the solver's residuals against fitted values with a reference at zero.</summary>
    /// <exception cref="ArgumentNullException">The fit is null.</exception>
    public static Panel Residuals(LeastSquaresResult fit)
    {
        ArgumentNullException.ThrowIfNull(fit);
        return Residuals(fit.FittedValues, fit.Residuals);
    }

    /// <summary>Plots the supplied residuals against fitted values. Adds a zero rule if any pair is complete.</summary>
    /// <remarks>Read the point table with the key <c>residuals</c>. A NaN in either coordinate omits the pair.</remarks>
    /// <exception cref="ArgumentException">The lengths differ.</exception>
    public static Panel Residuals(ReadOnlySpan<double> fitted, ReadOnlySpan<double> residuals)
    {
        var points = Mark.Residuals(fitted, residuals).WithKey("residuals");
        var hasPair = false;
        for (var i = 0; i < fitted.Length; i++)
        {
            if (!double.IsNaN(fitted[i]) && !double.IsNaN(residuals[i]))
            {
                hasPair = true;
                break;
            }
        }

        var panel = hasPair
            ? Panel.Create(Mark.RuleY(0).WithKey("zero").WithOpacity(0.5), points)
            : Panel.Create(points);
        return panel.WithX(Axis.Linear().WithTitle("Fitted value")).WithY(Axis.Linear().WithTitle("Residual"));
    }
}
