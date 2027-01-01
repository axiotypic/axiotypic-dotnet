// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>The result of a <see cref="WelchTest"/>.</summary>
/// <remarks>
/// <para>
/// The statistic, the second degrees of freedom and the p-value are NaN if the standard deviation of a sample is too large
/// for a <see cref="double"/>, or so small that it rounds to zero.
/// </para>
/// <para>
/// The statistic and the p-value are also NaN if the means are too far apart for a <see cref="double"/>. These cases need a
/// type with a wider range, such as <see cref="System.Numerics.BigInteger"/> or <see cref="System.Numerics.Decimal128"/>.
/// </para>
/// </remarks>
public readonly record struct WelchTestResult
{
    /// <summary>
    /// Gets the statistic F, which is large if the sample means are far apart for their standard errors. If the population
    /// means are equal and the samples are not small, it is near one on average. With two samples, it is the square of the t
    /// statistic.
    /// </summary>
    public required double Statistic { get; init; }

    /// <summary>Gets the first degrees of freedom, which are one fewer than the number of samples.</summary>
    public required int NumeratorDegreesOfFreedom { get; init; }

    /// <summary>
    /// Gets the second degrees of freedom, which are seldom a whole number. They are small if the least precise sample
    /// means come from few values.
    /// </summary>
    public required double DenominatorDegreesOfFreedom { get; init; }

    /// <summary>
    /// Gets the approximate probability of a statistic at least as large as this one if the population means are equal.
    /// </summary>
    public required double PValue { get; init; }
}
