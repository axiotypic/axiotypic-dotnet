// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Axiotypic.Numerics.SignalProcessing;

/// <summary>Reusable one-dimensional complex Fourier transform for a fixed signal length.</summary>
/// <remarks>
/// Plans are immutable and safe for concurrent calls with independent buffers. Power-of-two lengths use
/// radix-2 butterflies. Other lengths use Bluestein's algorithm with pooled convolution storage.
/// If any input component is non-finite, every output has NaN real and imaginary components.
/// The radix-2 method follows sections 4.1 and 4.2 of
/// <see href="https://doi.org/10.5281/zenodo.7898076">Gough (1997)</see>. The SciPy reference names
/// <see href="https://doi.org/10.1109/TAU.1970.1162132">Bluestein (1970)</see> for the other one.
/// </remarks>
public sealed class FourierPlan
{
    private readonly int[] _reversed;
    private readonly Complex[] _roots;
    private readonly Complex[] _chirp;
    private readonly Complex[] _kernel;

    private FourierPlan(int length)
    {
        Length = length;
        var size = BitOperations.IsPow2(length) ? length : (int)BitOperations.RoundUpToPowerOf2((uint)(2 * length - 1));
        _reversed = new int[size];
        for (var i = 1; i < size; i++)
        {
            _reversed[i] = (_reversed[i >> 1] >> 1) | ((i & 1) * (size >> 1));
        }

        // The stage that joins blocks of length half reads roots half to 2 half - 1, in order.
        _roots = new Complex[size];
        for (var i = size / 2; i < size; i++)
        {
            _roots[i] = UnitPhase(1 - 2.0 * i / size);
        }

        for (var i = size / 2 - 1; i > 0; i--)
        {
            _roots[i] = _roots[2 * i];
        }

        if (size == length)
        {
            _chirp = [];
            _kernel = [];
            return;
        }

        // Bluestein rewrites -2jk as (j-k)² - j² - k². The even kernel spans
        // -(n-1)..(n-1), wrapped around the padded buffer for circular convolution.
        _chirp = new Complex[length];
        _kernel = new Complex[size];
        for (var i = 0; i < length; i++)
        {
            // Reduce the square as an integer before evaluating the phase in units of pi.
            var square = (long)i * i % (2 * length);
            if (square > length)
            {
                square -= 2 * length;
            }

            _chirp[i] = UnitPhase(-square / (double)length);
            _kernel[i] = Complex.Conjugate(_chirp[i]) * (1.0 / size);
            if (i != 0)
            {
                _kernel[size - i] = _kernel[i];
            }
        }

        Radix2(_kernel);
    }

    /// <summary>Number of complex values in the input and output.</summary>
    public int Length { get; }

    /// <summary>Precomputes a plan for a transform of 1 to 2^29 values.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The length is less than 1 or more than 2^29.</exception>
    public static FourierPlan Create(int length) => Create(length, nameof(length));

    // The name is that of the caller's parameter which sets the length.
    internal static FourierPlan Create(int length, string name)
    {
        ValidateLength(length, name);
        return new(length);
    }

    /// <summary>Returns the negative-exponent transform of a signal of the planned length.</summary>
    /// <exception cref="ArgumentException">The input length differs from the plan length.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The normalization is not a named one.</exception>
    public Complex[] Forward(ReadOnlySpan<Complex> input,
        FourierNormalization normalization = FourierNormalization.Backward) =>
        Transform(input, normalization, inverse: false);

    /// <summary>Writes the forward transform to the first <see cref="Length"/> destination elements.</summary>
    /// <remarks>The input and output may be identical or disjoint.</remarks>
    /// <exception cref="ArgumentException">The input length differs from the plan length, or the destination is too
    /// short or partly overlaps the input.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The normalization is not a named one.</exception>
    public void Forward(ReadOnlySpan<Complex> input, Span<Complex> destination,
        FourierNormalization normalization = FourierNormalization.Backward) =>
        Transform(input, destination, normalization, inverse: false);

    /// <summary>Returns the positive-exponent transform of a spectrum of the planned length.</summary>
    /// <exception cref="ArgumentException">The input length differs from the plan length.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The normalization is not a named one.</exception>
    public Complex[] Inverse(ReadOnlySpan<Complex> input,
        FourierNormalization normalization = FourierNormalization.Backward) =>
        Transform(input, normalization, inverse: true);

    /// <summary>Writes the inverse transform to the first <see cref="Length"/> destination elements.</summary>
    /// <remarks>The input and output may be identical or disjoint.</remarks>
    /// <exception cref="ArgumentException">The input length differs from the plan length, or the destination is too
    /// short or partly overlaps the input.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The normalization is not a named one.</exception>
    public void Inverse(ReadOnlySpan<Complex> input, Span<Complex> destination,
        FourierNormalization normalization = FourierNormalization.Backward) =>
        Transform(input, destination, normalization, inverse: true);

    internal static void ValidateLength(int length, string name)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length, name);
        // A longer signal has more real and imaginary parts than one span of doubles can hold, or needs a
        // convolution longer than 2^30, the largest power of two in an Int32.
        if (length > 1 << 29)
        {
            throw new ArgumentOutOfRangeException(name, "A complex transform can have at most 2^29 values.");
        }
    }

    internal static void ValidateNormalization(FourierNormalization normalization)
    {
        if (normalization is < FourierNormalization.Backward or > FourierNormalization.Ortho)
        {
            throw new ArgumentOutOfRangeException(nameof(normalization));
        }
    }

    internal static double NormalizationFactor(int length, bool inverse, FourierNormalization normalization) =>
        normalization switch
        {
            FourierNormalization.Backward => inverse ? 1.0 / length : 1,
            FourierNormalization.Forward => inverse ? 1 : 1.0 / length,
            FourierNormalization.Ortho => 1 / Math.Sqrt(length),
            _ => throw new ArgumentOutOfRangeException(nameof(normalization)),
        };

    internal static double ConstantFactor(int length, bool inverse, FourierNormalization normalization) =>
        normalization switch
        {
            FourierNormalization.Backward => inverse ? 1 : length,
            FourierNormalization.Forward => inverse ? length : 1,
            FourierNormalization.Ortho => Math.Sqrt(length),
            _ => throw new ArgumentOutOfRangeException(nameof(normalization)),
        };

    // Exact powers of two leave headroom for unnormalized intermediate sums,
    // and lift subnormal signals into the normal range before multiplying by roots.
    internal static double InputScale(double maximum) => maximum > 1e260 ? Math.ScaleB(1, -160)
        : maximum is > 0 and < 1e-260 ? Math.ScaleB(1, 160) : 1;

    // Views each value as its real then imaginary part, so double kernels can process both.
    internal static ReadOnlySpan<double> AsDoubles(ReadOnlySpan<Complex> values)
    {
        // SAFETY: Complex is a struct of two doubles, the real part then the imaginary part.
        // The view covers the same memory and keeps the span's lifetime.
        unsafe
        {
            return MemoryMarshal.Cast<Complex, double>(values);
        }
    }

    internal static Span<double> AsDoubles(Span<Complex> values)
    {
        // SAFETY: as above, and every pair of doubles written through the view is a valid Complex.
        unsafe
        {
            return MemoryMarshal.Cast<Complex, double>(values);
        }
    }

    private static Complex UnitPhase(double halfTurns)
    {
        var (sin, cos) = double.SinCosPi(halfTurns);
        return new(cos, sin);
    }

    // A single nonzero sample transforms to a scaled phase ramp. Near the
    // finite limit even one ulp of gain error can turn a unit peak into infinity.
    internal static int ImpulseIndex<T>(ReadOnlySpan<T> input) where T : struct, INumberBase<T>
    {
        var index = input.IndexOfAnyExcept(T.Zero);
        return index >= 0 && input[(index + 1)..].IndexOfAnyExcept(T.Zero) < 0 ? index : -1;
    }

    internal static void WriteImpulse(Span<Complex> destination, int length, int index, Complex amplitude, bool inverse)
    {
        if (index == 0)
        {
            destination.Fill(amplitude);
            return;
        }

        for (var k = 0; k < destination.Length; k++)
        {
            destination[k] = ImpulseBin(length, index, k, amplitude, inverse);
        }
    }

    private static Complex ImpulseBin(int length, int index, int k, Complex amplitude, bool inverse)
    {
        var phase = (long)index * k % length;
        return amplitude * UnitPhase((inverse ? 2.0 : -2.0) * phase / length);
    }

    // Recover the shift from the first phase step, then verify every bin before
    // bypassing the inverse. Clipping arbitrary FFT results would hide real overflow.
    internal static bool TryReadImpulse(ReadOnlySpan<Complex> input, int length, FourierNormalization normalization,
        bool real, out int index, out Complex amplitude)
    {
        index = 0;
        amplitude = default;
        var dc = real ? new Complex(input[0].Real, 0) : input[0];
        if (length == 1 || dc == Complex.Zero)
        {
            return false;
        }

        var first = real && length == 2 ? new Complex(input[1].Real, 0) : input[1];
        var shift = (int)Math.Round((dc.Phase - first.Phase) * (length / Math.Tau)) % length;
        index = shift < 0 ? shift + length : shift;
        for (var k = 1; k < input.Length; k++)
        {
            var bin = real && 2 * k == length ? new Complex(input[k].Real, 0) : input[k];
            if (bin != ImpulseBin(length, index, k, dc, inverse: false))
            {
                return false;
            }
        }

        // Multiplying the rounded forward limit by the inverse gain can itself overflow.
        var limit = double.MaxValue * NormalizationFactor(length, false, normalization);
        var gain = ConstantFactor(length, true, normalization);
        double Restore(double value) => Math.Abs(value) == limit ? Math.CopySign(double.MaxValue, value) : value * gain;
        amplitude = new(Restore(dc.Real), Restore(dc.Imaginary));
        return true;
    }

    private Complex[] Transform(ReadOnlySpan<Complex> input, FourierNormalization normalization, bool inverse)
    {
        var destination = new Complex[Length];
        Transform(input, destination, normalization, inverse);
        return destination;
    }

    private void Transform(ReadOnlySpan<Complex> input, Span<Complex> destination,
        FourierNormalization normalization, bool inverse)
    {
        if (input.Length != Length)
        {
            throw new ArgumentException("The input must match the plan length.", nameof(input));
        }

        if (destination.Length < Length || (input.Overlaps(destination[..Length], out var offset) && offset != 0))
        {
            throw new ArgumentException("Use an identical buffer or disjoint storage.", nameof(destination));
        }

        destination = destination[..Length];
        var factor = NormalizationFactor(Length, inverse, normalization);
        // The largest part in magnitude, or NaN when any part is NaN. The plan length is positive.
        var maximum = VectorKernels.MaxAbs(AsDoubles(input));
        if (!double.IsFinite(maximum))
        {
            destination.Fill(new(double.NaN, double.NaN));
            return;
        }

        // Avoid intermediate roundoff for extreme constants and impulses.
        if (maximum > 1e260)
        {
            if (inverse && TryReadImpulse(input, Length, normalization, real: false, out var shift, out var amplitude))
            {
                destination.Clear();
                destination[shift] = amplitude;
                return;
            }

            if (input[1..].IndexOfAnyExcept(input[0]) < 0)
            {
                destination[0] = input[0] * ConstantFactor(Length, inverse, normalization);
                destination[1..].Clear();
                return;
            }

            var index = ImpulseIndex(input);
            if (index >= 0)
            {
                WriteImpulse(destination, Length, index, input[index] * factor, inverse);
                return;
            }
        }

        var scale = InputScale(maximum);
        factor /= scale;
        if (_chirp.Length == 0)
        {
            if (scale == 1)
            {
                input.CopyTo(destination);
            }
            else
            {
                // Every part is finite here, so scaling both parts equals Complex multiplication.
                PinnedPrimitives.Multiply(AsDoubles(input), scale, AsDoubles(destination));
            }

            Radix2(destination);
            if (factor != 1)
            {
                for (var i = 0; i < Length; i++)
                {
                    destination[i] *= factor;
                }
            }
        }
        else
        {
            Bluestein(input, destination, scale, factor);
        }

        // Reversing all bins except DC changes the sign of the exponent.
        if (inverse)
        {
            destination[1..].Reverse();
        }
    }

    private void Bluestein(ReadOnlySpan<Complex> input, Span<Complex> destination, double scale, double factor)
    {
        var size = _kernel.Length;
        var buffer = ArrayPool<Complex>.Shared.Rent(size);
        try
        {
            var work = buffer.AsSpan(0, size);
            for (var i = 0; i < Length; i++)
            {
                work[i] = input[i] * scale * _chirp[i];
            }

            work[Length..].Clear();
            Radix2(work);
            for (var i = 0; i < size; i++)
            {
                work[i] *= _kernel[i];
            }

            // Read F(product) at -k mod size to obtain the inverse transform.
            // The kernel already includes the 1/size inverse factor.
            Radix2(work);
            for (var i = 0; i < Length; i++)
            {
                destination[i] = work[-i & (size - 1)] * _chirp[i] * factor;
            }
        }
        finally
        {
            ArrayPool<Complex>.Shared.Return(buffer);
        }
    }

    // Iterative decimation in time with negative-exponent roots. The first stage uses only the unit root.
    private void Radix2(Span<Complex> data)
    {
        for (var i = 0; i < data.Length; i++)
        {
            var j = _reversed[i];
            if (j > i)
            {
                (data[i], data[j]) = (data[j], data[i]);
            }
        }

        if (data.Length == 1)
        {
            return;
        }

        for (var i = 0; i < data.Length; i += 2)
        {
            var even = data[i];
            var odd = data[i + 1];
            data[i] = even + odd;
            data[i + 1] = even - odd;
        }

        for (var half = 2; half < data.Length; half <<= 1)
        {
            var roots = _roots.AsSpan(half, half);
            for (var start = 0; start < data.Length; start += 2 * half)
            {
                Butterflies(data.Slice(start, half), data.Slice(start + half, half), roots);
            }
        }
    }

    // Each pair of lanes holds one complex value. The vector loop repeats the operations of the Complex
    // operators in the same order, without fused multiply-adds, so it gives the same bits as the scalar loop.
    private static void Butterflies(Span<Complex> low, Span<Complex> high, ReadOnlySpan<Complex> roots)
    {
        var j = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            var negateReal = Vector256.Create(-0.0, 0.0, -0.0, 0.0);
            var evens = AsDoubles(low);
            var odds = AsDoubles(high);
            var phases = AsDoubles(roots);
            for (; j <= low.Length - 2; j += 2)
            {
                var root = Vector256.Create(phases[(2 * j)..]);
                var value = Vector256.Create(odds[(2 * j)..]);
                var swapped = Vector256.Shuffle(value, Vector256.Create(1L, 0, 3, 2));
                var odd = value * Vector256.Shuffle(root, Vector256.Create(0L, 0, 2, 2))
                    + ((swapped * Vector256.Shuffle(root, Vector256.Create(1L, 1, 3, 3))) ^ negateReal);
                var even = Vector256.Create(evens[(2 * j)..]);
                (even + odd).CopyTo(evens[(2 * j)..]);
                (even - odd).CopyTo(odds[(2 * j)..]);
            }
        }

        for (; j < low.Length; j++)
        {
            var even = low[j];
            var odd = high[j] * roots[j];
            low[j] = even + odd;
            high[j] = even - odd;
        }
    }
}
