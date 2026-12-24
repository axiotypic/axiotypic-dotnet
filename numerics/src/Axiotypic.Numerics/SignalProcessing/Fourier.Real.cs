// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics.SignalProcessing;

public static partial class Fourier
{
    /// <summary>Transforms a real signal and returns bins zero through floor(length / 2).</summary>
    /// <remarks>Reuse a <see cref="RealFourierPlan"/> for repeated transforms of the same length.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The input is empty or too long for a
    /// <see cref="RealFourierPlan"/>, or the normalization is not a named one.</exception>
    public static Complex[] RealForward(ReadOnlySpan<double> input,
        FourierNormalization normalization = FourierNormalization.Backward) =>
        RealFourierPlan.Create(input.Length, nameof(input)).Forward(input, normalization);

    /// <summary>Transforms a real signal into the first floor(length / 2) + 1 destination elements.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The input is empty or too long for a
    /// <see cref="RealFourierPlan"/>, or the normalization is not a named one.</exception>
    /// <exception cref="ArgumentException">The destination is too short.</exception>
    public static void RealForward(ReadOnlySpan<double> input, Span<Complex> destination,
        FourierNormalization normalization = FourierNormalization.Backward) =>
        RealFourierPlan.Create(input.Length, nameof(input)).Forward(input, destination, normalization);

    /// <summary>Reconstructs a real signal from its nonnegative frequency bins.</summary>
    /// <remarks>
    /// Supply the original length to distinguish odd and even signals with the same bin count.
    /// Finite imaginary components at zero frequency and, for even lengths, Nyquist are ignored.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The length is not positive or is too long for a
    /// <see cref="RealFourierPlan"/>, or the normalization is not a named one.</exception>
    /// <exception cref="ArgumentException">The input does not have floor(length / 2) + 1 bins.</exception>
    public static double[] RealInverse(ReadOnlySpan<Complex> input, int length,
        FourierNormalization normalization = FourierNormalization.Backward)
    {
        RealFourierPlan.ValidateSpectrum(input, length);
        return RealFourierPlan.Create(length).Inverse(input, normalization);
    }

    /// <summary>Writes the real signal of the specified original length to the start of a destination span.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The length is not positive or is too long for a
    /// <see cref="RealFourierPlan"/>, or the normalization is not a named one.</exception>
    /// <exception cref="ArgumentException">The input does not have floor(length / 2) + 1 bins, or the destination is
    /// too short.</exception>
    public static void RealInverse(ReadOnlySpan<Complex> input, int length, Span<double> destination,
        FourierNormalization normalization = FourierNormalization.Backward)
    {
        RealFourierPlan.ValidateSpectrum(input, length);
        RealFourierPlan.Create(length).Inverse(input, destination, normalization);
    }
}
