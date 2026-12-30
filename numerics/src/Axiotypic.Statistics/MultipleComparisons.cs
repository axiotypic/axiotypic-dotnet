// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>Adjusts the p-values of several tests that are read together.</summary>
/// <remarks>
/// Suppose that 20 independent tests each have a 5% chance of a false positive. If no difference is real, the chance of
/// at least one false positive is about 64%. An adjusted p-value takes the other tests into account.
/// </remarks>
public static class MultipleComparisons
{
    /// <summary>Returns p-values adjusted by the method of Holm (1979), in the order of the input.</summary>
    /// <remarks>
    /// If you count as significant each adjusted p-value of at most 0.05, the chance of one or more false positives
    /// among all the tests is at most 5%. This holds however the tests depend on each other, provided that each p-value
    /// is valid on its own. It never finds less than the Bonferroni method, which multiplies every p-value by the number
    /// of tests.
    /// The smallest of n p-values is multiplied by n, the next by n − 1, and so on. A result is never below the one
    /// before it in that order, nor above 1. Equal p-values get equal results.
    /// Include every test that you ran and not only those that look interesting, because each result depends on how many
    /// there are. For the same reason, a missing value is an error. See https://www.jstor.org/stable/4615733.
    /// </remarks>
    /// <param name="pValues">The p-values, one for each test. If there are none, the result is empty.</param>
    /// <exception cref="ArgumentOutOfRangeException">A p-value is missing (NaN) or outside 0 to 1.</exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// double[] adjusted = MultipleComparisons.Holm([0.01, 0.04, 0.03]);
    /// // 0.03, 0.06 and 0.06
    /// </code>
    /// All three p-values are below 0.05, but only the first adjusted one is.
    /// </example>
    public static double[] Holm(ReadOnlySpan<double> pValues)
    {
        for (var i = 0; i < pValues.Length; i++)
        {
            if (pValues[i] is not (>= 0 and <= 1))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(pValues), pValues[i], $"The p-value at index {i} must be between 0 and 1 and not missing.");
            }
        }

        var ordered = pValues.ToArray();
        var indices = new int[ordered.Length];
        for (var i = 0; i < indices.Length; i++)
            indices[i] = i;
        Array.Sort(ordered, indices);

        var adjusted = new double[ordered.Length];
        var largest = 0.0;
        for (var i = 0; i < ordered.Length; i++)
        {
            largest = Math.Max(largest, Math.Min(1, (ordered.Length - i) * ordered[i]));
            adjusted[indices[i]] = largest;
        }

        return adjusted;
    }
}
