// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

public sealed class BlockBootstrapTests
{
    private static readonly double[] s_values = [3, 5, 4, 8, 9, 7, 2, 1, 4, 6, 8, 5];

    [Fact]
    public void BlocksRunOnFromTheirStartAndWrapAtTheEnd()
    {
        double[] rows = [.. Enumerable.Range(0, 11)];
        var samples = new List<double[]>();
        Bootstrap.BlockReplicates<double>(rows, sample => { samples.Add(sample.ToArray()); return 0; }, Months(11), 4, 200, new Philox(7));

        // The expected rows come from the same draws. Three blocks need three draws, and the last has three rows.
        var random = new Philox(7);
        foreach (var sample in samples)
        {
            int[] starts = [random.NextInt32(11), random.NextInt32(11), random.NextInt32(11)];
            Assert.Equal([.. Enumerable.Range(0, 11).Select(i => (double)((starts[i / 4] + i % 4) % 11))], sample);
        }

        Assert.Equal(200, samples.Count);
        Assert.Contains(samples, sample => sample[0] == 10 && sample[1] == 0);
    }

    [Fact]
    public void ZeroBlockReplicatesNeedNoBuffers()
    {
        var months = Months(s_values.Length);
        var random = new Philox(7);
        double[] DrawNone() => Bootstrap.BlockReplicates<double>(s_values, Stats.Mean, months, 3, 0, random);

        Assert.Empty(DrawNone());
        var before = AllocationCounter.Start();
        var empty = DrawNone();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Empty(empty);
        Assert.Equal(new Philox(7).NextUInt64(), random.NextUInt64());
        Assert.Throws<ArgumentOutOfRangeException>("blockLength",
            () => Bootstrap.BlockReplicates<double>(s_values, Stats.Mean, months, 0, 0, random));
    }

    [Fact]
    public void BlocksOfOneValueGiveTheUsualSamples() => Assert.Equal(
        Bootstrap.Replicates<double>(s_values, Stats.Mean, 50, new Philox(3)),
        Bootstrap.BlockReplicates<double>(s_values, Stats.Mean, Months(12), 1, 50, new Philox(3)));

    [Fact]
    public void TheSpreadOfTheMeanFollowsTheMeansOfTheBlocks()
    {
        // Four whole blocks of three are independent, and each is one of the 12 circular blocks with equal chance.
        var mean = s_values.Average();
        var variance = Enumerable.Range(0, 12).Average(start =>
            Math.Pow(Enumerable.Range(0, 3).Average(i => s_values[(start + i) % 12]) - mean, 2)) / 4;
        const int Iterations = 40_000;
        var result = Bootstrap.BlockConfidenceInterval<double>(
            s_values, Stats.Mean, Months(12), 3, Iterations, new Philox(236));

        // Five standard errors of a variance from this many samples.
        Assert.Equal(1, result.StandardError * result.StandardError / variance, 5 * Math.Sqrt(2.0 / Iterations));
        Assert.Equal(3, result.BlockLength);
        Assert.Equal(mean, result.Estimate, 14);

        // By hand, the ratio to the variance from single values is 1.297, which is far outside that tolerance.
        Assert.True(variance > 1.29 * s_values.Average(value => Math.Pow(value - mean, 2)) / 12);
    }

    [Theory]
    [InlineData(BootstrapIntervalMethod.Percentile)]
    [InlineData(BootstrapIntervalMethod.Basic)]
    public void TheLimitsAreThoseOfTheReplicates(BootstrapIntervalMethod method)
    {
        var values = Bootstrap.BlockReplicates<double>(s_values, Stats.Mean, Months(12), 4, 99, new Philox(5));
        var expected = Bootstrap.ConfidenceIntervalFromReplicates(s_values.Average(), values, 0.9, method, AlternativeHypothesis.Greater);
        var actual = Bootstrap.BlockConfidenceInterval<double>(
            s_values, Stats.Mean, Months(12), 4, 99, new Philox(5), 0.9, method, AlternativeHypothesis.Greater);
        Assert.Equal(expected with { BlockLength = 4 }, actual);
        Assert.Null(expected.BlockLength);
    }

    [Fact]
    public void ArgumentsThatCannotWorkAreRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>("blockLength", () => Replicates(0, 12));
        Assert.Throws<ArgumentOutOfRangeException>("blockLength", () => Replicates(7, 12));
        Assert.Equal(5, Replicates(6, 12).Length);
        Assert.Throws<ArgumentException>("periods", () => Replicates(3, 11));
        Assert.Throws<ArgumentException>("method", () => Bootstrap.BlockConfidenceInterval<double>(s_values,
            Stats.Mean, Months(12), 3, 99, new Philox(1), method: BootstrapIntervalMethod.BiasCorrectedAndAccelerated));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => Bootstrap.BlockConfidenceInterval<double>(
            s_values, Stats.Mean, Months(12), 3, 99, new Philox(1), level: 1));
        Assert.Throws<ArgumentOutOfRangeException>("iterations", () => Bootstrap.BlockConfidenceInterval<double>(
            s_values, Stats.Mean, Months(12), 3, 1, new Philox(1)));

        static double[] Replicates(int length, int months) => Bootstrap.BlockReplicates<double>(
            s_values, Stats.Mean, Months(months), length, 5, new Philox(1));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(-1)]
    public void TheNumberOfWorkersDoesNotChangeBlocksFromASeed(int workers)
    {
        var token = TestContext.Current.CancellationToken;
        var expected = Bootstrap.BlockReplicates<double>(s_values, Stats.Mean, Months(12), 5, 2_000, 7, 1, token);
        Assert.Equal(expected,
            Bootstrap.BlockReplicates<double>(s_values, Stats.Mean, Months(12), 5, 2_000, 7, workers, token));
        foreach (var method in new[] { BootstrapIntervalMethod.Percentile, BootstrapIntervalMethod.Basic })
        {
            var limits = Bootstrap.ConfidenceIntervalFromReplicates(
                Stats.Mean<double>(s_values), expected, 0.9, method, AlternativeHypothesis.Less);
            Assert.Equal(limits with { BlockLength = 5 }, Bootstrap.BlockConfidenceInterval<double>(s_values, Stats.Mean,
                Months(12), 5, 2_000, 7, workers, 0.9, method, AlternativeHypothesis.Less, token));
        }
    }

    [Fact]
    public void BlocksFromASeedUseTheSameStreamsAsSingleValues()
    {
        var token = TestContext.Current.CancellationToken;
        Assert.Equal(Bootstrap.Replicates<double>(s_values, Stats.Mean, 60, 811, -1, token),
            Bootstrap.BlockReplicates<double>(s_values, Stats.Mean, Months(12), 1, 60, 811, -1, token));

        // One stream replays one sample.
        var values = Bootstrap.BlockReplicates<double>(s_values, Stats.Mean, Months(12), 5, 60, 811, -1, token);
        var rng = PhiloxStreams.Create(811, RandomStreamOperation.NumericsBootstrap, job: 37);
        Assert.Equal(values[37], Bootstrap.BlockReplicates<double>(s_values, Stats.Mean, Months(12), 5, 1, rng)[0]);
    }

    [Fact]
    public void BlocksFromASeedRefuseWhatCannotWork()
    {
        var token = TestContext.Current.CancellationToken;
        Assert.Throws<ArgumentOutOfRangeException>("maxDegreeOfParallelism", () => Replicates(3, 0, token));
        Assert.Throws<ArgumentOutOfRangeException>("maxDegreeOfParallelism", () => Replicates(3, -2, token));
        Assert.Throws<ArgumentOutOfRangeException>("blockLength", () => Replicates(7, 1, token));
        Assert.Throws<ArgumentException>("method", () => Interval(99, 1, BootstrapIntervalMethod.BiasCorrectedAndAccelerated));
        Assert.Throws<ArgumentOutOfRangeException>("iterations", () => Interval(1, 1, BootstrapIntervalMethod.Basic));
        Assert.Throws<ArgumentOutOfRangeException>("maxDegreeOfParallelism", () => Interval(99, 0, BootstrapIntervalMethod.Basic));
        Assert.Empty(Bootstrap.BlockReplicates<double>(s_values, Stats.Mean, Months(12), 3, 0, 1, 1, token));

        foreach (var workers in new[] { 1, 4 })
        {
            Assert.ThrowsAny<OperationCanceledException>(() => Replicates(3, workers, new CancellationToken(true)));
            using var source = new CancellationTokenSource();
            Assert.ThrowsAny<OperationCanceledException>(() => Bootstrap.BlockReplicates<double>(s_values,
                _ => { source.Cancel(); return 0; }, Months(12), 3, 500, 1, workers, source.Token));

            // The statistic's own exception arrives, and nothing wraps it.
            Assert.Throws<InvalidOperationException>(() => Bootstrap.BlockReplicates<double>(s_values,
                _ => throw new InvalidOperationException(), Months(12), 3, 500, 1, workers, token));
        }

        static double[] Replicates(int length, int workers, CancellationToken token) => Bootstrap.BlockReplicates<double>(
            s_values, Stats.Mean, Months(12), length, 5, 1, workers, token);
        static BootstrapResult Interval(int iterations, int workers, BootstrapIntervalMethod method) =>
            Bootstrap.BlockConfidenceInterval<double>(s_values, Stats.Mean, Months(12), 3, iterations, 1, workers,
                method: method, cancellationToken: TestContext.Current.CancellationToken);
    }

    /// <summary>Reproduces a trial with 120 values, whose result is in the issue that asked for the blocks.</summary>
    [Fact]
    [Trait("Tier", "Slow")]
    public void BlocksHoldTheTrueMeanMoreOftenThanSingleValues()
    {
        const int Cases = 4_000;
        const int Count = 120;
        const int Iterations = 999;
        const ulong Seed = 236;
        var periods = Months(Count);
        var (single, blocks) = (0, 0);
        Parallel.For(0, Cases, new ParallelOptions { CancellationToken = TestContext.Current.CancellationToken }, i =>
        {
            // A correlation of 0.8 between neighbors, and a true mean of zero.
            var random = new Philox(Seed, (uint)i);
            var values = new double[Count];
            values[0] = NormalDistribution.Standard.Sample(random);
            for (var t = 1; t < Count; t++)
            {
                values[t] = 0.8 * values[t - 1] + 0.6 * NormalDistribution.Standard.Sample(random);
            }

            if (Holds(Bootstrap.ConfidenceInterval<double>(values, Stats.Mean, Iterations, random)))
            {
                Interlocked.Increment(ref single);
            }

            if (Holds(Bootstrap.BlockConfidenceInterval<double>(values, Stats.Mean, periods, 10, Iterations, random)))
            {
                Interlocked.Increment(ref blocks);
            }
        });

        TestContext.Current.TestOutputHelper?.WriteLine($"Seed {Seed}, {Cases} cases. Held: {single} and {blocks}");
        Check(0.47, single);
        Check(0.82, blocks);

        static bool Holds(BootstrapResult interval) => interval.Lower <= 0 && interval.Upper >= 0;

        // Four standard errors of the difference from a trial with 2,000 cases, and half a point for its rounding.
        static void Check(double trial, int held)
        {
            var limit = 4 * Math.Sqrt(trial * (1 - trial) * (1.0 / 2_000 + 1.0 / Cases)) + 0.005;
            Assert.InRange((double)held / Cases, trial - limit, trial + limit);
        }
    }

    private static PeriodSequence Months(int count)
    {
        DateTime[] dates = [.. Enumerable.Range(0, count).Select(i => new DateTime(2000, 1, 1).AddMonths(i))];
        return PeriodSequence.Create(dates, ResamplingFrequency.Monthly);
    }
}
