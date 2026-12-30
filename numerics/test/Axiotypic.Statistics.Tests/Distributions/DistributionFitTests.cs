// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// Checks the distributions that maximum likelihood fits to a sample. The expected values come from hand calculations, from
/// exact fractions and from <c>ReferenceValues/distribution_fits.py</c>, which also compares them with a search by SciPy.
/// </summary>
/// <remarks>
/// The limits were set before the first comparison. A step is half the gap between 1 and the next double, the most that one
/// operation can round by for its size. The limit for a sum of logarithms adds up the largest errors that the README of
/// Statistics gives for one log density or log probability.
/// </remarks>
public sealed class DistributionFitTests
{
    private const double Step = 1.0 / (1L << 53);

    // The samples in the reference file have at most 12 values. Adding those rounds by up to a step for each.
    private const double EstimateLimit = 16 * Step;

    // The last is for a value or a scale outside 1e-10 to 1e10.
    private const double LogProbabilityLimit = 2e-15;
    private const double LogDensityLimit = 2e-14;
    private const double WideLogDensityLimit = 3e-13;

    private const int GeneratedCount = 200;

    // Steps away from an estimate, as parts of its spread.
    private static readonly double[] s_steps = [-0.1, -0.01, 0.01, 0.1];

    private static readonly JsonElement s_reference = ReferenceFile.Load("distribution_fits.json");
    private static readonly JsonElement s_nist = ReferenceFile.Load("nist_univariate.json").GetProperty("cases");

    public static TheoryData<string> NormalSamples => ReferenceFile.Names(s_reference.GetProperty("normal"));

    public static TheoryData<string> ExponentialSamples => ReferenceFile.Names(s_reference.GetProperty("exponential"));

    public static TheoryData<string> PoissonSamples => ReferenceFile.Names(s_reference.GetProperty("poisson"));

    public static TheoryData<string> NistSamples => ReferenceFile.Names(s_nist);

    public static TheoryData<SampleKind> Kinds => [.. Enum.GetValues<SampleKind>()];

    [Fact]
    public void TheReferenceHasEverySample()
    {
        Assert.Equal(9, NormalSamples.Count);
        Assert.Equal(7, ExponentialSamples.Count);
        Assert.Equal(7, PoissonSamples.Count);

        // SciPy can move the start of these two distributions, and ours stay at zero.
        AssertFixed("exponential", ["loc"]);
        AssertFixed("poisson", ["loc"]);
        AssertFixed("normal", []);

        static void AssertFixed(string family, string[] expected)
        {
            var searches = s_reference.GetProperty(family).EnumerateArray().Select(e => e.GetProperty("scipy"))
                .Where(s => s.ValueKind != JsonValueKind.Null).ToArray();
            Assert.True(searches.Length >= 5);
            Assert.All(searches, search =>
            {
                var parameters = search.GetProperty("fixed").EnumerateObject().ToArray();
                Assert.Equal(expected, parameters.Select(p => p.Name));
                Assert.All(parameters, p => Assert.Equal(0.0, p.Value.GetDouble()));
            });
        }
    }

    [Fact]
    public void TheNumbersOneToThreeGiveTheAnswersByHand()
    {
        var normal = NormalDistribution.Fit([1.0, 2.0, 3.0]);
        Assert.Equal(DistributionFitStatus.Success, normal.Status);
        Assert.True(normal.Succeeded);
        Assert.Equal(3, normal.Count);
        Assert.Equal(2.0, normal.Distribution.Mean);
        Assert.Equal(2.0 / 3.0, normal.Distribution.Variance, 4 * Step);
        Assert.Equal(-1.5 * (Math.Log(2.0 * Math.PI * 2.0 / 3.0) + 1.0), normal.LogLikelihood, 1e-14);

        var exponential = ExponentialDistribution.Fit([1.0, 2.0, 3.0]);
        Assert.Equal(DistributionFitStatus.Success, exponential.Status);
        Assert.True(exponential.Succeeded);
        Assert.Equal(3, exponential.Count);
        Assert.Equal(0.5, exponential.Distribution.Rate);
        Assert.Equal((3.0 * Math.Log(0.5)) - 3.0, exponential.LogLikelihood, 1e-14);

        // The product of the three probabilities is exp(-6) times 2, 2 and 4/3.
        var poisson = PoissonDistribution.Fit([1, 2, 3]);
        Assert.Equal(DistributionFitStatus.Success, poisson.Status);
        Assert.True(poisson.Succeeded);
        Assert.Equal(3, poisson.Count);
        Assert.Equal(2.0, poisson.Distribution.Mean);
        Assert.Equal(Math.Log(16.0 / 3.0) - 6.0, poisson.LogLikelihood, 1e-14);
    }

    [Theory]
    [MemberData(nameof(NormalSamples))]
    public void ANormalFitMatchesTheReference(string name)
    {
        var entry = ReferenceFile.Find(s_reference.GetProperty("normal"), name);
        var values = ReferenceFile.Doubles(entry.GetProperty("values"));
        var fit = NormalDistribution.Fit(values);

        // A mean can be much smaller than the values that it comes from. If they are close together, it rounds only once.
        var mean = entry.GetProperty("mean").GetDouble();
        var largest = values.Max(Math.Abs);
        var isClose = values.Max() - values.Min() < 1e-3 * largest;
        Assert.Equal(mean, fit.Distribution.Mean, isClose ? 0.0 : (4 * Step * largest) + double.Epsilon);

        AssertEstimate(entry.GetProperty("standardDeviation").GetDouble(), fit.Distribution.StandardDeviation);
        CheckLogLikelihood(entry, fit, values.Select(fit.Distribution.LogDensity), GetDensityLimit(values));
    }

    [Theory]
    [MemberData(nameof(ExponentialSamples))]
    public void AnExponentialFitMatchesTheReference(string name)
    {
        var entry = ReferenceFile.Find(s_reference.GetProperty("exponential"), name);
        var values = ReferenceFile.Doubles(entry.GetProperty("values"));
        var fit = ExponentialDistribution.Fit(values);

        AssertEstimate(entry.GetProperty("rate").GetDouble(), fit.Distribution.Rate);
        CheckLogLikelihood(entry, fit, values.Select(fit.Distribution.LogDensity), GetDensityLimit(values));
    }

    [Theory]
    [MemberData(nameof(PoissonSamples))]
    public void APoissonFitMatchesTheReference(string name)
    {
        var entry = ReferenceFile.Find(s_reference.GetProperty("poisson"), name);
        int[] counts = [.. entry.GetProperty("values").EnumerateArray().Select(e => e.GetInt32())];
        var fit = PoissonDistribution.Fit(counts);

        // The total is exact, so only the division rounds.
        Assert.Equal(entry.GetProperty("mean").GetDouble(), fit.Distribution.Mean);
        CheckLogLikelihood(entry, fit, counts.Select(fit.Distribution.LogProbability), LogProbabilityLimit);

        var same = PoissonDistribution.Fit(Array.ConvertAll(counts, c => (double)c));
        Assert.Equal(fit.Status, same.Status);
        Assert.Equal(fit.Count, same.Count);
        Assert.Equal(fit.Distribution.Mean, same.Distribution.Mean);
        Assert.Equal(fit.LogLikelihood, same.LogLikelihood);
    }

    [Theory]
    [MemberData(nameof(NormalSamples))]
    public void NoNearbyNormalDistributionIsMoreLikely(string name)
    {
        var values = ReferenceFile.Doubles(ReferenceFile.Find(s_reference.GetProperty("normal"), name).GetProperty("values"));
        var fit = NormalDistribution.Fit(values);
        var (mean, spread) = (fit.Distribution.Mean, fit.Distribution.StandardDeviation);

        foreach (var step in s_steps)
        {
            // Far from zero a small step can be less than the distance to the next double.
            var next = step < 0.0 ? Math.BitDecrement(mean) : Math.BitIncrement(mean);
            var moved = mean + (step * spread);
            moved = moved == mean ? next : moved;

            AssertLess(new NormalDistribution(moved, spread));
            AssertLess(new NormalDistribution(mean, spread * (1.0 + step)));
            AssertLess(new NormalDistribution(moved, spread * (1.0 + step)));
            AssertLess(new NormalDistribution(moved, spread * (1.0 - step)));
        }

        void AssertLess(NormalDistribution other) =>
            Assert.True(values.Sum(other.LogDensity) < fit.LogLikelihood,
                $"The mean {other.Mean:R} and standard deviation {other.StandardDeviation:R} are more likely.");
    }

    [Theory]
    [MemberData(nameof(ExponentialSamples))]
    public void NoNearbyExponentialDistributionIsMoreLikely(string name)
    {
        var entry = ReferenceFile.Find(s_reference.GetProperty("exponential"), name);
        var values = ReferenceFile.Doubles(entry.GetProperty("values"));
        var fit = ExponentialDistribution.Fit(values);

        foreach (var step in s_steps)
        {
            var other = new ExponentialDistribution(fit.Distribution.Rate * (1.0 + step));
            Assert.True(values.Sum(other.LogDensity) < fit.LogLikelihood, $"The rate {other.Rate:R} is more likely.");
        }
    }

    [Theory]
    [MemberData(nameof(PoissonSamples))]
    public void NoNearbyPoissonDistributionIsMoreLikely(string name)
    {
        var entry = ReferenceFile.Find(s_reference.GetProperty("poisson"), name);
        int[] counts = [.. entry.GetProperty("values").EnumerateArray().Select(e => e.GetInt32())];
        var fit = PoissonDistribution.Fit(counts);

        foreach (var step in s_steps)
        {
            var other = new PoissonDistribution(fit.Distribution.Mean + (step * fit.Distribution.StandardDeviation));
            Assert.True(counts.Sum(other.LogProbability) < fit.LogLikelihood, $"The mean {other.Mean:R} is more likely.");
        }
    }

    [Theory]
    [MemberData(nameof(NistSamples))]
    public void ANormalFitHasTheCertifiedDigitsOfNist(string name)
    {
        var entry = ReferenceFile.Find(s_nist, name);
        var values = ReferenceFile.Doubles(entry.GetProperty("y"));
        var fit = NormalDistribution.Fit(values);
        Check("mean", fit.Distribution.Mean);

        // NIST divides by n - 1.
        Check("standardDeviation", fit.Distribution.StandardDeviation * Math.Sqrt(values.Length / (values.Length - 1.0)));

        void Check(string statistic, double actual)
        {
            var expected = entry.GetProperty(statistic);
            var certified = expected.GetProperty("certified").GetDouble();
            var digits = -Math.Log10(Math.Abs((actual - certified) / certified));
            Assert.True(digits >= expected.GetProperty("digits").GetInt32(),
                $"{name} {statistic}: NIST certifies {certified:R}, got {actual:R}.");
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void ANormalFitMatchesTheExactAnswer(SampleKind kind)
    {
        for (var seed = 0; seed < GeneratedCount; seed++)
        {
            var values = GeneratedSamples.Create(kind, seed);
            var exact = new ExactSample(values.Select(v => (ExactFraction)v));
            var fit = NormalDistribution.Fit(values);
            var name = $"{kind} {seed}";

            Assert.Equal(values.Length, fit.Count);
            if (exact.IsConstant)
            {
                Assert.Equal(DistributionFitStatus.NoMaximum, fit.Status);
                continue;
            }

            Assert.True(fit.Succeeded, name);
            var (mean, deviation) = (fit.Distribution.Mean, fit.Distribution.StandardDeviation);
            var error = ExactFraction.Abs((ExactFraction)mean - exact.Mean);
            Assert.True(!(error > (exact.MeanMagnitude * (4 * Step)) + double.Epsilon), $"{name}: the mean is {mean:R}.");

            var expected = ExactFraction.Sqrt(exact.PopulationVariance);
            var spreadError = ExactFraction.Abs((ExactFraction)deviation - expected);
            Assert.True(!(spreadError > (expected * (64 * Step)) + double.Epsilon), $"{name}: the spread is {deviation:R}.");

            // The squared distances from the rounded mean add up to this, whatever the rounding of either parameter.
            var square = (exact.PopulationVariance + (error * error)) / ((ExactFraction)deviation * deviation);
            var logLikelihood = -values.Length
                * (Math.Log(deviation) + (0.5 * Math.Log(2.0 * Math.PI)) + (0.5 * square.ToDouble()));
            var limit = values.Sum(v => WideLogDensityLimit * (1.0 + Math.Abs(fit.Distribution.LogDensity(v))));
            Assert.True(Math.Abs(fit.LogLikelihood - logLikelihood) <= limit,
                $"{name}: expected {logLikelihood:R}, got {fit.LogLikelihood:R}.");
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void AnExponentialFitMatchesTheExactAnswer(SampleKind kind)
    {
        for (var seed = 0; seed < GeneratedCount; seed++)
        {
            AssertExactRate([.. GeneratedSamples.Create(kind, seed).Select(Math.Abs)], $"{kind} {seed}");
        }
    }

    [Fact]
    public void AnExponentialFitOfVeryShortTimesMatchesTheExactAnswer()
    {
        // These means lie on both sides of 2 to the power of -1022, below which a double has fewer digits, and of -1024,
        // below which the rate is too large.
        var random = new Philox(1617);
        var outcomes = new HashSet<DistributionFitStatus>();
        for (var i = 0; i < GeneratedCount; i++)
        {
            double[] waits = [.. Enumerable.Range(0, 1 + (i % 20)).Select(_ =>
                Math.ScaleB(random.NextDouble(), -1025 + (i % 7)))];
            outcomes.Add(AssertExactRate(waits, $"sample {i}"));
        }

        Assert.Equal([DistributionFitStatus.Success, DistributionFitStatus.OutOfRange], outcomes.Order());
    }

    [Fact]
    public void ManyValuesFarFromZeroKeepTheirSmallDifferences()
    {
        // Each of the seven values from 0 to 6 eighths comes 10,000 times. Their mean is 3/8 and their variance is 4/64.
        const double Offset = 1e12;
        var values = Enumerable.Range(0, 70_000).Select(i => Offset + (0.125 * (i % 7))).ToArray();
        var fit = NormalDistribution.Fit(values);

        Assert.Equal(Offset + 0.375, fit.Distribution.Mean);
        Assert.Equal(0.25, fit.Distribution.StandardDeviation, 1e-13);
        var expected = -70_000 * (Math.Log(0.25) + (0.5 * Math.Log(2.0 * Math.PI)) + 0.5);
        Assert.Equal(expected, fit.LogLikelihood, 70_000 * WideLogDensityLimit);
    }

    [Fact]
    public void ALongSumOfLogarithmsRoundsOnlyOnce()
    {
        // The rounding of a plain sum adds up when values repeat. For evenly spaced values it can cancel by chance.
        int[] counts = [.. Enumerable.Range(1, 2_000).Select(i => i % 11)];
        var poisson = PoissonDistribution.Fit(counts);
        AssertSum(counts.Select(poisson.Distribution.LogProbability), poisson.LogLikelihood);

        double[] values = [.. counts];
        var normal = NormalDistribution.Fit(values);
        AssertSum(values.Select(normal.Distribution.LogDensity), normal.LogLikelihood);

        double[] waits = [.. Enumerable.Repeat(0.1, 2_000)];
        var exponential = ExponentialDistribution.Fit(waits);
        AssertSum(waits.Select(exponential.Distribution.LogDensity), exponential.LogLikelihood);

        static void AssertSum(IEnumerable<double> terms, double actual)
        {
            double[] logarithms = [.. terms];
            var exact = logarithms.Aggregate((ExactFraction)0.0, (sum, term) => sum + (ExactFraction)term);
            var limit = ExactFraction.Abs(exact) * (2 * Step);
            Assert.False(ExactFraction.Abs((ExactFraction)actual - exact) > limit);

            // A plain sum rounds after every term, so it misses the same limit.
            Assert.True(ExactFraction.Abs((ExactFraction)logarithms.Sum() - exact) > limit);
        }
    }

    [Fact]
    public void AnEmptySampleThrows()
    {
        Assert.Throws<EmptySequenceException>(() => NormalDistribution.Fit([]));
        Assert.Throws<EmptySequenceException>(() => ExponentialDistribution.Fit([]));
        Assert.Throws<EmptySequenceException>(() => PoissonDistribution.Fit(ReadOnlySpan<int>.Empty));
        Assert.Throws<EmptySequenceException>(() => PoissonDistribution.Fit(ReadOnlySpan<double>.Empty));
    }

    [Fact]
    public void AValueThatIsNotFiniteThrows()
    {
        // A negative value or a fraction is not a possible count either, but this comes first. Long samples are checked
        // several values at a time.
        double[][] samples =
        [
            [double.NaN], [1.0, double.NaN, 2.0], [double.PositiveInfinity], [1.0, 2.0, double.NegativeInfinity],
            [-1.5, double.NaN], [.. Enumerable.Repeat(1.0, 40), double.NaN],
            [.. Enumerable.Repeat(1.0, 40), double.PositiveInfinity, 3.0],
        ];
        Assert.All(samples, sample =>
        {
            Assert.Equal("values", Assert.Throws<NumericsArgumentException>(() => NormalDistribution.Fit(sample)).ParamName);
            Assert.Equal("values", Assert.Throws<NumericsArgumentException>(() => ExponentialDistribution.Fit(sample)).ParamName);
            Assert.Equal("counts", Assert.Throws<NumericsArgumentException>(() => PoissonDistribution.Fit(sample)).ParamName);
        });
    }

    [Fact]
    public void EqualValuesHaveNoNormalFit()
    {
        // The rounded mean of three values of 0.1 is not 0.1, so the distances from it are not a safe test.
        double[][] samples =
        [
            [5.0], [0.0], [2.0, 2.0, 2.0], [0.1, 0.1, 0.1], [.. Enumerable.Repeat(0.1, 1_000)], [1e300, 1e300],
            [double.MaxValue, double.MaxValue, double.MaxValue], [double.Epsilon, double.Epsilon], [0.0, -0.0],
        ];
        Assert.All(samples, values => AssertFailed(DistributionFitStatus.NoMaximum, values.Length, NormalDistribution.Fit(values)));
    }

    [Fact]
    public void ValuesTooCloseToZeroHaveNoNormalFit()
    {
        // The standard deviation is half the smallest double, which rounds to zero.
        AssertFailed(DistributionFitStatus.OutOfRange, 2, NormalDistribution.Fit([0.0, double.Epsilon]));

        // At the other end of the range everything fits.
        var fit = NormalDistribution.Fit([-double.MaxValue, double.MaxValue]);
        Assert.Equal(0.0, fit.Distribution.Mean);
        Assert.Equal(double.MaxValue, fit.Distribution.StandardDeviation);
        Assert.Equal(-2.0 * (Math.Log(double.MaxValue) + (0.5 * Math.Log(2.0 * Math.PI)) + 0.5), fit.LogLikelihood, 1e-9);
    }

    [Fact]
    public void ANegativeWaitingTimeIsOutsideTheSupport()
    {
        double[][] samples = [[-1.0], [1.0, 2.0, -double.Epsilon], [-3.0, 0.0], [.. Enumerable.Repeat(1.0, 40), -1.0]];
        Assert.All(samples, values =>
            AssertFailed(DistributionFitStatus.OutsideSupport, values.Length, ExponentialDistribution.Fit(values)));
    }

    [Fact]
    public void WaitingTimesOfZeroHaveNoExponentialFit()
    {
        double[][] samples = [[0.0], [0.0, 0.0, 0.0], [0.0, -0.0]];
        Assert.All(samples, values =>
            AssertFailed(DistributionFitStatus.NoMaximum, values.Length, ExponentialDistribution.Fit(values)));

        // One over the mean is above the largest double.
        AssertFailed(DistributionFitStatus.OutOfRange, 2, ExponentialDistribution.Fit([0.0, double.Epsilon]));
        AssertFailed(DistributionFitStatus.OutOfRange, 1, ExponentialDistribution.Fit([5.5e-309]));
        Assert.True(ExponentialDistribution.Fit([5.7e-309]).Succeeded);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(128)]
    [InlineData(1_000)]
    public void ShortWaitingTimesKeepARateThatFits(int count)
    {
        // Below 2.2e-308 a double has fewer digits, so a rounded mean can have a reciprocal that is too large when the rate
        // is not. This wait is the shortest whose rate fits.
        var shortest = Math.BitIncrement(Math.ScaleB(1.0, -1024));
        double[] waits = [.. Enumerable.Repeat(shortest, count)];
        var fit = ExponentialDistribution.Fit(waits);
        Assert.Equal(DistributionFitStatus.Success, fit.Status);
        Assert.Equal(1.0 / shortest, fit.Distribution.Rate);
        Assert.Equal(count * (Math.Log(1.0 / shortest) - 1.0), fit.LogLikelihood, count * 710 * WideLogDensityLimit);

        Array.Fill(waits, Math.BitDecrement(shortest));
        AssertFailed(DistributionFitStatus.OutOfRange, count, ExponentialDistribution.Fit(waits));

        // Half of this wait is not a double, so the mean cannot be exact.
        var wait = Math.BitIncrement(Math.ScaleB(1.0, -1023));
        double[] pairs = [.. Enumerable.Repeat<double[]>([0.0, wait], count).SelectMany(p => p)];
        Assert.Equal(2.0 / wait, ExponentialDistribution.Fit(pairs).Distribution.Rate);
    }

    [Fact]
    public void EqualWaitingTimesHaveAnExponentialFit()
    {
        var fit = ExponentialDistribution.Fit([4.0, 4.0, 4.0]);
        Assert.Equal(DistributionFitStatus.Success, fit.Status);
        Assert.Equal(0.25, fit.Distribution.Rate);
    }

    [Fact]
    public void ANegativeOrFractionalCountIsOutsideTheSupport()
    {
        double[][] samples = [[-1.0], [1.0, 2.5], [0.0, 1e-300], [3.0, 2.0, -0.5], [2.0, Math.BitIncrement(2.0)]];
        Assert.All(samples, counts =>
            AssertFailed(DistributionFitStatus.OutsideSupport, counts.Length, PoissonDistribution.Fit(counts)));

        AssertFailed(DistributionFitStatus.OutsideSupport, 3, PoissonDistribution.Fit([4, 0, -1]));
        AssertFailed(DistributionFitStatus.OutsideSupport, 1, PoissonDistribution.Fit([int.MinValue]));

        // An impossible count decides, wherever it is.
        AssertFailed(DistributionFitStatus.OutsideSupport, 2, PoissonDistribution.Fit([3e9, -1.0]));
        AssertFailed(DistributionFitStatus.OutsideSupport, 2, PoissonDistribution.Fit([-1.0, 3e9]));
    }

    [Fact]
    public void ACountAboveTheLargestInt32IsOutOfRange()
    {
        // The mean of the first two would fit.
        AssertFailed(DistributionFitStatus.OutOfRange, 2, PoissonDistribution.Fit([2147483648.0, 0.0]));
        AssertFailed(DistributionFitStatus.OutOfRange, 1, PoissonDistribution.Fit([1e300]));
        Assert.Equal(int.MaxValue, PoissonDistribution.Fit([2147483647.0]).Distribution.Mean);
    }

    [Fact]
    public void ManyOfTheLargestCountHaveThatMean()
    {
        // This is the smallest number of them whose total rounds up when it becomes a double.
        const int Count = (1 << 22) + 1;
        var counts = new int[Count];
        Array.Fill(counts, int.MaxValue);
        AssertFit(PoissonDistribution.Fit(counts));
        AssertFit(PoissonDistribution.Fit(Array.ConvertAll(counts, c => (double)c)));

        static void AssertFit(DistributionFit<PoissonDistribution> fit)
        {
            Assert.Equal(DistributionFitStatus.Success, fit.Status);
            Assert.Equal(Count, fit.Count);
            Assert.Equal(int.MaxValue, fit.Distribution.Mean);
            var expected = Count * fit.Distribution.LogProbability(int.MaxValue);
            Assert.Equal(expected, fit.LogLikelihood, 4 * Step * Math.Abs(expected));
        }
    }

    [Fact]
    public void CountsOfZeroGiveAPoissonMeanAtItsBoundary()
    {
        DistributionFit<PoissonDistribution>[] fits =
            [PoissonDistribution.Fit([0, 0, 0]), PoissonDistribution.Fit([0.0, -0.0, 0.0])];
        Assert.All(fits, fit =>
        {
            Assert.Equal(DistributionFitStatus.Boundary, fit.Status);
            Assert.True(fit.Succeeded);
            Assert.Equal(3, fit.Count);
            Assert.Equal(0.0, fit.Distribution.Mean);

            // A count of zero is certain, so its probability is one. A higher mean is less likely.
            Assert.Equal(0.0, fit.LogLikelihood);
            Assert.True(3 * new PoissonDistribution(1e-3).LogProbability(0) < fit.LogLikelihood);
        });
    }

    [Fact]
    public void ASearchThatStoppedEarlyHasNoResult()
    {
        // No family that needs a search has a fit yet. This holds the common result to what it says about one.
        AssertFailed(DistributionFitStatus.NotConverged, 7,
            new DistributionFit<GammaDistribution>(DistributionFitStatus.NotConverged, 7));
    }

    private static void AssertEstimate(double expected, double actual)
    {
        Assert.Equal(expected, actual, (EstimateLimit * expected) + double.Epsilon);
    }

    private static DistributionFitStatus AssertExactRate(double[] waits, string name)
    {
        var rate = (ExactFraction)(long)waits.Length / waits.Aggregate(ExactFraction.Zero, (sum, wait) => sum + wait);
        var fit = ExponentialDistribution.Fit(waits);

        // From halfway between the largest double and the next power of two, a number rounds to infinity.
        if (!(rate < (ExactFraction)double.MaxValue + Math.ScaleB(1.0, 970)))
        {
            AssertFailed(DistributionFitStatus.OutOfRange, waits.Length, fit);
            return fit.Status;
        }

        // For the shortest times the rate is the nearest double. For others each addition and the two divisions can round,
        // and a rate can be too small to have all its digits.
        Assert.True(fit.Succeeded, $"{name}: {fit.Status}");
        var steps = rate > (ExactFraction)Math.ScaleB(1.1, 1022) ? 1 : waits.Length + 2;
        var error = ExactFraction.Abs((ExactFraction)fit.Distribution.Rate - rate);
        Assert.False(error > (rate * (steps * Step)) + double.Epsilon, $"{name}: the rate is {fit.Distribution.Rate:R}.");
        return fit.Status;
    }

    private static double GetDensityLimit(double[] values)
    {
        return values.All(v => v == 0.0 || Math.Abs(v) is >= 1e-10 and <= 1e10) ? LogDensityLimit : WideLogDensityLimit;
    }

    private static void CheckLogLikelihood<TDistribution>(
        JsonElement entry, DistributionFit<TDistribution> fit, IEnumerable<double> terms, double limit)
        where TDistribution : class
    {
        double[] logarithms = [.. terms];
        var tolerance = logarithms.Sum(t => limit * (1.0 + Math.Abs(t)));
        var expected = entry.GetProperty("logLikelihood").GetDouble();

        Assert.Equal(DistributionFitStatus.Success, fit.Status);
        Assert.Equal(logarithms.Length, fit.Count);
        Assert.True(Math.Abs(expected) > 1e6 * tolerance, "The tolerance would accept zero.");
        Assert.Equal(expected, fit.LogLikelihood, tolerance);
        Assert.Equal(logarithms.Sum(), fit.LogLikelihood, tolerance);
    }

    private static void AssertFailed<TDistribution>(
        DistributionFitStatus status, int count, DistributionFit<TDistribution> fit) where TDistribution : class
    {
        Assert.Equal(status, fit.Status);
        Assert.False(fit.Succeeded);
        Assert.Equal(count, fit.Count);
        var exception = Assert.Throws<InvalidOperationException>(() => fit.Distribution);
        Assert.Equal(exception.Message, Assert.Throws<InvalidOperationException>(() => fit.LogLikelihood).Message);
        Assert.StartsWith("There is no fitted distribution. ", exception.Message, StringComparison.Ordinal);
    }
}
