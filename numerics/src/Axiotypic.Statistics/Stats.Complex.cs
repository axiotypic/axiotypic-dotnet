// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Stats
{
    /// <summary>
    /// Returns the sample variance of complex numbers, a real number that is never negative. It adds the squared
    /// magnitudes of the differences from the mean and divides by <c>n - 1</c>.
    /// </summary>
    /// <param name="span">The complex numbers.</param>
    /// <param name="mean">The center for the differences. Omit it to compute the mean.</param>
    /// <remarks>
    /// This is the average squared distance from the mean in the complex plane, with the divisor <c>n - 1</c>. It is
    /// the variance of the real parts plus the variance of the imaginary parts. NumPy gives the same value with
    /// <c>np.var(z, ddof=1)</c>. To divide by <c>n</c>, use <c>PopulationComplexVariance</c>. To add the squares
    /// themselves, as <c>Variance</c> does, use <c>PseudoVariance</c>.
    /// A NaN or an infinity in either part of a value or of <paramref name="mean"/> gives NaN. For finite numbers the
    /// result is finite if it fits in a <see cref="double"/>, even when the sum of the squares does not. Otherwise it
    /// is positive infinity.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">There are fewer than two values.</exception>
    /// <example>
    /// <code>
    /// using System.Numerics;
    /// using Axiotypic.Statistics;
    ///
    /// Complex[] z = [Complex.ImaginaryOne, -Complex.ImaginaryOne]; // Mean 0, squares -1 and -1
    /// double sample = z.ComplexVariance();                 // (1 + 1) / 1 = 2
    /// double population = z.PopulationComplexVariance();   // (1 + 1) / 2 = 1
    /// Complex pseudo = z.PseudoVariance();                 // (-1 - 1) / 1 = -2
    /// </code>
    /// </example>
    public static double ComplexVariance(this ReadOnlySpan<Complex> span, Complex? mean = null)
    {
        ValidateSampleLength(span.Length);
        using var deviations = new ComplexDeviations(span, mean);
        return deviations.GetVariance(span.Length - 1);
    }

    /// <summary>
    /// Returns the population variance of complex numbers, a real number that is never negative. It adds the squared
    /// magnitudes of the differences from the mean and divides by <c>n</c>.
    /// </summary>
    /// <param name="span">The complex numbers, treated as the whole population.</param>
    /// <param name="mean">The center for the differences. Omit it to compute the mean.</param>
    /// <remarks>
    /// NumPy gives the same value with <c>np.var(z)</c>, whose default is <c>ddof=0</c>. A single finite value has
    /// zero spread about its own mean. To divide by <c>n - 1</c>, use <c>ComplexVariance</c>.
    /// A NaN or an infinity in either part of a value or of <paramref name="mean"/> gives NaN. For finite numbers the
    /// result is finite if it fits in a <see cref="double"/>, even when the sum of the squares does not. Otherwise it
    /// is positive infinity.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The input is empty.</exception>
    public static double PopulationComplexVariance(this ReadOnlySpan<Complex> span, Complex? mean = null)
    {
        EmptySequenceException.ThrowIfEmpty(span);
        using var deviations = new ComplexDeviations(span, mean);
        return deviations.GetVariance(span.Length);
    }

    /// <summary>
    /// Returns the sample pseudo-variance of complex numbers, which is complex. It adds the squares of the differences
    /// from the mean, without conjugation, and divides by <c>n - 1</c>.
    /// </summary>
    /// <param name="span">The complex numbers.</param>
    /// <param name="mean">The center for the differences. Omit it to compute the mean.</param>
    /// <remarks>
    /// The real part is the variance of the real parts less the variance of the imaginary parts. The imaginary part is
    /// twice their covariance. Both are zero when the values spread equally in every direction. <c>Variance</c> with a
    /// <see cref="Complex"/> result defines the same statistic, but a step in the middle can overflow. To divide by
    /// <c>n</c>, use <c>PopulationPseudoVariance</c>. For the average squared distance from the mean, use
    /// <c>ComplexVariance</c>.
    /// A NaN or an infinity in either part of a value or of <paramref name="mean"/> gives NaN in both parts. For finite
    /// numbers each part of the result is finite if it fits in a <see cref="double"/>. Otherwise it is an infinity with
    /// the sign of the exact result.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">There are fewer than two values.</exception>
    public static Complex PseudoVariance(this ReadOnlySpan<Complex> span, Complex? mean = null)
    {
        ValidateSampleLength(span.Length);
        using var deviations = new ComplexDeviations(span, mean);
        return deviations.GetPseudoVariance(span.Length - 1);
    }

    /// <summary>
    /// Returns the population pseudo-variance of complex numbers, which is complex. It adds the squares of the
    /// differences from the mean, without conjugation, and divides by <c>n</c>.
    /// </summary>
    /// <param name="span">The complex numbers, treated as the whole population.</param>
    /// <param name="mean">The center for the differences. Omit it to compute the mean.</param>
    /// <remarks>
    /// The real part is the variance of the real parts less the variance of the imaginary parts. The imaginary part is
    /// twice their covariance. To divide by <c>n - 1</c>, use <c>PseudoVariance</c>. A single finite value has zero
    /// spread about its own mean.
    /// A NaN or an infinity in either part of a value or of <paramref name="mean"/> gives NaN in both parts. For finite
    /// numbers each part of the result is finite if it fits in a <see cref="double"/>. Otherwise it is an infinity with
    /// the sign of the exact result.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The input is empty.</exception>
    public static Complex PopulationPseudoVariance(this ReadOnlySpan<Complex> span, Complex? mean = null)
    {
        EmptySequenceException.ThrowIfEmpty(span);
        using var deviations = new ComplexDeviations(span, mean);
        return deviations.GetPseudoVariance(span.Length);
    }
}
