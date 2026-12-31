// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A deletion or indicator refit, or a one-step approximation. Changes are new values minus old values.</summary>
public sealed class CellChange
{
    private readonly double[] _parameters;
    private readonly double[] _means;
    private readonly TableFit _fit;

    internal CellChange(TableFit fit, string? reason, double[] parameters, double[] means, ChiSquaredTestResult? test = null) =>
        (_fit, Ineligibility, _parameters, _means, OutlierTest) = (fit, reason, parameters, means, test);

    /// <summary>Gets the reason for a declined request, or null on success.</summary>
    public string? Ineligibility { get; }

    /// <summary>Gets changes of the independent coefficients in Poisson design order, excluding any added indicator.
    /// Empty if unavailable.</summary>
    public ReadOnlySpan<double> ParameterChanges => _parameters;

    /// <summary>Gets changes of fitted counts in full order, including the prediction at a deleted row.
    /// Empty if unavailable.</summary>
    public ReadOnlySpan<double> FittedChanges => _means;

    /// <summary>Gets the likelihood ratio test for the added indicator, otherwise null.</summary>
    public ChiSquaredTestResult? OutlierTest { get; }

    /// <summary>Evaluates coefficient changes for each estimable contrast row on the original table basis.</summary>
    /// <exception cref="ArgumentException">The schema is wrong or a row is unidentified.</exception>
    /// <exception cref="InvalidOperationException">No changes are available.</exception>
    public double[] ContrastChanges(Contrast contrast)
    {
        ArgumentNullException.ThrowIfNull(contrast);
        if (Ineligibility is not null)
            throw new InvalidOperationException(Ineligibility);
        var projected = _fit.Basis.Project(contrast, nameof(contrast));
        var result = new double[contrast.RowCount];
        for (var i = 0; i < result.Length; i++)
        {
            for (var j = 0; j < _parameters.Length; j++)
                result[i] += projected[i * _parameters.Length + j] * _parameters[j];
        }

        return result;
    }
}
