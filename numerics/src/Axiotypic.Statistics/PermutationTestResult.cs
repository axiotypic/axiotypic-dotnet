// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>The observed statistic and its significance under exchangeable labels.</summary>
public readonly record struct PermutationTestResult
{
    /// <summary>Gets the statistic evaluated on the original samples.</summary>
    public required double Statistic { get; init; }

    /// <summary>Gets the p-value, or NaN if any value that the test counts is nonfinite.</summary>
    public required double PValue { get; init; }

    /// <summary>Gets the tail or tails tested.</summary>
    public required AlternativeHypothesis Alternative { get; init; }

    /// <summary>Gets the number of label assignments evaluated for the null distribution.</summary>
    public required int Permutations { get; init; }

    /// <summary>Gets whether the test enumerated every possible assignment.</summary>
    public required bool IsExact { get; init; }
}
