// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

/// <summary>Marginal confidence intervals from refits to blocks of neighboring rows.</summary>
/// <remarks>
/// Each sample joins blocks that start at random rows. After the last row a block continues with the first, which is
/// called a circular block bootstrap. The last block is cut so that the sample has as many rows as the original.
/// </remarks>
public sealed class BlockBootstrap
{
    private BlockBootstrap(ulong seed, int blockLength, IReadOnlyList<string> labels, BootstrapResult[] intervals,
        PairsBootstrapReplicate[] replicates)
    {
        Seed = seed;
        BlockLength = blockLength;
        Labels = labels;
        Intervals = ImmutableCollectionsMarshal.AsImmutableArray(intervals);
        Replicates = ImmutableCollectionsMarshal.AsImmutableArray(replicates);
        Failed = replicates.Count(item => !item.Succeeded);
    }

    /// <summary>Gets the name of the method, which <see cref="ToDataFrame"/> repeats.</summary>
    public string Method { get; } = "Circular block bootstrap";
    /// <summary>Gets the seed used for resampling.</summary>
    public ulong Seed { get; }
    /// <summary>Gets the number of neighboring rows in a block.</summary>
    public int BlockLength { get; }
    /// <summary>Gets coefficient names or contrast row labels.</summary>
    public IReadOnlyList<string> Labels { get; }
    /// <summary>Gets the intervals in label order.</summary>
    public IReadOnlyList<BootstrapResult> Intervals { get; }
    /// <summary>Gets all refits, including failures, in replicate order.</summary>
    public IReadOnlyList<PairsBootstrapReplicate> Replicates { get; }
    /// <summary>Gets the number of failed refits.</summary>
    public int Failed { get; }

    /// <summary>Refits blocks of neighboring rows, for all coefficients or for the supplied contrast rows.</summary>
    /// <remarks>
    /// Replicate i uses a random stream of its own, so the draws do not depend on the number of threads. Training
    /// transformations and levels stay fixed. A failed refit gives NaN limits and standard errors.
    /// </remarks>
    /// <param name="fit">A fit with its training rows.</param>
    /// <param name="periods">The period of each training row.</param>
    /// <param name="blockLength">The number of rows in a block. At least two whole blocks must fit in the rows.</param>
    /// <param name="replicates">The number of refits, at least 2.</param>
    /// <param name="seed">The seed of the random streams.</param>
    /// <param name="contrast">Linear functions of the coefficients, or null for each coefficient.</param>
    /// <param name="level">The confidence level, between 0 and 1.</param>
    /// <param name="method">Percentile or basic. BCa is refused, because it leaves out single rows.</param>
    /// <param name="alternative">Greater gives a lower bound and Less an upper bound.</param>
    /// <param name="maxDegreeOfParallelism">The largest number of refits at a time, or -1 for no limit.</param>
    /// <param name="cancellationToken">Stops the calculation.</param>
    /// <exception cref="ArgumentException">The contrast is from another schema, there is not one period for each row, or
    /// the method is BCa.</exception>
    /// <exception cref="ArgumentOutOfRangeException">There are fewer than two replicates, the level is not between 0 and 1,
    /// the block length is below 1, two blocks do not fit, or the method or the alternative is unknown.</exception>
    /// <exception cref="InvalidOperationException">The fit was loaded from a file, or rounding in the refits could change an
    /// interval.</exception>
    public static BlockBootstrap ConfidenceIntervals(RegressionFit fit, PeriodSequence periods, int blockLength,
        int replicates, ulong seed, Contrast? contrast = null, double level = 0.95,
        BootstrapIntervalMethod method = BootstrapIntervalMethod.Percentile,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        int maxDegreeOfParallelism = -1, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fit);
        ArgumentNullException.ThrowIfNull(periods);
        // A fit without its training rows fails here, before any parallel work can wrap the error.
        var spec = fit.Specification;
        ArgumentOutOfRangeException.ThrowIfLessThan(replicates, 2);
        if (contrast is not null && contrast.Schema != fit.Schema)
        {
            throw new ArgumentException("Use a contrast from the fitted schema.", nameof(contrast));
        }

        var n = fit.ObservationCount;
        Bootstrap.ValidateBlocks(n, periods, blockLength);
        Bootstrap.ValidateBlockInterval(level, method, alternative);
        var options = new ParallelOptions
        {
            CancellationToken = cancellationToken,
            MaxDegreeOfParallelism = maxDegreeOfParallelism,
        };
        cancellationToken.ThrowIfCancellationRequested();
        var estimates = PairsBootstrap.Evaluate(fit, contrast);
        var labels = contrast?.Labels ?? fit.Schema.Columns.Select(c => c.DisplayName).ToImmutableArray();
        var samples = new PairsBootstrapReplicate[replicates];
        var again = new double[]?[replicates];
        Parallel.For(0, replicates, options, i =>
        {
            // BLOK occupies a separate Philox seed domain from the other bootstraps and Bayesian sampling.
            var rng = new Philox(((UInt128)0x424C4F4B << 96) | seed, (uint)i);
            var rows = new int[n];
            Bootstrap.DrawBlocks(rows, blockLength, rng);
            (samples[i], again[i]) = PairsBootstrap.Refit(spec, rows, contrast);
        });

        var intervals = PairsBootstrap.GetIntervals(fit, contrast, labels, estimates, new(samples, again), new([], []),
            level, method, alternative, cancellationToken);
        for (var j = 0; j < intervals.Length; j++)
        {
            intervals[j] = intervals[j] with { BlockLength = blockLength };
        }

        return new BlockBootstrap(seed, blockLength, labels, intervals, samples);
    }

    /// <summary>Makes a table with a row for each interval.</summary>
    /// <returns>A frame with the columns <c>term</c>, <c>estimate</c>, <c>standardError</c>, <c>lower</c>, <c>upper</c>,
    /// <c>method</c> and <c>blockLength</c>.</returns>
    public ReadOnlyDataFrame ToDataFrame()
    {
        return ReadOnlyDataFrame.Create(
        [
            ReadOnlySeries.Create(Labels.ToArray(), name: "term"),
            Column("estimate", interval => interval.Estimate),
            Column("standardError", interval => interval.StandardError),
            Column("lower", interval => interval.Lower),
            Column("upper", interval => interval.Upper),
            ReadOnlySeries.Create(Enumerable.Repeat(Method, Labels.Count).ToArray(), name: "method"),
            ReadOnlySeries.Create(Enumerable.Repeat(BlockLength, Labels.Count).ToArray(), name: "blockLength"),
        ]);

        ReadOnlySeries Column(string name, Func<BootstrapResult, double> value) =>
            ReadOnlySeries.Create(Intervals.Select(value).ToArray(), name: name);
    }
}
