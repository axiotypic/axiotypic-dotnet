// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Statistics;

/// <summary>The result of a Shapiro–Wilk test for normality.</summary>
public readonly record struct ShapiroWilkTestResult
{
    /// <summary>
    /// Gets W, from 0 to 1. It is the squared correlation between the ordered values and weights close to their expected
    /// values under normality, so a value near 1 agrees with a normal population.
    /// </summary>
    public required double Statistic { get; init; }

    /// <summary>Gets the probability of a W this small or smaller under normality.</summary>
    public required double PValue { get; init; }
}
