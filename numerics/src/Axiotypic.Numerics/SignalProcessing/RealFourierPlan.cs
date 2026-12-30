// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;

namespace Axiotypic.Numerics.SignalProcessing;

/// <summary>A reusable, thread-safe real Fourier transform for a fixed number of samples.</summary>
/// <remarks>
/// Forward transforms store only bins zero through floor(length / 2). The other bins are their conjugate
/// reflections. In either direction, a non-finite input makes every output NaN. The span overloads use
/// pooled scratch space and leave any excess destination elements untouched. For an even length, two samples
/// share one complex value, as in section 7 of
/// <see href="https://doi.org/10.5281/zenodo.7898076">Gough (1997)</see>.
/// </remarks>
public sealed class RealFourierPlan
{
    private readonly FourierPlan _plan;
    private readonly Complex[] _rotations;

    private RealFourierPlan(int length)
    {
        Length = length;
        _plan = FourierPlan.Create(IsEven ? length / 2 : length);
        if (!IsEven)
        {
            _rotations = [];
            return;
        }

        // Combine the even and odd subsequences with -i exp(-2πik / length).
        // One rotation handles both k and length / 2 - k.
        _rotations = new Complex[length / 4];
        for (var k = 1; k <= _rotations.Length; k++)
        {
            var (sin, cos) = double.SinCosPi((double)k / _plan.Length);
            _rotations[k - 1] = new(-sin, -cos);
        }
    }

    /// <summary>Number of real samples.</summary>
    public int Length { get; }

    /// <summary>Number of complex bins, including the zero frequency.</summary>
    public int SpectrumLength => Length / 2 + 1;

    private bool IsEven => (Length & 1) == 0;

    /// <summary>Creates a plan for a real signal of 1 to 2^30 samples, or at most 2^29 when the length is odd.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The length is outside that range.</exception>
    public static RealFourierPlan Create(int length) => Create(length, nameof(length));

    internal static RealFourierPlan Create(int length, string name)
    {
        // An even length needs only a complex transform of half that length.
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length, name);
        FourierPlan.ValidateLength((length & 1) == 0 ? length / 2 : length, name);
        return new(length);
    }

    /// <summary>Returns the nonredundant bins of a real signal.</summary>
    /// <exception cref="ArgumentException">The input length differs from the plan length.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The normalization is not a named one.</exception>
    public Complex[] Forward(ReadOnlySpan<double> input,
        FourierNormalization normalization = FourierNormalization.Backward)
    {
        var result = new Complex[SpectrumLength];
        Forward(input, result, normalization);
        return result;
    }

    /// <summary>Writes <see cref="SpectrumLength"/> bins, starting with zero frequency.</summary>
    /// <exception cref="ArgumentException">The input length differs from the plan length, or the destination is too
    /// short.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The normalization is not a named one.</exception>
    public void Forward(ReadOnlySpan<double> input, Span<Complex> destination,
        FourierNormalization normalization = FourierNormalization.Backward)
    {
        FourierPlan.ValidateNormalization(normalization);
        if (input.Length != Length)
        {
            throw new ArgumentException("The signal length must match the plan.", nameof(input));
        }

        if (destination.Length < SpectrumLength)
        {
            throw new ArgumentException("Supply one output per frequency bin.", nameof(destination));
        }

        destination = destination[..SpectrumLength];
        // The largest sample in magnitude, or NaN when any sample is NaN. The plan length is positive.
        var maximum = VectorKernels.MaxAbs(input);
        if (!double.IsFinite(maximum))
        {
            destination.Fill(Complex.NaN);
            return;
        }

        var scale = FourierPlan.InputScale(maximum);
        if (IsEven && scale < 1 && TryExactForward(input, destination, normalization))
        {
            return;
        }

        var buffer = ArrayPool<Complex>.Shared.Rent(_plan.Length);
        try
        {
            var work = buffer.AsSpan(0, _plan.Length);
            if (IsEven)
            {
                // Pack one even and one odd sample per complex value. Scale before
                // the transform so the final split has headroom even at DC.
                PinnedPrimitives.Multiply(input, scale, FourierPlan.AsDoubles(work));

                _plan.Forward(work, work);
                Split(work, destination, FourierPlan.NormalizationFactor(Length, false, normalization) / scale);
            }
            else
            {
                for (var j = 0; j < work.Length; j++)
                {
                    work[j] = new(input[j], 0);
                }

                _plan.Forward(work, work, normalization);
                work[..SpectrumLength].CopyTo(destination);
                destination[0] = new(work[0].Real, 0);
            }
        }
        finally
        {
            ArrayPool<Complex>.Shared.Return(buffer);
        }
    }

    /// <summary>Reconstructs a real signal from exactly <see cref="SpectrumLength"/> bins.</summary>
    /// <exception cref="ArgumentException">The input length differs from <see cref="SpectrumLength"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The normalization is not a named one.</exception>
    public double[] Inverse(ReadOnlySpan<Complex> input,
        FourierNormalization normalization = FourierNormalization.Backward)
    {
        var result = new double[Length];
        Inverse(input, result, normalization);
        return result;
    }

    /// <summary>Reconstructs <see cref="Length"/> real samples from the nonredundant spectrum.</summary>
    /// <remarks>Imaginary components of the DC bin and the even-length Nyquist bin are projected to zero.</remarks>
    /// <exception cref="ArgumentException">The input length differs from <see cref="SpectrumLength"/>, or the
    /// destination is too short.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The normalization is not a named one.</exception>
    public void Inverse(ReadOnlySpan<Complex> input, Span<double> destination,
        FourierNormalization normalization = FourierNormalization.Backward)
    {
        FourierPlan.ValidateNormalization(normalization);
        ValidateSpectrum(input, Length);
        if (destination.Length < Length)
        {
            throw new ArgumentException("Supply one output per real sample.", nameof(destination));
        }

        destination = destination[..Length];
        // The imaginary parts of the DC and Nyquist bins do not affect the scale, but must be finite.
        var last = IsEven ? input[^1] : default;
        var paired = IsEven ? input[1..^1] : input[1..];
        var maximum = Math.Max(Math.Abs(input[0].Real), Math.Abs(last.Real));
        if (!paired.IsEmpty)
        {
            maximum = Math.Max(maximum, VectorKernels.MaxAbs(FourierPlan.AsDoubles(paired)));
        }

        if (!double.IsFinite(maximum) || !double.IsFinite(input[0].Imaginary) || !double.IsFinite(last.Imaginary))
        {
            destination.Fill(double.NaN);
            return;
        }

        var scale = FourierPlan.InputScale(maximum);
        if (scale < 1 && TryExactInverse(input, destination, normalization))
        {
            return;
        }

        var buffer = ArrayPool<Complex>.Shared.Rent(_plan.Length);
        try
        {
            var work = buffer.AsSpan(0, _plan.Length);
            if (IsEven)
            {
                Combine(input, work, scale);
                // Combine produces twice the packed spectrum. An unscaled
                // inverse of length n/2 then needs the full length-n factor.
                _plan.Inverse(work, work, FourierNormalization.Forward);
                var factor = FourierPlan.NormalizationFactor(Length, true, normalization) / scale;
                // Each complex value holds one even and one odd sample.
                PinnedPrimitives.Multiply(FourierPlan.AsDoubles(work), factor, destination);
            }
            else
            {
                work[0] = new(input[0].Real, 0);
                for (var k = 1; k < input.Length; k++)
                {
                    work[k] = input[k];
                    work[^k] = Complex.Conjugate(input[k]);
                }

                _plan.Inverse(work, work, normalization);
                for (var j = 0; j < work.Length; j++)
                {
                    destination[j] = work[j].Real;
                }
            }
        }
        finally
        {
            ArrayPool<Complex>.Shared.Return(buffer);
        }
    }

    internal static void ValidateSpectrum(ReadOnlySpan<Complex> input, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);
        if (input.Length != length / 2 + 1)
        {
            throw new ArgumentException("Supply exactly floor(length / 2) + 1 frequency bins.", nameof(input));
        }
    }

    // At the finite limit a unit gain rounded up by one bit can overflow.
    // Handle impulses and mixtures of DC and Nyquist before packing. For odd
    // lengths the full complex plan already handles impulses and constants.
    private bool TryExactForward(ReadOnlySpan<double> input, Span<Complex> destination,
        FourierNormalization normalization)
    {
        var index = FourierPlan.ImpulseIndex(input);
        if (index >= 0)
        {
            var factor = FourierPlan.NormalizationFactor(Length, false, normalization);
            FourierPlan.WriteImpulse(destination, Length, index, input[index] * factor, inverse: false);
            return true;
        }

        if (!input[2..].SequenceEqual(input[..^2]))
        {
            return false;
        }

        var even = input[0] * 0.5;
        var odd = input[1] * 0.5;
        var gain = FourierPlan.ConstantFactor(Length, false, normalization);
        destination[0] = new((even + odd) * gain, 0);
        destination[^1] = new((even - odd) * gain, 0);
        destination[1..^1].Clear();
        return true;
    }

    private bool TryExactInverse(ReadOnlySpan<Complex> input, Span<double> destination,
        FourierNormalization normalization)
    {
        if (FourierPlan.TryReadImpulse(input, Length, normalization, real: true, out var shift, out var amplitude))
        {
            destination.Clear();
            destination[shift] = amplitude.Real;
            return true;
        }

        if (!IsEven || input[1..^1].IndexOfAnyExcept(Complex.Zero) >= 0)
        {
            return false;
        }

        var dc = input[0].Real;
        var nyquist = input[^1].Real;
        var factor = FourierPlan.NormalizationFactor(Length, true, normalization);
        for (var j = 0; j < Length; j += 2)
        {
            destination[j] = dc * factor + nyquist * factor;
            destination[j + 1] = dc * factor - nyquist * factor;
        }

        return true;
    }

    private void Split(ReadOnlySpan<Complex> work, Span<Complex> output, double factor)
    {
        output[0] = new((work[0].Real + work[0].Imaginary) * factor, 0);
        output[^1] = new((work[0].Real - work[0].Imaginary) * factor, 0);
        for (var k = 1; k <= _rotations.Length; k++)
        {
            var a = work[k];
            var b = Complex.Conjugate(work[^k]);
            var sum = a + b;
            var difference = _rotations[k - 1] * (a - b);
            output[k] = (sum + difference) * (0.5 * factor);
            output[work.Length - k] = Complex.Conjugate(sum - difference) * (0.5 * factor);
        }
    }

    private void Combine(ReadOnlySpan<Complex> input, Span<Complex> work, double scale)
    {
        var dc = input[0].Real * scale;
        var nyquist = input[^1].Real * scale;
        work[0] = new(dc + nyquist, dc - nyquist);
        for (var k = 1; k <= _rotations.Length; k++)
        {
            var a = input[k] * scale;
            var b = Complex.Conjugate(input[work.Length - k]) * scale;
            var sum = a + b;
            var difference = Complex.Conjugate(_rotations[k - 1]) * (a - b);
            work[k] = sum + difference;
            work[^k] = Complex.Conjugate(sum - difference);
        }
    }
}
