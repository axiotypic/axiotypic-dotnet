// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Distributions;

/// <summary>The distribution that maximum likelihood chose for a sample, or the reason why there is none.</summary>
/// <remarks>
/// <para>
/// The likelihood of a distribution is the probability that it gives to the whole sample, or the probability density for a
/// continuous distribution. Maximum likelihood chooses the parameters that make this as high as possible. It assumes that
/// the values are independent and come from one distribution of the family.
/// </para>
/// <para>
/// Check <see cref="Succeeded"/> first. If it is false, there is no partial result, and <see cref="Distribution"/> and
/// <see cref="LogLikelihood"/> throw. A successful fit does not show that the family suits the data.
/// </para>
/// </remarks>
/// <typeparam name="TDistribution">The family of distributions.</typeparam>
/// <example>
/// <code>
/// using Axiotypic.Statistics.Distributions;
///
/// double[] waits = [1, 2, 3]; // Minutes
/// var fit = ExponentialDistribution.Fit(waits);
/// if (fit.Succeeded)
/// {
///     double rate = fit.Distribution.Rate;                    // 0.5 per minute
///     double late = fit.Distribution.UpperProbability(5);     // About 0.082
///     double logLikelihood = fit.LogLikelihood;               // About -5.08
/// }
/// </code>
/// </example>
public sealed class DistributionFit<TDistribution> where TDistribution : class
{
    private readonly TDistribution? _distribution;
    private readonly double _logLikelihood;

    internal DistributionFit(TDistribution distribution, double logLikelihood, int count, bool isAtBoundary = false)
    {
        Status = isAtBoundary ? DistributionFitStatus.Boundary : DistributionFitStatus.Success;
        Count = count;
        _distribution = distribution;
        _logLikelihood = logLikelihood;
    }

    internal DistributionFit(DistributionFitStatus failure, int count)
    {
        Status = failure;
        Count = count;
    }

    /// <summary>Gets whether there is a fitted distribution, and if not, why.</summary>
    public DistributionFitStatus Status { get; }

    /// <summary>
    /// Gets whether there is a fitted distribution. This includes one with a parameter at the end of its range, which
    /// <see cref="DistributionFitStatus.Boundary"/> reports.
    /// </summary>
    public bool Succeeded => _distribution is not null;

    /// <summary>Gets the number of values in the sample.</summary>
    public int Count { get; }

    /// <summary>Gets the fitted distribution.</summary>
    /// <exception cref="InvalidOperationException">The fit did not succeed. The message gives the reason.</exception>
    public TDistribution Distribution => _distribution ?? throw NoResult();

    /// <summary>
    /// Gets the natural logarithm of the likelihood of the fitted distribution. It is the sum of the logarithms of the
    /// density or probability of each value, with every constant.
    /// </summary>
    /// <remarks>
    /// Of two continuous distributions for the same values, or two distributions of the same counts, the one with the higher
    /// value fits more closely. If one family includes the other, as the gamma family includes the exponential, its highest
    /// value is at least as high. A small gain may only reflect the extra freedom to fit this sample. A density depends on the
    /// units, so do not compare it with a probability or with values in other units.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The fit did not succeed. The message gives the reason.</exception>
    public double LogLikelihood => _distribution is null ? throw NoResult() : _logLikelihood;

    private InvalidOperationException NoResult()
    {
        return new InvalidOperationException("There is no fitted distribution. " + Status switch
        {
            DistributionFitStatus.OutsideSupport => "No distribution of this family can give one of the values.",
            DistributionFitStatus.NoMaximum =>
                "The likelihood has no maximum, because it always rises as a parameter approaches a limit.",
            DistributionFitStatus.OutOfRange => "A value or an estimate is too large or too small for its type.",
            _ => "The search stopped before it found the maximum of the likelihood.",
        });
    }
}
