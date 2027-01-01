// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Numerics;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public sealed class WelchTestTests
{
    private const double Tolerance = 1e-12;

    // A rounding error in the statistic changes a small probability by several times as much.
    private const double ProbabilityTolerance = 1e-11;

    // The same limit as for the exact checks of the t-tests.
    private const double ExactLimit = 64.0 / (1L << 53);

    private static readonly JsonElement s_reference = ReferenceFile.Load("welch_test.json").GetProperty("cases");

    private static readonly double[][] s_samples = [[6, 8, 4, 5, 3, 4], [8, 12, 9, 11, 6, 8], [13, 9, 11, 8, 7, 12]];

    public static TheoryData<string> References => ReferenceFile.Names(s_reference);

    public static TheoryData<SampleKind> Kinds => [.. Enum.GetValues<SampleKind>()];

    [Theory]
    [MemberData(nameof(References))]
    public void EveryReferenceMatches(string name)
    {
        var entry = s_reference.EnumerateArray().Single(e => e.GetProperty("name").GetString() == name);
        var samples = entry.GetProperty("samples").EnumerateArray().Select(ReferenceFile.Doubles).ToArray();
        var test = WelchTest.IndependentSamples(samples);
        AssertClose(entry.GetProperty("statistic").GetDouble(), test.Statistic, Tolerance);
        AssertClose(
            entry.GetProperty("denominatorDegreesOfFreedom").GetDouble(), test.DenominatorDegreesOfFreedom, Tolerance);
        AssertClose(entry.GetProperty("pValue").GetDouble(), test.PValue, ProbabilityTolerance);
        Assert.Equal(entry.GetProperty("numeratorDegreesOfFreedom").GetInt32(), test.NumeratorDegreesOfFreedom);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void ValuesOfEverySizeMatchTheExactAnswer(SampleKind kind)
    {
        for (var seed = 0; seed < 50; seed++)
        {
            var samples = Enumerable.Range(0, 2 + (seed % 4))
                .Select(i => GeneratedSamples.Create(kind, seed + (50 * i)))
                .Where(HasSpread)
                .ToArray();

            if (samples.Length >= 2)
            {
                CheckExactly(samples, sample => Array.ConvertAll(sample, v => (ExactFraction)v), $"{kind} {seed}");
            }
        }
    }

    [Fact]
    public void SamplesOfVeryDifferentSizesOfNumberMatchTheExactAnswer()
    {
        for (var seed = 0; seed < 30; seed++)
        {
            var samples = Enum.GetValues<SampleKind>()
                .Select(kind => GeneratedSamples.Create(kind, seed))
                .Where(HasSpread)
                .ToArray();
            CheckExactly(samples, sample => Array.ConvertAll(sample, v => (ExactFraction)v), $"{seed}");
        }
    }

    [Fact]
    public void AShareOfTheWeightNearOneKeepsItsDigits()
    {
        // The mean of the first sample is one, with a variance of one. That of the second is zero, with a variance of
        // b² / (n − 1). The first has nearly all the weight and few values, and the second the opposite, so what the first
        // leaves over decides the degrees of freedom.
        const int Count = 1_000_000;
        const long Value = 31_623;
        double[] large = [.. Enumerable.Range(0, Count).Select(i => i % 2 == 0 ? Value : -Value)];
        var variance = new ExactFraction(Value * Value, Count - 1);
        var total = 1L + variance;
        var test = WelchTest.IndependentSamples([[0.0, 2.0], large]);
        AssertClose((1L / total).ToDouble(), test.Statistic, ExactLimit);
        AssertClose(
            (total * total / (1L + (variance * variance / (Count - 1L)))).ToDouble(),
            test.DenominatorDegreesOfFreedom,
            ExactLimit);
    }

    [Fact]
    public void AnOutlierInALargeSampleCostsNoDigits()
    {
        // All the values but the first are equal, so that the distances from that one would all round the same way. The
        // powers of two let the squares behind the variance add up with almost no rounding.
        const int Count = 1 << 20;
        const double Outlier = 1 << 30;
        double[] large = [Outlier, .. Enumerable.Repeat(0.1, Count - 1)];
        double[] small = [-1000.3, 1500.9];
        var gap = (ExactFraction)Outlier - 0.1;
        var spread = (ExactFraction)small[1] - small[0];
        var difference = (gap / (long)Count) + 0.1 - (((ExactFraction)small[0] + small[1]) / 2L);
        var variance = (gap * gap / ((long)Count * Count)) + (spread * spread / 4L);
        var test = WelchTest.IndependentSamples([large, small]);
        AssertClose((difference * difference / variance).ToDouble(), test.Statistic, Tolerance);
    }

    [Fact]
    public void TwoSamplesGiveTheSquareOfTheTStatistic()
    {
        double[] x = [10.2, 11.5, 9.8, 12.1, 10.9];
        double[] y = [8.9, 9.4, 10.1, 9.0];
        CheckTwo(x, y);

        for (var seed = 0; seed < 50; seed++)
        {
            CheckTwo(
                GeneratedSamples.Create(SampleKind.Ordinary, seed),
                Array.ConvertAll(GeneratedSamples.Create(SampleKind.Ordinary, seed + 50), v => (3.0 * v) + 150.0));
        }

        static void CheckTwo(double[] x, double[] y)
        {
            var t = TTest.TwoSample<double, double>(x, y);
            var test = WelchTest.IndependentSamples([x, y]);
            AssertClose(t.Statistic * t.Statistic, test.Statistic, Tolerance);
            AssertClose(t.DegreesOfFreedom, test.DenominatorDegreesOfFreedom, Tolerance);
            AssertClose(t.PValue, test.PValue, ProbabilityTolerance);
            Assert.Equal(1, test.NumeratorDegreesOfFreedom);
        }
    }

    [Fact]
    public void ReorderingSamplesOrValuesChangesNothing()
    {
        var expected = WelchTest.IndependentSamples(s_samples);

        foreach (var order in new int[][] { [0, 2, 1], [1, 0, 2], [1, 2, 0], [2, 0, 1], [2, 1, 0] })
        {
            AssertSame(expected, WelchTest.IndependentSamples(Array.ConvertAll(order, i => s_samples[i])));
        }

        AssertSame(expected, WelchTest.IndependentSamples(Array.ConvertAll(s_samples, s => s.Reverse().ToArray())));
        Assert.Equal([6, 8, 4, 5, 3, 4], s_samples[0]);
    }

    [Theory]
    [InlineData(1.0, 1e9)]
    [InlineData(1.0, -1e15)]
    [InlineData(-3.0, 0.0)]
    [InlineData(1e-310, 0.0)]
    [InlineData(1e307, 0.0)]
    public void ShiftingAndScalingEveryValueChangesNothing(double factor, double constant)
    {
        // The products of 1e-310 round to subnormal numbers, which have fewer digits.
        var tolerance = Math.Abs(factor) < 1e-300 ? 1e-9 : ProbabilityTolerance;
        var expected = WelchTest.IndependentSamples(s_samples);
        var changed = WelchTest.IndependentSamples(
            Array.ConvertAll(s_samples, s => Array.ConvertAll(s, v => (factor * v) + constant)));
        AssertClose(expected.Statistic, changed.Statistic, tolerance);
        AssertClose(expected.DenominatorDegreesOfFreedom, changed.DenominatorDegreesOfFreedom, tolerance);
        AssertClose(expected.PValue, changed.PValue, tolerance);
    }

    [Fact]
    public void AFewLargeDeviationsInALargeSampleCostNoDigits()
    {
        // The first values are one more than all the others, so the small squares come after the large ones.
        const int Count = 1_000_000;
        const double Expected = 16.0 * (Count - 1) / ((Count - 1) + (5.0 * (Count - 5)));
        Check(Create(0.0));
        Check(Create((double)(1L << 32)));
        Check(Create(1L << 32));

        static void Check<T>(T[][] samples)
            where T : struct, INumber<T>
        {
            AssertClose(Expected, WelchTest.IndependentSamples(samples).Statistic, Tolerance);
        }

        static T[][] Create<T>(T constant)
            where T : struct, INumber<T>
        {
            return Array.ConvertAll(
                [1, 5], ones => Enumerable.Range(0, Count).Select(i => i < ones ? constant + T.One : constant).ToArray());
        }
    }

    [Fact]
    public void EveryInputTypeGivesTheSameResult()
    {
        var expected = WelchTest.IndependentSamples(s_samples);
        IReadOnlyList<IReadOnlySeries<double>> series = [.. s_samples.Select(s => Series.Create(s))];
        Assert.Equal(expected, WelchTest.IndependentSamples(series));
        Check(v => (int)v);
        Check(v => (float)v);
        Check(v => (byte)v);
        Check(v => (decimal)v);

        // As doubles, many of these neighbors would be equal.
        Check(v => (1L << 60) + (long)v);
        Check(v => ulong.MaxValue - (ulong)v);
        Check(v => 1e14m + ((decimal)v * 1e-14m));
        Check(v => BigInteger.Pow(10, 400) + (BigInteger)v);

        void Check<T>(Converter<double, T> convert)
            where T : struct, INumber<T>
        {
            AssertSame(expected, WelchTest.IndependentSamples(Array.ConvertAll(s_samples, s => Array.ConvertAll(s, convert))));
        }
    }

    [Fact]
    public void LargeIntegersOfBothSignsMatchTheExactAnswer()
    {
        long[][] samples =
        [
            [long.MaxValue, long.MaxValue - 5, long.MaxValue - 1],
            [long.MinValue, long.MinValue + 7, long.MinValue + 2, long.MinValue],
            [0, 3, long.MaxValue],
        ];
        CheckExactly(samples, sample => Array.ConvertAll(sample, v => (ExactFraction)v), "large integers");
    }

    [Fact]
    public void EqualMeansGiveAPValueOfOne()
    {
        var test = WelchTest.IndependentSamples<double>([[1, 4], [2, 3], [0, 5, 2.5]]);
        Assert.InRange(test.Statistic, 0.0, 1e-24);
        Assert.Equal(1.0, test.PValue, 1e-12);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ASampleWithoutSpreadIsRefusedByItsIndex(int index)
    {
        // The mean of three times 0.1 is not 0.1 after rounding.
        double[][] samples = [.. s_samples];
        samples[index] = [0.1, 0.1, 0.1];
        AssertRefused(samples, "not all be equal", index);

        // Both zeros are the same number.
        samples[index] = [0.0, -0.0];
        AssertRefused(samples, "not all be equal", index);
    }

    [Fact]
    public void TheSmallestPossibleSpreadIsEnough()
    {
        var test = WelchTest.IndependentSamples<double>([[0.0, double.Epsilon], [2 * double.Epsilon, 3 * double.Epsilon]]);

        // The means differ by two units, and each has a variance of a quarter of one.
        AssertClose(8.0, test.Statistic, Tolerance);
        AssertClose(2.0, test.DenominatorDegreesOfFreedom, Tolerance);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void AValueThatIsNotFiniteIsRefused(double value)
    {
        AssertRefused([[1, 2], [3, value], [4, 5]], "must be finite", 1);
        AssertRefused([[1, 2], [3, 4], [value, value]], "must be finite", 2);
        Assert.Throws<NumericsArgumentException>(
            "samples", () => WelchTest.IndependentSamples([Series.Create([1.0, value]), Series.Create([2.0, 3.0])]));
    }

    [Fact]
    public void SamplesThatTheTestCannotTakeAreRefused()
    {
        AssertRefused([], "at least two samples");
        AssertRefused([[1, 2]], "at least two samples");
        AssertRefused([[1, 2], []], "at least two values", 1);
        AssertRefused([[1], [1, 2]], "at least two values", 0);
        Assert.Throws<ArgumentNullException>("samples", () => WelchTest.IndependentSamples((double[][])null!));
        Assert.Throws<ArgumentNullException>(
            "samples", () => WelchTest.IndependentSamples((IReadOnlyList<IReadOnlySeries<double>>)null!));
        Assert.Throws<ArgumentNullException>("samples", () => WelchTest.IndependentSamples(new double[][] { [1, 2], null! }));
    }

    [Theory]
    [InlineData(-390)]
    [InlineData(-324)]
    [InlineData(-320)]
    [InlineData(-300)]
    [InlineData(0)]
    [InlineData(307)]
    [InlineData(308)]
    [InlineData(370)]
    public void AScaleOutsideTheRangeOfADoubleChangesNothing(int exponent)
    {
        // The last two samples have the same standard error, so their order decides which one the means are measured from.
        int[][] samples = [[17, 29, 20], [0, 6], [23, 17]];
        var expected = WelchTest.IndependentSamples(samples);
        var unit = Decimal64.Parse($"1e{exponent}", CultureInfo.InvariantCulture);
        var wide = Decimal128.Parse($"1e{exponent * 10}", CultureInfo.InvariantCulture);

        foreach (var order in new int[][] { [0, 1, 2], [0, 2, 1], [1, 0, 2], [1, 2, 0], [2, 0, 1], [2, 1, 0] })
        {
            Check(v => v * unit);
            Check(v => v * wide);

            if (exponent >= 0)
            {
                Check(v => v * BigInteger.Pow(10, exponent));
                Check(v => (v - 20) * BigInteger.Pow(10, exponent));
            }

            void Check<T>(Converter<int, T> convert)
                where T : struct, INumber<T>
            {
                AssertSame(
                    expected, WelchTest.IndependentSamples(Array.ConvertAll(order, i => Array.ConvertAll(samples[i], convert))));
            }
        }
    }

    [Fact]
    public void ADifferenceTooLargeForADoubleChangesNothing()
    {
        // Every standard deviation and every distance between two means fits, and twice this does not.
        var h = BigInteger.Pow(10, 308);
        BigInteger[][] samples = [[0, h], [h, 2 * h], [0, h]];

        foreach (var order in new int[][] { [0, 1, 2], [1, 0, 2], [0, 2, 1] })
        {
            var test = WelchTest.IndependentSamples(Array.ConvertAll(order, i => samples[i]));
            AssertClose(1.0, test.Statistic, Tolerance);
            AssertClose(0.5, test.PValue, Tolerance);
        }
    }

    [Fact]
    public void SamplesOnVeryDifferentScalesKeepTheirAnswer()
    {
        // The mean of the second sample is 1.5 with a variance of 1/4. Beside that the first sample is a point at zero.
        var tiny = Decimal64.Parse("1e-390", CultureInfo.InvariantCulture);
        var test = WelchTest.IndependentSamples<Decimal64>([[0, tiny], [1, 2]]);
        AssertClose(9.0, test.Statistic, Tolerance);
        AssertClose(1.0, test.DenominatorDegreesOfFreedom, Tolerance);
    }

    [Fact]
    public void ASumOfSquaresTooLargeForADoubleKeepsTheStatistic()
    {
        // The outer means are 10¹⁵⁴ standard errors from the middle one. F is 2e308 / 2 / (4/3), and the tail of F with two
        // and two degrees of freedom is 1 / (1 + F).
        var n = BigInteger.Pow(10, 154);
        var test = WelchTest.IndependentSamples<BigInteger>([[0, 2], [n, n + 2], [2 * n, (2 * n) + 2]]);
        AssertClose(7.5e307, test.Statistic, Tolerance);
        AssertClose(1.0 / 7.5e307, test.PValue, ProbabilityTolerance);
    }

    [Fact]
    public void APValueThatFitsSurvivesAStatisticThatDoesNot()
    {
        // mpmath gives the p-values, from exact fractions for F and the degrees of freedom.
        var n = BigInteger.Pow(10, 160);
        Check(2.9595686755071781e-159, [0, 1], [n, n + 100]);
        Check(1.2926840547704371e-211, [0, 1], [n, n + 100], [2 * n, (2 * n) + 10_000]);

        n = BigInteger.Pow(10, 400);
        var far = WelchTest.IndependentSamples<BigInteger>([[n, n + 1, n + 2], [0, 1, 2]]);
        Assert.Equal((double.PositiveInfinity, 0.0), (far.Statistic, far.PValue));
        AssertClose(4.0, far.DenominatorDegreesOfFreedom, Tolerance);

        static void Check(double expected, params BigInteger[][] samples)
        {
            var test = WelchTest.IndependentSamples(samples);
            Assert.Equal(double.PositiveInfinity, test.Statistic);
            AssertClose(expected, test.PValue, ProbabilityTolerance);
        }
    }

    [Theory]
    [InlineData(1 << 30, double.PositiveInfinity, 0.0)]
    [InlineData(int.MaxValue, double.PositiveInfinity, 0.0)]
    [InlineData(-(1 << 30) - 1, 0.0, 1.0)]
    public void AnExponentThatDoesNotFitWhenDoubledKeepsItsSign(int power, double statistic, double pValue)
    {
        // Only a BigInteger of 128 MB or more gives such an exponent, so this leaves out the samples.
        var test = WelchTest.CreateResult(1.5, power, 1, 2.0);
        Assert.Equal((statistic, pValue), (test.Statistic, test.PValue));
    }

    [Fact]
    public void AListIsNotReadByIndex()
    {
        // Finding an item of an F# list takes time in proportion to its index.
        AssertSame(WelchTest.IndependentSamples(s_samples), WelchTest.IndependentSamples(new ListWithoutIndex(s_samples)));
    }

    private static bool HasSpread(double[] sample) => sample.Distinct().Skip(1).Any();

    private static void CheckExactly<T>(T[][] samples, Func<T[], ExactFraction[]> convert, string name)
        where T : struct, INumber<T>
    {
        // These are the formulas in the documentation. Without a common factor taken out, the fractions become too long.
        var exact = Array.ConvertAll(samples, sample => new ExactSample(convert(sample)));
        var weights = Array.ConvertAll(exact, sample => Reduce((ExactFraction)(long)sample.Count / sample.Variance));
        var total = Sum(weights);
        var center = Reduce(Sum(exact.Zip(weights, (sample, w) => w * sample.Mean)) / total);
        var between = Sum(exact.Zip(weights, (sample, w) => w * Square(sample.Mean - center)));
        var lambda = Sum(exact.Zip(weights, (sample, w) => Square(1L - (w / total)) / (sample.Count - 1L)));
        long k = samples.Length;
        var expected = between / (k - 1) / (1L + (new ExactFraction(2 * (k - 2), (k * k) - 1) * lambda));
        var freedom = new ExactFraction((k * k) - 1, 3) / lambda;
        var test = WelchTest.IndependentSamples(samples);

        // Each mean rounds in proportion to the spread of its sample, which is √n standard errors.
        var root = ExactFraction.Sqrt(expected).ToDouble();
        var limit = ExactLimit * (root + Math.Sqrt(samples.Max(sample => sample.Length)));
        Assert.True(
            Math.Abs(Math.Sqrt(test.Statistic) - root) <= limit,
            FormattableString.Invariant($"{name}: expected F = {expected}, got {test.Statistic:R}."));
        AssertClose(freedom.ToDouble(), test.DenominatorDegreesOfFreedom, ExactLimit);

        static ExactFraction Square(ExactFraction value)
        {
            var reduced = Reduce(value);
            return reduced * reduced;
        }

        static ExactFraction Sum(IEnumerable<ExactFraction> values) => values.Aggregate((a, b) => Reduce(a + b));

        static ExactFraction Reduce(ExactFraction value)
        {
            var factor = BigInteger.GreatestCommonDivisor(value.Numerator, value.Denominator);
            return new(value.Numerator / factor, value.Denominator / factor);
        }
    }

    private static void AssertRefused(double[][] samples, string reason, int? index = null)
    {
        var exception = Assert.Throws<NumericsArgumentException>(nameof(samples), () => WelchTest.IndependentSamples(samples));
        Assert.Contains(reason, exception.Message, StringComparison.Ordinal);

        if (index is { } position)
        {
            Assert.Contains($"index {position}.", exception.Message, StringComparison.Ordinal);
        }
    }

    private static void AssertSame(WelchTestResult expected, WelchTestResult actual)
    {
        AssertClose(expected.Statistic, actual.Statistic, Tolerance);
        AssertClose(expected.DenominatorDegreesOfFreedom, actual.DenominatorDegreesOfFreedom, Tolerance);
        AssertClose(expected.PValue, actual.PValue, ProbabilityTolerance);
        Assert.Equal(expected.NumeratorDegreesOfFreedom, actual.NumeratorDegreesOfFreedom);
    }

    private static void AssertClose(double expected, double actual, double tolerance)
    {
        Assert.True(expected > 0.0);
        Assert.True(
            Math.Abs(actual - expected) <= tolerance * expected,
            FormattableString.Invariant($"Expected {expected:R}, got {actual:R}."));
    }

    private sealed class ListWithoutIndex(double[][] items) : IReadOnlyList<double[]>
    {
        public int Count => items.Length;

        public double[] this[int index] => throw new NotSupportedException();

        public IEnumerator<double[]> GetEnumerator() => items.AsEnumerable().GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
