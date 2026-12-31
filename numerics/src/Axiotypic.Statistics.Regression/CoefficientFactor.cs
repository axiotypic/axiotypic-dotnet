// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Coefficient estimates with a square matrix B, for which B Bᵀ is their covariance V.</summary>
/// <remarks>
/// The terms of a contrast row l can cancel. Rounding in the row l B is relative to the size of its terms, but rounding in
/// the variance l V lᵀ is relative to the square of that size. So calculate errors and tests from l B.
/// </remarks>
/// <param name="coefficients">The estimates in schema order.</param>
/// <param name="factor">The matrix B, with one row for each coefficient.</param>
internal sealed class CoefficientFactor(CoefficientVector coefficients, ReadOnlyMemory<double> factor)
{
    internal int Rank => coefficients.Length;

    /// <summary>Estimates a linear function and writes its row of L B, whose length is its standard error.</summary>
    internal double EstimateRow(ReadOnlySpan<double> weights, Span<double> row)
    {
        GetRow(weights, row);
        var estimate = PinnedPrimitives.Dot(weights, coefficients.AsReadOnlySpan());
        return double.IsFinite(estimate) ? estimate : throw new OverflowException("Contrast estimate overflowed.");
    }

    /// <summary>Writes the row of L B for one row of L.</summary>
    internal void GetRow(ReadOnlySpan<double> weights, Span<double> row)
    {
        var root = factor.Span;
        var p = Rank;
        row.Clear();
        for (var i = 0; i < p; i++)
        {
            for (var j = 0; j < p; j++)
            {
                row[j] = Math.FusedMultiplyAdd(weights[i], root[i * p + j], row[j]);
            }
        }
    }

    /// <summary>Gets L B by rows.</summary>
    internal double[] GetRows(Contrast contrast)
    {
        var rows = new double[checked(contrast.RowCount * Rank)];
        for (var i = 0; i < contrast.RowCount; i++)
        {
            GetRow(contrast.RowSpan(i), rows.AsSpan(i * Rank, Rank));
        }

        return rows;
    }

    /// <summary>Gets an orthonormal basis for the rows of L B, one vector in each row.</summary>
    /// <exception cref="ArgumentException">The rows of L B are dependent.</exception>
    /// <exception cref="InvalidOperationException">The standard error of a single row is zero, apart from rounding.</exception>
    internal double[] GetRowSpace(Contrast contrast, string parameter)
    {
        // The size of a row does not change what the rows span.
        var count = contrast.RowCount;
        var sizes = new Scaled[count];
        MeasureTerms(contrast, [], sizes);
        var rows = GetRows(contrast);
        for (var i = 0; i < rows.Length; i++)
        {
            var size = sizes[i / Rank].Normalize();
            rows[i] = size.Value == 0 ? 0 : new Scaled(rows[i], 0).Ratio(size);
        }

        // The decomposition completes the basis with an arbitrary vector for each singular value of zero.
        var decomposition = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(rows, [count, Rank]));
        if (!(decomposition.SingularValues[^1] > RegressionFit.GetRoundingLimit(count, Rank)))
        {
            throw count > 1 ? RegressionFit.DependentRows(parameter)
                : new InvalidOperationException("The contrast variance is not estimable.");
        }

        return decomposition.CopyVT();
    }

    /// <summary>Gets the products of all pairs of rows, which are L V Lᵀ for the rows of L B.</summary>
    internal static double[] GetCovariance(ReadOnlySpan<double> rows, int count)
    {
        var width = rows.Length / count;
        var covariance = new double[checked(count * count)];
        for (var i = 0; i < count; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                covariance[i * count + j] = covariance[j * count + i] =
                    PinnedPrimitives.Dot(rows.Slice(i * width, width), rows.Slice(j * width, width));
            }
        }

        return covariance;
    }

    /// <summary>Measures the terms that <see cref="EstimateRow"/> adds, as <see cref="RegressionFit.MeasureTerms"/> does.</summary>
    internal void MeasureTerms(Contrast contrast, ReadOnlySpan<double> scales, Span<Scaled> sizes)
    {
        var p = Rank;
        var lengths = new Scaled[p];
        for (var j = 0; j < p; j++)
        {
            lengths[j] = RegressionFit.GetLength(factor.Span.Slice(j * p, p), scales);
        }

        var weights = new Scaled[p];
        for (var i = 0; i < sizes.Length; i++)
        {
            var row = contrast.RowSpan(i);
            for (var j = 0; j < p; j++)
            {
                weights[j] = new Scaled(row[j], 0);
            }

            sizes[i] = Scaled.SumOfMagnitudes(weights, lengths);
        }
    }

    /// <summary>Gets the Wald sum of squares.</summary>
    /// <exception cref="ArgumentException">The restrictions are dependent, or an error is zero or not finite.</exception>
    internal double WaldStatistic(LinearHypothesis hypothesis)
    {
        // For one row, RegressionFit.WaldStatistic divides by the standard error itself only if it gets no size.
        Scaled[] sizes = [];
        if (hypothesis.Contrast.RowCount > 1)
        {
            sizes = new Scaled[hypothesis.Contrast.RowCount];
            MeasureTerms(hypothesis.Contrast, [], sizes);
        }

        return RegressionFit.WaldStatistic(hypothesis, Rank, EstimateRow, sizes);
    }
}
