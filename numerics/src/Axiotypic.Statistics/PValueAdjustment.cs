// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>Adjusts the p-values of several tests, to allow for the number of tests.</summary>
/// <remarks>
/// <para>
/// <see cref="Holm(ReadOnlySpan{double})"/> limits the chance of rejecting even one true null hypothesis. The other two
/// methods control the false discovery rate. This is the expected share of true null hypotheses among those that you
/// reject, counted as zero if you reject none. Choose a limit, such as 0.05, and reject each hypothesis whose adjusted
/// p-value is at most that limit. Choose the limit and the method before you see the results.
/// </para>
/// <para>
/// Pass the p-values of every test that you ran, and not only the small ones. Each adjusted value depends on how many
/// there are.
/// </para>
/// <para>
/// Each adjusted value is calculated from the numbers that the p-values hold, and then rounded to the nearest
/// <see cref="double"/>. So a p-value exactly at its threshold is rejected, and one past it by less than that last rounding
/// can be rejected too.
/// </para>
/// </remarks>
public static class PValueAdjustment
{
    /// <summary>
    /// Adjusts p-values with the method of Benjamini and Hochberg, for tests that are independent or that depend on each
    /// other in a suitable positive way.
    /// </summary>
    /// <remarks>
    /// With m tests, the p-value of rank i in order of size is multiplied by m / i. Its adjusted value is the smallest of
    /// these products from rank i up, so the adjusted values keep the order of the p-values. Use
    /// <see cref="BenjaminiYekutieli(ReadOnlySpan{double})"/> if you cannot say how the tests depend on each other.
    /// </remarks>
    /// <param name="pValues">The p-values in any order, which stay as they are.</param>
    /// <returns>The adjusted p-values in the order of the input. The array is empty if there are no p-values.</returns>
    /// <exception cref="NumericsArgumentException">
    /// A p-value is NaN or outside 0 to 1. Leaving one out would change the others, so remove it yourself only if the test
    /// was never part of the set.
    /// </exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// double[] p = [0.01, 0.04, 0.03];
    /// double[] adjusted = PValueAdjustment.BenjaminiHochberg(p); // 0.03, 0.04, 0.04
    /// </code>
    /// </example>
    public static double[] BenjaminiHochberg(ReadOnlySpan<double> pValues)
    {
        Validate(pValues);
        return StepUp(pValues, 1.0, 0.0);
    }

    /// <summary>Adjusts a rank-one tensor of p-values with the method of Benjamini and Hochberg.</summary>
    /// <inheritdoc cref="BenjaminiHochberg(ReadOnlySpan{double})"/>
    [OverloadResolutionPriority(-1)]
    public static double[] BenjaminiHochberg(ReadOnlyTensorSpan<double> pValues)
    {
        using var values = new TensorSample<double>(pValues);
        return BenjaminiHochberg(values.Values);
    }

    /// <inheritdoc cref="BenjaminiHochberg(ReadOnlySpan{double})"/>
    public static double[] BenjaminiHochberg(IReadOnlySeries<double> pValues)
    {
        ArgumentNullException.ThrowIfNull(pValues);
        return BenjaminiHochberg(pValues.AsReadOnlySpan());
    }

    /// <summary>
    /// Adjusts p-values with the method of Benjamini and Yekutieli, for tests that can depend on each other in any way.
    /// </summary>
    /// <remarks>
    /// With m tests, this multiplies each product in <see cref="BenjaminiHochberg(ReadOnlySpan{double})"/> by
    /// 1 + 1/2 + … + 1/m, and replaces a result above 1 by 1. The factor is about 2.9 for 10 tests and 7.5 for 1,000, so
    /// this method rejects fewer hypotheses.
    /// </remarks>
    /// <param name="pValues">The p-values in any order, which stay as they are.</param>
    /// <returns>The adjusted p-values in the order of the input. The array is empty if there are no p-values.</returns>
    /// <exception cref="NumericsArgumentException">
    /// A p-value is NaN or outside 0 to 1. Leaving one out would change the others, so remove it yourself only if the test
    /// was never part of the set.
    /// </exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// double[] p = [0.01, 0.04, 0.03];
    /// double[] adjusted = PValueAdjustment.BenjaminiYekutieli(p); // 0.055, 0.0733, 0.0733
    /// </code>
    /// </example>
    public static double[] BenjaminiYekutieli(ReadOnlySpan<double> pValues)
    {
        Validate(pValues);

        // Keep what each division and each addition loses. This holds whichever of the two numbers is larger.
        var (sum, lost) = (0.0, 0.0);
        for (var i = pValues.Length; i > 0; i--)
        {
            var term = 1.0 / i;
            var next = sum + term;
            var added = next - sum;
            lost += (sum - (next - added)) + (term - added) + (Math.FusedMultiplyAdd(-term, i, 1.0) / i);
            sum = next;
        }

        var rounded = sum + lost;
        return StepUp(pValues, rounded, sum - rounded + lost);
    }

    /// <summary>Adjusts a rank-one tensor of p-values with the method of Benjamini and Yekutieli.</summary>
    /// <inheritdoc cref="BenjaminiYekutieli(ReadOnlySpan{double})"/>
    [OverloadResolutionPriority(-1)]
    public static double[] BenjaminiYekutieli(ReadOnlyTensorSpan<double> pValues)
    {
        using var values = new TensorSample<double>(pValues);
        return BenjaminiYekutieli(values.Values);
    }

    /// <inheritdoc cref="BenjaminiYekutieli(ReadOnlySpan{double})"/>
    public static double[] BenjaminiYekutieli(IReadOnlySeries<double> pValues)
    {
        ArgumentNullException.ThrowIfNull(pValues);
        return BenjaminiYekutieli(pValues.AsReadOnlySpan());
    }

    /// <summary>
    /// Adjusts p-values with the method of Holm (1979), for tests that can depend on each other in any way.
    /// </summary>
    /// <remarks>
    /// If you reject each hypothesis whose adjusted p-value is at most 0.05, the chance of rejecting one or more true null
    /// hypotheses is at most 5%. With m tests, the smallest p-value is multiplied by m, the next by m − 1, and so on. A
    /// result is never below the one before it in that order, nor above 1. The method never rejects fewer hypotheses than
    /// the Bonferroni method, which multiplies every p-value by m. See https://www.jstor.org/stable/4615733.
    /// </remarks>
    /// <param name="pValues">The p-values in any order, which stay as they are.</param>
    /// <returns>The adjusted p-values in the order of the input. The array is empty if there are no p-values.</returns>
    /// <exception cref="NumericsArgumentException">
    /// A p-value is NaN or outside 0 to 1. Leaving one out would change the others, so remove it yourself only if the test
    /// was never part of the set.
    /// </exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// double[] p = [0.01, 0.04, 0.03];
    /// double[] adjusted = PValueAdjustment.Holm(p); // 0.03, 0.06, 0.06
    /// </code>
    /// All three p-values are below 0.05, but only the first adjusted one is.
    /// </example>
    public static double[] Holm(ReadOnlySpan<double> pValues)
    {
        Validate(pValues);
        var count = pValues.Length;
        using var sortedBuffer = new PooledBuffer<double>(count);
        using var positionBuffer = new PooledBuffer<int>(count);
        var sorted = sortedBuffer.Values;
        var positions = positionBuffer.Values;
        Sort(pValues, sorted, positions);
        var adjusted = new double[count];
        var largest = 0.0;

        for (var i = 0; i < count; i++)
        {
            largest = Math.Max(largest, Math.Min(1.0, (count - i) * sorted[i]));
            adjusted[positions[i]] = largest;
        }

        return adjusted;
    }

    /// <summary>Adjusts a rank-one tensor of p-values with the method of Holm (1979).</summary>
    /// <inheritdoc cref="Holm(ReadOnlySpan{double})"/>
    [OverloadResolutionPriority(-1)]
    public static double[] Holm(ReadOnlyTensorSpan<double> pValues)
    {
        using var values = new TensorSample<double>(pValues);
        return Holm(values.Values);
    }

    /// <inheritdoc cref="Holm(ReadOnlySpan{double})"/>
    public static double[] Holm(IReadOnlySeries<double> pValues)
    {
        ArgumentNullException.ThrowIfNull(pValues);
        return Holm(pValues.AsReadOnlySpan());
    }

    private static void Validate(ReadOnlySpan<double> pValues)
    {
        foreach (var value in pValues)
        {
            if (value is not (>= 0.0 and <= 1.0))
            {
                throw new NumericsArgumentException("Every p-value must be between 0 and 1.", nameof(pValues));
            }
        }
    }

    /// <summary>Copies the p-values in order of size, with the position in the input of each one.</summary>
    private static void Sort(ReadOnlySpan<double> pValues, Span<double> sorted, Span<int> positions)
    {
        pValues.CopyTo(sorted);

        for (var i = 0; i < positions.Length; i++)
        {
            positions[i] = i;
        }

        sorted.Sort(positions);
    }

    /// <summary>Adjusts p-values, with a factor that is the sum of two numbers, the second far smaller.</summary>
    private static double[] StepUp(ReadOnlySpan<double> pValues, double factor, double factorRest)
    {
        var count = pValues.Length;
        using var sortedBuffer = new PooledBuffer<double>(count);
        using var positionBuffer = new PooledBuffer<int>(count);
        var sorted = sortedBuffer.Values;
        var positions = positionBuffer.Values;
        Sort(pValues, sorted, positions);
        var adjusted = new double[count];
        var smallest = 1.0;

        for (var rank = count; rank > 0; rank--)
        {
            smallest = Math.Min(smallest, Scale(sorted[rank - 1], count, rank, factor, factorRest));
            adjusted[positions[rank - 1]] = smallest;
        }

        return adjusted;
    }
    /// <summary>
    /// Multiplies a p-value by the factor and by the count over the rank, and rounds the result to the nearest
    /// <see cref="double"/>. Rounding each step instead could move a p-value to the other side of its threshold.
    /// </summary>
    private static double Scale(double pValue, int count, int rank, double factor, double factorRest)
    {
        // The parts that rounding loses must not be too small for a double.
        const int Power = 200;
        if (pValue < 1e-250)
        {
            return pValue == 0.0
                ? 0.0
                : Math.ScaleB(Scale(Math.ScaleB(pValue, Power), count, rank, factor, factorRest), -Power);
        }

        // A fused multiply-add gives exactly what a product or a quotient loses.
        var product = pValue * count;
        var productRest = Math.FusedMultiplyAdd(pValue, count, -product);
        var quotient = product / rank;
        var quotientRest = (Math.FusedMultiplyAdd(-quotient, rank, product) + productRest) / rank;
        var result = quotient * factor;
        return result + (Math.FusedMultiplyAdd(quotient, factor, -result)
            + (quotient * factorRest) + (quotientRest * factor));
    }
}
