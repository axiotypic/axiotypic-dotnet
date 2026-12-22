// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>The result of a Shapiro–Wilk test for normality.</summary>
public readonly record struct ShapiroWilkTestResult
{
    /// <summary>Gets W, the squared correlation between the ordered values and their normal scores.</summary>
    public required double Statistic { get; init; }

    /// <summary>Gets the probability of a W this small or smaller under normality.</summary>
    public required double PValue { get; init; }
}
