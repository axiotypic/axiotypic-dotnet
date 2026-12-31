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
    private readonly double[] _added;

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

        // With sqrt(W) X = U S Vᵀ, the score in orthonormal coordinates is S⁻¹ Vᵀ Xᵀ(y − μ).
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
            var origin = j > 0 && fit.Schema.Terms[0].Kind == TermKind.Intercept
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

        // The score of the retained terms need not vanish at a finite stopping tolerance.
        // Their directions are the corresponding columns of S Vᵀ. The other columns of
        // S⁻¹ Vᵀ span the orthogonal complement, since V S S⁻¹ Vᵀ = I. Project onto that
        // space for the efficient score (Smyth, 2003, section 2, https://doi.org/10.1214/lnms/1215091138).
        var directions = new double[DegreesOfFreedom * p];
        var added = 0;
        for (var j = 0; j < p; j++)
        {
            if (fit.Specification.FullColumnIndices.Contains(full.FullColumnIndices[j]))
            {
                continue;
            }

            for (var k = 0; k < p; k++)
            {
                // A common scale avoids overflowing the reciprocal of a tiny singular value.
                directions[added * p + k] = _vt[k * p + j] * (_singularValues[^1] / _singularValues[k]);
            }

            added++;
        }

        _added = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(directions, [DegreesOfFreedom, p])).CopyVT();
    }

    internal int WorkspaceLength => 2 * _singularValues.Length;

    internal double Evaluate() => Evaluate(null, new double[WorkspaceLength]);

    internal double Evaluate(int[]? order, double[] workspace)
    {
        var p = _singularValues.Length;
        var rows = _fit.Rows;
        var score = workspace.AsSpan(0, p);
        score.Clear();
        for (var i = 0; i < rows.Length; i++)
        {
            var residual = rows[order is null ? i : order[i]].Score;
            for (var j = 0; j < p; j++)
            {
                score[j] = Math.FusedMultiplyAdd(_design[i * p + j], residual, score[j]);
            }
        }

        var standardized = workspace.AsSpan(p);
        for (var j = 0; j < p; j++)
        {
            standardized[j] = PinnedPrimitives.Dot<double>(_vt.AsSpan(j * p, p), score) / _singularValues[j];
        }

        var statistic = 0.0;
        for (var j = 0; j < DegreesOfFreedom; j++)
        {
            var z = PinnedPrimitives.Dot<double>(_added.AsSpan(j * p, p), standardized);
            statistic = Math.FusedMultiplyAdd(z, z, statistic);
        }

        // A projection of only rounding error must tie the restricted model.
        var limit = RegressionFit.GetRoundingLimit(1, p) * RobustInference.Length(standardized);
        return double.IsFinite(limit) && Math.Sqrt(statistic) <= limit ? 0 : statistic;
    }
}
