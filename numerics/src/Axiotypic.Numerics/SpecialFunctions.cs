// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>Functions that appear in the densities of distributions, for formulas of your own.</summary>
/// <remarks>
/// <para>
/// Both functions accept every positive finite number and return NaN for zero, a negative number, an infinity or NaN. They
/// allocate no memory, and several threads can call them at once.
/// </para>
/// <para>
/// The last digits of a result can differ between platforms and between versions of this library.
/// </para>
/// </remarks>
public static class SpecialFunctions
{
    /// <summary>
    /// Returns the natural logarithm of the gamma function. For a whole number n, that is the logarithm of (n − 1)
    /// factorial.
    /// </summary>
    /// <param name="z">The argument, a positive finite number.</param>
    /// <returns>
    /// The logarithm, or NaN if <paramref name="z"/> is not positive and finite. The result is positive infinity for an
    /// argument above about 2.55 × 10³⁰⁵, where the logarithm is too large for a <see cref="double"/>.
    /// </returns>
    /// <remarks>
    /// The result has a relative error below about 2 × 10⁻¹⁵, also next to 1 and 2, where the logarithm is zero. The gamma
    /// function itself overflows above 171.6, so use differences of its logarithm for a ratio.
    /// </remarks>
    public static double LogGamma(double z) => GammaFunctions.LogGamma(z);

    /// <summary>Returns the digamma function, which is the derivative of <see cref="LogGamma"/>.</summary>
    /// <param name="z">The argument, a positive finite number.</param>
    /// <returns>
    /// The derivative, or NaN if <paramref name="z"/> is not positive and finite. The result is negative infinity for an
    /// argument below about 5.6 × 10⁻³⁰⁹, where the derivative is too large for a <see cref="double"/>.
    /// </returns>
    /// <remarks>
    /// The error is below about 2 × 10⁻¹⁵ times the larger of 1 and the size of the result. Digamma is zero near 1.4616, so
    /// the relative error can be larger there.
    /// </remarks>
    public static double Digamma(double z) => GammaFunctions.Digamma(z);
}
