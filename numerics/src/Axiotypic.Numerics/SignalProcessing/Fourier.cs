// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics.SignalProcessing;

/// <summary>One-dimensional discrete Fourier transforms and spectrum utilities.</summary>
/// <remarks>
/// The forward transform uses a negative exponent. The default normalization divides only the inverse
/// by the input length. Reuse a <see cref="FourierPlan"/> for repeated complex transforms of the same length.
/// </remarks>
public static partial class Fourier
{
    /// <summary>Returns the complex spectrum of a nonempty signal, starting with the zero-frequency bin.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The input is empty or has more than 2^29 values, or the
    /// normalization is not a named one.</exception>
    public static Complex[] Forward(ReadOnlySpan<Complex> input,
        FourierNormalization normalization = FourierNormalization.Backward) =>
        FourierPlan.Create(input.Length, nameof(input)).Forward(input, normalization);

    /// <summary>Writes the complex spectrum to the first input.Length elements of the destination.</summary>
    /// <remarks>The input and output may be identical or disjoint.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The input is empty or has more than 2^29 values, or the
    /// normalization is not a named one.</exception>
    /// <exception cref="ArgumentException">The destination is too short or partly overlaps the input.</exception>
    public static void Forward(ReadOnlySpan<Complex> input, Span<Complex> destination,
        FourierNormalization normalization = FourierNormalization.Backward) =>
        FourierPlan.Create(input.Length, nameof(input)).Forward(input, destination, normalization);

    /// <summary>Returns the inverse transform of a nonempty complex spectrum.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The input is empty or has more than 2^29 values, or the
    /// normalization is not a named one.</exception>
    public static Complex[] Inverse(ReadOnlySpan<Complex> input,
        FourierNormalization normalization = FourierNormalization.Backward) =>
        FourierPlan.Create(input.Length, nameof(input)).Inverse(input, normalization);

    /// <summary>Writes the inverse transform to the first input.Length elements of the destination.</summary>
    /// <remarks>The input and output may be identical or disjoint.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The input is empty or has more than 2^29 values, or the
    /// normalization is not a named one.</exception>
    /// <exception cref="ArgumentException">The destination is too short or partly overlaps the input.</exception>
    public static void Inverse(ReadOnlySpan<Complex> input, Span<Complex> destination,
        FourierNormalization normalization = FourierNormalization.Backward) =>
        FourierPlan.Create(input.Length, nameof(input)).Inverse(input, destination, normalization);
}
