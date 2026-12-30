// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>The result of a <see cref="WilcoxonSignedRankTest"/>.</summary>
public readonly record struct WilcoxonSignedRankTestResult
{
    /// <summary>Gets the sum of the ranks of the positive differences.</summary>
    public required double PositiveRankSum { get; init; }

    /// <summary>
    /// Gets the sum of the ranks of the negative differences. SciPy reports the smaller of the two sums for a two-sided
    /// test, and the positive one otherwise.
    /// </summary>
    public required double NegativeRankSum { get; init; }

    /// <summary>Gets the number of differences that are not zero. Only these have ranks.</summary>
    public required int NonzeroCount { get; init; }

    /// <summary>Gets the alternative hypothesis of the test.</summary>
    public required AlternativeHypothesis Alternative { get; init; }

    /// <summary>
    /// Gets how the p-value was calculated, which is <see cref="PValueMethod.Exact"/> or
    /// <see cref="PValueMethod.Approximate"/>.
    /// </summary>
    public required PValueMethod Method { get; init; }

    /// <summary>
    /// Gets the probability of rank sums at least this far in the direction of <see cref="Alternative"/> if the null
    /// hypothesis is true.
    /// </summary>
    public required double PValue { get; init; }
}
