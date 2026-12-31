// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>The result of a <see cref="TukeyTest"/>.</summary>
public sealed class TukeyTestResult
{
    internal TukeyTestResult(TukeyComparison[] comparisons, double level, int degreesOfFreedom, double pooledVariance)
    {
        Comparisons = Array.AsReadOnly(comparisons);
        Level = level;
        DegreesOfFreedom = degreesOfFreedom;
        PooledVariance = pooledVariance;
    }

    /// <summary>
    /// Gets the comparison of each pair of groups. The first group is compared with the second, the third and so on, then
    /// the second with the third and so on.
    /// </summary>
    public IReadOnlyList<TukeyComparison> Comparisons { get; }

    /// <summary>Gets the confidence level that all the intervals share.</summary>
    public double Level { get; }

    /// <summary>
    /// Gets the degrees of freedom of <see cref="PooledVariance"/>, which is the number of values less the number of groups.
    /// </summary>
    public int DegreesOfFreedom { get; }

    /// <summary>
    /// Gets the estimate of the variance within a group, from the distances of all the values to the means of their groups.
    /// </summary>
    /// <remarks>
    /// This is a square, so it can round to zero although the values differ, or be infinite, for values below about 1e-162 or
    /// above about 1e154. The rest of the result stays right. Use <see cref="TukeyComparison.StandardError"/> for them.
    /// </remarks>
    public double PooledVariance { get; }
}
