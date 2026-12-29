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

    [Theory]
    [InlineData(719)]
    [InlineData(720)]
    public void BudgetDeterminesAssignmentsAndWhetherToAddTheObservedPairing(int budget)
    {
        double[] x = [0, 1, 2, 3, 4, 10];
        double[] y = [4, 1, 0, 3, 5, 2];
        const ulong seed = 42;
        var rng = new Philox(seed);
        var reference = new Philox(seed);
        var serial = PermutationTest.PearsonPairings(x, y, budget, rng, Greater);
        Assert.Equal(Expected(reference), serial.PValue);
        Assert.Equal(reference.NextUInt32(), rng.NextUInt32());
        Assert.Equal(budget == 720, serial.IsExact);
        Assert.Equal(budget, serial.Permutations);

        var seeded = PermutationTest.PearsonPairings(x, y, budget, seed, 1, Greater, Token);
        Assert.Equal(serial with { PValue = Expected(null) }, seeded);
        var progress = new ResamplingProgress();
        Assert.Equal(seeded, PermutationTest.PearsonPairings(x, y, progress, budget, seed, 3, Greater, Token));
        Assert.Equal(new ResamplingSnapshot(budget, budget, false), progress.Read());

        double Expected(IRandomSource? generator)
        {
            if (budget == 720)
            {
                var (_, equal, greater) = Enumerate(x, y);
                return (equal + greater) / 720.0;
            }

            // Replay each shuffle. The products here are small whole numbers, so double arithmetic is exact.
            var observed = Product(y);
            var shuffled = new double[y.Length];
            var count = 0;
            for (var i = 0; i < budget; i++)
            {
                var stream = generator ?? PhiloxStreams.Create(seed, RandomStreamOperation.NumericsPermutation, job: i);
                y.CopyTo(shuffled, 0);
                stream.Shuffle(shuffled.AsSpan());
                if (Product(shuffled) >= observed)
                {
                    count++;
                }
            }

            return (count + 1.0) / (budget + 1);
        }

        double Product(double[] values) => x.Zip(values, (a, b) => a * b).Sum();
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

    // Enumerate by swapping positions recursively. Convert binary fractions to whole units independently of
    // ExactDotProduct. The largest denominator is a multiple of all the others because each is a power of two.
    private static (int Less, int Equal, int Greater) Enumerate(double[] x, double[] y)
    {
        var a = Units(x);
        var b = Units(y);
        var observed = Product();
        var less = 0;
        var equal = 0;
        var greater = 0;
        Visit(0);
        return (less, equal, greater);

        void Visit(int start)
        {
            if (start == b.Length)
            {
                var order = Product().CompareTo(observed);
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

        BigInteger Product()
        {
            var sum = BigInteger.Zero;
            for (var i = 0; i < a.Length; i++)
            {
                sum += a[i] * b[i];
            }

            return sum;
        }

        static BigInteger[] Units(double[] values)
        {
            var fractions = Array.ConvertAll(values, v => (ExactFraction)v);
            var largest = fractions.Max(f => f.Denominator);
            return Array.ConvertAll(fractions, f => f.Numerator * (largest / f.Denominator));
        }
    }
}
