// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Modeling;

/// <summary>The uncertainty of the linear predictors of a logistic or Poisson fit.</summary>
/// <remarks>A fit and its predictor both use this, so they give the same bits.</remarks>
internal static class CountErrors
{
    /// <summary>Writes a row l times a square matrix B.</summary>
    /// <remarks>
    /// If B times its transpose is the covariance of the coefficients, the length of the result is the standard error of the sum
    /// of the coefficients with the weights l.
    /// </remarks>
    /// <param name="factor">The matrix B by rows, with one row for each weight.</param>
    /// <param name="weights">The row l.</param>
    /// <param name="row">Receives one number for each column of B.</param>
    public static void ApplyFactor(ReadOnlySpan<double> factor, ReadOnlySpan<double> weights, Span<double> row)
    {
        var p = weights.Length;
        row.Clear();
        for (var i = 0; i < p; i++)
        {
            for (var j = 0; j < p; j++)
            {
                row[j] = Math.FusedMultiplyAdd(weights[i], factor[i * p + j], row[j]);
            }
        }
    }

    /// <summary>Gets the number of standard errors from the estimate to each limit, from the normal distribution.</summary>
    public static Scaled GetCritical(double level) => StudentTInference.GetCentralQuantile(NormalDistribution.Standard, level);

    /// <summary>Gets the two limits of a linear predictor.</summary>
    /// <param name="factor">The matrix of <see cref="ApplyFactor"/>.</param>
    /// <param name="weights">The encoded row.</param>
    /// <param name="predictor">The linear predictor with any offset, which is a known number and adds no uncertainty.</param>
    /// <param name="critical">The result of <see cref="GetCritical"/>.</param>
    /// <param name="row">Working memory with one number for each coefficient.</param>
    public static (double Lower, double Upper) GetLimits(ReadOnlySpan<double> factor, ReadOnlySpan<double> weights, double predictor,
        Scaled critical, Span<double> row)
    {
        ApplyFactor(factor, weights, row);
        var error = GetLength(row);
        return double.IsFinite(error) ? StudentTInference.GetCentralInterval(predictor, error, critical)
            : GetScaledLimits(factor, weights, predictor, critical, row);
    }

    /// <summary>Gets the two limits if the standard error is outside the range of a double, because a limit can still be in it.</summary>
    private static (double Lower, double Upper) GetScaledLimits(ReadOnlySpan<double> factor, ReadOnlySpan<double> weights,
        double predictor, Scaled critical, Span<double> row)
    {
        // Divide the row by a power of two that leaves no number of the product above 1.
        var p = weights.Length;
        var exponent = GetExponent(weights) + Math.Max(GetExponent(factor), 0) + BitOperations.Log2((uint)p) + 1;
        row.Clear();
        for (var i = 0; i < p; i++)
        {
            var weight = Math.ScaleB(weights[i], -exponent);
            for (var j = 0; j < p; j++)
            {
                row[j] = Math.FusedMultiplyAdd(weight, factor[i * p + j], row[j]);
            }
        }

        var (lower, upper) = StudentTInference.GetCentralInterval(Math.ScaleB(predictor, -exponent), GetLength(row), critical);
        return (Math.ScaleB(lower, exponent), Math.ScaleB(upper, exponent));

        // Every number is below two to this power.
        static int GetExponent(ReadOnlySpan<double> values)
        {
            var largest = 0.0;
            foreach (var value in values)
            {
                largest = Math.Max(largest, Math.Abs(value));
            }

            return largest == 0 ? 0 : Math.ILogB(largest) + 1;
        }
    }

    /// <summary>Gets the length of a vector, which can be in range when the squares of its numbers are not.</summary>
    public static double GetLength(ReadOnlySpan<double> vector)
    {
        var length = 0.0;
        foreach (var component in vector)
        {
            length = double.Hypot(length, component);
        }

        return length;
    }
}
