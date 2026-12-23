// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public sealed class SavitzkyGolayTests
{
    [Fact]
    public void FivePointQuadraticHasTheClassicalCenteredWeights()
    {
        var filter = SavitzkyGolay.Create(5, 2);
        Assert.Equal(5, filter.WindowLength);
        Assert.Equal(2, filter.PolynomialOrder);
        Assert.Equal(0, filter.Derivative);
        Assert.Equal(1, filter.Delta);
        double[] numerator = [-3, 12, 17, 12, -3];
        for (var i = 0; i < numerator.Length; i++)
        {
            Assert.Equal(numerator[i] / 35, filter.Coefficients[i], 1e-15);
        }

        var copy = filter.GetCoefficients(2);
        Array.Clear(copy);
        Assert.Equal(17.0 / 35, filter.Coefficients[2], 1e-15);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(17)]
    public void PolynomialMomentsAndReflectionParityHoldAtArbitraryPositions(int window)
    {
        const double delta = 0.25;
        for (var derivative = 0; derivative <= 4; derivative++)
        {
            var filter = SavitzkyGolay.Create(window, 4, derivative, delta);
            Assert.Equal(derivative, filter.Derivative);
            Assert.Equal(delta, filter.Delta);
            var sign = derivative % 2 == 0 ? 1 : -1;
            for (var j = 0; j < window; j++)
            {
                Assert.Equal(sign * filter.Coefficients[j], filter.Coefficients[window - 1 - j]);
            }

            foreach (var position in new[] { 0, 0.375, (window - 1) * 0.5, window - 1 })
            {
                var weights = filter.GetCoefficients(position);
                var factorial = 1.0;
                for (var power = 0; power <= 4; power++)
                {
                    if (power > 0)
                    {
                        factorial *= power;
                    }

                    var moment = 0.0;
                    for (var j = 0; j < window; j++)
                    {
                        moment += weights[j] * Math.Pow((j - position) * delta, power);
                    }

                    Assert.Equal(power == derivative ? factorial : 0, moment, 2e-10);
                }
            }
        }
    }

    [Theory]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(301)]
    public void InterpolatedEdgesAndInteriorReproduceCubicAndDerivatives(int window)
    {
        const double delta = 0.03125;
        static double Cubic(double x) => 1 + x * (3 + x * (2 - x));
        var samples = Enumerable.Range(0, window + 19).Select(i => Cubic(delta * i)).ToArray();
        var smooth = SavitzkyGolay.Filter(samples, window, 3);
        var first = SavitzkyGolay.Filter(samples, window, 3, derivative: 1, delta: delta);
        var second = SavitzkyGolay.Filter(samples, window, 3, derivative: 2, delta: delta);
        var third = SavitzkyGolay.Create(window, 3, derivative: 3, delta: delta);
        var inPlace = samples.ToArray();
        third.Filter(inPlace, inPlace);
        for (var i = 0; i < samples.Length; i++)
        {
            var halfStep = window % 2 == 0 && i >= window / 2 && i < samples.Length - window / 2;
            var x = (i + (halfStep ? 0.5 : 0)) * delta;
            Assert.Equal(Cubic(x), smooth[i], 5e-12);
            Assert.Equal(3 + x * (4 - 3 * x), first[i], 2e-11);
            Assert.Equal(4 - 6 * x, second[i], 1e-10);
            Assert.Equal(-6, inPlace[i], 2e-9);
        }
    }

    [Theory]
    [InlineData(101, 20, 0, 50)]
    [InlineData(101, 20, 1, 50)]
    [InlineData(101, 30, 0, 50)]
    [InlineData(101, 30, 0, 0)]
    [InlineData(101, 30, 1, 100)]
    [InlineData(100, 30, 1, 3)]
    public void HighDegreeWeightsAgreeWithExactArithmetic(int window, int degree, int derivative, int position)
    {
        var expected = ExactWeights(window, degree, derivative, position);
        var actual = SavitzkyGolay.Create(window, degree, derivative).GetCoefficients(position);
        var tolerance = 1e-14 * expected.Max(Math.Abs);
        for (var i = 0; i < window; i++)
        {
            Assert.Equal(expected[i], actual[i], tolerance);
        }
    }

    [Fact]
    public void AHighDegreeFilterReproducesAPolynomialOfThatDegree()
    {
        var values = Enumerable.Range(0, 300).Select(i => Math.Cos(30 * Math.Acos((i - 149.5) / 149.5))).ToArray();
        var actual = SavitzkyGolay.Create(101, 30).Filter(values);
        for (var i = 0; i < values.Length; i++)
        {
            Assert.Equal(values[i], actual[i], 1e-12);
        }
    }

    [Fact]
    public void ADegreeTooHighForDoublePrecisionIsRejected() =>
        Assert.Throws<InvalidOperationException>(() => SavitzkyGolay.Create(100, 98));

    [Fact]
    public void ConstantsArePreservedAcrossExtremeScales()
    {
        var smooth = SavitzkyGolay.Create(9, 4);
        var derivative = SavitzkyGolay.Create(9, 4, derivative: 2);
        foreach (var value in new[] { 0, -42.125, double.Epsilon, double.MaxValue, double.MinValue })
        {
            var constant = Enumerable.Repeat(value, 23).ToArray();
            foreach (var mode in Enum.GetValues<SavitzkyGolayMode>())
            {
                Assert.Equal(constant, smooth.Filter(constant, mode, value));
                Assert.Equal(new double[constant.Length], derivative.Filter(constant, mode, value));
            }
        }
    }

    [Fact]
    public void AConstantOffsetDoesNotDominateSmallDerivatives()
    {
        var signal = Enumerable.Range(0, 40).Select(i => 1e15 + 0.25 * i).ToArray();
        var slopes = SavitzkyGolay.Filter(signal, 11, 3, derivative: 1, delta: 0.25);
        Assert.All(slopes, slope => Assert.Equal(1, slope, 1e-13));
    }

    [Theory]
    [InlineData(-900)]
    [InlineData(900)]
    public void JointlyScalingValuesAndSpacingPreservesTheSlope(int exponent)
    {
        var scale = Math.ScaleB(1, exponent);
        var signal = Enumerable.Range(-10, 21).Select(i => i * scale).ToArray();
        var slopes = SavitzkyGolay.Filter(signal, 7, 3, derivative: 1, delta: scale);
        Assert.All(slopes, slope => Assert.Equal(1, slope, 1e-13));
    }

    [Fact]
    public void OddDerivativesIgnoreTheUnpairedCenterAtExtremeScales()
    {
        double[] samples = [0, 1e300, 1];
        var slope = SavitzkyGolay.Create(3, 1, derivative: 1);
        Assert.All(slope.Filter(samples), value => Assert.Equal(0.5, value, 1e-14));
        Assert.Equal(0.5, SavitzkyGolay.Filter(samples, 3, 2, derivative: 1)[1], 1e-14);
        Assert.Equal(0, slope.Filter([2, 1e300, 2], SavitzkyGolayMode.Mirror)[1]);
    }

    [Fact]
    public void SecondDerivativesPreserveSmallSamplesBetweenOpposingValues()
    {
        var filter = SavitzkyGolay.Create(3, 2, derivative: 2);
        foreach (var magnitude in new[] { 1e100, 1e300, double.MaxValue })
        {
            double[] samples = [magnitude, 1, -magnitude];
            Assert.All(filter.Filter(samples), value => Assert.Equal(-2, value, 1e-14));
            Assert.Equal(-2, filter.Filter(samples, SavitzkyGolayMode.Mirror)[1], 1e-14);
            Assert.Equal(-0.5, SavitzkyGolay.Filter(samples, 3, 2, derivative: 2, delta: 2)[1], 1e-14);
        }
    }

    [Fact]
    public void SmoothingPreservesSmallSamplesBetweenOpposingValues()
    {
        var filter = SavitzkyGolay.Create(5, 2);
        foreach (var magnitude in new[] { 1e100, 1e300, double.MaxValue })
        {
            double[] samples = [magnitude, magnitude, 1, -magnitude, -magnitude];
            Assert.Equal(17.0 / 35, filter.Filter(samples)[2], 1e-14);
            Assert.Equal(17.0 / 35, filter.Filter([1, -magnitude, -magnitude, magnitude, magnitude],
                SavitzkyGolayMode.Wrap)[0], 1e-14);
        }
    }

    // A smooth signal that passes close to zero gives many windows with a wide range of magnitudes.
    [Theory]
    [InlineData(5, 2, 0)]
    [InlineData(8, 3, 2)]
    [InlineData(21, 3, 1)]
    public void WindowsWithAWideRangeDoNotAllocate(int window, int order, int derivative)
    {
        var filter = SavitzkyGolay.Create(window, order, derivative);
        var signal = Enumerable.Range(0, 200).Select(i => Math.Sin(i * Math.PI / 10)).ToArray();
        var output = new double[signal.Length];
        filter.Filter(signal, output);
        var before = AllocationCounter.Start();
        filter.Filter(signal, output);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(3, 2, 2)]
    [InlineData(5, 1, 0)]
    [InlineData(5, 2, 0)]
    [InlineData(8, 3, 2)]
    [InlineData(9, 5, 3)]
    [InlineData(21, 3, 1)]
    [InlineData(101, 6, 4)]
    public void WindowsWithAWideRangeAgreeWithTheExactSum(int window, int order, int derivative)
    {
        var filter = SavitzkyGolay.Create(window, order, derivative);
        var weights = filter.Coefficients.ToArray();
        var random = new Pcg64Dxsm(window * 100 + order * 10 + derivative);
        // The last ranges cross the magnitudes at which the filter changes method.
        foreach (var (low, high) in new[] { (-12, 0), (-30, 30), (-150, 150), (-300, -230), (230, 300), (-300, 300) })
        {
            for (var trial = 0; trial < 200; trial++)
            {
                var samples = new double[window];
                for (var i = 0; i < window; i++)
                {
                    samples[i] = (random.NextDouble() - 0.5) * Math.Pow(10, low + (high - low) * random.NextDouble());
                }

                // Opposing samples cancel in half of the trials.
                for (var i = 0; trial % 2 == 0 && i < window / 2; i += 2)
                {
                    samples[window - 1 - i] = derivative % 2 == 0 ? -samples[i] : samples[i];
                }

                if (samples.Max(Math.Abs) <= Math.ScaleB(samples.Min(Math.Abs), 26))
                {
                    continue;
                }

                var exact = SpectralProduct.ExactDot(weights, samples);
                var expected = Math.ScaleB(exact.Value, exact.Exponent);
                // Rounding each weight would already change the sum by this much.
                var scale = 0.0;
                for (var i = 0; i < window; i++)
                {
                    var pair = samples[i] + (derivative % 2 == 0 ? 1 : -1) * samples[window - 1 - i];
                    scale += Math.Abs(weights[i] * pair) / 2;
                }

                var actual = filter.Filter(samples, SavitzkyGolayMode.Mirror)[(window - 1) / 2];
                Assert.Equal(expected, actual, Math.ScaleB(scale, -52) + double.Epsilon);
            }
        }
    }

    [Fact]
    public void ProductsOfTinyWeightsAndSamplesDoNotUnderflow()
    {
        // The weights are below 1e-82 before the spacing scales them, so the products would be subnormal or zero.
        var filter = SavitzkyGolay.Create(20_001, 30, derivative: 30, delta: Math.ScaleB(1, -20));
        var random = new Pcg64Dxsm(30);
        var samples = new double[filter.WindowLength];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = Math.CopySign(Math.Pow(10, -249 + 9 * random.NextDouble()), random.NextDouble() - 0.5);
        }

        var exact = SpectralProduct.ExactDot(filter.Coefficients, samples);
        var expected = Math.ScaleB(exact.Value, exact.Exponent);
        Assert.NotEqual(0, expected);
        Assert.Equal(1, filter.Filter(samples)[filter.WindowLength / 2] / expected, 1e-13);
    }

    // The samples have similar magnitudes, so the filter measures them from a local origin.
    [Theory]
    [InlineData(1e-249, 30)]
    [InlineData(1e-240, 30)]
    [InlineData(1e-245, 29)]
    public void TinySamplesOfSimilarSizeKeepTheirDigitsWithTinyWeights(double magnitude, int derivative)
    {
        var filter = SavitzkyGolay.Create(20_001, 30, derivative, delta: Math.ScaleB(1, -20));
        var random = new Pcg64Dxsm(31);
        var samples = new double[filter.WindowLength];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = magnitude * (1 + random.NextDouble());
        }

        // Multiplying every sample by a power of two scales each result by the same factor.
        var scaled = filter.Filter(samples.Select(value => Math.ScaleB(value, 700)).ToArray());
        var actual = filter.Filter(samples);
        Assert.NotEqual(0, scaled[0]);
        Assert.Equal(1, actual[0] / Math.ScaleB(scaled[0], -700), 1e-12);
        Assert.Equal(1, actual[filter.WindowLength / 2] / Math.ScaleB(scaled[filter.WindowLength / 2], -700), 1e-12);
    }

    [Fact]
    public void DegreeZeroPreservesTheMeanAfterCancellation()
    {
        var filter = SavitzkyGolay.Create(3, 0);
        double[] samples = [1e100, 1, -1e100];
        Assert.All(filter.Filter(samples), mean => Assert.Equal(1.0 / 3, mean));
        Assert.All(filter.Filter(samples, SavitzkyGolayMode.Wrap), mean => Assert.Equal(1.0 / 3, mean));
    }

    [Fact]
    public void DegreeZeroMatchesCompleteWindowAverages()
    {
        double[] values = [0, 4, 9, -2, 7, 5, 3, 0, -6, 1];
        var averages = MovingAverage.Simple(values, 5);
        var result = SavitzkyGolay.Filter(values, 5, 0);
        for (var i = 0; i < values.Length; i++)
        {
            Assert.Equal(averages[Math.Clamp(i - 2, 0, averages.Length - 1)], result[i], 1e-14);
        }
    }

    [Fact]
    public void FullDegreeAtIntegerSamplesIsIdentityAndExcessDerivativesVanish()
    {
        double[] values = [double.MaxValue, 0, 1, 2, -12, double.Epsilon, double.MinValue];
        Assert.Equal(values, SavitzkyGolay.Filter(values, 1, 0));
        Assert.Equal(values, SavitzkyGolay.Filter(values, 5, 4));
        var zero = SavitzkyGolay.Create(5, 3, derivative: 4);
        Assert.Equal(new double[5], zero.Coefficients.ToArray());
        Assert.Equal(new double[values.Length], zero.Filter(values));
    }

    [Fact]
    public void ReusingTheFilterDoesNotShareMutableSignalStorage()
    {
        var filter = SavitzkyGolay.Create(13, 2);
        var signal = Enumerable.Range(0, 100).Select(i => Math.Sin(i)).ToArray();
        var expected = filter.Filter(signal);
        var outputs = new double[16][];
        Parallel.For(0, outputs.Length, i => outputs[i] = filter.Filter(signal));
        Array.Clear(signal);
        foreach (var output in outputs)
        {
            Assert.Equal(expected, output);
        }
    }

    // A complete window filtered on its own gives one interior output, which is evaluated alone. A longer
    // signal evaluates several interior outputs at a time, and each must have exactly the same bits.
    [Theory]
    [InlineData(2, 1, 0)]
    [InlineData(4, 2, 1)]
    [InlineData(5, 2, 0)]
    [InlineData(7, 3, 1)]
    [InlineData(8, 3, 2)]
    [InlineData(11, 4, 3)]
    [InlineData(21, 3, 0)]
    public void InteriorOutputsMatchWindowsEvaluatedAlone(int window, int order, int derivative)
    {
        var random = new Pcg64Dxsm(window * 100 + order * 10 + derivative);
        Func<int, double>[] signals =
        [
            i => Math.Sin(i / 8.0) + 0.05 * Math.Cos(i * 1.3),
            i => 1e6 + random.NextDouble(),
            // Tiny and large samples make some windows wide, so they are summed without a local origin.
            i => i % 17 == 3 ? 1e-12 * (random.NextDouble() - 0.5) : i % 23 == 5 ? 1e9 : random.NextDouble(),
            // Some windows reach the scaled range and the others do not.
            i => i % 31 == 7 ? 3e252 : 1e245 * (random.NextDouble() + 0.5),
            i => 1e-280 * (1 + random.NextDouble()),
            i => double.Epsilon * Math.Floor(random.NextDouble() * 2000 - 1000),
            i => i % 3 == 0 ? -0.0 : i % 3 == 1 ? 0.0 : 1.5,
        ];

        var filter = SavitzkyGolay.Create(window, order, derivative, delta: 0.375);
        var right = window / 2;
        var left = window - right - 1;
        foreach (var signal in signals)
        {
            foreach (var length in new[] { window + 1, window + 6, window + 37 })
            {
                var values = Enumerable.Range(0, length).Select(signal).ToArray();
                var filtered = filter.Filter(values, SavitzkyGolayMode.Mirror);
                for (var i = left; i < length - right; i++)
                {
                    var alone = filter.Filter(values.AsSpan(i - left, window), SavitzkyGolayMode.Mirror)[left];
                    Assert.True(BitConverter.DoubleToInt64Bits(alone) == BitConverter.DoubleToInt64Bits(filtered[i]),
                        $"Output {i} of {length} is {filtered[i]:R}, not {alone:R}.");
                }
            }
        }
    }

    [Theory]
    [InlineData(new[] { 1.3e308, 1.3e308, 1, 1.3e308, 1.3e308 }, 0, 1, 18.0 / 35)]
    [InlineData(new[] { 1.3e308, 1.3e308, 1, 1.3e308, 1.3e308 }, 2, 1, 2.0 / 7)]
    [InlineData(new[] { -1.3e308, 0, 1, 0, 1.3e308 }, 1, 2, 0.2)]
    public void PairsThatOverflowAreSummedExactly(double[] samples, int derivative, double delta, double expected) =>
        Assert.Equal(expected, SavitzkyGolay.Filter(samples, 5, 2, derivative, delta)[2] / 1.3e308, 1e-14);

    [Fact]
    public void InvalidArgumentsAreRejectedBeforeWriting()
    {
        Assert.Throws<ArgumentOutOfRangeException>("windowLength", () => SavitzkyGolay.Create(0, 0));
        Assert.Throws<ArgumentOutOfRangeException>("polynomialOrder", () => SavitzkyGolay.Create(3, 3));
        Assert.Throws<ArgumentOutOfRangeException>("polynomialOrder", () => SavitzkyGolay.Create(3, -1));
        Assert.Throws<ArgumentOutOfRangeException>("derivative", () => SavitzkyGolay.Create(3, 1, -1));
        var filter = SavitzkyGolay.Create(3, 1);
        double[] values = [1, 2, 3, 4];
        Assert.Throws<NumericsArgumentException>(() => filter.Filter([1, 2], values));
        Assert.Throws<NumericsArgumentException>(() => filter.Filter(values, values.AsSpan(0, 3)));
        Assert.Throws<NumericsArgumentException>(() => filter.Filter(values.AsSpan(1), values));
        Assert.Throws<NumericsArgumentException>(() => filter.Filter(values.AsSpan(0, 3), values.AsSpan(1)));
        Assert.Throws<ArgumentOutOfRangeException>("mode", () => filter.Filter(values, (SavitzkyGolayMode)42));
        Assert.Throws<ArgumentOutOfRangeException>("position", () => filter.GetCoefficients(-0.01));
        Assert.Throws<ArgumentOutOfRangeException>("position", () => filter.GetCoefficients(2.01));
        Assert.Throws<ArgumentOutOfRangeException>("delta", () => SavitzkyGolay.Create(5, 2, delta: 0));
        Assert.Throws<ArgumentOutOfRangeException>("delta", () => SavitzkyGolay.Create(5, 2, delta: -1));
        Assert.Throws<NumericsArgumentException>(() => filter.Filter([]));
        Assert.Empty(filter.Filter([], SavitzkyGolayMode.Wrap));
        Assert.Equal<double[]>([1, 2, 3, 4], values);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void RejectsNonfiniteSamplesAndParameters(double bad)
    {
        var filter = SavitzkyGolay.Create(3, 1);
        double[] buffer = [1, 2, 3];
        Assert.Throws<ArgumentOutOfRangeException>("delta", () => SavitzkyGolay.Create(3, 1, delta: bad));
        Assert.Throws<ArgumentOutOfRangeException>("position", () => filter.GetCoefficients(bad));
        Assert.Throws<ArgumentOutOfRangeException>("constantValue", () =>
            filter.Filter(buffer, buffer, SavitzkyGolayMode.Constant, bad));
        Assert.Throws<NumericsArgumentException>("values", () => filter.Filter([1, 2, bad], buffer));
        Assert.Equal<double[]>([1, 2, 3], buffer);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void RejectsANonfiniteSampleAtAnyPositionOfALongSignal(double bad)
    {
        var filter = SavitzkyGolay.Create(5, 2);
        var values = new double[37];
        for (var position = 0; position < values.Length; position++)
        {
            Array.Fill(values, 1.0);
            values[position] = bad;
            Assert.Throws<NumericsArgumentException>("values", () => filter.Filter(values));
        }
    }

    // Discrete Chebyshev polynomials take whole-number values at the samples and are orthogonal over the window:
    // (k + 1) t_(k+1) = (2k + 1) (2x - n + 1) t_k - k (n^2 - k^2) t_(k-1).
    // The slopes and the quotients keep 600 bits after the binary point.
    private static double[] ExactWeights(int window, int degree, int derivative, int position)
    {
        const int Bits = 600;
        var values = new BigInteger[window];
        var previous = new BigInteger[window];
        Array.Fill(values, BigInteger.One);
        BigInteger slope = 0, previousSlope = 0;
        var sums = new BigInteger[window];
        for (var k = 0; k <= degree; k++)
        {
            var norm = values.Aggregate(BigInteger.Zero, (sum, value) => sum + value * value);
            var factor = derivative == 0 ? values[position] << Bits : slope;
            for (var i = 0; i < window; i++)
            {
                sums[i] += values[i] * factor / norm;
            }

            var back = k * ((BigInteger)window * window - k * k);
            var nextSlope = ((2 * k + 1) * ((values[position] << (Bits + 1)) + (2 * position - window + 1) * slope)
                - back * previousSlope) / (k + 1);
            (previousSlope, slope) = (slope, nextSlope);
            for (var i = 0; i < window; i++)
            {
                var next = ((2 * k + 1) * (2 * i - window + 1) * values[i] - back * previous[i]) / (k + 1);
                (previous[i], values[i]) = (values[i], next);
            }
        }

        return sums.Select(sum => new ExactFraction(sum, BigInteger.One << Bits).ToDouble()).ToArray();
    }
}
