// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Distributions;

/// <summary>Whether a distribution could be fitted to a sample by maximum likelihood, and if not, why.</summary>
/// <remarks>
/// An empty sample, or one with a value that is NaN or infinite, has no status, because it throws a
/// <see cref="Numerics.NumericsArgumentException"/>.
/// </remarks>
public enum DistributionFitStatus
{
    /// <summary>The likelihood has its maximum inside the range of every parameter.</summary>
    Success,

    /// <summary>
    /// The likelihood has its maximum at the end of the range of a parameter. The result holds that distribution. An example
    /// is a Poisson mean of zero, from counts that are all zero. It says that an event can never happen, although the sample
    /// shows only that events are rare. Standard errors that come from the curvature of the likelihood do not apply here.
    /// </summary>
    Boundary,

    /// <summary>
    /// No distribution of the family can give one of the values, so the likelihood is zero for all parameters. Examples are a
    /// negative waiting time and a count with a fraction.
    /// </summary>
    OutsideSupport,

    /// <summary>
    /// The likelihood has no maximum, because it always rises as a parameter approaches a limit that it cannot reach. For
    /// values that are all the same, a normal curve gets higher without end as its standard deviation approaches zero.
    /// </summary>
    NoMaximum,

    /// <summary>
    /// There is a maximum, but a value or an estimate is too large or too small for the type that holds it. An example is a
    /// count above <see cref="int.MaxValue"/>.
    /// </summary>
    OutOfRange,

    /// <summary>
    /// A numerical search stopped before it found the maximum. The result does not hold the point where it stopped. The normal,
    /// exponential and Poisson fits have a formula and never report this.
    /// </summary>
    NotConverged,
}
