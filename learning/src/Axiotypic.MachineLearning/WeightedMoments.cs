// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Statistics;

namespace Axiotypic.MachineLearning;

/// <summary>The mean and population standard deviation of finite values with positive weights.</summary>
/// <remarks>Both come from exact sums, so the order of the rows and the size of the weights do not matter.</remarks>
internal static class WeightedMoments
{
    /// <summary>Returns the mean, and what rounding took from it if the values lie close together.</summary>
    internal static (double Mean, double Remainder) Mean(ReadOnlySpan<double> values, ReadOnlySpan<double> weights)
    {
        var (minimum, maximum) = (TensorPrimitives.Min(values), TensorPrimitives.Max(values));
        if (minimum == maximum)
        {
            return (minimum, 0);
        }

        var sum = ExactDotProduct.Compute(weights, values);
        var total = ExactDotProduct.Sum(weights, CancellationToken.None);
        var mean = sum.GetSum(total);
        if (maximum - minimum > Math.Max(Math.Abs(minimum), Math.Abs(maximum)) * 0.5)
        {
            // As in TrainingMean, the remainder only matters for values far from zero compared with their range.
            return (mean, 0);
        }

        total.Multiply(-mean);
        sum.Add(total);
        return (mean, sum.GetSum(ExactDotProduct.Sum(weights, CancellationToken.None)));
    }

    /// <summary>Returns the weighted median of values from 0 up, which can include infinity.</summary>
    internal static double Median(ReadOnlySpan<double> values, ReadOnlySpan<double> weights)
    {
        var sorted = values.ToArray();
        var order = weights.ToArray();
        Array.Sort(sorted, order);

        // Rounded sums find a place just before the middle, and exact ones then compare the weight with half of the total.
        var scaled = RowWeights.Scale(order);
        var half = PinnedPrimitives.Sum<double>(scaled) / 2 * (1 - 1e-6);
        var (place, below) = (0, scaled[0]);
        while (below < half)
        {
            below += scaled[++place];
        }

        var remaining = ExactDotProduct.Sum(order, CancellationToken.None);
        var selected = ExactDotProduct.Sum(order.AsSpan(0, place + 1), CancellationToken.None);
        selected.Multiply(-2);
        remaining.Add(selected);
        while (remaining.Sign > 0)
        {
            remaining.AddProduct(order[++place], -2);
        }

        return remaining.Sign < 0 ? sorted[place] : Stats.Median<double>([sorted[place], sorted[place + 1]]);
    }

    /// <summary>Returns the standard deviation as a value times a power of two. It is 0 only for equal values.</summary>
    internal static (double Value, int Exponent) StandardDeviation(ReadOnlySpan<double> values, ReadOnlySpan<double> weights)
    {
        // With S = Σw, the variance is (S Σwx² − (Σwx)²) / S².
        using var columns = new WeightedColumns(weights, 1);
        columns.Set(0, values);
        Span<ExactProductSum> squares = [default];
        columns.Multiply(0, 0, squares, CancellationToken.None);
        var total = ExactDotProduct.Sum(weights, CancellationToken.None);
        var sum = columns.Sum(0, CancellationToken.None);
        sum.Multiply(sum);
        sum.Multiply(-1);
        var numerator = squares[0];
        numerator.Multiply(total);
        numerator.Add(sum);

        // An even exponent has an exact root.
        var (value, exponent) = numerator.GetNormalizedSum();
        var odd = exponent & 1;
        var (divisor, shift) = total.GetNormalizedSum();
        return (Math.Sqrt(Math.ScaleB(value, odd)) / divisor, (exponent - odd) / 2 - shift);
    }
}
