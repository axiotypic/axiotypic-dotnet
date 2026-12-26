// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics.SignalProcessing;

public sealed class ComplexFourierTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(12)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(25)]
    [InlineData(31)]
    [InlineData(32)]
    [InlineData(33)]
    [InlineData(67)]
    [InlineData(95)]
    [InlineData(127)]
    public void BothDirectionsAndAllNormalizationsMatchDirectSums(int length)
    {
        var input = Signal(length);
        var plan = FourierPlan.Create(length);
        Assert.Equal(length, plan.Length);
        foreach (var mode in Enum.GetValues<FourierNormalization>())
        {
            var forward = plan.Forward(input, mode);
            var inverse = plan.Inverse(input, mode);
            for (var k = 0; k < length; k++)
            {
                Close(Direct(input, k, -1, mode), forward[k], 2e-14 * length);
                Close(Direct(input, k, 1, mode), inverse[k], 2e-14 * length);
            }

            Close(input, plan.Inverse(forward, mode), 3e-14);
            Close(input, plan.Forward(inverse, mode), 3e-14);
        }
    }

    [Theory]
    [InlineData(31)]
    [InlineData(32)]
    [InlineData(1000)]
    [InlineData(4096)]
    public void PositiveAndNegativeTonesAppearAtTheirSignedBins(int length)
    {
        var input = new Complex[length];
        var expected = new Complex[length];
        expected[0] = new Complex(-0.25, 0.5);
        expected[3] = Complex.One;
        expected[^5] = new Complex(0, 0.25);
        for (var i = 0; i < length; i++)
        {
            var phase = Math.Tau * i / length;
            input[i] = expected[0] + Complex.FromPolarCoordinates(1, 3 * phase)
                + expected[^5] * Complex.FromPolarCoordinates(1, -5 * phase);
        }

        Close(expected, Fourier.Forward(input, FourierNormalization.Forward), 5e-15);
    }

    [Fact]
    public void PrimeLengthChirpReducesTheSquareBeforeConvertingToAPhase()
    {
        // The last index squared exceeds even an unsigned 32-bit integer.
        const int Length = 65537;
        var input = new Complex[Length];
        input[^1] = Complex.One;
        var spectrum = Fourier.Forward(input);
        for (var k = 0; k < Length; k++)
        {
            Close(Complex.FromPolarCoordinates(1, Math.Tau * k / Length), spectrum[k], 5e-14);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(61)]
    [InlineData(1024)]
    [InlineData(1500)]
    public void OrthonormalTransformPreservesEnergyAndForwardTwiceReversesTime(int length)
    {
        var data = Signal(length);
        var energy = data.Sum(z => z.Real * z.Real + z.Imaginary * z.Imaginary);
        var expected = (Complex[])data.Clone();
        expected.AsSpan(1).Reverse();
        var plan = FourierPlan.Create(length);
        plan.Forward(data, data, FourierNormalization.Ortho);
        var transformed = data.Sum(z => z.Real * z.Real + z.Imaginary * z.Imaginary);
        Assert.InRange(Math.Abs(transformed - energy), 0, 2e-14 * energy);
        plan.Forward(data, data, FourierNormalization.Ortho);
        Close(expected, data, 4e-14);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(25)]
    public void SpanOverloadsRespectBoundsAndAllowExactOverlap(int length)
    {
        var source = Signal(length);
        var expected = Fourier.Forward(source);
        var buffer = new Complex[length + 2];
        buffer[0] = 42;
        buffer[^1] = -42;
        Fourier.Forward(source, buffer.AsSpan(1));
        Close(expected, buffer.AsSpan(1, length), 0);
        Fourier.Inverse(buffer.AsSpan(1, length), buffer.AsSpan(1));
        Close(source, buffer.AsSpan(1, length), 2e-14);
        Assert.Equal(new Complex(42, 0), buffer[0]);
        Assert.Equal(new Complex(-42, 0), buffer[^1]);
        Assert.Equal(Signal(length), source);
        Close(source, Fourier.Inverse(expected), 2e-14);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(9)]
    public void NormalizedTransformsAvoidIntermediateOverflowAndUnderflow(int length)
    {
        var data = Signal(length).Select(z => z * 8e307).ToArray();
        var spectrum = Fourier.Forward(data, FourierNormalization.Forward);
        Close(data, Fourier.Inverse(spectrum, FourierNormalization.Forward), 5e294);

        var tiny = new Complex[length];
        tiny[0] = new Complex(double.Epsilon, -double.Epsilon);
        var bins = Fourier.Forward(tiny);
        Assert.All(bins, value => Assert.Equal(tiny[0], value));
        Assert.Equal(tiny, Fourier.Inverse(bins));
    }

    [Theory]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(17)]
    public void UnitGainAtTheFiniteLimitRemainsRepresentable(int length)
    {
        var limit = new Complex(double.MaxValue, -double.MaxValue);
        var constant = Enumerable.Repeat(limit, length).ToArray();
        var dc = new Complex[length];
        dc[0] = limit;
        Assert.Equal(dc, Fourier.Forward(constant, FourierNormalization.Forward));
        Assert.Equal(constant, Fourier.Inverse(dc, FourierNormalization.Forward));
        Assert.Equal(dc, Fourier.Inverse(constant));
        Assert.Equal(constant, Fourier.Forward(dc));
    }

    [Theory]
    [InlineData(FourierNormalization.Backward)]
    [InlineData(FourierNormalization.Forward)]
    [InlineData(FourierNormalization.Ortho)]
    public void MaximumImpulseRoundTripsInPlaceAtEveryOffset(FourierNormalization normalization)
    {
        for (var length = 2; length <= 80; length++)
        {
            var plan = FourierPlan.Create(length);
            var data = new Complex[length];
            for (var position = 0; position < length; position++)
            {
                var peak = position % 2 == 0 ? Complex.One : -Complex.ImaginaryOne;
                Array.Clear(data);
                data[position] = peak * double.MaxValue;
                plan.Forward(data, data, normalization);
                plan.Inverse(data, data, normalization);
                for (var i = 0; i < length; i++)
                {
                    Close(i == position ? peak : Complex.Zero, data[i] / double.MaxValue, 1e-14);
                }
            }
        }
    }

    [Fact]
    public void ModifiedImpulseSpectrumCanStillOverflow()
    {
        // The first phase step suggests a shift of two, but the third bin differs.
        var half = double.MaxValue / 2;
        Complex[] bins = [half, -half, half / 2, -half];
        var complex = Fourier.Inverse(bins, FourierNormalization.Forward);
        var real = Fourier.RealInverse(bins.AsSpan(0, 3), 4, FourierNormalization.Forward);
        Assert.Equal(double.PositiveInfinity, complex[2].Real);
        Assert.Equal(double.PositiveInfinity, real[2]);
        Assert.Equal(-half / 2, complex[0].Real, 1e293);
        Assert.Equal(-half / 2, real[0], 1e293);
    }

    [Theory]
    [InlineData(6, 1)]
    [InlineData(7, 5)]
    [InlineData(10, 2)]
    [InlineData(32, 3)]
    public void ShiftedImpulseAtTheFiniteLimitHasUnitGain(int length, int position)
    {
        var input = new Complex[length];
        input[position] = double.MaxValue;
        var inverse = Fourier.Inverse(input, FourierNormalization.Forward);
        Fourier.Forward(input, input);
        for (var k = 0; k < length; k++)
        {
            var (sin, cos) = double.SinCosPi(2.0 * position * k / length);
            Assert.Equal(cos, input[k].Real / double.MaxValue, 1e-14);
            Assert.Equal(-sin, input[k].Imaginary / double.MaxValue, 1e-14);
            Assert.Equal(cos, inverse[k].Real / double.MaxValue, 1e-14);
            Assert.Equal(sin, inverse[k].Imaginary / double.MaxValue, 1e-14);
        }
    }

    [Theory]
    [InlineData(8)]
    [InlineData(11)]
    public void NonFiniteInputPropagatesToBothComponentsOfEveryOutput(int length)
    {
        var data = Signal(length);
        foreach (var value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            data[^1] = new Complex(0, value);
            Assert.All(Fourier.Forward(data), BothNaN);
            data[^1] = new Complex(value, 0);
            Assert.All(Fourier.Inverse(data), BothNaN);
        }

        static void BothNaN(Complex z) => Assert.True(double.IsNaN(z.Real) && double.IsNaN(z.Imaginary));
    }

    [Theory]
    [InlineData(37)]
    [InlineData(64)]
    public void NonFiniteInputAtAnyPositionPropagatesToEveryOutput(int length)
    {
        var plan = FourierPlan.Create(length);
        var output = new Complex[length];
        for (var position = 0; position < length; position++)
        {
            var data = Signal(length);
            data[position] = position % 2 == 0
                ? new Complex(double.NaN, 0)
                : new Complex(0, double.NegativeInfinity);
            plan.Forward(data, output);
            Assert.All(output, z => Assert.True(double.IsNaN(z.Real) && double.IsNaN(z.Imaginary)));
        }
    }

    [Fact]
    public void InvalidLengthsAndWorkspaceOverflowAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => FourierPlan.Create(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => FourierPlan.Create(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => FourierPlan.Create((1 << 29) + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => FourierPlan.Create(1 << 30));
        Assert.Throws<ArgumentOutOfRangeException>(() => FourierPlan.Create(int.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => Fourier.Forward([]));
        Assert.Throws<ArgumentOutOfRangeException>(() => Fourier.Inverse([]));
    }

    [Fact]
    public void AnEmptyInputIsNamedAsTheCallerNamesIt()
    {
        var result = new Complex[1];
        Assert.Throws<ArgumentOutOfRangeException>("input", () => Fourier.Forward([]));
        Assert.Throws<ArgumentOutOfRangeException>("input", () => Fourier.Forward([], result));
        Assert.Throws<ArgumentOutOfRangeException>("input", () => Fourier.Inverse([]));
        Assert.Throws<ArgumentOutOfRangeException>("input", () => Fourier.Inverse([], result));
        Assert.Throws<ArgumentOutOfRangeException>("length", () => FourierPlan.Create(0));
    }

    [Fact]
    public void InvalidCallsFailBeforeWritingToTheDestination()
    {
        var plan = FourierPlan.Create(7);
        var data = Signal(8);
        var original = (Complex[])data.Clone();
        Assert.Throws<ArgumentException>(() => plan.Forward(data));
        Assert.Throws<ArgumentException>(() => plan.Inverse(data.AsSpan(1, 6), data));
        Assert.Throws<ArgumentException>(() => plan.Forward(data.AsSpan(0, 7), data.AsSpan(1)));
        Assert.Throws<ArgumentException>(() => plan.Inverse(data.AsSpan(1), data));
        Assert.Throws<ArgumentException>(() => plan.Forward(data.AsSpan(1), data.AsSpan(0, 6)));
        Assert.Throws<ArgumentOutOfRangeException>(() => plan.Inverse(data.AsSpan(1), data.AsSpan(1),
            (FourierNormalization)(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => Fourier.Forward(data, data, (FourierNormalization)3));
        Assert.Equal(original, data);
    }

    [Theory]
    [InlineData(256)]
    [InlineData(257)]
    public void ConcurrentCallsShareOnlyImmutablePlanData(int length)
    {
        var plan = FourierPlan.Create(length);
        var source = Signal(length);
        var expected = plan.Forward(source);
        Parallel.For(0, 32, i =>
        {
            var data = (Complex[])source.Clone();
            data[0] += i;
            var spectrum = plan.Forward(data);
            for (var k = 0; k < length; k++)
            {
                Close(expected[k] + i, spectrum[k], 5e-13);
            }

            plan.Inverse(spectrum, spectrum);
            Close(data, spectrum, 8e-14);
        });
    }

    private static Complex[] Signal(int length) => Enumerable.Range(0, length)
        .Select(i => new Complex(Math.Cos(1.7 * i) - 0.25, Math.Sin(0.61 * i) + 0.5)).ToArray();

    private static Complex Direct(ReadOnlySpan<Complex> input, int bin, int sign, FourierNormalization mode)
    {
        var sum = Complex.Zero;
        for (var i = 0; i < input.Length; i++)
        {
            var angle = sign * Math.Tau * (i * bin % input.Length) / input.Length;
            sum += input[i] * Complex.FromPolarCoordinates(1, angle);
        }

        return mode switch
        {
            FourierNormalization.Ortho => sum / Math.Sqrt(input.Length),
            FourierNormalization.Backward when sign > 0 => sum / input.Length,
            FourierNormalization.Forward when sign < 0 => sum / input.Length,
            _ => sum,
        };
    }

    private static void Close(ReadOnlySpan<Complex> expected, ReadOnlySpan<Complex> actual, double tolerance)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Close(expected[i], actual[i], tolerance);
        }
    }

    private static void Close(Complex expected, Complex actual, double tolerance)
    {
        Assert.Equal(expected.Real, actual.Real, tolerance);
        Assert.Equal(expected.Imaginary, actual.Imaginary, tolerance);
    }
}
