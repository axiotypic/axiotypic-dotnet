// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Statistics;

/// <summary>The result of a test of whether values are spread evenly between 0 and 1.</summary>
public sealed class UniformityTestResult
{
    private readonly double[] _contributions;

    internal UniformityTestResult(double statistic, double pValue, double[] contributions)
    {
        Statistic = statistic;
        PValue = pValue;
        _contributions = contributions;
    }

    /// <summary>
    /// Gets the mean over the values of <c>1 / tan(π p)</c>, where p is the p-value of one position in sorted order. A
    /// position with a p of at least 0.5 counts as 0, so the statistic is never negative. Larger means less even.
    /// </summary>
    public double Statistic { get; }

    /// <summary>
    /// Gets the approximate probability of a statistic this large or larger when the values are spread evenly. It is at
    /// most 0.5, so compare it with a small level such as 0.05 and do not read a value near 0.5 as strong support.
    /// </summary>
    public double PValue { get; }

    /// <summary>
    /// Gets how much each value adds to the statistic, in the order of the values that were tested. The sum is
    /// <see cref="Statistic"/>. If the test rejects, look first at the values that contribute most.
    /// </summary>
    /// <remarks>
    /// This is the Shapley value: what the value adds to the mean of those before it, averaged over every order of adding
    /// them. It describes the position of a value among the others, so an ordinary value in a crowd can contribute too.
    /// Equal values contribute the same. If one value contributes far more than the rest, the contributions of the others
    /// can be negative even where they are unusual, because each of them lowers the mean.
    /// </remarks>
    public ReadOnlySpan<double> Contributions => _contributions;
}
