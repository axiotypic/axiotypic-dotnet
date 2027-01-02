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
        return maximum - minimum > Math.Max(Math.Abs(minimum), Math.Abs(maximum)) * 0.5
            ? (sum.GetSum(total), 0) : Center(sum, total);
    }

    private static (double Mean, double Remainder) Center(ExactProductSum sum, ExactProductSum total)
    {
        var mean = sum.GetSum(total);
        var rounded = total;
        rounded.Multiply(-mean);
        sum.Add(rounded);
        return (mean, sum.GetSum(total));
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
    internal static (double Value, int Exponent) StandardDeviation(ReadOnlySpan<double> values, ReadOnlySpan<double> weights) =>
        StandardDeviation(values, weights, out _, out _);

    /// <summary>Reuses the sums needed for the variance to center a column without another pass over the rows.</summary>
    internal static double Scale(ReadOnlySpan<double> values, ReadOnlySpan<double> weights,
        out (double Mean, double Remainder) center)
    {
        var (value, exponent) = StandardDeviation(values, weights, out var sum, out var total);
        // A distant row with little weight can widen the range while leaving the spread smaller than one ulp.
        center = Center(sum, total);

        // The variance is at most the mean square, so a finite sample's population standard deviation always fits.
        // Rounding the square root before dividing by the total weight can push it just past the upper limit.
        return Math.Min(Math.ScaleB(value, exponent), double.MaxValue);
    }

    private static (double Value, int Exponent) StandardDeviation(ReadOnlySpan<double> values, ReadOnlySpan<double> weights,
        out ExactProductSum sum, out ExactProductSum total)
    {
        // With S = Σw, the variance is (S Σwx² − (Σwx)²) / S².
        using var columns = new WeightedColumns(weights, 1);
        columns.Set(0, values);
        Span<ExactProductSum> squares = [default];
        columns.Multiply(0, 0, squares, CancellationToken.None);
        total = ExactDotProduct.Sum(weights, CancellationToken.None);
        sum = columns.Sum(0, CancellationToken.None);
        var correction = sum;
        correction.Multiply(sum);
        correction.Multiply(-1);
        var numerator = squares[0];
        numerator.Multiply(total);
        numerator.Add(correction);

        // An even exponent has an exact root.
        var (value, exponent) = numerator.GetNormalizedSum();
        var odd = exponent & 1;
        var (divisor, shift) = total.GetNormalizedSum();
        return (Math.Sqrt(Math.ScaleB(value, odd)) / divisor, (exponent - odd) / 2 - shift);
    }
}
