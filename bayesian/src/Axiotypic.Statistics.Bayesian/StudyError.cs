// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One probability or interval endpoint and its Monte Carlo error in the same units.</summary>
public sealed class StudyError
{
    internal StudyError(double estimate, double error, PrecisionFailure? failure, string unit, double tolerance)
    {
        Estimate = estimate;
        Failure = failure ?? (double.IsFinite(estimate) && double.IsFinite(error) && error > 0 ? null : PrecisionFailure.NumericalFailure);
        MonteCarloStandardError = Failure is null ? error : double.NaN;
        Unit = unit;
        Tolerance = tolerance;
    }

    /// <summary>Gets the estimate, or NaN if unavailable.</summary>
    public double Estimate { get; }

    /// <summary>Gets the estimated error of one run, or NaN if unavailable.</summary>
    public double MonteCarloStandardError { get; }

    /// <summary>Gets the reason the error is unavailable, or null on success.</summary>
    public PrecisionFailure? Failure { get; }

    /// <summary>Gets the unit of the estimate, its error and the tolerance.</summary>
    public string Unit { get; }

    /// <summary>Gets the absolute tolerance specified in the plan.</summary>
    public double Tolerance { get; }

    /// <summary>Gets whether an available error is at most the tolerance.</summary>
    public bool MeetsTolerance => Failure is null && MonteCarloStandardError <= Tolerance;

    internal MethodValues Store(MethodValues details, string name)
    {
        details = details.With(name + "Unit", Unit).With(name + "Tolerance", Tolerance).With(name + "MeetsTolerance", MeetsTolerance);
        if (double.IsFinite(Estimate))
        {
            details = details.With(name, Estimate);
        }

        return Failure is { } reason ? details.With(name + "Failure", reason.ToString())
            : details.With(name + "Mcse", MonteCarloStandardError);
    }
}
