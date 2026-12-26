// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Modeling;
using Axiotypic.Numerics.Distributions;

namespace Axiotypic.Numerics.Regression;

/// <summary>A test of nested binomial or Poisson models using the asymptotic chi-squared distribution.</summary>
public readonly record struct LikelihoodRatioTest(double Statistic, int DegreesOfFreedom, double PValue)
{
    /// <summary>Compares a strict reduction against a full fit on the same observations and offsets.</summary>
    public static LikelihoodRatioTest Compare(RegressionFit reduced, RegressionFit full)
    {
        ArgumentNullException.ThrowIfNull(reduced);
        ArgumentNullException.ThrowIfNull(full);
        if (reduced is not CountFit || full is not CountFit)
        {
            throw new ArgumentException("Supply two fits from the same count family. Use CompareNested for the Gaussian F test.");
        }

        var df = full.CheckNested(reduced);
        var difference = reduced.Deviance - full.Deviance;
        if (difference < -1e-12 * Math.Max(1, reduced.Deviance))
        {
            throw new InvalidOperationException("The larger model has a worse fit. Check the numerical convergence.");
        }

        var statistic = Math.Max(0, difference);
        return new(statistic, df, new ChiSquaredDistribution(df).UpperProbability(statistic));
    }
}

/// <summary>Rao's efficient score test of additional terms with an asymptotic chi-squared reference.</summary>
public readonly record struct ScoreTest(double Statistic, int DegreesOfFreedom, double PValue)
{
    /// <summary>Tests the omitted columns at the reduced maximum without fitting the larger model.</summary>
    public static ScoreTest Compare(RegressionFit reduced, RegressionSpec full)
    {
        ArgumentNullException.ThrowIfNull(reduced);
        ArgumentNullException.ThrowIfNull(full);
        if (reduced is not CountFit fit || full.Missing.Count != 0)
        {
            throw new ArgumentException("Use a complete binomial or Poisson specification and its reduced fit.");
        }

        var score = new CountScore(fit, full);
        var statistic = score.Evaluate();
        var df = score.DegreesOfFreedom;
        return new(statistic, df, new ChiSquaredDistribution(df).UpperProbability(statistic));
    }
}

// Permuting observations with the same null model row leaves the restricted fit and
// information matrix invariant. Factorize once and permute the score contributions.
internal sealed class CountScore
{
    private readonly CountFit _fit;
    private readonly double[] _design;
    private readonly double[] _vt;
    private readonly double[] _singularValues;

    internal int DegreesOfFreedom { get; }

    internal CountScore(CountFit fit, RegressionSpec full)
    {
        _fit = fit;
        var n = full.Design.RowCount;
        var p = full.Design.ColumnCount;
        DegreesOfFreedom = RegressionFit.CheckNested(fit, full, p);
        if (p > n)
        {
            throw new ArgumentException("The full design must have independent columns.", nameof(full));
        }

        // At the restricted maximum the retained coefficients have zero score.
        // With sqrt(W) X = U S Vᵀ, the efficient quadratic form is ||S⁻¹ Vᵀ Xᵀ(y − μ)||².
        var matrix = new double[checked(n * p)];
        _design = new double[matrix.Length];
        var rows = fit.Rows;
        for (var j = 0; j < p; j++)
        {
            var min = double.PositiveInfinity;
            var max = double.NegativeInfinity;
            for (var i = 0; i < n; i++)
            {
                min = Math.Min(min, full.Design[i, j]);
                max = Math.Max(max, full.Design[i, j]);
            }

            // With an intercept we can remove a common offset before division rounds away
            // differences between rows. The point nearest zero also avoids overflow for mixed signs.
            var origin = j > 0 && full.Design.Schema.Terms[0].Kind == TermKind.Intercept
                ? Math.Clamp(0d, min, max) : 0;
            var scale = Math.Max(Math.Abs(min - origin), Math.Abs(max - origin));
            for (var i = 0; i < n && scale != 0; i++)
            {
                var x = (full.Design[i, j] - origin) / scale;
                matrix[i * p + j] = x * rows[i].RootWeight;
                _design[i * p + j] = x;
            }
        }

        var svd = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(matrix, [n, p]));
        if (svd.Rank != p)
        {
            throw new ArgumentException("The full weighted design is rank deficient.", nameof(full));
        }

        _vt = svd.CopyVT();
        _singularValues = svd.SingularValues.ToArray();
    }

    internal double Evaluate(int[]? order = null)
    {
        var p = _singularValues.Length;
        var rows = _fit.Rows;
        var score = new double[p];
        for (var i = 0; i < rows.Length; i++)
        {
            var residual = rows[order is null ? i : order[i]].Score;
            for (var j = 0; j < p; j++)
            {
                score[j] = Math.FusedMultiplyAdd(_design[i * p + j], residual, score[j]);
            }
        }

        var statistic = 0.0;
        for (var j = 0; j < p; j++)
        {
            var z = TensorPrimitives.Dot<double>(_vt.AsSpan(j * p, p), score) / _singularValues[j];
            statistic = Math.FusedMultiplyAdd(z, z, statistic);
        }

        return statistic;
    }
}
