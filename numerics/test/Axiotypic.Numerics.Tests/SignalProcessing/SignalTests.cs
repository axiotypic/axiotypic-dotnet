// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics.SignalProcessing;

public sealed class SignalTests
{
    [Fact]
    public void DirectCorrelationKeepsSmallProductsEvenWhenTheSumIsNormal()
    {
        var normal = Math.ScaleB(1, -511);
        var tiny = Math.ScaleB(1, -538);
        double[] x = [normal, tiny, tiny, tiny];

        // The three small squares together round up to the smallest positive double.
        var result = Signal.Correlate(x, x, ConvolutionMode.Valid, ConvolutionMethod.Direct);
        Assert.Equal(Math.BitIncrement(normal * normal), Assert.Single(result));
    }

    [Theory]
    [InlineData(ConvolutionMethod.Auto)]
    [InlineData(ConvolutionMethod.Fft)]
    public void PartialAutocorrelationUsesEnoughPaddingToAvoidWraparound(ConvolutionMethod method)
    {
        // The mean is zero. At lag k exactly n - k products remain, each with sign (-1)^k.
        var x = new double[6144];
        for (var i = 0; i < x.Length; i++)
        {
            x[i] = (i & 1) == 0 ? 1 : -1;
        }

        // The requested products fit in 8192 samples, whereas the full result needs 16384.
        var result = Signal.Autocorrelation(x, 2048, method: method);
        Assert.Equal(2049, result.Length);
        for (var i = 0; i < result.Length; i++)
        {
            Assert.Equal(x[i] * (x.Length - i) / x.Length, result[i], 2e-13);
        }
    }

    [Theory]
    [InlineData(ConvolutionMethod.Auto)]
    [InlineData(ConvolutionMethod.Direct)]
    [InlineData(ConvolutionMethod.Fft)]
    public void ImpulsesAddPositionsForConvolutionAndSubtractForCorrelation(ConvolutionMethod method)
    {
        var x = new double[13];
        var y = new double[7];
        x[^1] = 2;
        y[^1] = -3;
        var convolved = Signal.Convolve(x, y, method: method);
        var correlated = Signal.Correlate(x, y, method: method);
        var reversed = Signal.Correlate(y, x, method: method);
        var lags = Signal.CorrelationLags(x.Length, y.Length);

        Assert.Equal(19, convolved.Length);
        for (var i = 0; i < convolved.Length; i++)
        {
            Assert.Equal(i == 18 ? -6 : 0, convolved[i], 2e-14);
            Assert.Equal(lags[i] == 6 ? -6 : 0, correlated[i], 2e-14);
            Assert.Equal(correlated[i], reversed[^(i + 1)], 2e-14);
        }
    }

    [Theory]
    [InlineData(ConvolutionMethod.Direct)]
    [InlineData(ConvolutionMethod.Fft)]
    public void EvenKernelAlignmentFollowsTheActualSameCrop(ConvolutionMethod method)
    {
        double[] x = [1, 2, 3];
        double[] y = [4, 5, 6, 7];
        Check([4, 13, 28, 34, 32, 21], Signal.Convolve(x, y, ConvolutionMode.Full, method));
        Check([13, 28, 34], Signal.Convolve(x, y, ConvolutionMode.Same, method));
        Check([13, 28, 34, 32], Signal.Convolve(y, x, ConvolutionMode.Same, method));
        Check([28, 34], Signal.Convolve(x, y, ConvolutionMode.Valid, method));
        Check([7, 20, 38, 32, 23, 12], Signal.Correlate(x, y, ConvolutionMode.Full, method));
        Check([20, 38, 32], Signal.Correlate(x, y, ConvolutionMode.Same, method));
        Check([23, 32, 38, 20], Signal.Correlate(y, x, ConvolutionMode.Same, method));
        Check([38, 32], Signal.Correlate(x, y, ConvolutionMode.Valid, method));
        Assert.Equal([-3, -2, -1, 0, 1, 2], Signal.CorrelationLags(3, 4));
        Assert.Equal([-2, -1, 0], Signal.CorrelationLags(3, 4, ConvolutionMode.Same));
        Assert.Equal([-1, 0, 1, 2], Signal.CorrelationLags(4, 3, ConvolutionMode.Same));
        Assert.Equal([-1, 0], Signal.CorrelationLags(3, 4, ConvolutionMode.Valid));
        Assert.Equal([0, 1], Signal.CorrelationLags(4, 3, ConvolutionMode.Valid));
    }

    [Theory]
    [InlineData(ConvolutionMethod.Auto)]
    [InlineData(ConvolutionMethod.Direct)]
    [InlineData(ConvolutionMethod.Fft)]
    public void RectangularPulsesProduceATrapezoid(ConvolutionMethod method)
    {
        var x = Enumerable.Repeat(1.0, 4093).ToArray();
        var y = Enumerable.Repeat(1.0, 8193).ToArray();
        var result = Signal.Convolve(x, y, method: method);
        Assert.Equal(x.Length + y.Length - 1, result.Length);
        for (var i = 0; i < result.Length; i++)
        {
            var expected = Math.Min(x.Length, Math.Min(i + 1, result.Length - i));
            Assert.Equal(expected, result[i], 2e-10);
        }
    }

    [Theory]
    [InlineData(ConvolutionMethod.Direct)]
    [InlineData(ConvolutionMethod.Fft)]
    public void LagLimitsAndDivisorsUseTheMeanOfAllSamples(ConvolutionMethod method)
    {
        double[] x = [1, 2, 3, 4];
        Check([1.25, 0.3125, -0.375, -0.5625], Signal.Autocovariance(x, method: method));
        Check([1, 0.25, -0.3, -0.45], Signal.Autocorrelation(x, method: method));
        Check([1.25, 5.0 / 12, -0.75, -2.25], Signal.Autocovariance(x, adjusted: true, method: method));
        Check([1, 1.0 / 3, -0.6, -1.8], Signal.Autocorrelation(x, adjusted: true, method: method));
        Check([1.25], Signal.Autocovariance(x, 0, method: method));
        Check([1, 0.25], Signal.Autocorrelation(x, 1, method: method));
    }

    [Theory]
    [InlineData(ConvolutionMethod.Auto)]
    [InlineData(ConvolutionMethod.Direct)]
    [InlineData(ConvolutionMethod.Fft)]
    public void SingletonAndConstantSignalsHaveDefinedOutcomes(ConvolutionMethod method)
    {
        Check([6], Signal.Convolve([2], [3], method: method));
        Check([6], Signal.Correlate([2], [3], method: method));
        Check([0, 0], Signal.Convolve([1, 2], [0], method: method));
        Check([0], Signal.Autocovariance([2], method: method));
        Assert.True(double.IsNaN(Signal.Autocorrelation([2], method: method)[0]));
        Check([0, 0, 0], Signal.Autocovariance([5, 5, 5], adjusted: true, method: method));
        Assert.All(Signal.Autocorrelation([5, 5, 5], method: method), value => Assert.True(double.IsNaN(value)));
    }

    [Theory]
    [InlineData(ConvolutionMethod.Direct)]
    [InlineData(ConvolutionMethod.Fft)]
    public void ScalingProtectsBothOperandsAndPreservesTranslationInvariance(ConvolutionMethod method)
    {
        var product = double.MaxValue * double.Epsilon;
        Check([product, 2 * product, product], Signal.Convolve([double.MaxValue, double.MaxValue],
            [double.Epsilon, double.Epsilon], method: method), 1e-29);
        Check([1, 0, -1], Signal.Correlate([1e308, 1e308], [-1e-308, 1e-308], method: method));
        Check([1, -0.75, 0.5, -0.25], Signal.Autocorrelation([1e308, -1e308, 1e308, -1e308], method: method));
        var epsilon = double.Epsilon;
        Check([1, 0.25, -0.3, -0.45], Signal.Autocorrelation([epsilon, 2 * epsilon, 3 * epsilon, 4 * epsilon],
            method: method));

        // The unshifted mean of these values cannot be represented in a double.
        const double origin = 1L << 52;
        Check([1.25, 0.3125, -0.375, -0.5625], Signal.Autocovariance(
            [origin + 1, origin + 2, origin + 3, origin + 4], method: method));
    }

    // The transform is often shorter than the full result, so wraparound reaches samples next to the window.
    // With one sample and a long kernel, the transform must still hold the whole kernel.
    [Theory]
    [InlineData(1, 100)]
    [InlineData(100, 1)]
    [InlineData(64, 33)]
    [InlineData(33, 64)]
    [InlineData(64, 64)]
    [InlineData(65, 64)]
    [InlineData(1000, 25)]
    [InlineData(1024, 1025)]
    public void TransformsOfEveryModeMatchDirectProducts(int n, int m)
    {
        var random = new Pcg64Dxsm(83);
        var x = Enumerable.Range(0, n).Select(_ => random.NextDouble()).ToArray();
        var y = Enumerable.Range(0, m).Select(_ => random.NextDouble()).ToArray();
        foreach (var mode in Enum.GetValues<ConvolutionMode>())
        {
            Check(Signal.Convolve(x, y, mode, ConvolutionMethod.Direct), Signal.Convolve(x, y, mode, ConvolutionMethod.Fft));
            Check(Signal.Correlate(x, y, mode, ConvolutionMethod.Direct), Signal.Correlate(x, y, mode, ConvolutionMethod.Fft));
        }

        static void Check(double[] expected, double[] actual) =>
            SignalTests.Check(expected, actual, 1e-12 * expected.Max(Math.Abs));
    }

    [Theory]
    [InlineData(ConvolutionMode.Full)]
    [InlineData(ConvolutionMode.Same)]
    [InlineData(ConvolutionMode.Valid)]
    public void ImpulseFiltersPreserveExtremeSamplesAtEveryOffset(ConvolutionMode mode)
    {
        var samples = new double[65];
        samples[1] = double.MaxValue;
        samples[5] = -double.Epsilon;
        samples[63] = 1;
        double[] impulse = [0, 1, 0, 0];
        Assert.Equal(samples, Signal.Convolve(samples, [1], mode, ConvolutionMethod.Fft));
        CheckFilter(samples, impulse);
        CheckFilter(impulse, samples);

        void CheckFilter(double[] x, double[] y)
        {
            Assert.Equal(Signal.Convolve(x, y, mode, ConvolutionMethod.Direct),
                Signal.Convolve(x, y, mode, ConvolutionMethod.Fft));
            Assert.Equal(Signal.Correlate(x, y, mode, ConvolutionMethod.Direct),
                Signal.Correlate(x, y, mode, ConvolutionMethod.Fft));
        }
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void NonFiniteDataInvalidateEveryLagRegardlessOfMethod(double invalid)
    {
        double[] x = [1, 2, invalid, 4];
        double[] y = [0, 1];
        foreach (var method in Enum.GetValues<ConvolutionMethod>())
        {
            var result = new double[6];
            result[^1] = 78;
            Signal.Correlate(x, y, result, method: method);
            Assert.All(result[..^1], value => Assert.True(double.IsNaN(value)));
            Assert.Equal(78, result[^1]);
            Assert.All(Signal.Convolve(y, x, method: method), value => Assert.True(double.IsNaN(value)));
            Assert.All(Signal.Autocorrelation(x, method: method), value => Assert.True(double.IsNaN(value)));
            Assert.All(Signal.Autocovariance(x, method: method), value => Assert.True(double.IsNaN(value)));
        }
    }

    [Theory]
    [InlineData(ConvolutionMethod.Direct)]
    [InlineData(ConvolutionMethod.Fft)]
    public void SpanOverloadsPreserveInputsAndSpareCapacity(ConvolutionMethod method)
    {
        double[] x = [1, 2, 3, 4];
        double[] y = [1, -1];
        double[] buffer = [0, 0, 0, 50];
        Signal.Convolve(x, y, buffer, ConvolutionMode.Valid, method);
        Check([1, 1, 1, 50], buffer);
        Signal.Correlate(x, y, buffer, ConvolutionMode.Valid, method);
        Check([-1, -1, -1, 50], buffer);
        Signal.Autocovariance(x, buffer, 2, method: method);
        Check([1.25, 0.3125, -0.375, 50], buffer);
        Signal.Autocorrelation(x, buffer, 2, method: method);
        Check([1, 0.25, -0.3, 50], buffer);
        Assert.Equal([1, 2, 3, 4], x);
        Assert.Equal([1, -1], y);
    }

    [Fact]
    public void InvalidLengthsModesAndBuffersFailBeforeWriting()
    {
        double[] x = [1, 2, 3];
        double[] y = [4, 5, 6];
        double[] result = [7, 8, 9];
        Assert.Throws<ArgumentOutOfRangeException>(() => Signal.Convolve([], y));
        Assert.Throws<ArgumentOutOfRangeException>(() => Signal.Correlate(x, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => Signal.CorrelationLags(0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Signal.CorrelationLags(1, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Signal.CorrelationLags(int.MaxValue, int.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => Signal.Autocovariance([]));
        Assert.Throws<ArgumentOutOfRangeException>(() => Signal.Autocorrelation(x, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Signal.Autocovariance(x, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => Signal.Convolve(x, y, (ConvolutionMode)(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => Signal.Correlate(x, y, result, ConvolutionMode.Valid,
            (ConvolutionMethod)3));
        Assert.Throws<ArgumentOutOfRangeException>(() => Signal.Autocorrelation(x, method: (ConvolutionMethod)(-1)));
        Assert.Throws<ArgumentException>(() => Signal.Convolve(x, y, result));
        Assert.Throws<ArgumentException>(() => Signal.Correlate(x, y, x, ConvolutionMode.Same));
        Assert.Throws<ArgumentException>(() => Signal.Convolve(x, y, y.AsSpan(1), ConvolutionMode.Valid));
        Assert.Throws<ArgumentException>(() => Signal.Autocovariance(x, x));
        Assert.Throws<ArgumentException>(() => Signal.Autocorrelation(x, result.AsSpan(1)));
        Assert.Equal([1, 2, 3], x);
        Assert.Equal([4, 5, 6], y);
        Assert.Equal([7, 8, 9], result);
    }

    [Theory]
    [InlineData(0, 2, "x")]
    [InlineData(2, 0, "y")]
    [InlineData(0, 0, "x")]
    public void AnEmptyOperandIsNamedAsTheCallerNamesIt(int n, int m, string name)
    {
        var x = new double[n];
        var y = new double[m];
        var result = new double[4];
        Assert.Throws<ArgumentOutOfRangeException>(name, () => Signal.Convolve(x, y));
        Assert.Throws<ArgumentOutOfRangeException>(name, () => Signal.Convolve(x, y, result));
        Assert.Throws<ArgumentOutOfRangeException>(name, () => Signal.Correlate(x, y));
        Assert.Throws<ArgumentOutOfRangeException>(name, () => Signal.Correlate(x, y, result));
        Assert.Throws<ArgumentOutOfRangeException>(name + "Length", () => Signal.CorrelationLags(n, m));
    }

    [Fact]
    public void AnEmptySignalIsNamedAsTheCallerNamesIt()
    {
        var result = new double[1];
        Assert.Throws<ArgumentOutOfRangeException>("x", () => Signal.Autocovariance([]));
        Assert.Throws<ArgumentOutOfRangeException>("x", () => Signal.Autocovariance([], result));
        Assert.Throws<ArgumentOutOfRangeException>("x", () => Signal.Autocorrelation([]));
        Assert.Throws<ArgumentOutOfRangeException>("x", () => Signal.Autocorrelation([], result));
        Assert.Throws<ArgumentOutOfRangeException>("maxLag", () => Signal.Autocovariance([1, 2], 2));
    }

    private static void Check(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual, double tolerance = 2e-13)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], tolerance);
        }
    }
}
