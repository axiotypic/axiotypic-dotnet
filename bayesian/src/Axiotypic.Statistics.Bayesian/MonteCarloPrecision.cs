// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>An estimate and the uncertainty due to sampling it in one run.</summary>
/// <remarks>
/// For example, if the estimated probability is 0.8 and its Monte Carlo standard error is 0.01,
/// repeating the run with different seeds should give estimates with a standard deviation of about
/// one percentage point, provided the chains explore the distribution well.
/// Check <see cref="Failure"/> before using the error or effective sample size. Neither a small error nor a large
/// effective sample size establishes convergence. Check the sampler separately.
/// </remarks>
public sealed class MonteCarloPrecision
{
    internal MonteCarloPrecision(PrecisionFailure failure, double estimate = double.NaN)
    {
        Failure = failure;
        Estimate = estimate;
        EffectiveSampleSize = double.NaN;
        MonteCarloStandardError = double.NaN;
    }

    private MonteCarloPrecision(double estimate, double size, double error)
    {
        Estimate = estimate;
        EffectiveSampleSize = size;
        MonteCarloStandardError = error;
    }

    /// <summary>Gets the estimated probability, quantile or standard deviation, or NaN if unavailable.</summary>
    public double Estimate { get; }

    /// <summary>Gets the effective sample size for this statistic, or NaN if unavailable.</summary>
    public double EffectiveSampleSize { get; }

    /// <summary>Gets the estimated Monte Carlo standard error in the units of the estimate, or NaN if unavailable.</summary>
    public double MonteCarloStandardError { get; }

    /// <summary>Gets the reason precision is unavailable, or null on success.</summary>
    public PrecisionFailure? Failure { get; }

    /// <summary>Tests whether the error is available and at most the specified absolute tolerance.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The tolerance is negative or non-finite.</exception>
    public bool MeetsTolerance(double tolerance)
    {
        if (!double.IsFinite(tolerance) || tolerance < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tolerance));
        }

        return Failure is null && MonteCarloStandardError <= tolerance;
    }

    internal static MonteCarloPrecision Create(double estimate, double size, double error) =>
        double.IsFinite(estimate) && double.IsFinite(size) && size > 0 && double.IsFinite(error) && error > 0
            ? new(estimate, size, error)
            : new(PrecisionFailure.NumericalFailure);
}
