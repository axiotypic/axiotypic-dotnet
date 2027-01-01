// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>The result of a <see cref="WelchTest"/>.</summary>
/// <remarks>
/// The statistic, the second degrees of freedom and the p-value are NaN if the values of a sample are so far apart that
/// their standard deviation is too large for a <see cref="double"/>.
/// </remarks>
public readonly record struct WelchTestResult
{
    /// <summary>
    /// Gets the statistic F. It is near one on average if the population means are equal, and larger if the sample means
    /// are far apart for their standard errors. With two samples, it is the square of the t statistic.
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
