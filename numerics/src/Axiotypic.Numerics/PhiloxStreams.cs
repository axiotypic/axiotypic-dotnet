// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>Permanent operation IDs for replayable Philox streams. Never renumber or reuse an ID.</summary>
#pragma warning disable CA1027 // The replay format selects one operation. Combining 1 and 2 would alias operation 3.
public enum RandomStreamOperation
#pragma warning restore CA1027
{
    /// <summary>No operation selected. This value cannot create a stream.</summary>
    None = 0,
    /// <summary>Bayesian model fitting.</summary>
    BayesianFit = 1,
    /// <summary>Updating a posterior.</summary>
    BayesianUpdate = 2,
    /// <summary>Moving resampled draws.</summary>
    BayesianMove = 3,
    /// <summary>Sampling a prior.</summary>
    BayesianPrior = 4,
    /// <summary>Posterior prediction.</summary>
    BayesianPredict = 5,
    /// <summary>Resampling weighted posterior draws.</summary>
    BayesianResample = 6,
    /// <summary>Prediction after a posterior update.</summary>
    BayesianUpdatePredict = 7,
    /// <summary>Sampling effects for a previously unseen group.</summary>
    BayesianNewGroup = 8,
    /// <summary>Sampling observation noise for a previously unseen group.</summary>
    BayesianNewGroupObservation = 9,
    /// <summary>Sampling conditional Gaussian process predictions.</summary>
    BayesianGaussianProcess = 10,
    /// <summary>Partitioning observations into training and validation sets.</summary>
    LearningSplit = 256,
    /// <summary>Drawing the training rows of a boosted tree. The job is the zero-based tree.</summary>
    LearningBoostingRows = 257,
    /// <summary>Drawing the columns of a boosted tree. The job is the zero-based tree.</summary>
    LearningBoostingColumns = 258,
    /// <summary>Drawing bootstrap samples. The job is the zero-based replicate.</summary>
    NumericsBootstrap = 512,
    /// <summary>Drawing the assignments of a permutation test. The job is the zero-based permutation.</summary>
    NumericsPermutation = 513,
    /// <summary>Fixed-effect parametric bootstrap replicates.</summary>
    RegressionParametricBootstrap = 0x42535450,
    /// <summary>Mixed-model parametric bootstrap replicates.</summary>
    RegressionMixedBootstrap = 0x4D495842,
    /// <summary>Regression pairs bootstrap replicates.</summary>
    RegressionPairsBootstrap = 0x50414952,
    /// <summary>Monte Carlo regression permutations.</summary>
    RegressionPermutation = 0x5045524D,
}

/// <summary>Creates independent, reproducible Philox streams for indexed jobs.</summary>
public static class PhiloxStreams
{
    /// <summary>Identifier of the seed layout and generator used for replay.</summary>
    public const string Scheme = "philox4x64-10-v1";

    /// <summary>Creates a fresh generator for an operation, run and zero-based logical job.</summary>
    /// <remarks>Use one generator per job. Run and job must each fit in an unsigned 32-bit word.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The operation is unknown or <see cref="RandomStreamOperation.None"/>, or the run or job does not fit.
    /// </exception>
    public static Philox Create(ulong seed, RandomStreamOperation operation, long run = 0, long job = 0)
    {
        Validate(operation, run, job);

        var key = ((UInt128)(uint)operation << 96) | ((UInt128)run << 64) | seed;
        return new Philox(key, (uint)job);
    }

    internal static void Validate(RandomStreamOperation operation, long run, long job)
    {
        if (operation == RandomStreamOperation.None || !Enum.IsDefined(operation))
        {
            throw new ArgumentOutOfRangeException(nameof(operation), operation, "The operation is unknown.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(run);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(run, (long)uint.MaxValue);
        ArgumentOutOfRangeException.ThrowIfNegative(job);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(job, (long)uint.MaxValue);
    }
}

/// <summary>A contiguous assignment of logical jobs under one Philox key, independent of worker order.</summary>
public sealed record PhiloxStreamRange
{
    /// <summary>Assigns a nonempty range of children. Both endpoints and the run must fit in unsigned 32-bit words.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The operation, run or child range is invalid.</exception>
    public PhiloxStreamRange(ulong seed, RandomStreamOperation operation, long count, long run = 0, long first = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(first);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(first, (long)uint.MaxValue);
        PhiloxStreams.Validate(operation, run, first);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, uint.MaxValue - first + 1);
        (Seed, Operation, Run, First, Count) = (seed, operation, run, first, count);
    }

    /// <summary>Gets the generator and key layout.</summary>
    public string Scheme { get; } = PhiloxStreams.Scheme;
    /// <summary>Gets the unsigned seed.</summary>
    public ulong Seed { get; }
    /// <summary>Gets the permanent operation ID.</summary>
    public RandomStreamOperation Operation { get; }
    /// <summary>Gets the run index.</summary>
    public long Run { get; }
    /// <summary>Gets the first child index, inclusive.</summary>
    public long First { get; }
    /// <summary>Gets the number of children.</summary>
    public long Count { get; }

    /// <summary>Returns the shared children, or null for disjoint assignments.</summary>
    public PhiloxStreamRange? Intersect(PhiloxStreamRange other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var start = Math.Max(First, other.First);
        var end = Math.Min(First + Count, other.First + other.Count);
        return Seed == other.Seed && Operation == other.Operation && Run == other.Run && start < end
            ? new(Seed, Operation, end - start, Run, start) : null;
    }
}
