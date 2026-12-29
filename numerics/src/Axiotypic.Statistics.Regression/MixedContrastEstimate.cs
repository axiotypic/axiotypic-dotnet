// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Population contrasts, their joint covariance and one small-sample test per row.</summary>
/// <remarks>
/// Use the indexer to test each row separately. For a single test of all the rows together, form a
/// hypothesis with the desired targets and call <see cref="MixedModelFit.WaldTest"/>.
/// </remarks>
public sealed class MixedContrastEstimate
{
    private readonly double[] _values;
    private readonly double[] _rows;
    private readonly double[] _covariance;
    private readonly CoefficientFactor _factor;
    private readonly SatterthwaiteSummary _inference;

    internal MixedContrastEstimate(Contrast contrast, MixedModelFit fit, SatterthwaiteSummary inference)
    {
        Contrast = contrast;
        _inference = inference;
        _factor = fit.CoefficientFactor;
        _values = contrast.Evaluate(fit.Coefficients);
        _rows = _factor.GetRows(contrast);
        _covariance = CoefficientFactor.GetCovariance(_rows, _values.Length);
        if (!VectorKernels.AllFinite(_covariance))
        {
            throw new OverflowException("Contrast covariance overflowed.");
        }
    }

    /// <summary>Gets the labeled combinations in row order, with weights in population schema order.</summary>
    public Contrast Contrast { get; }
    /// <summary>Gets the population estimates on the linear predictor scale.</summary>
    public ReadOnlySpan<double> Values => _values;
    /// <summary>Gets the row-by-row covariance at the fitted variance components.</summary>
    public ReadOnlyTensorSpan<double> Covariance => new(_covariance, [_values.Length, _values.Length]);
    /// <summary>Tests one contrast against zero using its own degrees of freedom.</summary>
    /// <exception cref="InvalidOperationException">The test has fewer than 0.01 degrees of freedom.</exception>
    public SatterthwaiteTTest this[int row] => Test(row, 0, nameof(row));

    internal SatterthwaiteTTest Test(int row, double target, string parameter)
    {
        var weights = Contrast.RowSpan(row);
        var variance = Covariance[row, row];
        var df = SatterthwaiteSummary.CheckDegreesOfFreedom(_inference.DegreesOfFreedom(weights, variance, parameter));
        var error = Math.Sqrt(variance);
        var t = (_values[row] - target) / error;
        return new(_values[row], error, t, df, 2 * new StudentTDistribution(df).UpperProbability(Math.Abs(t)));
    }

    internal SatterthwaiteFTest Joint(ReadOnlySpan<double> target, string parameter)
    {
        var n = Contrast.RowCount;
        if (n == 1)
        {
            var test = Test(0, target[0], parameter);
            return new(test.Statistic * test.Statistic, 1, test.DegreesOfFreedom, test.PValue);
        }

        // This refuses dependent restrictions.
        var f = _factor.WaldStatistic(Contrast.EqualTo(target)) / n;

        // The left singular vectors of L B are the eigenvectors of L V Lᵀ. They rotate the restrictions to uncorrelated
        // ones, and each of those has degrees of freedom of its own.
        var p = Contrast.ColumnCount;
        var decomposition = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(_rows, [n, p]));
        var errors = decomposition.SingularValues;
        var vectors = decomposition.CopyU();
        var weights = new double[p];
        var degrees = new double[n];
        for (var k = 0; k < n; k++)
        {
            Array.Clear(weights);
            for (var i = 0; i < n; i++)
            {
                var entry = vectors[i * n + k];
                var row = Contrast.RowSpan(i);
                for (var j = 0; j < row.Length; j++)
                {
                    weights[j] += entry * row[j];
                }
            }

            degrees[k] = _inference.DegreesOfFreedom(weights, errors[k] * errors[k], parameter);
        }

        var df = SatterthwaiteSummary.CheckDegreesOfFreedom(SatterthwaiteSummary.JointDegreesOfFreedom(degrees));
        return new(f, n, df, new FDistribution(n, df).UpperProbability(f));
    }
}
