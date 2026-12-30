// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>A bootstrap confidence interval and the estimates used to describe it.</summary>
public readonly record struct BootstrapResult
{
    /// <summary>Gets the statistic evaluated on the original sample.</summary>
    public required double Estimate { get; init; }

    /// <summary>
    /// Gets the sample standard deviation of the bootstrap replicates, or NaN when the estimate or a replicate is
    /// not finite.
    /// </summary>
    public required double StandardError { get; init; }

    /// <summary>Gets the lower limit, negative infinity for an upper bound, or NaN when the interval is undefined.</summary>
    public required double Lower { get; init; }

    /// <summary>Gets the upper limit, positive infinity for a lower bound, or NaN when the interval is undefined.</summary>
    public required double Upper { get; init; }

    /// <summary>Gets the confidence level, such as 0.95.</summary>
    public required double Level { get; init; }

    /// <summary>Gets the method used to compute the limits.</summary>
    public required BootstrapIntervalMethod Method { get; init; }

    /// <summary>Gets whether the interval is two-sided, a lower bound (Greater) or an upper bound (Less).</summary>
    public required AlternativeHypothesis Alternative { get; init; }

    /// <summary>Gets the number of bootstrap replicates.</summary>
    public required int Iterations { get; init; }

    /// <summary>Gets the number of neighboring values in a block, or null if the samples were of single values.</summary>
    public int? BlockLength { get; init; }
}
