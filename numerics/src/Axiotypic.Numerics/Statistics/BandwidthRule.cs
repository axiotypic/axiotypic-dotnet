// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Statistics;

/// <summary>A rule that chooses the bandwidth of a density estimate from the sample.</summary>
/// <remarks>
/// <para>
/// In each formula, <c>n</c> is the number of values, or the total weight of a weighted sample. <c>s</c> is the sample
/// standard deviation.
/// </para>
/// <para>
/// Both rules start from the best bandwidth for a normal population. For a population with separate peaks they choose
/// one that is too wide, and make the peaks look lower and broader than they are. Set
/// <see cref="KernelDensityOptions.Bandwidth"/> to see more detail.
/// </para>
/// </remarks>
public enum BandwidthRule
{
    /// <summary>
    /// Uses <c>0.9 min(s, r / 1.34) n^(-1/5)</c>, where <c>r</c> is the interquartile range. If <c>r</c> is zero, it uses
    /// <c>s</c> alone.
    /// </summary>
    /// <remarks>
    /// This is equation 3.31 of Silverman (1986), Density Estimation for Statistics and Data Analysis,
    /// https://doi.org/10.1201/9781315140919. R calls it <c>nrd0</c>. A few extreme values change it less than they
    /// change <see cref="NormalReference"/>.
    /// </remarks>
    Silverman = 0,

    /// <summary>Uses <c>(4/3)^(1/5) s n^(-1/5)</c>, or about <c>1.06 s n^(-1/5)</c>.</summary>
    /// <remarks>
    /// For a large sample from a normal population, this gives the smallest mean integrated squared error. Section 3.4.2
    /// of Silverman (1986), https://doi.org/10.1201/9781315140919, derives it. SciPy calls it <c>silverman</c>.
    /// </remarks>
    NormalReference = 1,
}
