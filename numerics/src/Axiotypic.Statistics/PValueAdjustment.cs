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
/// Both methods control the false discovery rate. This is the expected share of true null hypotheses among those that you
/// reject, counted as zero if you reject none. Choose a rate, such as 0.05, and reject each hypothesis whose adjusted
/// p-value is at most that rate. Choose the rate and the method before you see the results.
/// </para>
/// <para>
/// Pass the p-values of every test that you ran, and not only the small ones. Each adjusted value depends on how many
/// there are.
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
        return StepUp(pValues, 1.0);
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

        // Add the smallest terms first, which loses less to rounding.
        var harmonicSum = 0.0;
        for (var i = pValues.Length; i > 0; i--)
        {
            harmonicSum += 1.0 / i;
        }

        return StepUp(pValues, harmonicSum);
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

    private static double[] StepUp(ReadOnlySpan<double> pValues, double factor)
    {
        var count = pValues.Length;
        using var sortedBuffer = new PooledBuffer<double>(count);
        using var positionBuffer = new PooledBuffer<int>(count);
        var sorted = sortedBuffer.Values;
        var positions = positionBuffer.Values;
        pValues.CopyTo(sorted);

        for (var i = 0; i < count; i++)
        {
            positions[i] = i;
        }

        sorted.Sort(positions);
        var adjusted = new double[count];
        var smallest = 1.0;

        for (var rank = count; rank > 0; rank--)
        {
            // Dividing first keeps the largest p-value as it is when the factor is 1.
            smallest = Math.Min(smallest, sorted[rank - 1] * ((double)count / rank * factor));
            adjusted[positions[rank - 1]] = smallest;
        }

        return adjusted;
    }
}
