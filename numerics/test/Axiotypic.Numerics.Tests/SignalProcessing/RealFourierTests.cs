// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics.SignalProcessing;

public sealed class RealFourierTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(8)]
    [InlineData(10)]
    [InlineData(17)]
    [InlineData(32)]
    [InlineData(62)]
    [InlineData(127)]
    public void RealTransformMatchesTheDefiningSumAndConservesEnergy(int length)
    {
        var input = Enumerable.Range(0, length).Select(i => 1.5 + Math.Sin(0.8 * i) - (i % 5)).ToArray();
        var plan = RealFourierPlan.Create(length);
        Assert.Equal(length, plan.Length);
        Assert.Equal(length / 2 + 1, plan.SpectrumLength);

        var bins = plan.Forward(input);
        Assert.Equal(plan.SpectrumLength, bins.Length);
        Assert.Equal(0, bins[0].Imaginary);
        if (length % 2 == 0)
        {
            Assert.Equal(0, bins[^1].Imaginary);
        }

        var energy = 0.0;
        for (var k = 0; k < bins.Length; k++)
        {
            var expected = Complex.Zero;
            for (var j = 0; j < length; j++)
            {
                var angle = -2 * Math.PI * (k * j % length) / length;
                expected += Complex.FromPolarCoordinates(input[j], angle);
            }

            Assert.Equal(expected.Real, bins[k].Real, 2e-12);
            Assert.Equal(expected.Imaginary, bins[k].Imaginary, 2e-12);
            // Only the DC and even-length Nyquist bins have no distinct partner.
            var weight = k == 0 || 2 * k == length ? 1 : 2;
            energy += weight * bins[k].Magnitude * bins[k].Magnitude;
        }

        Assert.Equal(input.Sum(x => x * x), energy / length, 3e-12);
        CheckSamples(input, plan.Inverse(bins));
    }

    [Theory]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(16)]
    public void NormalizationAppliesToTheOriginalRealLength(int length)
    {
        var plan = RealFourierPlan.Create(length);
        var input = new double[length];
        input[0] = 1;
        foreach (var normalization in Enum.GetValues<FourierNormalization>())
        {
            var scale = normalization switch
            {
                FourierNormalization.Backward => 1,
                FourierNormalization.Forward => 1.0 / length,
                FourierNormalization.Ortho => 1 / Math.Sqrt(length),
                _ => throw new InvalidOperationException(),
            };
            var spectrum = Fourier.RealForward(input, normalization);
            Assert.All(spectrum, z =>
            {
                Assert.Equal(scale, z.Real, 1e-14);
                Assert.Equal(0, z.Imaginary, 1e-14);
            });
            CheckSamples(input, Fourier.RealInverse(spectrum, length, normalization));
            CheckSamples(input, plan.Inverse(plan.Forward(input, normalization), normalization));
        }
    }

    [Fact]
    public void RealCosineSineAndNyquistHaveExpectedSignsAndAmplitudes()
    {
        const int length = 24;
        var samples = Enumerable.Range(0, length).Select(j =>
            2 + 3 * Math.Cos(2 * Math.PI * 5 * j / length)
            - Math.Sin(2 * Math.PI * 3 * j / length) + (j % 2 == 0 ? 1 : -1)).ToArray();
        var bins = Fourier.RealForward(samples);
        var expected = new Complex[length / 2 + 1];
        expected[0] = 2 * length;
        expected[3] = new(0, length / 2);
        expected[5] = 3 * length / 2;
        expected[^1] = length;
        for (var k = 0; k < bins.Length; k++)
        {
            Assert.Equal(expected[k].Real, bins[k].Real, 1e-12);
            Assert.Equal(expected[k].Imaginary, bins[k].Imaginary, 1e-12);
        }

        CheckSamples(samples, Fourier.RealInverse(expected, length));
    }

    [Fact]
    public void OnlyEvenTransformsProjectTheLastBinOntoTheRealAxis()
    {
        Complex[] bins = [new(0, 9), 0, new(0, 5)];
        Assert.Equal(new double[4], Fourier.RealInverse(bins, 4));
        var expected = Enumerable.Range(0, 5).Select(j => -2 * Math.Sin(4 * Math.PI * j / 5)).ToArray();
        CheckSamples(expected, Fourier.RealInverse(bins, 5));
        Assert.Equal([3.0], Fourier.RealInverse([new(3, 12)], 1));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(8)]
    public void RealSpansRespectDestinationBoundariesAndDoNotModifyInput(int length)
    {
        var input = Enumerable.Range(0, length).Select(i => (double)i).ToArray();
        var original = (double[])input.Clone();
        var bins = new Complex[length / 2 + 2];
        var output = new double[length + 2];
        bins[^1] = new(37, 18);
        output[^2] = 15;
        output[^1] = 38;
        Fourier.RealForward(input, bins);
        var saved = (Complex[])bins.Clone();
        Fourier.RealInverse(bins.AsSpan(0, bins.Length - 1), length, output);
        Assert.Equal(original, input);
        Assert.Equal(saved, bins);
        Assert.Equal(new Complex(37, 18), bins[^1]);
        Assert.Equal(15, output[^2]);
        Assert.Equal(38, output[^1]);
        CheckSamples(input, output.AsSpan(0, length));
    }

    [Theory]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(10)]
    public void ExtremeScalesKeepRepresentableNormalizedValuesFinite(int length)
    {
        var plan = RealFourierPlan.Create(length);
        var values = Enumerable.Repeat(1e308, length).ToArray();
        var bins = plan.Forward(values, FourierNormalization.Forward);
        Assert.Equal(1, bins[0].Real / 1e308, 1e-14);
        Assert.All(bins, bin => Assert.True(Complex.IsFinite(bin)));
        var flat = Enumerable.Repeat(new Complex(1e308, 0), plan.SpectrumLength).ToArray();
        var recovered = plan.Inverse(flat);
        Assert.Equal(1, recovered[0] / 1e308, 1e-14);
        Assert.All(recovered, x => Assert.True(double.IsFinite(x)));

        Array.Fill(values, double.Epsilon);
        bins = plan.Forward(values);
        Assert.Equal(double.Epsilon * length, bins[0].Real);
        Assert.Equal(values, plan.Inverse(bins));
    }

    [Theory]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(14)]
    [InlineData(18)]
    [InlineData(22)]
    [InlineData(34)]
    public void ExactMaximumSignalsRemainRepresentable(int length)
    {
        var plan = RealFourierPlan.Create(length);
        var input = Enumerable.Repeat(double.MaxValue, length).ToArray();
        var bins = plan.Forward(input, FourierNormalization.Forward);
        Assert.Equal(double.MaxValue, bins[0].Real);
        Assert.Equal(input, plan.Inverse(bins, FourierNormalization.Forward));

        Array.Clear(input, 1, input.Length - 1);
        bins = plan.Forward(input);
        Assert.All(bins, z => Assert.Equal(new Complex(double.MaxValue, 0), z));
        Assert.Equal(input, plan.Inverse(bins));

        if (length % 2 == 0)
        {
            for (var i = 0; i < input.Length; i++)
            {
                input[i] = i % 2 == 0 ? double.MaxValue : -double.MaxValue;
            }

            bins = plan.Forward(input, FourierNormalization.Forward);
            Assert.Equal(double.MaxValue, bins[^1].Real);
            Assert.Equal(input, plan.Inverse(bins, FourierNormalization.Forward));
        }
    }

    [Theory]
    [InlineData(FourierNormalization.Backward)]
    [InlineData(FourierNormalization.Forward)]
    [InlineData(FourierNormalization.Ortho)]
    public void MaximumImpulseRoundTripsAtEveryOffset(FourierNormalization normalization)
    {
        for (var length = 2; length <= 80; length++)
        {
            var plan = RealFourierPlan.Create(length);
            var input = new double[length];
            for (var position = 0; position < length; position++)
            {
                input[position] = position % 2 == 0 ? double.MaxValue : -double.MaxValue;
                var output = plan.Inverse(plan.Forward(input, normalization), normalization);
                for (var i = 0; i < length; i++)
                {
                    Assert.Equal(input[i] / double.MaxValue, output[i] / double.MaxValue, 1e-14);
                }

                input[position] = 0;
            }
        }
    }

    [Theory]
    [InlineData(7, 5)]
    [InlineData(10, 2)]
    public void ShiftedNegativeImpulseHasFiniteHalfSpectrum(int length, int position)
    {
        var input = new double[length];
        input[position] = -double.MaxValue;
        var bins = Fourier.RealForward(input);
        Assert.Equal(-double.MaxValue, bins[0].Real);
        for (var k = 0; k < bins.Length; k++)
        {
            var (sin, cos) = double.SinCosPi(2.0 * position * k / length);
            Assert.Equal(-cos, bins[k].Real / double.MaxValue, 1e-14);
            Assert.Equal(sin, bins[k].Imaginary / double.MaxValue, 1e-14);
        }
    }

    [Theory]
    [InlineData(256)]
    [InlineData(257)]
    [InlineData(260)]
    public void ASharedPlanSupportsConcurrentTransforms(int length)
    {
        var plan = RealFourierPlan.Create(length);
        _ = Parallel.For(0, 12, i =>
        {
            var source = Enumerable.Range(0, length).Select(j => Math.Cos(j + i)).ToArray();
            var spectrum = plan.Forward(source);
            CheckSamples(source, plan.Inverse(spectrum));
        });
    }

    [Theory]
    [InlineData(5, double.NaN)]
    [InlineData(8, double.PositiveInfinity)]
    [InlineData(10, double.NegativeInfinity)]
    public void NonFiniteInputInvalidatesAllOutputs(int length, double missing)
    {
        var plan = RealFourierPlan.Create(length);
        var samples = new double[length];
        samples[^1] = missing;
        Assert.All(plan.Forward(samples), z =>
        {
            Assert.True(double.IsNaN(z.Real));
            Assert.True(double.IsNaN(z.Imaginary));
        });

        var bins = new Complex[plan.SpectrumLength];
        bins[0] = new(0, missing);
        Assert.All(plan.Inverse(bins), sample => Assert.True(double.IsNaN(sample)));
        bins[0] = 0;
        bins[^1] = new(missing, 0);
        Assert.All(plan.Inverse(bins), sample => Assert.True(double.IsNaN(sample)));
    }

    [Theory]
    [InlineData(37)]
    [InlineData(64)]
    public void NonFiniteSampleAtAnyPositionInvalidatesAllOutputs(int length)
    {
        var plan = RealFourierPlan.Create(length);
        for (var position = 0; position < length; position++)
        {
            var samples = Enumerable.Range(0, length).Select(i => Math.Sin(0.3 * i) - 0.2).ToArray();
            samples[position] = position % 2 == 0 ? double.NaN : double.PositiveInfinity;
            Assert.All(plan.Forward(samples), z => Assert.True(double.IsNaN(z.Real) && double.IsNaN(z.Imaginary)));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(37)]
    [InlineData(64)]
    public void NonFinitePartOfAnyBinInvalidatesAllSamples(int length)
    {
        var plan = RealFourierPlan.Create(length);
        for (var bin = 0; bin < plan.SpectrumLength; bin++)
        {
            foreach (var part in new Complex[] { new(double.NaN, 1), new(1, double.NaN), new(1, double.NegativeInfinity) })
            {
                var spectrum = Enumerable.Repeat(Complex.One, plan.SpectrumLength).ToArray();
                spectrum[bin] = part;
                Assert.All(plan.Inverse(spectrum), sample => Assert.True(double.IsNaN(sample)));
            }
        }
    }

    [Fact]
    public void AnEmptySignalIsNamedAsTheCallerNamesIt()
    {
        var result = new Complex[1];
        Assert.Throws<ArgumentOutOfRangeException>("input", () => Fourier.RealForward([]));
        Assert.Throws<ArgumentOutOfRangeException>("input", () => Fourier.RealForward([], result));
        Assert.Throws<ArgumentOutOfRangeException>("length", () => Fourier.RealInverse([1], 0));
        Assert.Throws<ArgumentOutOfRangeException>("length", () => RealFourierPlan.Create(0));
    }

    [Fact]
    public void RejectsInvalidTransformsBeforeWriting()
    {
        var plan = RealFourierPlan.Create(4);
        double[] input = [1, 2, 3, 4];
        Complex[] bins = [5, 6, 7];
        Assert.Throws<ArgumentOutOfRangeException>(() => RealFourierPlan.Create(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => RealFourierPlan.Create(int.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => Fourier.RealForward([]));
        Assert.Throws<ArgumentOutOfRangeException>(() => Fourier.RealInverse([], 0));
        Assert.Throws<ArgumentException>(() => Fourier.RealInverse(bins, 6));
        Assert.Throws<ArgumentException>(() => Fourier.RealInverse(bins, 3, input));
        Assert.Throws<ArgumentException>(() => plan.Inverse(bins.AsSpan(1), input));
        Assert.Throws<ArgumentException>(() => plan.Forward(input.AsSpan(1), bins));
        Assert.Throws<ArgumentException>(() => plan.Inverse(bins, input.AsSpan(1)));
        Assert.Throws<ArgumentException>(() => plan.Forward(input, bins.AsSpan(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => plan.Forward(input, bins, (FourierNormalization)4));
        Assert.Throws<ArgumentOutOfRangeException>(() => plan.Inverse(bins, input, (FourierNormalization)(-1)));
        Assert.Equal([1, 2, 3, 4], input);
        Assert.Equal([5, 6, 7], bins);
    }

    [Fact]
    public void FrequenciesUseTheCorrectSignedNyquistAndLength()
    {
        Assert.Equal([0.0], Fourier.Frequencies(1));
        Assert.Equal([0.0], Fourier.RealFrequencies(1));
        Assert.Equal([0, 0.5, -1, -0.5], Fourier.Frequencies(4, 0.5));
        Assert.Equal([0, 0.5, 1], Fourier.RealFrequencies(4, 0.5));
        Assert.Equal([0, -0.2, -0.4, 0.4, 0.2], Fourier.Frequencies(5, -1));
        Assert.Equal([0, -0.2, -0.4], Fourier.RealFrequencies(5, -1));

        double[] buffer = [4, 5, 6, 7, 8];
        Fourier.RealFrequencies(4, buffer);
        Assert.Equal([0, 0.25, 0.5, 7, 8], buffer);
        Fourier.Frequencies(4, buffer);
        Assert.Equal([0, 0.25, -0.5, -0.25, 8], buffer);
    }

    [Fact]
    public void FrequencyScaleAvoidsOverflowOfTheSamplingDuration()
    {
        var bins = Fourier.Frequencies(4, 1e308);
        Assert.Equal(0.25 / 1e308, bins[1]);
        Assert.Equal(-0.5 / 1e308, bins[2]);
        Assert.Equal(0, Fourier.RealFrequencies(2, double.Epsilon)[0]);
    }

    [Fact]
    public void RejectsInvalidFrequenciesBeforeWriting()
    {
        double[] output = [1, 2, 3];
        Assert.Throws<ArgumentOutOfRangeException>(() => Fourier.Frequencies(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Fourier.RealFrequencies(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Fourier.RealFrequencies(5, output, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Fourier.Frequencies(3, output, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => Fourier.Frequencies(3, double.PositiveInfinity));
        Assert.Throws<ArgumentException>(() => Fourier.Frequencies(4, output));
        Assert.Throws<ArgumentException>(() => Fourier.RealFrequencies(6, output));
        Assert.Equal([1, 2, 3], output);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(8)]
    [InlineData(13)]
    public void SpectrumShiftsRoundTripWithCallerStorageOrInPlace(int length)
    {
        var input = Enumerable.Range(0, length).ToArray();
        var expected = input.Skip(length - length / 2).Concat(input.Take(length - length / 2)).ToArray();
        var shifted = Fourier.Shift<int>(input);
        Assert.Equal(expected, shifted);
        Assert.Equal(input, Fourier.InverseShift<int>(shifted));
        var buffer = new int[length + 1];
        buffer[^1] = 17;
        Fourier.Shift<int>(input, buffer);
        Assert.Equal(expected, buffer[..length]);
        Fourier.InverseShift<int>(buffer.AsSpan(0, length), buffer);
        Assert.Equal(input, buffer[..length]);
        Fourier.Shift<int>(buffer.AsSpan(0, length), buffer);
        Assert.Equal(expected, buffer[..length]);
        Assert.Equal(17, buffer[^1]);
    }

    [Fact]
    public void SpectrumShiftsRejectShortAndPartiallyOverlappingBuffers()
    {
        int[] input = [1, 2, 3, 4, 5];
        Assert.Throws<ArgumentException>(() => Fourier.Shift<int>(input, input.AsSpan(1)));
        Assert.Throws<ArgumentException>(() => Fourier.Shift<int>(input.AsSpan(0, 4), input.AsSpan(1)));
        Assert.Throws<ArgumentException>(() => Fourier.InverseShift<int>(input.AsSpan(1), input));
        Assert.Equal([1, 2, 3, 4, 5], input);
    }

    private static void CheckSamples(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], 1e-12);
        }
    }
}
