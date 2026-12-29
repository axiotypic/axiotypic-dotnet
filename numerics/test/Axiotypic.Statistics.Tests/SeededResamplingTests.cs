// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

/// <summary>Checks resampling from a seed, where each replicate has its own stream and any worker can run it.</summary>
// Some of these tests need two workers at once. Parallel.For adds a second worker only when the thread pool has one
// free, so they must not share the pool with other tests.
[Collection(nameof(SeededResamplingTests))]
[CollectionDefinition(nameof(SeededResamplingTests), DisableParallelization = true)]
public sealed class SeededResamplingTests
{
    private const BootstrapIntervalMethod Bca = BootstrapIntervalMethod.BiasCorrectedAndAccelerated;
    private const int Unlimited = -1;

    private static readonly string[] s_kinds = ["independent", "samples", "pairings"];

    private static readonly JsonElement s_reference =
        ReferenceFile.Load("statistical_resampling.json").GetProperty("seeded");

    private static readonly double[] s_x = [0.3, 8.1, 1.7, 5.2, 2.9, -1.4, 11.6, 7.3, 6.8, 3.5, 17.1];
    private static readonly double[] s_y = [9.4, 8.2, -2.6, 5.5, 5.1, 18.7, 9.3, 16.9, 2.2, 1.8, 5.9];

    private delegate PermutationTestResult SeededTest(double[] x, double[] y,
        Func<ReadOnlySpan<double>, ReadOnlySpan<double>, double> statistic, int iterations, ulong seed, int workers,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided, CancellationToken token = default);

    private delegate PermutationTestResult GeneratorTest(double[] x, double[] y,
        Func<ReadOnlySpan<double>, ReadOnlySpan<double>, double> statistic, int iterations, IRandomSource rng,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> BootstrapCases => ReferenceFile.Names(s_reference.GetProperty("bootstrap"));

    public static TheoryData<string> PermutationKinds => ReferenceFile.Names(s_reference.GetProperty("permutation"));

    public static TheoryData<int> WorkerCounts => [2, 3, 16, Unlimited];

    [Theory]
    [MemberData(nameof(BootstrapCases))]
    public void EachReplicateDrawsFromItsOwnNumPyChildStream(string name)
    {
        var entry = ReferenceFile.Find(s_reference.GetProperty("bootstrap"), name);
        var sample = ReferenceFile.Doubles(entry.GetProperty("sample"));
        var expected = ReferenceFile.Doubles(entry.GetProperty("replicates"));
        var seed = entry.GetProperty("seed").GetUInt64();
        var mean = entry.GetProperty("statistic").GetString() == "mean";
        var statistic = mean ? (Func<ReadOnlySpan<double>, double>)Stats.Mean : s => Stats.Median(s);

        AssertClose(expected, Bootstrap.Replicates(sample, statistic, expected.Length, seed, Unlimited, Token));
        if (mean)
        {
            AssertClose(expected, Bootstrap.Mean(sample, expected.Length, seed, Unlimited, Token));
        }

        var interval = Bootstrap.ConfidenceInterval(sample, statistic, expected.Length, seed, Unlimited,
            cancellationToken: Token);
        var limits = ReferenceFile.Doubles(entry.GetProperty("percentile"));
        Assert.Equal(entry.GetProperty("standardError").GetDouble(), interval.StandardError, 1e-13);
        Assert.Equal(limits[0], interval.Lower, 1e-13);
        Assert.Equal(limits[1], interval.Upper, 1e-13);
    }

    [Theory]
    [MemberData(nameof(PermutationKinds))]
    public void EachPermutationDrawsFromItsOwnNumPyChildStream(string kind)
    {
        var entry = ReferenceFile.Find(s_reference.GetProperty("permutation"), kind);
        var x = ReferenceFile.Doubles(entry.GetProperty("x"));
        var y = ReferenceFile.Doubles(entry.GetProperty("y"));
        var seed = entry.GetProperty("seed").GetUInt64();
        var expected = ReferenceFile.Doubles(entry.GetProperty("draws"));
        foreach (var (alternative, tail) in new[]
        {
            (AlternativeHypothesis.TwoSided, "two-sided"),
            (AlternativeHypothesis.Less, "less"),
            (AlternativeHypothesis.Greater, "greater"),
        })
        {
            var values = new List<double>();
            var result = Seeded(kind)(
                x, y, Record(Statistic(kind), values), expected.Length, seed, 1, alternative, Token);
            Assert.Equal(entry.GetProperty("observed").GetDouble(), values[0], 1e-14);
            AssertClose(expected, values.Skip(1));
            Assert.False(result.IsExact);
            Assert.Equal(expected.Length, result.Permutations);
            Assert.Equal(alternative, result.Alternative);
            Assert.Equal(entry.GetProperty(tail).GetDouble(), result.PValue, 1e-15);
            Assert.Equal(result, Seeded(kind)(
                x, y, Statistic(kind), expected.Length, seed, Unlimited, alternative, Token));
        }
    }

    [Theory]
    [MemberData(nameof(WorkerCounts))]
    public void TheNumberOfWorkersDoesNotChangeABootstrap(int workers)
    {
        const int Iterations = 2_000;
        static double Median(ReadOnlySpan<double> sample) => Stats.Median(sample);

        Assert.Equal(Bootstrap.Mean(s_x, Iterations, 7, 1, Token), Bootstrap.Mean(s_x, Iterations, 7, workers, Token));
        // Both draw the same samples, but they add the values in a different order.
        AssertClose(Bootstrap.Mean(s_x, Iterations, 7, 1, Token),
            Bootstrap.Replicates(s_x, Stats.Mean, Iterations, 7, workers, Token));
        Assert.Equal(Bootstrap.Replicates(s_x, Median, Iterations, 7, 1, Token),
            Bootstrap.Replicates(s_x, Median, Iterations, 7, workers, Token));
        foreach (var method in Enum.GetValues<BootstrapIntervalMethod>())
        {
            var expected = Bootstrap.ConfidenceInterval(
                s_x, Median, Iterations, 7, 1, 0.9, method, cancellationToken: Token);
            Assert.True(double.IsFinite(expected.Lower) && double.IsFinite(expected.Upper));
            Assert.Equal(expected, Bootstrap.ConfidenceInterval(
                s_x, Median, Iterations, 7, workers, 0.9, method, cancellationToken: Token));
        }
    }

    [Fact]
    public void AnIntervalFollowsTheRulesForItsReplicates()
    {
        // The delete-one estimates also run on the workers, so compare with those that Jackknife finds.
        var values = Bootstrap.Replicates(s_x, Stats.Mean, 999, 31, Unlimited, Token);
        var omitted = Jackknife.Replicates(s_x, Stats.Mean);
        var estimate = Stats.Mean<double>(s_x);
        foreach (var alternative in Enum.GetValues<AlternativeHypothesis>())
        {
            var expected = Bootstrap.ConfidenceIntervalFromReplicates(estimate, values, 0.9, Bca, alternative, omitted);
            var actual = Bootstrap.ConfidenceInterval(
                s_x, Stats.Mean, 999, 31, Unlimited, 0.9, Bca, alternative, Token);
            Assert.Equal(expected, actual);
            Assert.True(double.IsFinite(actual.Lower) || double.IsFinite(actual.Upper));
        }
    }

    [Fact]
    public void OneStreamReplaysOneReplicate()
    {
        var values = Bootstrap.Replicates(s_x, Stats.Mean, 60, 811, Unlimited, Token);
        var rng = PhiloxStreams.Create(811, RandomStreamOperation.NumericsBootstrap, job: 37);
        Assert.Equal(values[37], Bootstrap.Replicates(s_x, Stats.Mean, 1, rng)[0]);
    }

    [Theory]
    [InlineData("independent", 4, 3, 35)]
    [InlineData("independent", 2, 5, 21)]
    [InlineData("independent", 1, 9, 10)]
    [InlineData("independent", 9, 1, 10)]
    [InlineData("independent", 1, 1, 2)]
    [InlineData("samples", 1, 1, 2)]
    [InlineData("samples", 7, 7, 128)]
    [InlineData("pairings", 1, 1, 1)]
    [InlineData("pairings", 2, 2, 2)]
    [InlineData("pairings", 5, 5, 120)]
    public void AnExactTestVisitsTheAssignmentsInTheOrderOfTheGeneratorOverload(string kind, int n, int m, int count)
    {
        // The statistic depends on the order within a group, so a different arrangement would change it.
        static double Positional(ReadOnlySpan<double> a, ReadOnlySpan<double> b)
        {
            var total = 0.0;
            foreach (var value in a)
            {
                total = (total * 1.25) + value;
            }

            foreach (var value in b)
            {
                total = (total * 1.25) - value;
            }

            return total;
        }

        var (x, y) = (s_x[..n], s_y[..m]);
        var expected = new List<double>();
        var actual = new List<double>();
        var result = Generated(kind)(x, y, Record(Positional, expected), count, new Philox(5));
        Assert.Equal(result, Seeded(kind)(x, y, Record(Positional, actual), count, 5, 1, token: Token));
        Assert.True(result.IsExact);
        Assert.Equal(count, result.Permutations);
        Assert.Equal(expected, actual);
        foreach (var workers in (int[])[2, Unlimited])
        {
            var visited = new ConcurrentBag<double>();
            Assert.Equal(result, Seeded(kind)(x, y, (a, b) =>
            {
                var value = Positional(a, b);
                visited.Add(value);
                return value;
            }, count, 5, workers, token: Token));
            Assert.Equal(expected.Order(), visited.Order());
        }

        Assert.False(count > 1 && Seeded(kind)(x, y, Positional, count - 1, 5, Unlimited, token: Token).IsExact);
    }

    [Fact]
    public void ALargeEnumerationKeepsTheSameOrder()
    {
        // There are 265,182,525 partitions. That count times the size of the first group does not fit in an int.
        var x = Enumerable.Range(1, 17).Select(i => (double)i).ToArray();
        var y = Enumerable.Range(18, 14).Select(i => (double)i).ToArray();
        var expected = First(statistic => PermutationTest.TwoSample(x, y, statistic, int.MaxValue, new Philox(5)));
        var actual = First(statistic =>
            PermutationTest.TwoSample(x, y, statistic, int.MaxValue, 5, 1, cancellationToken: Token));
        Assert.Equal(2_000, expected.Distinct().Count());
        Assert.Equal(expected, actual);

        // Stops a test after the observed statistic and 1,999 partitions.
        static List<string> First(Action<Func<ReadOnlySpan<double>, ReadOnlySpan<double>, double>> run)
        {
            var visited = new List<string>();
            Assert.Throws<FormatException>(() => run((a, b) =>
            {
                visited.Add($"{visited.Count == 0} {string.Join(' ', a.ToArray())} | {string.Join(' ', b.ToArray())}");
                return visited.Count == 2_000 ? throw new FormatException() : a[0];
            }));
            return visited;
        }
    }

    [Theory]
    [InlineData("independent")]
    [InlineData("samples")]
    [InlineData("pairings")]
    public void OneNonfiniteStatisticOnAnyWorkerInvalidatesThePValue(string kind)
    {
        var calls = 0;
        var result = Seeded(kind)(s_x, s_y, (_, _) => Interlocked.Increment(ref calls) == 400 ? double.NaN : 1,
            999, 3, Unlimited, token: Token);
        Assert.Equal(1_000, calls);
        Assert.Equal(999, result.Permutations);
        Assert.True(double.IsNaN(result.PValue));
    }

    [Fact]
    public void TensorsAndSeriesGiveTheResultsOfSpans()
    {
        var mixed = new double[22];
        for (var i = 0; i < 11; i++)
        {
            (mixed[2 * i], mixed[(2 * i) + 1]) = (s_x[i], s_y[i]);
        }

        // Both columns have a stride of two.
        var x = new ReadOnlyTensorSpan<double>(mixed, [11], [2]);
        var y = new ReadOnlyTensorSpan<double>(mixed.AsSpan(1), [11], [2]);
        var (a, b) = (Series.Create(s_x), Series.Create(s_y));
        static double Median(ReadOnlySpan<double> s) => Stats.Median(s);

        var means = Bootstrap.Mean(s_x, 50, 9, 2, Token);
        Assert.Equal(means, Bootstrap.Mean(x, 50, 9, 2, Token));
        Assert.Equal(means, Bootstrap.Mean(a, 50, 9, 2, Token));
        var values = Bootstrap.Replicates(s_x, Median, 50, 9, 2, Token);
        Assert.Equal(values, Bootstrap.Replicates(x, Median, 50, 9, 2, Token));
        Assert.Equal(values, Bootstrap.Replicates(a, Median, 50, 9, 2, Token));
        const AlternativeHypothesis Greater = AlternativeHypothesis.Greater;
        var interval = Bootstrap.ConfidenceInterval(s_x, Median, 50, 9, 2, 0.8, Bca, Greater, Token);
        Assert.Equal(interval, Bootstrap.ConfidenceInterval(x, Median, 50, 9, 2, 0.8, Bca, Greater, Token));
        Assert.Equal(interval, Bootstrap.ConfidenceInterval(a, Median, 50, 9, 2, 0.8, Bca, Greater, Token));

        var (difference, correlation) = (Statistic("independent"), Statistic("pairings"));
        var independent = PermutationTest.TwoSample(s_x, s_y, difference, 50, 9, 2, Greater, Token);
        Assert.Equal(independent, PermutationTest.TwoSample(x, y, difference, 50, 9, 2, Greater, Token));
        Assert.Equal(independent, PermutationTest.TwoSample(a, b, difference, 50, 9, 2, Greater, Token));
        var paired = PermutationTest.Paired(s_x, s_y, difference, 50, 9, 2, Greater, Token);
        Assert.Equal(paired, PermutationTest.Paired(x, y, difference, 50, 9, 2, Greater, Token));
        Assert.Equal(paired, PermutationTest.Paired(a, b, difference, 50, 9, 2, Greater, Token));
        var pairings = PermutationTest.Pairings(s_x, s_y, correlation, 50, 9, 2, Greater, Token);
        Assert.Equal(pairings, PermutationTest.Pairings(x, y, correlation, 50, 9, 2, Greater, Token));
        Assert.Equal(pairings, PermutationTest.Pairings(a, b, correlation, 50, 9, 2, Greater, Token));
    }

    [Fact]
    public void MissingValuesAndZeroIterationsFollowTheGeneratorOverloads()
    {
        NaInt<int>[] sample = [1, 9, NaInt<int>.Na, 3, -2];
        var means = Bootstrap.Mean(sample, 200, 18, Unlimited, Token);
        Assert.Contains(double.NaN, means);
        Assert.Contains(means, double.IsFinite);
        Assert.Equal(means,
            Bootstrap.Replicates(sample, Stats.Mean<NaInt<int>, double>, 200, 18, Unlimited, Token));

        Assert.Empty(Bootstrap.Mean(s_x, 0, 18, Unlimited, Token));
        Assert.Empty(Bootstrap.Replicates(s_x, _ => throw new InvalidOperationException(), 0, 18, Unlimited, Token));
    }

    [Fact]
    public void OneWorkerStaysOnTheCallingThread()
    {
        var caller = Environment.CurrentManagedThreadId;
        double Check(ReadOnlySpan<double> sample)
        {
            Assert.Equal(caller, Environment.CurrentManagedThreadId);
            return Stats.Mean(sample);
        }

        _ = Bootstrap.ConfidenceInterval(s_x, Check, 500, 1, 1, method: Bca, cancellationToken: Token);
        _ = PermutationTest.TwoSample(s_x, s_y, (a, b) => Check(a) - Check(b), 500, 1, 1, cancellationToken: Token);
    }

    [Fact]
    public async Task SeveralWorkersEvaluateTheStatisticAtTheSameTimeWithinTheLimit()
    {
        using var both = new Barrier(2);
        var met = 0;
        var running = 0;
        var most = 0;
        double Statistic(ReadOnlySpan<double> sample)
        {
            var now = Interlocked.Increment(ref running);
            lock (both)
            {
                most = Math.Max(most, now);
            }

            // The first evaluation waits until another worker arrives. If none does, no later one waits.
            if (Volatile.Read(ref met) == 0)
            {
                Volatile.Write(ref met, both.SignalAndWait(TimeSpan.FromSeconds(30), Token) ? 1 : -1);

                // Stay a little longer. A third worker, which the limit rules out, would then overlap with these two.
                Thread.Sleep(50);
            }

            Interlocked.Decrement(ref running);
            return sample[0];
        }

        // The second worker needs a thread from the pool. Give it the one that runs this test: run the first worker on
        // a thread outside the pool, and await the result.
        _ = await Task.Factory.StartNew(() => Bootstrap.Replicates(s_x, Statistic, 200, 1, 2, Token), Token,
            TaskCreationOptions.LongRunning, TaskScheduler.Default).ConfigureAwait(true);
        Assert.Equal(1, met);
        Assert.Equal(2, most);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(2, true)]
    [InlineData(Unlimited, false)]
    [InlineData(Unlimited, true)]
    public void TheEarliestReplicateThatFailsIsTheOneReported(int workers, bool laterFailsFirst)
    {
        // The second of two workers starts halfway, beyond the first replicate to fail.
        const int Iterations = 600;
        var means = Bootstrap.Replicates(s_x, Stats.Mean, Iterations, 7, 1, Token);
        var limit = means.Order().ElementAt(Iterations - 40);
        var first = Array.FindIndex(means, mean => mean > limit);
        Assert.InRange(first, 1, Iterations / 2);
        Assert.Single(means, mean => mean == means[0]);
        var waiting = 0;
        var failed = 0;
        double Statistic(ReadOnlySpan<double> sample)
        {
            var mean = Stats.Mean(sample);
            if (laterFailsFirst && mean == means[0])
            {
                // The first replicate to fail comes after this one, so it cannot start yet. The pause lets the loop
                // record the later failure, so a loop that then stopped at once would miss the first.
                WaitFor(ref failed);
                Thread.Sleep(50);
            }

            if (mean == means[first])
            {
                if (!laterFailsFirst)
                {
                    WaitFor(ref waiting);
                }

                Volatile.Write(ref failed, 1);
                throw new FormatException("first");
            }

            if (mean > limit)
            {
                if (!laterFailsFirst)
                {
                    Volatile.Write(ref waiting, 1);
                    WaitFor(ref failed);
                    Thread.Sleep(50);
                }

                Volatile.Write(ref failed, 1);
                throw new FormatException("later");
            }

            return mean;
        }

        var error = Assert.Throws<FormatException>(() =>
            Bootstrap.Replicates(s_x, Statistic, Iterations, 7, workers, Token));
        Assert.Equal("first", error.Message);
        Assert.Contains(nameof(Statistic), error.StackTrace, StringComparison.Ordinal);

        // One worker has nothing to wait for. Others give up after a while and then prove less.
        void WaitFor(ref int flag)
        {
            var clock = Stopwatch.StartNew();
            while (workers != 1 && Volatile.Read(ref flag) == 0 && clock.Elapsed < TimeSpan.FromSeconds(5))
            {
                Thread.Yield();
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(Unlimited)]
    public void EachMethodPropagatesWhatTheStatisticThrows(int workers)
    {
        var calls = 0;
        double Single(ReadOnlySpan<double> sample) =>
            Interlocked.Increment(ref calls) > 20 ? throw new FormatException() : sample[0];
        double Pair(ReadOnlySpan<double> a, ReadOnlySpan<double> b) => Single(a);

        Assert.Throws<FormatException>(() => Bootstrap.Replicates(s_x, Single, 90, 7, workers, Token));
        calls = 0;
        Assert.Throws<FormatException>(() =>
            Bootstrap.ConfidenceInterval(s_x, Single, 90, 7, workers, cancellationToken: Token));
        Assert.Throws<FormatException>(() => Bootstrap.ConfidenceInterval(s_x,
            sample => sample.Length < s_x.Length ? throw new FormatException() : sample[0], 90, 7, workers,
            method: Bca, cancellationToken: Token));
        foreach (var kind in s_kinds)
        {
            calls = 0;
            Assert.Throws<FormatException>(() => Seeded(kind)(s_x, s_y, Pair, 90, 7, workers, token: Token));
            calls = 0;
            Assert.Throws<FormatException>(() => Seeded(kind)(s_x[..5], s_y[..5], Pair, 300, 7, workers, token: Token));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(Unlimited)]
    public void CancellationStopsTheLoopAndKeepsTheToken(int workers)
    {
        const int Iterations = 1_000_000;
        var calls = 0;
        CancellationTokenSource? source = null;
        double Single(ReadOnlySpan<double> sample)
        {
            if (Interlocked.Increment(ref calls) == 50)
            {
                source!.Cancel();
            }

            return sample[0];
        }

        double Pair(ReadOnlySpan<double> a, ReadOnlySpan<double> b) => Single(a);

        Stops(token => Bootstrap.Replicates(s_x, Single, Iterations, 7, workers, token));
        Stops(token => Bootstrap.ConfidenceInterval(s_x, Single, Iterations, 7, workers, cancellationToken: token));
        foreach (var kind in s_kinds)
        {
            Stops(token => Seeded(kind)(s_x, s_y, Pair, Iterations, 7, workers, token: token));
        }

        // The delete-one estimates of BCa stop too.
        var values = new double[2_000];
        new Pcg64Dxsm(1).Fill(values);
        Stops(token => Bootstrap.ConfidenceInterval(values,
            sample => sample.Length < values.Length ? Single(sample) : sample[0], 100, 7, workers, method: Bca,
            cancellationToken: token), values.Length);

        void Stops(Action<CancellationToken> run, int limit = Iterations)
        {
            using var current = new CancellationTokenSource();
            source = current;
            calls = 0;
            var error = Assert.Throws<OperationCanceledException>(() => run(current.Token));
            Assert.Equal(current.Token, error.CancellationToken);
            Assert.InRange(calls, 50, workers == 1 ? 50 : limit - 1);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(Unlimited)]
    public void ACancellationDuringAReplicateHasTheSameOutcomeForAnyNumberOfWorkers(int workers)
    {
        const int Iterations = 200;
        // The statistic that cancels also fails.
        Assert.Throws<FormatException>(() => Run(50, fail: true));

        // The replicate that cancels is the last one to run.
        Assert.Throws<OperationCanceledException>(() => Run(Iterations, fail: false));

        void Run(int last, bool fail)
        {
            using var source = new CancellationTokenSource();
            var calls = 0;
            Bootstrap.Replicates(s_x, sample =>
            {
                if (Interlocked.Increment(ref calls) == last)
                {
                    source.Cancel();
                    return fail ? throw new FormatException() : sample[0];
                }

                return sample[0];
            }, Iterations, 7, workers, source.Token);
        }
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 2)]
    [InlineData(1, Unlimited)]
    [InlineData(1_000, 1)]
    [InlineData(1_000, 2)]
    [InlineData(1_000, Unlimited)]
    public async Task ACancellationCountsBeforeItsCallbacksRun(int iterations, int workers)
    {
        using var source = new CancellationTokenSource();
        using var gate = new ManualResetEventSlim();
        var limit = TimeSpan.FromSeconds(30);
        var calls = 0;
        var cancellation = Task.CompletedTask;
        double Statistic(ReadOnlySpan<double> sample)
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                // The newest callback runs first, so this one holds back the one that stops Parallel.For.
                source.Token.Register(() => gate.Wait(limit));
                cancellation = source.CancelAsync();
            }

            SpinWait.SpinUntil(() => source.IsCancellationRequested, limit);
            return sample[0];
        }

        try
        {
            var error = Assert.Throws<OperationCanceledException>(() =>
                Bootstrap.Replicates(s_x, Statistic, iterations, 7, workers, source.Token));
            Assert.Equal(source.Token, error.CancellationToken);

            // Each worker finishes at most the replicate that it was running.
            Assert.InRange(calls, 1, workers > 0 ? workers : Math.Max(1, iterations - 1));
        }
        finally
        {
            gate.Set();
            await cancellation.ConfigureAwait(true);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(Unlimited)]
    public void ACancellationByTheFirstEstimateStopsBeforeTheReplicates(int workers)
    {
        // Room for this many replicates would not fit in an array.
        const int Iterations = int.MaxValue;
        var calls = 0;
        CancellationTokenSource? source = null;
        double Single(ReadOnlySpan<double> sample)
        {
            calls++;
            source!.Cancel();
            return sample[0];
        }

        double Pair(ReadOnlySpan<double> a, ReadOnlySpan<double> b) => Single(a);

        Stops(token => Bootstrap.ConfidenceInterval(s_x, Single, Iterations, 7, workers, cancellationToken: token));
        foreach (var kind in s_kinds)
        {
            Stops(token => Seeded(kind)(s_x, s_y, Pair, Iterations, 7, workers, token: token));
        }

        void Stops(Action<CancellationToken> run)
        {
            using var current = new CancellationTokenSource();
            source = current;
            calls = 0;
            Assert.Throws<OperationCanceledException>(() => run(current.Token));
            Assert.Equal(1, calls);
        }
    }

    [Fact]
    public void ZeroDrawsLeaveABroadcastSampleInPlace()
    {
        // A broadcast of one value has more elements than any array can hold.
        var view = new ReadOnlyTensorSpan<double>((double[])[1], [int.MaxValue], [0]);
        var rng = new Philox(7);
        var means = new ResamplingProgress();
        var replicates = new ResamplingProgress();
        Assert.Empty(Bootstrap.Mean(view, 0, rng));
        Assert.Empty(Bootstrap.Replicates(view, Stats.Mean, 0, rng));
        Assert.Empty(Bootstrap.Mean(view, means, 0, 7, 2, Token));
        Assert.Empty(Bootstrap.Replicates(view, Stats.Mean, replicates, 0, 7, 2, Token));
        var expected = new ResamplingSnapshot(0, 0, false);
        Assert.Equal(expected, means.Read());
        Assert.Equal(expected, replicates.Read());
        Assert.Equal(new Philox(7).NextUInt32(), rng.NextUInt32());
    }

    [Fact]
    public void InvalidArgumentsAreRejectedBeforeGatheringABroadcastSample()
    {
        static ReadOnlyTensorSpan<double> View() => new((double[])[1], [int.MaxValue], [0]);
        static double Difference(ReadOnlySpan<double> a, ReadOnlySpan<double> b) => a[0] - b[0];
        var rng = new Philox(7);
        var progress = new ResamplingProgress();
        Assert.Throws<ArgumentOutOfRangeException>("iterations", () => Bootstrap.Mean(View(), -1, rng));
        Assert.Throws<ArgumentOutOfRangeException>("maxDegreeOfParallelism", () =>
            Bootstrap.Replicates(View(), Stats.Mean, progress, 0, 7, 0, Token));
        Assert.Throws<ArgumentOutOfRangeException>("level", () =>
            Bootstrap.ConfidenceInterval(View(), Stats.Mean, 2, rng, level: 1));
        Assert.Throws<ArgumentOutOfRangeException>("iterations", () =>
            Bootstrap.ConfidenceInterval(View(), Stats.Mean, progress, 1, 7, 1, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("statistic", () => Jackknife.Replicates(View(), null!));
        Assert.Throws<ArgumentNullException>("statistic", () => Jackknife.Estimate(View(), null!));
        Assert.Throws<ArgumentOutOfRangeException>("iterations", () =>
            PermutationTest.Paired(View(), View(), Difference, 0, rng));
        Assert.Throws<ArgumentOutOfRangeException>("maxDegreeOfParallelism", () =>
            PermutationTest.Pairings(View(), View(), Difference, progress, 1, 7, 0, cancellationToken: Token));
        Assert.Equal(default, progress.Read());
    }

    [Fact]
    public void ACanceledTokenStopsBeforeATensorIsGathered()
    {
        // The view repeats one stored value, and its elements would not fit in an array.
        var token = new CancellationToken(canceled: true);
        static ReadOnlyTensorSpan<double> View() => new((double[])[1], [int.MaxValue], [0]);
        static double Single(ReadOnlySpan<double> sample) => sample[0];
        static double Pair(ReadOnlySpan<double> a, ReadOnlySpan<double> b) => a[0] - b[0];

        Stops(() => Bootstrap.Mean(View(), 9, 1, 1, token));
        Stops(() => Bootstrap.Replicates(View(), Single, 9, 1, 1, token));
        Stops(() => Bootstrap.ConfidenceInterval(View(), Single, 9, 1, 1, cancellationToken: token));
        Stops(() => PermutationTest.TwoSample(View(), View(), Pair, 9, 1, 1, cancellationToken: token));
        Stops(() => PermutationTest.Paired(View(), View(), Pair, 9, 1, 1, cancellationToken: token));
        Stops(() => PermutationTest.Pairings(View(), View(), Pair, 9, 1, 1, cancellationToken: token));

        static void Stops(Func<object> run) => Assert.Throws<OperationCanceledException>(run);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(Unlimited)]
    public void NoReplicatesCopyNothing(int workers)
    {
        var sample = new double[10_000];
        static double First(ReadOnlySpan<double> values) => values[0];
        Func<ReadOnlySpan<double>, double> statistic = First;
        var before = AllocationCounter.Start();
        var means = Bootstrap.Mean(sample, 0, 1, workers, CancellationToken.None);
        var values = Bootstrap.Replicates(sample, statistic, 0, 1, workers, CancellationToken.None);
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Empty(means);
        Assert.Empty(values);

        // A copy of the sample takes 80,000 bytes. The delegates of Mean take a few.
        Assert.InRange(bytes, 0, 1_000);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(Unlimited)]
    public void AWorkerThatCannotCreateItsBuffersThrowsItsOwnException(int workers)
    {
        var finished = 0;
        Assert.Throws<InsufficientMemoryException>(() => ReplicateLoop.Run<double[]>(200, workers,
            () => throw new InsufficientMemoryException(), (_, _) => { }, _ => Interlocked.Increment(ref finished),
            null, Token));
        Assert.Equal(0, finished);
    }

    [Fact]
    public void ACanceledTokenStopsEveryMethodBeforeTheStatisticRuns()
    {
        var token = new CancellationToken(canceled: true);
        static double Single(ReadOnlySpan<double> sample) => throw new InvalidOperationException();
        static double Pair(ReadOnlySpan<double> a, ReadOnlySpan<double> b) => throw new InvalidOperationException();
        foreach (var workers in (int[])[1, Unlimited])
        {
            Assert.Throws<OperationCanceledException>(() => Bootstrap.Mean(s_x, 9, 1, workers, token));
            Assert.Throws<OperationCanceledException>(() => Bootstrap.Replicates(s_x, Single, 9, 1, workers, token));
            Assert.Throws<OperationCanceledException>(() =>
                Bootstrap.ConfidenceInterval(s_x, Single, 9, 1, workers, cancellationToken: token));
            foreach (var kind in s_kinds)
            {
                Assert.Throws<OperationCanceledException>(() =>
                    Seeded(kind)(s_x, s_y, Pair, 9, 1, workers, token: token));
            }
        }
    }

    [Fact]
    public void ArgumentsAreCheckedBeforeTheStatisticRuns()
    {
        static double Single(ReadOnlySpan<double> sample) => throw new InvalidOperationException();
        static double Pair(ReadOnlySpan<double> a, ReadOnlySpan<double> b) => throw new InvalidOperationException();
        foreach (var workers in (int[])[0, -2, int.MinValue])
        {
            const string Name = "maxDegreeOfParallelism";
            Assert.Throws<ArgumentOutOfRangeException>(Name, () => Bootstrap.Mean(s_x, 9, 1, workers, Token));
            Assert.Throws<ArgumentOutOfRangeException>(Name, () =>
                Bootstrap.Replicates(s_x, Single, 9, 1, workers, Token));
            Assert.Throws<ArgumentOutOfRangeException>(Name, () =>
                Bootstrap.ConfidenceInterval(s_x, Single, 9, 1, workers, cancellationToken: Token));
            foreach (var kind in s_kinds)
            {
                Assert.Throws<ArgumentOutOfRangeException>(Name, () =>
                    Seeded(kind)(s_x, s_y, Pair, 9, 1, workers, token: Token));
            }
        }

        double[] none = [];
        Assert.Throws<EmptySequenceException>(() => Bootstrap.Mean(none, 9, 1, 1, Token));
        Assert.Throws<EmptySequenceException>(() => Bootstrap.Replicates(none, Single, 9, 1, 1, Token));
        Assert.Throws<EmptySequenceException>(() =>
            Bootstrap.ConfidenceInterval(none, Single, 9, 1, 1, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("iterations", () => Bootstrap.Mean(s_x, -1, 1, 1, Token));
        Assert.Throws<ArgumentOutOfRangeException>("iterations", () =>
            Bootstrap.Replicates(s_x, Single, -1, 1, 1, Token));
        Assert.Throws<ArgumentOutOfRangeException>("iterations", () =>
            Bootstrap.ConfidenceInterval(s_x, Single, 1, 1, 1, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("statistic", () =>
            Bootstrap.Replicates<double>(s_x, null!, 9, 1, 1, Token));
        Assert.Throws<ArgumentNullException>("statistic", () =>
            Bootstrap.ConfidenceInterval<double>(s_x, null!, 9, 1, 1, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("level", () =>
            Bootstrap.ConfidenceInterval(s_x, Single, 9, 1, 1, 1, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("method", () => Bootstrap.ConfidenceInterval(
            s_x, Single, 9, 1, 1, 0.9, (BootstrapIntervalMethod)9, cancellationToken: Token));
        Assert.Throws<NumericsArgumentException>(() =>
            Bootstrap.ConfidenceInterval([1.0], Single, 9, 1, 1, method: Bca, cancellationToken: Token));
        IReadOnlySeries<double> missing = null!;
        Assert.Throws<ArgumentNullException>("sample", () => Bootstrap.Mean(missing, 9, 1, 1, Token));
        Assert.Throws<ArgumentNullException>("sample", () => Bootstrap.Replicates(missing, Single, 9, 1, 1, Token));
        Assert.Throws<ArgumentNullException>("sample", () =>
            Bootstrap.ConfidenceInterval(missing, Single, 9, 1, 1, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("x", () =>
            PermutationTest.TwoSample(missing, missing, Pair, 9, 1, 1, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("x", () =>
            PermutationTest.Paired(missing, missing, Pair, 9, 1, 1, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("x", () =>
            PermutationTest.Pairings(missing, missing, Pair, 9, 1, 1, cancellationToken: Token));

        foreach (var kind in s_kinds)
        {
            var test = Seeded(kind);
            Assert.Throws<ArgumentNullException>("statistic", () => test(s_x, s_y, null!, 9, 1, 1, token: Token));
            Assert.Throws<ArgumentOutOfRangeException>("iterations", () => test(s_x, s_y, Pair, 0, 1, 1, token: Token));
            Assert.Throws<ArgumentOutOfRangeException>("alternative", () =>
                test(s_x, s_y, Pair, 9, 1, 1, (AlternativeHypothesis)9, Token));
            Assert.Throws<EmptySequenceException>(() => test(s_x, none, Pair, 9, 1, 1, token: Token));
        }

        Assert.Throws<NumericsArgumentException>(() =>
            PermutationTest.Paired(s_x, s_y.AsSpan(1), Pair, 9, 1, 1, cancellationToken: Token));
        Assert.Throws<NumericsArgumentException>(() =>
            PermutationTest.Pairings(s_x, s_y.AsSpan(1), Pair, 9, 1, 1, cancellationToken: Token));
    }

    private static SeededTest Seeded(string kind) => kind switch
    {
        "independent" => (x, y, statistic, iterations, seed, workers, alternative, token) =>
            PermutationTest.TwoSample(x, y, statistic, iterations, seed, workers, alternative, token),
        "samples" => (x, y, statistic, iterations, seed, workers, alternative, token) =>
            PermutationTest.Paired(x, y, statistic, iterations, seed, workers, alternative, token),
        "pairings" => (x, y, statistic, iterations, seed, workers, alternative, token) =>
            PermutationTest.Pairings(x, y, statistic, iterations, seed, workers, alternative, token),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static GeneratorTest Generated(string kind) => kind switch
    {
        "independent" => (x, y, statistic, iterations, rng, alternative) =>
            PermutationTest.TwoSample(x, y, statistic, iterations, rng, alternative),
        "samples" => (x, y, statistic, iterations, rng, alternative) =>
            PermutationTest.Paired(x, y, statistic, iterations, rng, alternative),
        "pairings" => (x, y, statistic, iterations, rng, alternative) =>
            PermutationTest.Pairings(x, y, statistic, iterations, rng, alternative),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static Func<ReadOnlySpan<double>, ReadOnlySpan<double>, double> Statistic(string kind) =>
        kind == "pairings"
            ? Stats.PearsonCorrelation
            : (a, b) => Stats.Mean(a) - Stats.Mean(b);

    private static Func<ReadOnlySpan<double>, ReadOnlySpan<double>, double> Record(
        Func<ReadOnlySpan<double>, ReadOnlySpan<double>, double> statistic, List<double> values) => (a, b) =>
        {
            var value = statistic(a, b);
            values.Add(value);
            return value;
        };

    private static void AssertClose(IEnumerable<double> expected, IEnumerable<double> actual)
    {
        Assert.Equal(expected.Count(), actual.Count());
        foreach (var (a, b) in expected.Zip(actual))
        {
            Assert.Equal(a, b, 1e-13);
        }
    }
}
