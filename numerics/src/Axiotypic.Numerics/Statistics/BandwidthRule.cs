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
/// <see cref="Silverman"/> and <see cref="NormalReference"/> start from the best bandwidth for a normal population. For a
/// population with separate peaks they choose one that is too wide, and make the peaks look lower and broader than they
/// are. Use <see cref="SheatherJones"/> for such a population, or set <see cref="KernelDensityOptions.Bandwidth"/>.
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

    /// <summary>Estimates from the sample how sharply the density bends, and solves an equation for the bandwidth.</summary>
    /// <remarks>
    /// <para>
    /// This is the method of Sheather and Jones (1991), A reliable data-based bandwidth selection method for kernel
    /// density estimation, https://doi.org/10.1111/j.2517-6161.1991.tb01857.x. R calls it <c>bw.SJ</c>. It follows
    /// separate peaks that <see cref="Silverman"/> smooths away, but it takes longer and changes more from one sample to
    /// the next.
    /// </para>
    /// <para>
    /// The equation can have several solutions if the values are rounded to a few distinct numbers. The rule then takes
    /// the largest that it finds, where R can return a smaller one. It searches down from about 4.6 n^(-1/5) times the
    /// smaller of <c>s</c> and the interquartile range / 1.349, in steps of about 10%. Between the steps it looks for a
    /// solution only where the equation comes closest to one, so it can miss two that are within about 10% of each other.
    /// If only a small one exists, the curve shows a peak at each number. Use another rule for such a sample.
    /// </para>
    /// </remarks>
    SheatherJones = 2,
}
