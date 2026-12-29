// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using System.Runtime.ExceptionServices;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

// Exact sufficient statistics for a ridge fit. A new query can expose
// cancellation after training, so the model keeps the upper triangle
// until all slopes are solved exactly. No input rows are retained.
internal sealed class RidgeStatistics
{
    // About 0.1 ms of products. Starting workers takes a noticeable part of a shorter calculation.
    private const long ParallelWork = 1 << 17;

    private readonly ExactProductSum[][] _matrix;

    // Each row counts once if there are no weights. Otherwise every sum over the rows below has the factor w.
    internal RidgeStatistics(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        ReadOnlySpan<double> weights, double penalty, bool penalizeIntercept, RidgeColumns groups, int workers,
        CancellationToken cancellationToken)
    {
        Groups = groups;
        Sums = new ExactProductSum[groups.Count];
        Crosses = new ExactProductSum[groups.Count];
        SumY = weights.IsEmpty
            ? ExactDotProduct.Sum(targets, cancellationToken) : ExactDotProduct.Compute(weights, targets);

        var n = targets.Length;
        Observations = n;
        TotalWeight = weights.IsEmpty ? null : ExactDotProduct.Sum(weights, cancellationToken);
        (Weight, Regularization) = Weigh(TotalWeight ?? Count(n), penalty, penalizeIntercept, groups);
        _matrix = [];
        if (groups.Count == 0)
        {
            return;
        }

        if (!weights.IsEmpty)
        {
            _matrix = MultiplyWeighted(features, targets, weights, workers, cancellationToken);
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

    // Sets the sums and cross products, and returns the products of the columns, or none if the optimum is constant.
    private ExactProductSum[][] MultiplyWeighted(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        ReadOnlySpan<double> weights, int workers, CancellationToken cancellationToken)
    {
        var (n, count) = (targets.Length, Groups.Count);
        using var columns = new WeightedColumns(weights, checked(count + 1));
        columns.Set(count, targets);
        var scratch = ArrayPool<double>.Shared.Rent(n);
        try
        {
            for (var j = 0; j < count; j++)
            {
                columns.Set(j, DenseData.ReadColumn(features, Groups.Representative(j), scratch.AsSpan(0, n)));
                Sums[j] = columns.Sum(j, cancellationToken);
                Shifted |= Sums[j].MagnitudeExponent != int.MinValue;
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(scratch);
        }

        columns.Multiply(count, 0, Crosses, cancellationToken);
        var constant = true;
        for (var j = 0; j < count; j++)
        {
            Crosses[j] = Cross(j, Crosses[j], SumY);
            constant &= Crosses[j].MagnitudeExponent == int.MinValue;
        }

        if (constant)
        {
            return [];
        }

        // A weighted sum takes two products.
        workers = 2 * (long)n * count * count < ParallelWork ? 1 : workers;
        return Fill(count, workers, (i, row) => columns.Multiply(i, i, row, cancellationToken), cancellationToken);
    }

    // The upper triangle of the products of the first columns. They are exact, so the number of workers cannot change
    // them.
    internal static ExactProductSum[][] Multiply(ExactColumns columns, int count, int workers,
        CancellationToken cancellationToken) => Fill(count, workers, (i, row) =>
        {
            for (var j = 0; j < row.Length; j++)
            {
                row[j] = columns.Dot(i, i + j, cancellationToken);
            }
        }, cancellationToken);

    // Row i of the upper triangle starts at column i.
    private static ExactProductSum[][] Fill(int count, int workers, Action<int, ExactProductSum[]> multiply,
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

        void FillRow(int i) => multiply(i, matrix[i] = new ExactProductSum[count - i]);
    }

    // Restores saved statistics. The caller has checked their sizes and ranges.
    internal RidgeStatistics(int observations, double penalty, bool penalizeIntercept, RidgeColumns groups,
        ExactProductSum sumY, ExactProductSum[] sums, ExactProductSum[] crosses, ExactProductSum[][] products,
        ExactProductSum? totalWeight = null)
    {
        Observations = observations;
        TotalWeight = totalWeight;
        (Weight, Regularization) = Weigh(totalWeight ?? Count(observations), penalty, penalizeIntercept, groups);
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

    // The sum of the row weights, or null if every row counts once.
    internal ExactProductSum? TotalWeight { get; }
    internal RidgeColumns Groups { get; }
    internal ExactProductSum[] Sums { get; }
    internal ExactProductSum[] Crosses { get; }
    internal ExactProductSum SumY { get; }
    internal ExactProductSum Weight { get; }
    internal ExactProductSum Regularization { get; }
    internal bool Shifted { get; private set; }
    internal bool IsConstant => _matrix.Length == 0;

    // Row i starts at column i and holds the sums of products of two columns.
    internal ReadOnlySpan<ExactProductSum[]> Products => _matrix;

    // Keep the raw products compact until a solve actually needs them.
    internal ExactProductSum Cross(int i, int j) =>
        Cross(i, i <= j ? _matrix[i][j - i] : _matrix[j][i - j], Sums[j]);

    private static ExactProductSum Count(int observations) => ExactProductSum.FromFixedPoint(observations, 0);

    private static (ExactProductSum Weight, ExactProductSum Regularization) Weigh(in ExactProductSum total, double penalty,
        bool penalizeIntercept, RidgeColumns groups)
    {
        var weight = groups.ConstantNormSquared;
        weight.Multiply(total);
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
