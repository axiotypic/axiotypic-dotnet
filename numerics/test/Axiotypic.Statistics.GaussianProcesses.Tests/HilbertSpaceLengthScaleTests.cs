// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.GaussianProcesses;

/// <summary>The basis for a range of length scales, and the range that a basis covers.</summary>
public sealed class HilbertSpaceLengthScaleTests
{
    [Fact]
    public void TheIntervalFollowsTheLongestLengthScaleAndTheCountTheShortest()
    {
        var basis = HilbertSpaceBasis.ForLengthScales(0, 10, 2.5, 6.5);
        // The half-width is 5 + 2 × 6.5, and the count is 2 × 18 / 2.5 = 14.4, rounded up.
        Assert.Equal((5, 18, 15), (basis.Center, basis.HalfWidth, basis.Count));
        Assert.Equal((2.4, 6.5), basis.GetLengthScaleRange(0, 10));

        // Here they are 5 + 3 × 6.5, and 4 × 24.5 / 2.5 = 39.2.
        var strict = HilbertSpaceBasis.ForLengthScales(0, 10, 2.5, 6.5, HilbertSpaceAccuracy.Strict);
        Assert.Equal((5, 24.5, 40), (strict.Center, strict.HalfWidth, strict.Count));
        Assert.Equal((2.45, 6.5), strict.GetLengthScaleRange(0, 10, HilbertSpaceAccuracy.Strict));
    }

    [Theory]
    [InlineData(HilbertSpaceAccuracy.Standard, 0, 10, 2.5, 6.5)]
    [InlineData(HilbertSpaceAccuracy.Standard, -3, 400, 40, 41)]
    [InlineData(HilbertSpaceAccuracy.Strict, 0, 10, 2.5, 6.5)]
    [InlineData(HilbertSpaceAccuracy.Strict, -0.02, 0.01, 0.002, 0.05)]
    public void TheCovarianceErrorStaysWithinTheLimitAcrossTheRange(HilbertSpaceAccuracy accuracy, double smallest,
        double largest, double shortest, double longest)
    {
        const double variance = 1.7;
        var limit = (accuracy == HilbertSpaceAccuracy.Strict ? 1e-7 : 0.005) * variance;
        var basis = HilbertSpaceBasis.ForLengthScales(smallest, largest, shortest, longest, accuracy);
        double[] inputs = [.. Enumerable.Range(0, 41).Select(i => smallest + ((largest - smallest) * i / 40))];
        inputs[^1] = largest;
        for (var i = 0; i < 10; i++)
        {
            var scale = i == 9 ? longest : shortest + ((longest - shortest) * i / 9);
            Assert.InRange(HilbertSpaceBasisTests.LargestError(basis, inputs, scale, variance), 0, limit);
        }

        // The limit can fail. Half the waves miss it at the shortest length scale, and half the margin at the longest.
        var few = new HilbertSpaceBasis(basis.Center, basis.HalfWidth, basis.Count / 2);
        Assert.True(HilbertSpaceBasisTests.LargestError(few, inputs, shortest, variance) > limit);
        var reach = largest - basis.Center;
        var narrow = new HilbertSpaceBasis(basis.Center, (reach + basis.HalfWidth) / 2, basis.Count);
        Assert.True(HilbertSpaceBasisTests.LargestError(narrow, inputs, longest, variance) > limit);
    }

    // The range must contain the request exactly, so that a comparison without a tolerance is safe.
    [Fact]
    public void TheReportedRangeContainsTheRequestDespiteRounding()
    {
        var random = new Philox(1597);
        for (var i = 0; i < 20_000; i++)
        {
            var accuracy = i % 2 == 0 ? HilbertSpaceAccuracy.Standard : HilbertSpaceAccuracy.Strict;
            var smallest = (random.NextDouble() - 0.5) * Math.Pow(10, random.NextInt32(-3, 6));
            var largest = smallest + (random.NextDouble() * Math.Pow(10, random.NextInt32(-3, 4)));
            var shortest = (largest - smallest) * (0.02 + random.NextDouble());
            var longest = shortest * (1 + (3 * random.NextDouble()));
            var basis = HilbertSpaceBasis.ForLengthScales(smallest, largest, shortest, longest, accuracy);
            var range = basis.GetLengthScaleRange(smallest, largest, accuracy);
            Assert.True(range.Shortest <= shortest && longest <= range.Longest,
                $"{range} does not contain {(shortest, longest)} for inputs from {smallest:R} to {largest:R}.");

            // One wave less is too few, except where rounding alone asked for the last one. The half-width is no larger
            // than it must be, up to the rounding of the inputs.
            var (margin, waves) = accuracy == HilbertSpaceAccuracy.Strict ? (3, 4) : (2, 2);
            Assert.InRange(basis.Count, 1, Math.Ceiling(waves * basis.HalfWidth / shortest * (1 + 1e-15)));
            var size = Math.Max(Math.Abs(smallest), Math.Abs(largest)) + basis.HalfWidth;
            Assert.InRange(basis.HalfWidth, 0, ((largest - smallest) / 2) + (margin * longest) + (1e-15 * size));
        }
    }

    // The quotient that gives the count can round down to a whole number of waves. Then that number is one too few.
    [Fact]
    public void ALengthScaleJustBelowAWholeCountGetsOneMoreWave()
    {
        // The half-width is 1 + 2 × 2 = 5.
        for (var count = 5; count < 1000; count++)
        {
            var shortest = Math.BitDecrement(new HilbertSpaceBasis(0, 5, count).GetLengthScaleRange(-1, 1).Shortest);
            var basis = HilbertSpaceBasis.ForLengthScales(-1, 1, shortest, 2);
            Assert.Equal((5, count + 1), (basis.HalfWidth, basis.Count));
            Assert.InRange(basis.GetLengthScaleRange(-1, 1).Shortest, 0, shortest);
        }
    }

    // At the bottom of the range of a double, a quotient can round by a third of its value.
    [Theory]
    [InlineData(HilbertSpaceAccuracy.Standard, 2, 2)]
    [InlineData(HilbertSpaceAccuracy.Strict, 3, 4)]
    public void TheSmallestLengthScalesKeepTheirRange(HilbertSpaceAccuracy accuracy, int margin, int waves)
    {
        for (var i = 1; i <= 100; i++)
        {
            var s = i * double.Epsilon;
            var basis = HilbertSpaceBasis.ForLengthScales(0, 0, s, s, accuracy);
            Assert.Equal((margin * s, margin * waves), (basis.HalfWidth, basis.Count));
            Assert.Equal((s, s), basis.GetLengthScaleRange(0, 0, accuracy));

            for (var j = 1; j <= 20; j++)
            {
                var wider = HilbertSpaceBasis.ForLengthScales(0, j * double.Epsilon, s, 1.5 * s, accuracy);
                var range = wider.GetLengthScaleRange(0, j * double.Epsilon, accuracy);
                Assert.True(range.Shortest <= s && 1.5 * s <= range.Longest);
            }
        }
    }

    [Fact]
    public void ABasisThatIsTooSmallReportsARangeThatLeavesOutTheRequest()
    {
        var narrow = new HilbertSpaceBasis(5, 17, 15).GetLengthScaleRange(0, 10);
        Assert.True(narrow.Shortest < 2.5);
        Assert.Equal(6, narrow.Longest);

        var coarse = new HilbertSpaceBasis(5, 18, 14).GetLengthScaleRange(0, 10);
        Assert.Equal(36 / 14.0, coarse.Shortest);
        Assert.Equal(6.5, coarse.Longest);

        // Six waves need a length scale of at least 6, and the ends allow at most 6.5.
        Assert.Equal((6, 6.5), new HilbertSpaceBasis(5, 18, 6).GetLengthScaleRange(0, 10));
        // With five waves no length scale meets the limit, and at an end of the interval none ever does.
        var none = new HilbertSpaceBasis(5, 18, 5).GetLengthScaleRange(0, 10);
        Assert.True(none.Shortest > none.Longest);
        Assert.Equal(0, new HilbertSpaceBasis(5, 5, 1000).GetLengthScaleRange(0, 10).Longest);
        // 0.1 + 0.3 lies just outside the interval after rounding, but it is the end.
        Assert.Equal(0, new HilbertSpaceBasis(0.1, 0.3, 9).GetLengthScaleRange(0.1, 0.1 + 0.3).Longest);
    }

    [Fact]
    public void TheRangeDependsOnTheFartherInput()
    {
        var basis = new HilbertSpaceBasis(center: 0, halfWidth: 10, count: 40);
        Assert.Equal((0.5, 3.5), basis.GetLengthScaleRange(-1, 3));
        Assert.Equal((0.5, 2), basis.GetLengthScaleRange(-6, 3));
        Assert.Equal((1, 3), basis.GetLengthScaleRange(-1, 1, HilbertSpaceAccuracy.Strict));
    }

    [Fact]
    public void OneInputNeedsNoReach()
    {
        var basis = HilbertSpaceBasis.ForLengthScales(7, 7, 1, 1);
        Assert.Equal((7, 2, 4), (basis.Center, basis.HalfWidth, basis.Count));
    }

    [Fact]
    public void ARequestForMoreWavesThanTheLimitIsRefused()
    {
        Assert.Equal(15, HilbertSpaceBasis.ForLengthScales(0, 10, 2.5, 6.5, maximumCount: 15).Count);
        var error = Assert.Throws<ArgumentOutOfRangeException>("maximumCount",
            () => HilbertSpaceBasis.ForLengthScales(0, 10, 2.5, 6.5, maximumCount: 14));
        Assert.Equal(14, error.ActualValue);
        Assert.StartsWith("These inputs and length scales need 15 waves.", error.Message, StringComparison.Ordinal);

        // The default limit is 1000. These need 2 × (499 + 2) = 1002, and then 2 × (498 + 2) = 1000.
        Assert.Throws<ArgumentOutOfRangeException>("maximumCount", () => HilbertSpaceBasis.ForLengthScales(0, 998, 1, 1));
        Assert.Equal(1000, HilbertSpaceBasis.ForLengthScales(0, 996, 1, 1).Count);
        // A count can exceed the range of an integer, or of a double.
        Assert.Throws<ArgumentOutOfRangeException>("maximumCount",
            () => HilbertSpaceBasis.ForLengthScales(0, 1, 1e-12, 1, maximumCount: int.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>("maximumCount",
            () => HilbertSpaceBasis.ForLengthScales(0, 1e300, 1e-300, 1e300, maximumCount: int.MaxValue));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(0)]
    [InlineData(-1)]
    public void InvalidArgumentsAreNamed(double bad)
    {
        Refuses("shortestLengthScale", () => HilbertSpaceBasis.ForLengthScales(0, 1, bad, 1));
        Refuses("longestLengthScale", () => HilbertSpaceBasis.ForLengthScales(0, 1, 1, bad));
        if (double.IsFinite(bad))
        {
            return;
        }

        var basis = new HilbertSpaceBasis(0, 2, 5);
        Refuses("smallestInput", () => HilbertSpaceBasis.ForLengthScales(bad, 1, 1, 1));
        Refuses("largestInput", () => HilbertSpaceBasis.ForLengthScales(0, bad, 1, 1));
        Refuses("smallestInput", () => basis.GetLengthScaleRange(bad, 1));
        Refuses("largestInput", () => basis.GetLengthScaleRange(0, bad));
    }

    [Fact]
    public void ArgumentsInTheWrongOrderOrOutsideTheIntervalAreNamed()
    {
        var basis = new HilbertSpaceBasis(0, 2, 5);
        const HilbertSpaceAccuracy unknown = (HilbertSpaceAccuracy)2;
        Refuses("largestInput", () => HilbertSpaceBasis.ForLengthScales(1, 0, 1, 1));
        Refuses("longestLengthScale", () => HilbertSpaceBasis.ForLengthScales(0, 1, 2, 1));
        Refuses("accuracy", () => HilbertSpaceBasis.ForLengthScales(0, 1, 1, 1, unknown));
        Refuses("maximumCount", () => HilbertSpaceBasis.ForLengthScales(0, 1, 1, 1, maximumCount: 0));
        Refuses("largestInput", () => basis.GetLengthScaleRange(1, 0));
        Refuses("smallestInput", () => basis.GetLengthScaleRange(-3, 0));
        Refuses("largestInput", () => basis.GetLengthScaleRange(0, 3));
        Refuses("accuracy", () => basis.GetLengthScaleRange(0, 1, unknown));
    }

    [Fact]
    public void InputsNearTheLimitsOfDoublePrecisionGiveABasisOrNameTheLengthScale()
    {
        // The sum of the inputs overflows, but their middle does not.
        var far = HilbertSpaceBasis.ForLengthScales(1e308, 1.2e308, 1e307, 1e307);
        Assert.Equal(1.1e308, far.Center, 1e293);
        Assert.Equal(3e307, far.HalfWidth, 1e293);
        Refuses("longestLengthScale", () => HilbertSpaceBasis.ForLengthScales(-1e308, 1e308, 1e308, 1e308));
        // Two length scales round away next to an input of 1e20.
        Refuses("longestLengthScale", () => HilbertSpaceBasis.ForLengthScales(1e20, 1e20, 1, 1));
    }

    private static void Refuses(string parameter, Func<object> action) =>
        Assert.Throws<ArgumentOutOfRangeException>(parameter, action);
}
