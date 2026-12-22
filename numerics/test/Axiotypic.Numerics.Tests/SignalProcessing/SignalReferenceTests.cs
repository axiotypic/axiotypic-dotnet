// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;

namespace Axiotypic.Numerics.SignalProcessing;

public sealed class SignalReferenceTests
{
    private static readonly JsonElement s_data = ReferenceFile.Load("signal_processing.json");

    public static TheoryData<string> Transforms => ReferenceFile.Names(s_data.GetProperty("transforms"));

    public static TheoryData<string> Grids => ReferenceFile.Names(s_data.GetProperty("grids"));

    public static TheoryData<string> LongSignals => ReferenceFile.Names(s_data.GetProperty("longSignals"));

    public static TheoryData<string> Products => ReferenceFile.Names(s_data.GetProperty("products"));

    public static TheoryData<string> Statistics => ReferenceFile.Names(s_data.GetProperty("statistics"));

    [Theory]
    [MemberData(nameof(Transforms))]
    public void ComplexTransformsMatchSciPyAndNumPyInBothDirections(string name)
    {
        var row = ReferenceFile.Find(s_data.GetProperty("transforms"), name);
        var normalization = Enum.Parse<FourierNormalization>(row.GetProperty("normalization").GetString()!, true);
        var input = ComplexValues(row.GetProperty("input"));
        var expected = ComplexValues(row.GetProperty("forward"));
        var inverse = ComplexValues(row.GetProperty("inverse"));
        Check(expected, Fourier.Forward(input, normalization));
        Check(inverse, Fourier.Inverse(input, normalization));

        var plan = FourierPlan.Create(input.Length);
        var buffer = new Complex[input.Length];
        plan.Forward(input, buffer, normalization);
        Check(expected, buffer);
        plan.Inverse(input, buffer, normalization);
        Check(inverse, buffer);
    }

    [Theory]
    [MemberData(nameof(Transforms))]
    public void RealTransformsMatchIndependentForwardAndInverseInputs(string name)
    {
        var row = ReferenceFile.Find(s_data.GetProperty("transforms"), name);
        var normalization = Enum.Parse<FourierNormalization>(row.GetProperty("normalization").GetString()!, true);
        var input = ReferenceFile.Doubles(row.GetProperty("input")[0]);
        var half = ComplexValues(row.GetProperty("input"))[..(input.Length / 2 + 1)];
        var expected = ComplexValues(row.GetProperty("real"));
        var restored = ReferenceFile.Doubles(row.GetProperty("restored"));
        Check(expected, Fourier.RealForward(input, normalization));
        Check(restored, Fourier.RealInverse(half, input.Length, normalization));

        var plan = RealFourierPlan.Create(input.Length);
        var spectrum = new Complex[plan.SpectrumLength];
        plan.Forward(input, spectrum, normalization);
        Check(expected, spectrum);
        var signal = new double[input.Length];
        plan.Inverse(half, signal, normalization);
        Check(restored, signal);
    }

    [Theory]
    [MemberData(nameof(LongSignals))]
    public void LongTransformsMatchReferenceBinsAndRoundTrip(string name)
    {
        var row = ReferenceFile.Find(s_data.GetProperty("longSignals"), name);
        var n = row.GetProperty("length").GetInt32();
        var period = ComplexValues(row.GetProperty("period"));
        var x = Enumerable.Range(0, n).Select(i => period[i % period.Length]).ToArray();
        var y = x.Select(z => z.Real).ToArray();
        var indices = Integers(row.GetProperty("bins"));
        var complex = FourierPlan.Create(n);
        var real = RealFourierPlan.Create(n);
        var full = complex.Forward(x, FourierNormalization.Ortho);
        var half = real.Forward(y, FourierNormalization.Ortho);

        Check(ComplexValues(row.GetProperty("forward")), indices.Select(i => full[i]).ToArray());
        Check(ComplexValues(row.GetProperty("real")), indices.Where(i => i < half.Length).Select(i => half[i]).ToArray());
        Check(x, complex.Inverse(full, FourierNormalization.Ortho));
        Check(y, real.Inverse(half, FourierNormalization.Ortho));
    }

    [Theory]
    [MemberData(nameof(Grids))]
    public void FrequenciesAndIndexPermutationsMatchNumPy(string name)
    {
        var row = ReferenceFile.Find(s_data.GetProperty("grids"), name);
        var spacing = row.GetProperty("spacing").GetDouble();
        var expected = ReferenceFile.Doubles(row.GetProperty("frequencies"));
        var n = expected.Length;
        Check(expected, Fourier.Frequencies(n, spacing), 2e-15);
        Check(ReferenceFile.Doubles(row.GetProperty("real")), Fourier.RealFrequencies(n, spacing), 2e-15);
        var indices = Enumerable.Range(0, n).ToArray();
        Assert.Equal(Integers(row.GetProperty("shift")), Fourier.Shift<int>(indices));
        Assert.Equal(Integers(row.GetProperty("inverseShift")), Fourier.InverseShift<int>(indices));
    }

    [Theory]
    [MemberData(nameof(Products))]
    public void LinearProductsAndLagAlignmentMatchSciPy(string name)
    {
        var row = ReferenceFile.Find(s_data.GetProperty("products"), name);
        var mode = Enum.Parse<ConvolutionMode>(row.GetProperty("mode").GetString()!, true);
        var x = ReferenceFile.Doubles(row.GetProperty("x"));
        var y = ReferenceFile.Doubles(row.GetProperty("y"));
        var convolution = ReferenceFile.Doubles(row.GetProperty("convolution"));
        var correlation = ReferenceFile.Doubles(row.GetProperty("correlation"));
        Assert.Equal(Integers(row.GetProperty("lags")), Signal.CorrelationLags(x.Length, y.Length, mode));
        foreach (var method in Enum.GetValues<ConvolutionMethod>())
        {
            Check(convolution, Signal.Convolve(x, y, mode, method));
            Check(correlation, Signal.Correlate(x, y, mode, method));
        }
    }

    [Theory]
    [InlineData(ConvolutionMode.Full)]
    [InlineData(ConvolutionMode.Same)]
    [InlineData(ConvolutionMode.Valid)]
    public void LongUnequalSignalsMatchDirectProductsAtEveryOutput(ConvolutionMode mode)
    {
        var x = Enumerable.Range(0, 5003).Select(i => Math.Sin(i * 0.27)).ToArray();
        var y = Enumerable.Range(0, 3072).Select(i => Math.Cos(i * 0.14)).ToArray();
        var expected = Signal.Convolve(x, y, mode, ConvolutionMethod.Direct);
        Check(expected, Signal.Convolve(x, y, mode), 2e-11);
        Check(expected, Signal.Convolve(x, y, mode, ConvolutionMethod.Fft), 2e-11);

        expected = Signal.Correlate(y, x, mode, ConvolutionMethod.Direct);
        Check(expected, Signal.Correlate(y, x, mode), 2e-11);
        Check(expected, Signal.Correlate(y, x, mode, ConvolutionMethod.Fft), 2e-11);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(1024)]
    [InlineData(8191)]
    public void PaddingProtectsBothShortAndLongLagRangesFromWraparound(int maxLag)
    {
        var x = Enumerable.Range(0, 8192).Select(i => Math.Sin(i * 0.017) + Math.Cos(i * 0.31)).ToArray();
        var expected = Signal.Autocovariance(x, maxLag, method: ConvolutionMethod.Direct);
        Check(expected, Signal.Autocovariance(x, maxLag));
        Check(expected, Signal.Autocovariance(x, maxLag, method: ConvolutionMethod.Fft));
    }

    [Theory]
    [MemberData(nameof(Statistics))]
    public void CenteredLagStatisticsMatchNumPyAndSciPy(string name)
    {
        var row = ReferenceFile.Find(s_data.GetProperty("statistics"), name);
        var x = ReferenceFile.Doubles(row.GetProperty("x"));
        var covariance = ReferenceFile.Doubles(row.GetProperty("covariance"));
        var adjusted = ReferenceFile.Doubles(row.GetProperty("adjusted"));
        var correlation = ReferenceFile.Doubles(row.GetProperty("correlation"));
        var adjustedCorrelation = adjusted.Select(value => value / covariance[0]).ToArray();
        var limit = x.Length / 2;
        foreach (var method in Enum.GetValues<ConvolutionMethod>())
        {
            Check(covariance, Signal.Autocovariance(x, method: method));
            Check(correlation, Signal.Autocorrelation(x, method: method));
            Check(adjusted, Signal.Autocovariance(x, adjusted: true, method: method));
            Check(adjustedCorrelation, Signal.Autocorrelation(x, adjusted: true, method: method));
            Check(covariance.AsSpan(0, limit + 1), Signal.Autocovariance(x, limit, method: method));
            Check(correlation.AsSpan(0, limit + 1), Signal.Autocorrelation(x, limit, method: method));
        }
    }

    private static int[] Integers(JsonElement values) =>
        [.. values.EnumerateArray().Select(x => x.GetInt32())];

    private static Complex[] ComplexValues(JsonElement data)
    {
        var real = ReferenceFile.Doubles(data[0]);
        var imaginary = ReferenceFile.Doubles(data[1]);
        return [.. real.Zip(imaginary, (x, y) => new Complex(x, y))];
    }

    private static void Check(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual, double tolerance = 3e-13)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], tolerance * Math.Max(1, Math.Abs(expected[i])));
        }
    }

    private static void Check(ReadOnlySpan<Complex> expected, ReadOnlySpan<Complex> actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            var tolerance = 3e-13 * Math.Max(1, expected[i].Magnitude);
            Assert.Equal(expected[i].Real, actual[i].Real, tolerance);
            Assert.Equal(expected[i].Imaginary, actual[i].Imaginary, tolerance);
        }
    }
}
