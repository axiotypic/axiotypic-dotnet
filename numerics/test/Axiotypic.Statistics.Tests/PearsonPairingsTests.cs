// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

public sealed class PearsonPairingsTests
{
    private const AlternativeHypothesis Greater = AlternativeHypothesis.Greater;
    private const AlternativeHypothesis Less = AlternativeHypothesis.Less;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void WholeTenthsAndDecimalTenthsTieWhereBinaryFractionsDiffer()
    {
        var rng = new Philox(42);
        int[] x = [0, 1, 2];
        int[] y = [1, 3, 2];
        Assert.Equal(3.0 / 6, PermutationTest.PearsonPairings(x, y, 6, rng, Greater).PValue);
        Assert.Equal(3.0 / 6, PermutationTest.PearsonPairings<long>([0, 1, 2], [1, 3, 2], 6, rng, Greater).PValue);
        Assert.Equal(3.0 / 6, PermutationTest.PearsonPairings<decimal>([0, 1, 2], [1, 3, 2], 6, rng, Greater).PValue);

        decimal[] positions = [0m, 1m, 2m];
        decimal[] readings = [0.1m, 0.30m, 0.2m];
        var result = PermutationTest.PearsonPairings(positions, readings, 6, rng, Greater);
        Assert.Equal(3.0 / 6, result.PValue);
        Assert.Equal(Stats.PearsonCorrelation<decimal, decimal, double>(positions, readings), result.Statistic);
        Assert.Equal(2.0 / 6, PermutationTest.PearsonPairings<double>([0, 1, 2], [0.1, 0.3, 0.2], 6, rng, Greater).PValue);
    }

    [Fact]
    public void AdjacentLongValuesStayDistinctForArraysAndInlineCollections()
    {
        long[] x = [9007199254740992L, 9007199254740993L, 9007199254740994L];
        var rng = new Philox(42);
        var result = PermutationTest.PearsonPairings(x, x, 6, rng, Greater);
        Assert.Equal(1.0 / 6, result.PValue);
        Assert.Equal(Stats.PearsonCorrelation<long, long, double>(x, x), result.Statistic);
        Assert.Equal(result, PermutationTest.PearsonPairings(
            [9007199254740992L, 9007199254740993L, 9007199254740994L],
            [9007199254740992L, 9007199254740993L, 9007199254740994L], 6, rng, Greater));
        var rounded = Array.ConvertAll(x, value => (double)value);
        Assert.Equal(2.0 / 6, PermutationTest.PearsonPairings(rounded, rounded, 6, rng, Greater).PValue);
        var series = Series.Create(x);
        Assert.Equal(result, PermutationTest.PearsonPairings(series, series, 6, 42, 1, Greater, Token));
    }

    [Fact]
    public void StridedDecimalSamplesKeepDifferencesInTheLastDigit()
    {
        const decimal last = decimal.MaxValue;
        decimal[] storage = [last - 2, 0, last - 1, 0, last];
        var x = new ReadOnlyTensorSpan<decimal>(storage, [3], [2]);
        var progress = new ResamplingProgress();
        var result = PermutationTest.PearsonPairings(x, x, progress, 6, 42, 3, Greater, Token);
        Assert.Equal(1.0 / 6, result.PValue);
        Assert.Equal(1, result.Statistic);
        Assert.Equal(new ResamplingSnapshot(6, 6, false), progress.Read());
    }

    [Theory]
    [InlineData(100_000)]
    [InlineData(1_000_000)]
    [InlineData(10_000_000)]
    [InlineData(100_000_000)]
    [InlineData(1_000_000_000)]
    public void OnlyOneOrderOfDistinctValuesGivesPerfectCorrelation(double last)
    {
        double[] x = [0, 1, 2, 3, 4, last];
        var rng = new Philox(42);
        var result = PermutationTest.PearsonPairings(x, x, 720, rng, Greater);
        Assert.Equal(Stats.PearsonCorrelation(x, x), result.Statistic);
        Assert.Equal(1.0 / 720, result.PValue);
        Assert.True(result.IsExact);
        Assert.Equal(720, result.Permutations);
        Assert.Equal(new Philox(42).NextUInt32(), rng.NextUInt32());
        Assert.Equal(result, PermutationTest.PearsonPairings(x, x, 720, 42, 3, Greater, Token));
    }

    [Fact]
    public void BothTailsIncludeAllTwelveOrdersTiedAtZeroCorrelation()
    {
        double[] x = [0, 1, 2, 3, 4, 10];
        double[] y = [4, 1, 0, 3, 5, 2];
        Assert.Equal((354, 12, 354), Enumerate(x, y));
        var rng = new Philox(11);
        foreach (var alternative in new[] { Less, Greater })
        {
            var result = PermutationTest.PearsonPairings(x, y, 720, rng, alternative);
            Assert.Equal(366.0 / 720, result.PValue);
            Assert.Equal(Stats.PearsonCorrelation(x, y), result.Statistic);
        }

        Assert.Equal(1, PermutationTest.PearsonPairings(x, y, 720, rng).PValue);
    }

    [Fact]
    public void EqualValuesAtDifferentPositionsCountSeparately()
    {
        double[] x = [0, 1, 1, 3, 4, 1e9];
        var negative = Array.ConvertAll(x, v => -v);
        var rng = new Philox(123);
        Assert.Equal(2.0 / 720, PermutationTest.PearsonPairings(x, x, 720, rng, Greater).PValue);
        Assert.Equal(2.0 / 720, PermutationTest.PearsonPairings(x, negative, 720, rng, Less).PValue);
        Assert.Equal(4.0 / 720, PermutationTest.PearsonPairings(x, x, 720, rng).PValue);
    }

    [Fact]
    public void OrderAgreesWithIntegerProductsEvenWhenDoubleProductsOverflowOrUnderflow()
    {
        Check([0, 1, 2], [0.1, 0.3, 0.2]);
        Check([1, -2, 3, 4], [2, -1, 3, -4], double.Epsilon);
        Check([1, -2, 3, 4], [2, -1, 3, -4], Math.ScaleB(1, 1020));
        var huge = double.MaxValue;
        var tiny = double.Epsilon;
        Check([-huge, huge, 0, tiny, -tiny], [huge, huge, tiny, -tiny, 0]);

        static void Check(double[] x, double[] y, double scale = 1)
        {
            x = Array.ConvertAll(x, value => value * scale);
            y = Array.ConvertAll(y, value => value * scale);
            var (less, equal, greater) = Enumerate(x, y);
            var total = less + equal + greater;
            var rng = new Philox(42);
            var lower = PermutationTest.PearsonPairings(x, y, total, rng, Less);
            var upper = PermutationTest.PearsonPairings(x, y, total, rng, Greater);
            Assert.Equal((less + equal) / (double)total, lower.PValue);
            Assert.Equal((greater + equal) / (double)total, upper.PValue);
            Assert.Equal(Stats.PearsonCorrelation(x, y), upper.Statistic);
        }
    }

    [Fact]
    public void TheBoundCoversEveryOrderAndRejectsTheFirstSumOutsideUInt128()
    {
        // Four times (2^63)^2 is one more than UInt128.MaxValue. The repeated values give real ties.
        BigInteger limit = BigInteger.One << 63;
        BigInteger[] below = [0, 1, 1, limit - 1];
        BigInteger[] above = [0, 1, 1, limit];
        Assert.NotNull(PermutationTest.ReduceProducts(below, below, out _, out _));
        Assert.Null(PermutationTest.ReduceProducts(above, above, out _, out _));

        // One count can exceed 64 bits even when every possible sum fits in 128 bits.
        BigInteger[] wide = [0, 1, 1, BigInteger.One << 64];
        BigInteger[] small = [0, 1, 1, 2];
        Assert.Null(PermutationTest.ReduceProducts(wide, small, out _, out _));
        Assert.Null(PermutationTest.ReduceProducts(small, wide, out _, out _));
    }

    [Fact]
    public void EachSampleCanHaveItsOwnOffsetAndStep()
    {
        var offset = BigInteger.One << 200;
        var step = BigInteger.Pow(10, 28);
        BigInteger[] x = [-offset, 0, offset, 0];
        BigInteger[] y = [offset + step, offset, offset + 3 * step, offset + step];
        var reduced = Assert.NotNull(PermutationTest.ReduceProducts(x, y, out _, out _));
        Assert.Equal([0UL, 1, 2, 1], reduced.X);
        Assert.Equal([1UL, 0, 3, 1], reduced.Y);
    }

    [Fact]
    public void WideProductsDistinguishATrueTieFromAnUnderflowingDifference()
    {
        // Swapping zero and epsilon reduces the sum by epsilon squared. The two epsilons can exchange places.
        double[] x = [0, double.Epsilon, double.Epsilon, 1, 2, 3];
        Assert.Null(PermutationTest.ReduceProducts(x, x, out _, out var second));
        Assert.Null(second);
        Assert.Equal((718, 2, 0), Enumerate(x, x));
        var test = PermutationTest.PearsonPairings(x, x, 720, new Philox(42), Greater);
        Assert.Equal(2.0 / 720, test.PValue);
        Assert.Equal(test, PermutationTest.PearsonPairings(x, x, 720, 42, 3, Greater, Token));
    }

    [Fact]
    public void ReductionDependsOnTypeAndSampleSizeForSampledTests()
    {
        CheckCutoff<double>(128, 64);
        CheckCutoff<double>(4_095, 64);
        CheckCutoff<double>(4_096, 128);
        CheckCutoff<double>(65_536, 128);
        CheckCutoff<int>(128, 16);
        CheckCutoff<long>(128, 8);
        CheckCutoff<decimal>(128, 8);

        static void CheckCutoff<T>(int length, int minimum)
        {
            Assert.False(PermutationTest.ShouldReduceProducts<T>(length, minimum - 1));
            Assert.True(PermutationTest.ShouldReduceProducts<T>(length, minimum));
            Assert.True(PermutationTest.ShouldReduceProducts<T>(3, 6));
        }
    }

    [Fact]
    public void ShortRunsFollowTheSameAssignmentRulesWithAndWithoutReduction()
    {
        foreach (var budget in new[] { 7, 8, 15, 16, 63, 64 })
        {
            CheckAssignments<double>([0, 1, 2, 3, 4, 10], [4, 1, 0, 3, 5, 2], budget, Greater);
            CheckAssignments<int>([0, 1, 2, 3, 4, 10], [4, 1, 0, 3, 5, 2], budget, Greater);
            CheckAssignments<long>([0, 1, 2, 3, 4, 10], [4, 1, 0, 3, 5, 2], budget, Greater);
            CheckAssignments<decimal>([0, 1, 2, 3, 4, 10], [4, 1, 0, 3, 5, 2], budget, Greater);
        }
    }

    [Theory]
    [InlineData(719, Greater)]
    [InlineData(719, Less)]
    [InlineData(720, Greater)]
    [InlineData(720, Less)]
    public void BothTailsMatchTheOrdersDrawnOrEnumerated(int budget, AlternativeHypothesis alternative)
    {
        CheckAssignments<double>([0, 1, 2, 3, 4, 10], [4, 1, 0, 3, 5, 2], budget, alternative);
        CheckAssignments<int>([int.MinValue, -2, 0, 1, 1, int.MaxValue],
            [0, int.MaxValue, 3, int.MinValue, 2, 1], budget, alternative);
        const long high = 9007199254740992L;
        CheckAssignments<long>([high, high + 1, high + 2, high + 3, high + 4, high + 5],
            [-2, 1, 2, 1, 4, 5], budget, alternative);
        CheckAssignments<long>([long.MinValue, long.MinValue + 1, -1, 0, long.MaxValue, long.MaxValue],
            [long.MaxValue, 2, 1, 0, long.MaxValue, long.MinValue], budget, alternative);
        CheckAssignments<decimal>([-0.001m, 0.012m, 0m, 0.01m, 0.010m, 0.025m],
            [7.5m, 6.5m, -1m, 0m, 0.5m, -0.5m], budget, alternative);
        CheckAssignments<decimal>([decimal.MinValue, -0.1m, 0.01m, 0.010m, 1e-28m, decimal.MaxValue],
            [0m, decimal.MaxValue, 3.25m, decimal.MinValue, 2m, -1e-28m], budget, alternative);
    }

    private static void CheckAssignments<T>(T[] x, T[] y, int budget, AlternativeHypothesis alternative)
        where T : struct, INumberBase<T>
    {
        const ulong seed = 42;
        var rng = new Philox(seed);
        var reference = new Philox(seed);
        var serial = PermutationTest.PearsonPairings(x, y, budget, rng, alternative);
        Assert.Equal(Stats.PearsonCorrelation<T, T, double>(x, y), serial.Statistic);
        Assert.Equal(Expected(reference), serial.PValue);
        Assert.Equal(reference.NextUInt32(), rng.NextUInt32());
        Assert.Equal(budget == 720, serial.IsExact);
        Assert.Equal(budget, serial.Permutations);

        var seeded = PermutationTest.PearsonPairings(x, y, budget, seed, 1, alternative, Token);
        Assert.Equal(serial with { PValue = Expected(null) }, seeded);
        var progress = new ResamplingProgress();
        Assert.Equal(seeded, PermutationTest.PearsonPairings(x, y, progress, budget, seed, 3, alternative, Token));
        Assert.Equal(new ResamplingSnapshot(budget, budget, false), progress.Read());

        double Expected(IRandomSource? generator)
        {
            if (budget == 720)
            {
                var (less, equal, greater) = Enumerate(x, y);
                return (equal + (alternative == Greater ? greater : less)) / 720.0;
            }

            var first = Units(x);
            var second = Units(y);
            var observed = Product(first, second);
            var shuffled = new BigInteger[y.Length];
            var count = 0;
            for (var i = 0; i < budget; i++)
            {
                var stream = generator ?? PhiloxStreams.Create(seed, RandomStreamOperation.NumericsPermutation, job: i);
                second.CopyTo(shuffled, 0);
                stream.Shuffle(shuffled.AsSpan());
                var product = Product(first, shuffled);
                if (alternative == Greater ? product >= observed : product <= observed)
                {
                    count++;
                }
            }

            return (count + 1.0) / (budget + 1);
        }
    }

    [Fact]
    public void EveryInputFormUsesTheSamePositions()
    {
        double[] x = [2, 7, 4, 8, 1];
        double[] y = [3, 9, 5, 8, 2];
        double[] storage = [2, 3, 7, 9, 4, 5, 8, 8, 1, 2];
        var a = new ReadOnlyTensorSpan<double>(storage, [5], [2]);
        var b = new ReadOnlyTensorSpan<double>(storage.AsSpan(1), [5], [2]);
        var first = Series.Create(x);
        var second = Series.Create(y);
        var serial = PermutationTest.PearsonPairings(x, y, 19, new Philox(123), Less);
        Assert.Equal(serial, PermutationTest.PearsonPairings(a, b, 19, new Philox(123), Less));
        Assert.Equal(serial, PermutationTest.PearsonPairings(first, second, 19, new Philox(123), Less));

        var seeded = PermutationTest.PearsonPairings(x, y, 19, 123, 1, Less, Token);
        Assert.Equal(seeded, PermutationTest.PearsonPairings(a, b, 19, 123, 1, Less, Token));
        Assert.Equal(seeded, PermutationTest.PearsonPairings(first, second, 19, 123, 1, Less, Token));
        var tensor = new ResamplingProgress();
        var series = new ResamplingProgress();
        Assert.Equal(seeded, PermutationTest.PearsonPairings(a, b, tensor, 19, 123, 1, Less, Token));
        Assert.Equal(seeded, PermutationTest.PearsonPairings(first, second, series, 19, 123, 1, Less, Token));
        Assert.Equal(new ResamplingSnapshot(19, 19, false), tensor.Read());
        Assert.Equal(tensor.Read(), series.Read());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(double.NaN)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(double.PositiveInfinity)]
    public void UndefinedCorrelationStillUsesTheScheduledAssignments(double value)
    {
        double[] x = [1, 1, value];
        double[] y = [0, 1, 2];
        var rng = new Philox(42);
        var reference = new Philox(42);
        var result = PermutationTest.PearsonPairings(x, y, 5, rng);
        Assert.True(double.IsNaN(result.Statistic));
        Assert.True(double.IsNaN(result.PValue));
        Assert.Equal(5, result.Permutations);
        Assert.Equal(PermutationTest.Pairings(x, y, Stats.PearsonCorrelation, 5, reference), result);
        Assert.Equal(reference.NextUInt32(), rng.NextUInt32());

        var progress = new ResamplingProgress();
        var exhaustive = PermutationTest.PearsonPairings(y, x, progress, 9, 42, 3, cancellationToken: Token);
        Assert.Equal(result with { Permutations = 6, IsExact = true }, exhaustive);
        Assert.Equal(new ResamplingSnapshot(6, 6, false), progress.Read());
    }

    [Fact]
    public void UnsupportedTypesFailBeforeAnyDrawOrProgressEvenForExhaustiveTests()
    {
        Complex[] x = [1, 2, 3];
        var rng = new Philox(42);
        var progress = new ResamplingProgress();
        var error = Assert.Throws<NotSupportedException>(() => PermutationTest.PearsonPairings(x, x, 6, rng));
        Assert.Contains(nameof(Complex), error.Message, StringComparison.Ordinal);
        Assert.Contains("double", error.Message, StringComparison.Ordinal);
        Assert.Contains("int", error.Message, StringComparison.Ordinal);
        Assert.Contains("long", error.Message, StringComparison.Ordinal);
        Assert.Contains("decimal", error.Message, StringComparison.Ordinal);
        Assert.Throws<NotSupportedException>(() => PermutationTest.PearsonPairings(x, x, 5, rng));
        Assert.Throws<NotSupportedException>(() =>
            PermutationTest.PearsonPairings(x, x, progress, 6, 42, 1, cancellationToken: Token));
        Assert.Equal(default, progress.Read());
        Assert.Equal(new Philox(42).NextUInt32(), rng.NextUInt32());
    }

    [Fact]
    public void InvalidArgumentsAndCancellationLeaveTheGeneratorAndMonitorUntouched()
    {
        double[] empty = [];
        double[] single = [1];
        double[] x = [1, 2, 3];
        var rng = new Philox(42);
        var progress = new ResamplingProgress();
        Assert.Throws<EmptySequenceException>(() => PermutationTest.PearsonPairings(x, empty, 5, rng));
        Assert.Throws<NumericsArgumentException>(() => PermutationTest.PearsonPairings(x, single, 5, rng));
        Assert.Throws<NumericsArgumentException>(() => PermutationTest.PearsonPairings(single, single, 5, rng));
        Assert.Throws<ArgumentNullException>(() => PermutationTest.PearsonPairings(x, x, 5, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => PermutationTest.PearsonPairings(x, x, 0, rng));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PermutationTest.PearsonPairings(x, x, 5, rng, (AlternativeHypothesis)99));
        Assert.Equal(new Philox(42).NextUInt32(), rng.NextUInt32());

        Assert.Throws<NumericsArgumentException>(() =>
            PermutationTest.PearsonPairings(single, single, progress, 5, 42, 1, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PermutationTest.PearsonPairings(x, x, progress, 5, 42, 0, cancellationToken: Token));
        Assert.Throws<OperationCanceledException>(() =>
            PermutationTest.PearsonPairings(x, x, progress, 5, 42, 1, cancellationToken: new CancellationToken(true)));
        Assert.Equal(default, progress.Read());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task CancellationAfterTheFirstDrawLeavesPartialProgress(int workers)
    {
        const int budget = 5_000_000;
        var timeout = TimeSpan.FromSeconds(30);
        var sample = Enumerable.Range(0, 128).Select(i => (double)i).ToArray();
        var progress = new ResamplingProgress();
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var token = source.Token;
        // This test can occupy the last available pool thread while it waits for the first draw.
        var work = Task.Factory.StartNew(() => PermutationTest.PearsonPairings(
            sample, sample, progress, budget, 42UL, workers, cancellationToken: token),
            token, TaskCreationOptions.LongRunning, TaskScheduler.Default);

        // Cancel only after the public entry point has handed the token to the permutation loop.
        var started = SpinWait.SpinUntil(() => progress.Read().CompletedReplicates > 0 || work.IsCompleted, timeout);
        await source.CancelAsync().WaitAsync(timeout, Token);
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work.WaitAsync(timeout, Token));
        Assert.True(started);
        Assert.Equal(token, error.CancellationToken);
        var snapshot = progress.Read();
        Assert.InRange(snapshot.CompletedReplicates, 1, budget - 1);
        Assert.Equal(budget, snapshot.TotalReplicates);
        Assert.False(snapshot.IntervalStarted);
    }

    // Read the bits independently of the library. Within each sample the denominators are all powers of
    // two or all powers of ten. The largest one therefore provides a common unit. Every long fits in decimal.
    private static BigInteger[] Units<T>(T[] values)
        where T : struct, INumberBase<T>
    {
        var fractions = Array.ConvertAll(values, v => typeof(T) == typeof(double)
            ? (ExactFraction)double.CreateChecked(v)
            : (ExactFraction)decimal.CreateChecked(v));
        var largest = fractions.Max(f => f.Denominator);
        return Array.ConvertAll(fractions, f => f.Numerator * (largest / f.Denominator));
    }

    private static BigInteger Product(BigInteger[] x, BigInteger[] y) =>
        x.Zip(y, (a, b) => a * b).Aggregate(BigInteger.Zero, (sum, value) => sum + value);

    // Enumerate by swapping positions recursively.
    private static (int Less, int Equal, int Greater) Enumerate<T>(T[] x, T[] y)
        where T : struct, INumberBase<T>
    {
        var a = Units(x);
        var b = Units(y);
        var observed = Product(a, b);
        var less = 0;
        var equal = 0;
        var greater = 0;
        Visit(0);
        return (less, equal, greater);

        void Visit(int start)
        {
            if (start == b.Length)
            {
                var order = Product(a, b).CompareTo(observed);
                if (order < 0)
                {
                    less++;
                }
                else if (order > 0)
                {
                    greater++;
                }
                else
                {
                    equal++;
                }

                return;
            }

            for (var i = start; i < b.Length; i++)
            {
                (b[start], b[i]) = (b[i], b[start]);
                Visit(start + 1);
                (b[start], b[i]) = (b[i], b[start]);
            }
        }
    }
}
