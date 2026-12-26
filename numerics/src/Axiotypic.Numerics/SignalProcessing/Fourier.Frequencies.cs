// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.SignalProcessing;

public static partial class Fourier
{
    /// <summary>Returns the signed frequencies of a complex transform, in cycles per unit of sample spacing.</summary>
    /// <remarks>For even lengths the Nyquist frequency is negative when spacing is positive.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The length is not positive or exceeds the array limit, or the
    /// spacing is zero or not finite.</exception>
    public static double[] Frequencies(int length, double spacing = 1)
    {
        ValidateFrequencies(length, spacing);
        var frequencies = new double[length];
        WriteFrequencies(length, frequencies, spacing, real: false);
        return frequencies;
    }

    /// <summary>Writes one signed frequency per complex transform bin. Spacing must be finite and nonzero.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The length is not positive or exceeds the array limit, or the
    /// spacing is zero or not finite.</exception>
    /// <exception cref="ArgumentException">The destination is too short.</exception>
    public static void Frequencies(int length, Span<double> destination, double spacing = 1)
    {
        ValidateFrequencies(length, spacing);
        WriteFrequencies(length, destination, spacing, real: false);
    }

    /// <summary>Returns the frequencies of a real transform, in cycles per unit of sample spacing.</summary>
    /// <remarks>Use the original signal length. The Nyquist frequency has the sign of the spacing.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The length is not positive or exceeds the array limit, or the
    /// spacing is zero or not finite.</exception>
    public static double[] RealFrequencies(int length, double spacing = 1)
    {
        ValidateFrequencies(length, spacing);
        var frequencies = new double[length / 2 + 1];
        WriteFrequencies(length, frequencies, spacing, real: true);
        return frequencies;
    }

    /// <summary>Writes floor(length / 2) + 1 real transform frequencies. Spacing must be finite and nonzero.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The length is not positive or exceeds the array limit, or the
    /// spacing is zero or not finite.</exception>
    /// <exception cref="ArgumentException">The destination is too short.</exception>
    public static void RealFrequencies(int length, Span<double> destination, double spacing = 1)
    {
        ValidateFrequencies(length, spacing);
        WriteFrequencies(length, destination, spacing, real: true);
    }

    /// <summary>Rotates a spectrum right by floor(length / 2) to place zero frequency in the center.</summary>
    public static T[] Shift<T>(ReadOnlySpan<T> input)
    {
        var result = new T[input.Length];
        Shift(input, result);
        return result;
    }

    /// <summary>Centers a spectrum in a separate destination or in place. Partial overlap is invalid.</summary>
    /// <exception cref="ArgumentException">The destination is too short or partly overlaps the input.</exception>
    public static void Shift<T>(ReadOnlySpan<T> input, Span<T> destination) =>
        RotateLeft(input, destination, input.Length - input.Length / 2);

    /// <summary>Reverses <see cref="Shift{T}(ReadOnlySpan{T})"/> for odd and even lengths.</summary>
    public static T[] InverseShift<T>(ReadOnlySpan<T> input)
    {
        var result = new T[input.Length];
        InverseShift(input, result);
        return result;
    }

    /// <summary>Restores transform order in a separate destination or in place. Partial overlap is invalid.</summary>
    /// <exception cref="ArgumentException">The destination is too short or partly overlaps the input.</exception>
    public static void InverseShift<T>(ReadOnlySpan<T> input, Span<T> destination) =>
        RotateLeft(input, destination, input.Length / 2);

    private static void RotateLeft<T>(ReadOnlySpan<T> input, Span<T> destination, int split)
    {
        if (destination.Length < input.Length)
        {
            throw new ArgumentException("Supply one output per input element.", nameof(destination));
        }

        destination = destination[..input.Length];
        if (input.Overlaps(destination, out var offset))
        {
            if (offset != 0)
            {
                throw new ArgumentException("Use separate storage or shift in place.", nameof(destination));
            }

            destination[..split].Reverse();
            destination[split..].Reverse();
            destination.Reverse();
            return;
        }

        input[split..].CopyTo(destination);
        input[..split].CopyTo(destination[(input.Length - split)..]);
    }

    private static void ValidateFrequencies(int length, double spacing)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, Array.MaxLength);
        if (spacing == 0 || !double.IsFinite(spacing))
        {
            throw new ArgumentOutOfRangeException(nameof(spacing));
        }
    }

    private static void WriteFrequencies(int length, Span<double> destination, double spacing, bool real)
    {
        var count = real ? length / 2 + 1 : length;
        if (destination.Length < count)
        {
            throw new ArgumentException("Supply one output per frequency bin.", nameof(destination));
        }

        // Divide in stages so large spacings cannot overflow length * spacing
        // and tiny spacings still give exactly zero at the DC bin.
        var lastPositive = real ? count - 1 : (length - 1) / 2;
        for (var i = 0; i < count; i++)
        {
            var bin = i <= lastPositive ? i : i - length;
            destination[i] = (double)bin / length / spacing;
        }
    }
}
