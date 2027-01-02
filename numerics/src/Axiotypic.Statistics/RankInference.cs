// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>What the tests that use ranks have in common.</summary>
internal static class RankInference
{
    /// <exception cref="ArgumentOutOfRangeException">The alternative or the method is not a named one.</exception>
    public static void Validate(AlternativeHypothesis alternative, RankTestMethod method)
    {
        StudentTInference.Validate(alternative);
        if (method is < RankTestMethod.Automatic or > RankTestMethod.NormalWithoutContinuityCorrection)
        {
            throw new ArgumentOutOfRangeException(nameof(method), method, "The method is unknown.");
        }
    }

    /// <summary>Gets the p-value of a statistic from a normal distribution with the same mean and variance.</summary>
    /// <param name="distance">How far the statistic is above its mean, in units small enough for a whole number.</param>
    /// <param name="deviation">The standard deviation of the statistic in the same units. It is not zero.</param>
    /// <param name="correction">How much earlier to start the tail, in the same units.</param>
    /// <param name="alternative">The direction to test.</param>
    public static double GetNormalPValue(
        long distance, double deviation, double correction, AlternativeHypothesis alternative)
    {
        return alternative switch
        {
            AlternativeHypothesis.Greater => Tail(distance, 1.0),
            AlternativeHypothesis.Less => Tail(-distance, 1.0),
            _ => Math.Min(1.0, Tail(Math.Abs(distance), 2.0)),
        };

        // Doubling a tail after it has rounded to zero would lose a p-value that a double can hold.
        double Tail(long above, double weight)
        {
            var z = (above - correction) / deviation;
            return z >= 0.0
                ? NormalFunctions.Tail(z, weight: weight)
                : weight * (1.0 - NormalFunctions.Tail(-z));
        }
    }
}
