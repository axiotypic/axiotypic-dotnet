// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>The result of a <see cref="WelchTest"/>.</summary>
/// <remarks>
/// The values of the number types in .NET can be as large, as small or as far apart as the type allows. With a number type of
/// your own that is not an integer type which converts to <see cref="System.Numerics.BigInteger"/>, some results are NaN if a
/// standard deviation or the distance between two means does not fit in a <see cref="double"/>.
/// </remarks>
public readonly record struct WelchTestResult
{
    /// <summary>
    /// Gets the statistic F, which is large if the sample means are far apart for their standard errors. If the population
    /// means are equal and the samples are not small, it is near one on average. With two samples, it is the square of the t
    /// statistic. It is infinite if it is too large for a <see cref="double"/>, and the p-value is still right.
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
