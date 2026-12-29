// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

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
        // It equals the form in section 2 of Smyth (2003), https://doi.org/10.1214/lnms/1215091138, which has only the
        // scores of the omitted coefficients.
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
            var z = PinnedPrimitives.Dot<double>(_vt.AsSpan(j * p, p), score) / _singularValues[j];
            statistic = Math.FusedMultiplyAdd(z, z, statistic);
        }

        return statistic;
    }
}
