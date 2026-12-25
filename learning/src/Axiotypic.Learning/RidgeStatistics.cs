// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using System.Runtime.ExceptionServices;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

// Exact sufficient statistics for a ridge fit. A new query can expose
// cancellation after training, so the model keeps the upper triangle
// until all slopes are solved exactly. No input rows are retained.
internal sealed class RidgeStatistics
{
    // About 0.1 ms of products. Starting workers takes a noticeable part of a shorter calculation.
    private const long ParallelWork = 1 << 17;

    private readonly ExactProductSum[][] _matrix;

    internal RidgeStatistics(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets, double penalty,
        bool penalizeIntercept, RidgeColumns groups, int workers, CancellationToken cancellationToken)
    {
        Groups = groups;
        Sums = new ExactProductSum[groups.Count];
        Crosses = new ExactProductSum[groups.Count];
        SumY = ExactDotProduct.Sum(targets, cancellationToken);

        var n = targets.Length;
        Observations = n;
        (Weight, Regularization) = Weigh(n, penalty, penalizeIntercept, groups);
        _matrix = [];
        if (groups.Count == 0)
        {
            return;
        }

        // Read each representative once, with the targets in the last column.
        // Only form the Gram matrix if the optimum has a varying effect.
        using var columns = new ExactColumns(n, checked(groups.Count + 1));
        columns.Set(groups.Count, targets);
        var scratch = ArrayPool<double>.Shared.Rent(n);
        try
        {
            var constant = true;
            for (var j = 0; j < groups.Count; j++)
            {
                var x = DenseData.ReadColumn(features, groups.Representative(j), scratch.AsSpan(0, n));
                columns.Set(j, x);
                Sums[j] = ExactDotProduct.Sum(x, cancellationToken);
                Shifted |= Sums[j].MagnitudeExponent != int.MinValue;
                Crosses[j] = Cross(j, columns.Dot(j, groups.Count, cancellationToken), SumY);
                constant &= Crosses[j].MagnitudeExponent == int.MinValue;
            }

            if (constant)
            {
                return;
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(scratch);
        }

        if ((long)n * groups.Count * groups.Count < ParallelWork)
        {
            workers = 1;
        }

        _matrix = Multiply(columns, groups.Count, workers, cancellationToken);
    }

    // The upper triangle of the products of the first columns. They are exact, so the number of workers cannot change
    // them.
    internal static ExactProductSum[][] Multiply(ExactColumns columns, int count, int workers,
        CancellationToken cancellationToken)
    {
        var matrix = new ExactProductSum[count][];
        if (workers == 1)
        {
            for (var i = 0; i < count; i++)
            {
                FillRow(i);
            }

            return matrix;
        }

        try
        {
            // A row from the start and one from the end hold the same number of products in every pair.
            var options = new ParallelOptions { MaxDegreeOfParallelism = workers, CancellationToken = cancellationToken };
            Parallel.For(0, (count + 1) / 2, options, i =>
            {
                FillRow(i);
                if (count - 1 - i > i)
                {
                    FillRow(count - 1 - i);
                }
            });
        }
        catch (AggregateException error)
        {
            // Report what one worker would.
            ExceptionDispatchInfo.Throw(error.InnerExceptions[0]);
        }

        return matrix;

        void FillRow(int i)
        {
            var row = matrix[i] = new ExactProductSum[count - i];
            for (var j = i; j < count; j++)
            {
                row[j - i] = columns.Dot(i, j, cancellationToken);
            }
        }
    }

    // Restores saved statistics. The caller has checked their sizes and ranges.
    internal RidgeStatistics(int observations, double penalty, bool penalizeIntercept, RidgeColumns groups,
        ExactProductSum sumY, ExactProductSum[] sums, ExactProductSum[] crosses, ExactProductSum[][] products)
    {
        Observations = observations;
        (Weight, Regularization) = Weigh(observations, penalty, penalizeIntercept, groups);
        Groups = groups;
        SumY = sumY;
        Sums = sums;
        Crosses = crosses;
        Shifted = Array.Exists(sums, sum => sum.MagnitudeExponent != int.MinValue);
        IsRestored = true;
        _matrix = products;
    }

    // Whether these statistics come from a file, which can hold sums that no training rows have.
    internal bool IsRestored { get; }
    internal int Observations { get; }
    internal RidgeColumns Groups { get; }
    internal ExactProductSum[] Sums { get; }
    internal ExactProductSum[] Crosses { get; }
    internal ExactProductSum SumY { get; }
    internal ExactProductSum Weight { get; }
    internal ExactProductSum Regularization { get; }
    internal bool Shifted { get; }
    internal bool IsConstant => _matrix.Length == 0;

    // Row i starts at column i and holds the sums of products of two columns.
    internal ReadOnlySpan<ExactProductSum[]> Products => _matrix;

    // Keep the raw products compact until a solve actually needs them.
    internal ExactProductSum Cross(int i, int j) =>
        Cross(i, i <= j ? _matrix[i][j - i] : _matrix[j][i - j], Sums[j]);

    private static (ExactProductSum Weight, ExactProductSum Regularization) Weigh(int observations, double penalty,
        bool penalizeIntercept, RidgeColumns groups)
    {
        var weight = groups.ConstantNormSquared;
        weight.Multiply(observations);
        if (penalizeIntercept)
        {
            weight.AddProduct(penalty, 1);
        }

        var regularization = weight;
        regularization.Multiply(penalty);
        return (weight, regularization);
    }

    // Eliminate the intercept with C(x,z) = W Σxz − D (Σx)(Σz).
    private ExactProductSum Cross(int first, ExactProductSum product, ExactProductSum sum)
    {
        product.Multiply(Weight);
        sum.Multiply(Groups.ConstantNormSquared);
        sum.Multiply(Sums[first]);
        sum.Multiply(-1);
        product.Add(sum);
        return product;
    }
}
