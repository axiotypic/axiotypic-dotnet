// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

public sealed class KernelDensityTests
{
    private const double AreaTolerance = 1e-4; // The documentation of Heights states this.

    private static readonly Dictionary<string, (double[] Sample, KernelDensityOptions Options)> s_curves = new()
    {
        ["normal"] = (Normal(500, 1), new()),
        ["normal reference"] = (Normal(500, 1), new() { Rule = BandwidthRule.NormalReference }),
        ["Sheather and Jones"] = (Normal(500, 1), new() { Rule = BandwidthRule.SheatherJones }),
        ["one value"] = ([3], new() { Bandwidth = 0.2 }),
        ["one value, few points"] = ([3], new() { Bandwidth = 0.2, PointCount = 2 }),
        ["one value at a limit"] = ([0], new() { Bandwidth = 0.2, Lower = 0 }),
        ["equal values"] = ([-2, -2, -2], new() { Bandwidth = 5 }),
        ["lower limit"] = (Exponential(500, 2), new() { Lower = 0 }),
        ["lower limit out of reach"] = (Normal(500, 3), new() { Lower = -1e300 }),
        ["upper limit"] = ([.. Exponential(500, 2).Select(x => -x)], new() { Upper = 0 }),
        ["two limits"] = (Uniform(500, 4), new() { Lower = 0, Upper = 1 }),
        ["two limits, wide kernel"] = (Uniform(50, 5), new() { Bandwidth = 0.8, Lower = 0, Upper = 1 }),
        ["two limits, very wide kernel"] = (Uniform(50, 5), new() { Bandwidth = 1e9, Lower = 0, Upper = 1 }),
        ["two limits close to one end"] = ([0.001, 0.002, 0.004], new() { Bandwidth = 0.3, Lower = 0, Upper = 1 }),
        ["heavy tails"] = (Cauchy(2_000, 6), new()),
        ["heavy tails and a limit"] = ([.. Cauchy(2_000, 6).Select(Math.Abs)], new() { Lower = 0 }),
        ["distant values"] = ([-1e9, 0, 1e9], new() { Bandwidth = 1 }),
        ["far from zero"] = ([.. Normal(100, 7).Select(x => 1e8 + x)], new()),
        ["very large values"] = ([.. Normal(100, 7).Select(x => 1e300 * x)], new()),
        ["very small values"] = ([.. Normal(100, 7).Select(x => 1e-300 * x)], new()),
    };

    public static TheoryData<string> Curves => [.. s_curves.Keys];

    [Theory]
    [MemberData(nameof(Curves))]
    public void EachCurveHasAnAreaOfOneInsideItsLimits(string name)
    {
        var (sample, options) = s_curves[name];
        var curve = KernelDensity.Estimate(sample, options);
        var points = curve.Points.ToArray();

        var area = Area(curve);
        Assert.True(Math.Abs(area - 1) <= AreaTolerance, $"{name}: the area is {area}.");
        Assert.True(points[0] >= options.Lower && points[^1] <= options.Upper, name);
        Assert.All(points.Zip(points.Skip(1)), pair => Assert.True(pair.First < pair.Second));
        Assert.All(curve.Heights.ToArray(), height => Assert.True(height >= 0 && double.IsFinite(height)));
        Assert.InRange(curve.Mode, points[0], points[^1]);
    }

    [Fact]
    public void WithoutALimitTheCurveOfAPositiveSampleGoesBelowZero()
    {
        // The mistake that a limit prevents. An exponential density is highest at zero, so much of the area is at risk.
        var sample = Exponential(500, 2);
        var free = KernelDensity.Estimate(sample);
        var limited = KernelDensity.Estimate(sample, new KernelDensityOptions { Lower = 0 });

        Assert.True(free.Points.Span[0] < 0);
        Assert.Equal(0, limited.Points.Span[0]);
        Assert.InRange(limited.Heights.Span[0], 0.7, 1.3); // The true height is 1. Without the correction, it is halved.
    }

    [Theory]
    [InlineData("normal")]
    [InlineData("exponential")]
    [InlineData("two peaks")]
    public void TheErrorFallsAsTheSampleGrows(string population)
    {
        // The mean integrated squared error of 20 samples of each size. In theory it falls by a factor of about 6 for ten
        // times the values, and by about 4 where a density has a slope at its limit. A curve of zeros would not improve.
        double[] errors = [Error(100), Error(1_000), Error(10_000)];

        Assert.True(errors[1] < errors[0] / 2 && errors[2] < errors[1] / 2, string.Join(", ", errors));

        double Error(int size) => Enumerable.Range(0, 20).Average(replicate =>
        {
            var seed = 100 + replicate;
            var (sample, density, lower) = population switch
            {
                "normal" => (Normal(size, seed), (Func<double, double>)NormalPdf, double.NegativeInfinity),
                "exponential" => (Exponential(size, seed), x => Math.Exp(-x), 0.0),
                _ => ([.. Normal(size, seed).Select((x, i) => i % 2 == 0 ? x - 3 : x + 3)],
                    x => (NormalPdf(x + 3) + NormalPdf(x - 3)) / 2, double.NegativeInfinity),
            };
            var curve = KernelDensity.Estimate(sample, new KernelDensityOptions { Lower = lower });
            var points = curve.Points.ToArray();
            var squares = points.Zip(curve.Heights.ToArray(), (x, y) => Math.Pow(y - density(x), 2)).ToArray();
            return Trapezoid(points, squares);
        });
    }

    [Theory]
    [InlineData(40, 0.3)]
    [InlineData(1_000, 0.05)] // More values in reach of a point than the kernel evaluates at a time.
    [InlineData(1_000, 2)]
    [InlineData(300, 0.001)] // A range so many bandwidths wide that the curve leaves out the gaps.
    public void HeightsMatchADirectSumOfTheKernels(int size, double bandwidth)
    {
        var sample = Normal(size, 8);
        var curve = KernelDensity.Estimate(sample, new KernelDensityOptions { Bandwidth = bandwidth });
        var expected = curve.Points.ToArray()
            .Select(x => sample.Sum(value => NormalPdf((x - value) / bandwidth)) / (size * bandwidth)).ToArray();

        var tolerance = 1e-13 * expected.Max();
        Assert.Equal(bandwidth, curve.Bandwidth);
        Assert.Equal(expected, curve.Heights.ToArray(), (x, y) => Math.Abs(x - y) <= tolerance);
    }

    [Theory]
    [InlineData(null, BandwidthRule.Silverman)]
    [InlineData(null, BandwidthRule.NormalReference)]
    [InlineData(null, BandwidthRule.SheatherJones)]
    [InlineData(0.7, BandwidthRule.Silverman)]
    public void WholeNumberWeightsGiveTheCurveOfRepeatedValues(double? bandwidth, BandwidthRule rule)
    {
        var sample = Exponential(200, 9);
        var rng = new Pcg64Dxsm(10);
        double[] weights = [.. sample.Select(_ => (double)rng.NextInt32(5))];
        double[] repeated = [.. sample.Zip(weights).SelectMany(x => Enumerable.Repeat(x.First, (int)x.Second))];
        rng.Shuffle(repeated.AsSpan());
        var options = new KernelDensityOptions { Bandwidth = bandwidth, Rule = rule, Lower = 0 };

        AssertSame(KernelDensity.Estimate(repeated, options), KernelDensity.Estimate(sample, weights, options));
    }

    [Fact]
    public void SheatherAndJonesFollowSeparatePeaks()
    {
        // The true peaks are half as high as that of one normal population. A bandwidth that suits one is too wide here.
        double[] sample = [.. Normal(1_000, 20).Select((x, i) => i % 2 == 0 ? x - 4 : x + 4)];
        var height = NormalPdf(0) / 2;

        Assert.InRange(Highest(BandwidthRule.Silverman), 0.7 * height, 0.8 * height);
        Assert.InRange(Highest(BandwidthRule.SheatherJones), 0.9 * height, 1.1 * height);

        double Highest(BandwidthRule rule) =>
            KernelDensity.Estimate(sample, new KernelDensityOptions { Rule = rule }).Heights.ToArray().Max();
    }

    [Fact]
    public void SheatherAndJonesTakeTheLargestSolution()
    {
        // The equation also has solutions near 0.04 and 0.35. They give a separate peak at each whole number.
        double[] sample = [.. Normal(1_000, 21).Select(x => Math.Round(2 * x))];
        var curve = KernelDensity.Estimate(sample, new KernelDensityOptions { Rule = BandwidthRule.SheatherJones });

        Assert.InRange(curve.Bandwidth, 0.45, 0.7);
    }

    [Theory]
    [InlineData(1e100)]
    [InlineData(1e300)]
    public void SheatherAndJonesFinishForAnyTotalWeight(double weight)
    {
        // The bandwidth is far too narrow for a curve. The heights of its kernels are too large for a double.
        double[] sample = [0, 1, 2, 5, 7];
        var options = new KernelDensityOptions { Rule = BandwidthRule.SheatherJones };

        Assert.Throws<NumericsArgumentException>(
            () => KernelDensity.Estimate(sample, [.. sample.Select(_ => weight)], options));
    }

    [Fact]
    public void OnlyTheRatiosOfTheWeightsMatterAtAFixedBandwidth()
    {
        double[] sample = [1, 2, 4];
        var options = new KernelDensityOptions { Bandwidth = 0.5 };

        // Dividing by eight does not round.
        AssertSame(
            KernelDensity.Estimate(sample, [1.0, 2.0, 5.0], options),
            KernelDensity.Estimate(sample, [0.125, 0.25, 0.625], options));
    }

    [Fact]
    public void FractionalWeightsReachTheMinimumTotalForABandwidthRule()
    {
        // Ten weights of 0.2 total two. The mean is 4.5 and the sum of the weighted squared deviations is 16.5.
        double[] sample = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9];
        var curve = KernelDensity.Estimate(sample, [.. Enumerable.Repeat(0.2, 10)],
            new KernelDensityOptions { Rule = BandwidthRule.NormalReference });
        Assert.Equal(Math.Pow(2.0 / 3, 0.2) * Math.Sqrt(16.5), curve.Bandwidth, 1e-14);
    }

    [Fact]
    public void TiedFractionalWeightsGiveTheCurveOfTheirTotals()
    {
        // Each value has ten copies of weight 0.1, equivalent to one observation of weight 1.
        double[] sample = [.. Enumerable.Repeat(0.0, 10), .. Enumerable.Repeat(1.0, 10)];
        AssertSame(KernelDensity.Estimate([0.0, 1.0]), KernelDensity.Estimate(sample, [.. Enumerable.Repeat(0.1, 20)]));
    }

    [Fact]
    public void FractionalWeightsAtAQuartileBoundaryKeepTheFallbackToStandardDeviation()
    {
        // The first 20 values carry two units of weight. Both quartiles fall on 20, which carries the next five.
        // The weighted sums of values and squares are 161 and 3129, so the variance is (3129 - 161² / 9) / 8.
        var sample = Enumerable.Range(0, 22).ToArray();
        var curve = KernelDensity.Estimate(sample, [.. Enumerable.Repeat(0.1, 20), 5.0, 2.0]);
        Assert.Equal(0.9 * Math.Sqrt(280.0 / 9) * Math.Pow(9, -0.2), curve.Bandwidth, 1e-14);
    }

    [Fact]
    public void ARuleRefusesWeightsThatAreShares()
    {
        double[] sample = [1, 2, 4];

        Assert.Throws<NumericsArgumentException>(() => KernelDensity.Estimate(sample, [0.2, 0.3, 0.5]));
        Assert.True(KernelDensity.Estimate(sample, [2.0, 3.0, 5.0]).Bandwidth > 0);
    }

    [Theory]
    [InlineData(-1e10)]
    [InlineData(1e10)]
    public void ADistantObservationDoesNotRoundAwayTheQuartileSpread(double extreme)
    {
        // The middle three values span two units, whichever end holds the outlier.
        var curve = KernelDensity.Estimate([extreme, 0.0, 1, 2, 3]);
        Assert.Equal(0.9 * 2 / 1.34 * Math.Pow(5, -0.2), curve.Bandwidth, 1e-14);
    }

    [Fact]
    public void FractionalWeightsCanPutBothQuartilesInsideTheSameGap()
    {
        // The two units of weight split at 1.1. The first quartile takes 0.15 of the upper value,
        // the third takes 0.65. Their difference is half of the gap.
        var curve = KernelDensity.Estimate([0.0, 1], [1.1, 0.9]);
        Assert.Equal(0.9 * 0.5 / 1.34 * Math.Pow(2, -0.2), curve.Bandwidth, 1e-14);
    }

    [Theory]
    [InlineData(2.0)]
    [InlineData(2.1)]
    [InlineData(4.2)]
    public void QuartilesOnOneValueAreEqualWhateverItsWeight(double weight)
    {
        // Both quartiles are 1, so Silverman's rule uses the standard deviation. The squared deviations add up to 1.
        var total = weight + 1;
        var curve = KernelDensity.Estimate([0.0, 1, 2], [0.5, weight, 0.5]);

        Assert.Equal(0.9 * Math.Sqrt(1 / (total - 1)) * Math.Pow(total, -0.2), curve.Bandwidth, 1e-14);
    }

    [Theory]
    [InlineData(1e3)]
    [InlineData(1e17)] // Neighboring doubles near the total are more than 1 apart.
    public void ARuleKeepsTheQuartilesOfAnyTotalWeight(double weight)
    {
        // Of eleven equal weights, a quarter of the total ends in the third and three quarters in the ninth.
        double[] sample = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 1000];
        var curve = KernelDensity.Estimate(sample, [.. sample.Select(_ => weight)]);

        Assert.Equal(0.9 * (8 - 2) / 1.34, curve.Bandwidth * Math.Pow(11 * weight, 0.2), 1e-12);
    }

    [Fact]
    public void AWeightOfZeroLeavesTheValueOut()
    {
        var options = new KernelDensityOptions { Lower = 0 };

        AssertSame(
            KernelDensity.Estimate([1.0, 2, 4], options),
            KernelDensity.Estimate([double.NaN, 1, -5, 2, 4], [0.0, 1, 0, 1, 1], options));
    }

    [Fact]
    public void OneValueGivesOneKernel()
    {
        var curve = KernelDensity.Estimate([5.0], new KernelDensityOptions { Bandwidth = 2, PointCount = 101 });

        Assert.Equal(5, curve.Mode, 1e-12);
        Assert.Equal(NormalPdf(0) / 2, curve.Heights.ToArray().Max(), 1e-15);
        Assert.Equal(-3, curve.Points.Span[0]); // Four bandwidths below the value.
        AssertSame(curve, KernelDensity.Estimate([5.0, 5, 5], new() { Bandwidth = 2, PointCount = 101 }));
    }

    [Theory]
    [InlineData(new[] { 4.0 })]
    [InlineData(new[] { 4.0, 4, 4 })]
    [InlineData(new[] { 1, double.NaN, 3 })]
    [InlineData(new[] { 1, double.PositiveInfinity, 3 })]
    [InlineData(new[] { 1, double.NegativeInfinity, 3 })]
    public void ACurveThatDoesNotExistHasNoPoints(double[] sample)
    {
        AssertUndefined(KernelDensity.Estimate(sample));
        AssertUndefined(KernelDensity.Estimate(sample, [.. sample.Select(_ => 1.0)]));
    }

    [Fact]
    public void AMissingValueMakesTheCurveUndefinedAtAFixedBandwidthToo()
    {
        var options = new KernelDensityOptions { Bandwidth = 1 };

        AssertUndefined(KernelDensity.Estimate([1, double.NaN], options));
        AssertUndefined(KernelDensity.Estimate<NaInt<int>>([1, NaInt<int>.Na, 3], options));
    }

    [Fact]
    public void ValuesThatDifferOnlyAfterTheDigitsOfADoubleAreRefused()
    {
        const long Large = 1L << 60;

        Assert.Throws<NumericsArgumentException>(() => KernelDensity.Estimate([Large, Large + 1, Large + 2]));
        Assert.Throws<NumericsArgumentException>(() => KernelDensity.Estimate([1m, 1.00000000000000000001m]));
        AssertUndefined(KernelDensity.Estimate([Large, Large, Large]));
        AssertUndefined(KernelDensity.Estimate([Large, Large + 1, Large], [1.0, 0, 1])); // The second is left out.
    }

    [Fact]
    public void AFiniteValueTooLargeForADoubleIsRefused()
    {
        var large = BigInteger.Pow(10, 400);
        var decimalLarge = Decimal128.Parse("1e400", CultureInfo.InvariantCulture);
        var limited = new KernelDensityOptions { Bandwidth = 1, Upper = 5 };

        Assert.Throws<NumericsArgumentException>(() => KernelDensity.Estimate([1, 2, large]));
        Assert.Throws<NumericsArgumentException>(() => KernelDensity.Estimate([1, 2, -large]));
        Assert.Throws<NumericsArgumentException>(() => KernelDensity.Estimate([1, 2, large], limited));
        Assert.Throws<NumericsArgumentException>(() => KernelDensity.Estimate([1, 2, decimalLarge]));

        // A missing or infinite value makes the curve undefined, wherever it is in the sample.
        AssertUndefined(KernelDensity.Estimate([decimalLarge, 1, Decimal128.NaN]));
        AssertUndefined(KernelDensity.Estimate([Decimal128.PositiveInfinity, 1, decimalLarge]));
    }

    [Fact]
    public void ASampleThatIsMostlyOneValueStillHasABandwidth()
    {
        // Both quartiles are 0, so Silverman's rule uses the standard deviation, which is 2.
        double[] sample = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, -4, 4, 4, -4, 0];

        Assert.Equal(0.9 * 2 * Math.Pow(17, -0.2), KernelDensity.Estimate(sample).Bandwidth, 1e-14);
    }

    [Fact]
    public void AVeryWideKernelBetweenTwoLimitsGivesAFlatCurve()
    {
        var curve = KernelDensity.Estimate(
            [2.0, 2.5, 3], new KernelDensityOptions { Bandwidth = 1e6, Lower = 2, Upper = 6 });

        Assert.Equal(1e6, curve.Bandwidth);
        Assert.All(curve.Heights.ToArray(), height => Assert.Equal(0.25, height, 1e-14));
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(0.24)]
    [InlineData(0.26)] // From a quarter of the space between the limits on, the curve comes from a cosine series.
    [InlineData(0.5)]
    [InlineData(1)]
    [InlineData(2.9)]
    public void HeightsBetweenTwoLimitsMatchADirectSumOfTheReflections(double ratio)
    {
        const double Lower = -3;
        const double Upper = 1;
        var bandwidth = ratio * (Upper - Lower);
        double[] sample = [-3, -2.9, -2.5, -1, 0.75];
        double[] weights = [1, 2, 0.5, 1, 1.5];
        var curve = KernelDensity.Estimate(sample, weights, new KernelDensityOptions
        {
            Bandwidth = bandwidth,
            Lower = Lower,
            Upper = Upper,
            PointCount = 40,
        });

        // Each kernel of the direct sum is below 1e-18 beyond the last of these reflections.
        var expected = curve.Points.ToArray().Select(x => Enumerable.Range(-20, 41).Sum(i =>
        {
            var shift = 2 * i * (Upper - Lower);
            return Kernels(x + shift) + Kernels((2 * Lower) - x + shift);
        }));

        Assert.Equal(expected, curve.Heights.ToArray(), (x, y) => Math.Abs(x - y) <= 1e-14);

        double Kernels(double x) => sample.Zip(weights).Sum(
            pair => pair.Second * NormalPdf((x - pair.First) / bandwidth)) / (weights.Sum() * bandwidth);
    }

    [Theory]
    [InlineData(1.75e308)]
    [InlineData(double.MaxValue)]
    public void AReflectionCanLieBeyondTheRangeOfADouble(double upper)
    {
        // The value lies at its upper limit. At one bandwidth below it the height is twice that of
        // a single kernel, even though the reflected point would be at least 1.85e308.
        const double bandwidth = 1e307;
        var curve = KernelDensity.Estimate([upper], new KernelDensityOptions
        {
            Upper = upper,
            Bandwidth = bandwidth,
            PointCount = 13,
        });

        Assert.Equal(2 * NormalPdf(1), bandwidth * curve.Heights.Span[^4], 1e-14);
        Assert.Equal(1.0, Area(curve), AreaTolerance);
    }

    [Fact]
    public void APeakThatOverflowsBetweenTwoLimitsIsRefused()
    {
        // The average height just fits, but the reflection makes the peak higher.
        Assert.Throws<NumericsArgumentException>(() => KernelDensity.Estimate(
            [0.0], new KernelDensityOptions { Bandwidth = 5.6e-309, Lower = 0, Upper = 5.6e-309 }));
    }

    [Fact]
    public void ALongRangeAddsNoPointsWhereThereAreNoValues()
    {
        var curve = KernelDensity.Estimate([-1e9, 0, 1e9], new KernelDensityOptions { Bandwidth = 1 });
        var (points, heights) = (curve.Points.ToArray(), curve.Heights.ToArray());

        Assert.InRange(points.Length, 50, 200);
        // Neighboring doubles near 1e9 are 1e-7 apart.
        for (var i = 1; i < points.Length; i++)
        {
            Assert.True(points[i] - points[i - 1] <= 0.5 + 1e-6 || (heights[i] == 0 && heights[i - 1] == 0));
        }
    }

    [Fact]
    public void TheModeIsOnTheHigherOfTwoPeaksThatAreAlmostLevel()
    {
        // The peak at 0 is 1% higher. The end of the grid moves with the other peak, so that peak stays close to a grid
        // point, while the one at 0 can fall halfway between two and look 3% lower.
        for (var shift = 0.0; shift < 0.5; shift += 0.02)
        {
            var curve = KernelDensity.Estimate(
                [-20, 0, 10 + shift], [30, 101, 100.0], new KernelDensityOptions { Bandwidth = 1, PointCount = 2 });

            Assert.Equal(0, curve.Mode, 1e-3);
        }
    }

    [Fact]
    public void TheModeCanBeAtALimit()
    {
        var falling = Exponential(2_000, 11);

        Assert.Equal(0, KernelDensity.Estimate(falling, new KernelDensityOptions { Lower = 0, Bandwidth = 0.5 }).Mode);
        Assert.Equal(0, KernelDensity.Estimate(
            [.. falling.Select(x => -x)], new KernelDensityOptions { Upper = 0, Bandwidth = 0.5 }).Mode);
    }

    [Fact]
    public void EverySourceOfTheSampleGivesTheSameCurve()
    {
        int[] sample = [3, 1, 4, 1, 5, 9, 2, 6];
        double[] weights = [1, 2, 1, 3, 1, 1, 2, 1];
        int[] spaced = [3, 0, 1, 0, 4, 0, 1, 0, 5, 0, 9, 0, 2, 0, 6, 0];
        var strided = new ReadOnlyTensorSpan<int>(spaced, [8], [2]);
        var options = new KernelDensityOptions { Lower = 0 };
        var plain = KernelDensity.Estimate([.. sample.Select(x => (double)x)], options);
        var weighted = KernelDensity.Estimate(sample, weights, options);

        AssertSame(plain, KernelDensity.Estimate(sample, options));
        AssertSame(plain, KernelDensity.Estimate(strided, options));
        AssertSame(plain, KernelDensity.Estimate(Series.Create(sample), options));
        AssertSame(weighted, KernelDensity.Estimate(
            strided, new ReadOnlyTensorSpan<double>(weights, [8], [1]), options));
        AssertSame(weighted, KernelDensity.Estimate(Series.Create(sample), Series.Create(weights), options));
        Assert.NotEqual(plain.Bandwidth, weighted.Bandwidth);
        Assert.Equal([3, 1, 4, 1, 5, 9, 2, 6], sample);
    }

    [Theory]
    [InlineData(BandwidthRule.Silverman)]
    [InlineData(BandwidthRule.SheatherJones)]
    public void AChangeOfUnitChangesOnlyTheUnit(BandwidthRule rule)
    {
        var sample = Exponential(300, 12);
        var options = new KernelDensityOptions { Rule = rule, Lower = 0 };
        var curve = KernelDensity.Estimate(sample, options);

        foreach (var exponent in new[] { -900, 900 })
        {
            // A power of two does not round.
            var scaled = KernelDensity.Estimate([.. sample.Select(x => Math.ScaleB(x, exponent))], options);

            Assert.Equal(curve.Bandwidth, Math.ScaleB(scaled.Bandwidth, -exponent), 1e-14);
            Assert.Equal(curve.Mode, Math.ScaleB(scaled.Mode, -exponent), 1e-12);
            Assert.Equal(
                curve.Heights.ToArray(), [.. scaled.Heights.ToArray().Select(y => Math.ScaleB(y, exponent))],
                (x, y) => Math.Abs(x - y) <= 1e-13);
        }
    }

    [Fact]
    public void InvalidOptionsAreRefused()
    {
        KernelDensityOptions[] invalid =
        [
            new() { Bandwidth = 0 }, new() { Bandwidth = -1 }, new() { Bandwidth = double.NaN },
            new() { Bandwidth = double.PositiveInfinity }, new() { Rule = (BandwidthRule)3 },
            new() { Lower = 1, Upper = 1 }, new() { Lower = 5, Upper = 0 }, new() { Lower = double.NaN },
            new() { Upper = double.NaN }, new() { PointCount = 1 },
        ];

        Assert.All(invalid, options => Assert.Equal("options",
            Assert.Throws<ArgumentOutOfRangeException>(() => KernelDensity.Estimate([1.0, 2], options)).ParamName));

        // Validate the requested size even when the sample has no spread and needs no grid.
        Assert.Throws<ArgumentOutOfRangeException>("options",
            () => KernelDensity.Estimate([1.0], new KernelDensityOptions { PointCount = int.MaxValue }));
    }

    [Fact]
    public void WeightsWhoseTotalOverflowsAfterSortingAreRefused()
    {
        // Each small weight rounds away beside the largest one. Together they overflow the total.
        var small = Math.ScaleB(1.0, 969);
        double[] weights = [double.MaxValue, small, small];
        var options = new KernelDensityOptions { Bandwidth = 1 };
        Assert.Equal("weights", Assert.Throws<ArgumentOutOfRangeException>(
            () => KernelDensity.Estimate([3.0, 1.0, 2.0], weights, options)).ParamName);
    }

    [Fact]
    public void InvalidSamplesAndWeightsAreRefused()
    {
        double[] sample = [1, 2];

        Assert.Throws<EmptySequenceException>(() => KernelDensity.Estimate<double>([]));
        Assert.Throws<EmptySequenceException>(() => KernelDensity.Estimate<double>([], []));
        Assert.Throws<NumericsArgumentException>(() => KernelDensity.Estimate(sample, new() { Lower = 1.5 }));
        Assert.Throws<NumericsArgumentException>(() => KernelDensity.Estimate(sample, new() { Upper = 1.5 }));
        Assert.Throws<NumericsArgumentException>(() => KernelDensity.Estimate(sample, [1.0]));
        Assert.Throws<NumericsArgumentException>(() => KernelDensity.Estimate(sample, (double[])[]));
        double[][] invalid =
        [
            [1, -1], [1, double.NaN], [1, double.PositiveInfinity], [0, 0], [double.MaxValue, double.MaxValue],
        ];
        Assert.All(invalid, weights => Assert.Equal("weights",
            Assert.Throws<ArgumentOutOfRangeException>(() => KernelDensity.Estimate(sample, weights)).ParamName));
    }

    [Theory]
    [InlineData(1e16, 1e16 + 2, null)] // Neighboring doubles.
    [InlineData(1, 2, 1e-15)]
    [InlineData(-1e308, 1e308, null)] // The range overflows.
    [InlineData(0, 1, 1e308)]
    [InlineData(0, 1e-310, null)] // The heights overflow.
    public void ACurveThatADoubleCannotHoldIsRefused(double first, double second, double? bandwidth)
    {
        Assert.Throws<NumericsArgumentException>(
            () => KernelDensity.Estimate([first, second], new KernelDensityOptions { Bandwidth = bandwidth }));
    }

    [Fact]
    public void LimitsTooCloseForADoubleToHoldTheHeightsAreRefused()
    {
        Assert.Throws<NumericsArgumentException>(() => KernelDensity.Estimate(
            [0, 1e-310], new KernelDensityOptions { Bandwidth = 1, Lower = 0, Upper = 1e-310 }));
    }

    private static void AssertSame(DensityCurve expected, DensityCurve actual)
    {
        Assert.Equal(expected.Points.ToArray(), actual.Points.ToArray());
        Assert.Equal(expected.Heights.ToArray(), actual.Heights.ToArray());
        Assert.Equal(expected.Bandwidth, actual.Bandwidth);
        Assert.Equal(expected.Mode, actual.Mode);
    }

    private static void AssertUndefined(DensityCurve curve)
    {
        Assert.True(curve.Points.IsEmpty && curve.Heights.IsEmpty);
        Assert.True(double.IsNaN(curve.Bandwidth) && double.IsNaN(curve.Mode));
    }

    private static double Area(DensityCurve curve) => Trapezoid(curve.Points.ToArray(), curve.Heights.ToArray());

    private static double Trapezoid(double[] x, double[] y)
    {
        return Enumerable.Range(1, x.Length - 1).Sum(i => (x[i] - x[i - 1]) * (0.5 * (y[i] + y[i - 1])));
    }

    private static double NormalPdf(double z) => Math.Exp(-0.5 * z * z) / Math.Sqrt(2 * Math.PI);

    private static double[] Normal(int size, int seed) => Draw(size, seed, NormalDistribution.Standard.Quantile);

    private static double[] Exponential(int size, int seed) => Draw(size, seed, p => -Math.Log(p));

    private static double[] Uniform(int size, int seed) => Draw(size, seed, p => p);

    private static double[] Cauchy(int size, int seed) => Draw(size, seed, p => Math.Tan(Math.PI * (p - 0.5)));

    private static double[] Draw(int size, int seed, Func<double, double> quantile)
    {
        var rng = new Pcg64Dxsm((ulong)seed);
        return [.. Enumerable.Range(0, size).Select(_ => quantile(1 - rng.NextDouble()))];
    }
}
