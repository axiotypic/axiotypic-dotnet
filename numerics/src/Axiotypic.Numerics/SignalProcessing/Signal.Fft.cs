// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;

namespace Axiotypic.Numerics.SignalProcessing;

public static partial class Signal
{
    // Retain only the powers of two through 65,536. Larger plans live for the duration of the call.
    private static readonly RealFourierPlan?[] s_plans = new RealFourierPlan[17];

    private static RealFourierPlan Plan(int length)
    {
        var index = BitOperations.Log2((uint)length);
        if (index >= s_plans.Length)
        {
            return RealFourierPlan.Create(length);
        }

        ref var slot = ref s_plans[index];
        if (Volatile.Read(ref slot) is { } existing)
        {
            return existing;
        }

        var plan = RealFourierPlan.Create(length);
        return Interlocked.CompareExchange(ref slot, plan, null) ?? plan;
    }

    // A zero length selects direct products. For a short requested lag range or a small kernel,
    // the dot products can be much cheaper than transforming the entire padded signal.
    private static int TransformLength(ConvolutionMethod method, long required, long products, bool autocorrelation)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)method, (uint)ConvolutionMethod.Fft, nameof(method));
        if (method == ConvolutionMethod.Direct)
        {
            return 0;
        }

        if (required > 1 << 30)
        {
            return method == ConvolutionMethod.Auto ? 0
                : throw new ArgumentOutOfRangeException(nameof(method), "The padded transform is too long.");
        }

        var length = BitOperations.RoundUpToPowerOf2((uint)required);
        // Approximate the crossover in units of direct scalar products.
        // Autocovariance skips the second forward transform and spectrum buffer.
        // See the measured crossovers in benchmarks/Signal-processing-performance.md.
        var cost = (autocorrelation ? 16L : 32L) * length * Math.Max(1, BitOperations.Log2(length));
        return method == ConvolutionMethod.Fft || products > cost ? (int)length : 0;
    }

    // Reserve exponent space for both forward sums, their products and the unnormalised inverse.
    private static int Exponent(double magnitude) =>
        magnitude is > 1e120 or < 1e-120 ? Math.ILogB(magnitude) : 0;

    private static void TransformProducts(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination,
        int length, int offset, bool correlate, int xScale, int yScale)
    {
        // For an impulse, scaling and shifting directly preserves both a
        // near-overflow peak and small samples lost to global FFT roundoff.
        if ((xScale != 0 || yScale != 0) &&
            (TryImpulseFilter(x, y, destination, offset, reverseX: false, reverseY: correlate) ||
             TryImpulseFilter(y, x, destination, offset, reverseX: correlate, reverseY: false)))
        {
            return;
        }

        var plan = Plan(length);
        var timeBuffer = ArrayPool<double>.Shared.Rent(length);
        var frequencyBuffer = ArrayPool<Complex>.Shared.Rent(plan.SpectrumLength);
        try
        {
            var time = timeBuffer.AsSpan(0, length);
            var spectrum = frequencyBuffer.AsSpan(0, plan.SpectrumLength);
            Pad(x, time, xScale);
            plan.Forward(time, spectrum);

            if (y.IsEmpty)
            {
                // One forward transform suffices for autocovariance. The inverse power spectrum
                // begins with the nonnegative lags of the unnormalised autocorrelation.
                for (var i = 0; i < spectrum.Length; i++)
                {
                    var value = spectrum[i];
                    spectrum[i] = new(value.Real * value.Real + value.Imaginary * value.Imaginary, 0);
                }
            }
            else
            {
                Pad(y, time, yScale);
                if (correlate)
                {
                    time[..y.Length].Reverse();
                }

                var second = ArrayPool<Complex>.Shared.Rent(spectrum.Length);
                try
                {
                    plan.Forward(time, second.AsSpan(0, spectrum.Length));
                    for (var i = 0; i < spectrum.Length; i++)
                    {
                        spectrum[i] *= second[i];
                    }
                }
                finally
                {
                    ArrayPool<Complex>.Shared.Return(second);
                }
            }

            plan.Inverse(spectrum, time);
            var result = time.Slice(offset, destination.Length);
            CopyScaled(result, destination, xScale + yScale);
        }
        finally
        {
            ArrayPool<Complex>.Shared.Return(frequencyBuffer);
            ArrayPool<double>.Shared.Return(timeBuffer);
        }
    }

    private static bool TryImpulseFilter(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination,
        int offset, bool reverseX, bool reverseY)
    {
        var index = FourierPlan.ImpulseIndex(y);
        if (index < 0)
        {
            return false;
        }

        var delay = reverseY ? y.Length - 1 - index : index;
        for (var i = 0; i < destination.Length; i++)
        {
            var j = offset + i - delay;
            destination[i] = (uint)j < (uint)x.Length ? y[index] * x[reverseX ? x.Length - 1 - j : j] : 0;
        }

        return true;
    }

    private static void Pad(ReadOnlySpan<double> source, Span<double> destination, int exponent)
    {
        CopyScaled(source, destination, -exponent);
        destination[source.Length..].Clear();
    }

    private static void CopyScaled(ReadOnlySpan<double> source, Span<double> destination, int exponent)
    {
        if (exponent == 0)
        {
            source.CopyTo(destination);
            return;
        }

        for (var i = 0; i < source.Length; i++)
        {
            destination[i] = Math.ScaleB(source[i], exponent);
        }
    }
}
