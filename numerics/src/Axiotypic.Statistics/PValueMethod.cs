// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>Says how a test calculates its p-value, if it can do so in more than one way.</summary>
/// <remarks>
/// The documentation of each test names its approximation and says when <see cref="Automatic"/> uses it. A result reports
/// <see cref="Exact"/> or <see cref="Approximate"/>.
/// </remarks>
public enum PValueMethod
{
    /// <summary>The exact calculation for small samples, and the approximation for larger ones.</summary>
    Automatic = 0,

    /// <summary>
    /// The exact distribution of the statistic under the null hypothesis. A test refuses a sample that is too large for
    /// it, and does not approximate instead.
    /// </summary>
    Exact = 1,

    /// <summary>An approximation that suits large samples.</summary>
    Approximate = 2,
}
