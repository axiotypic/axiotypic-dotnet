// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Integration;

/// <summary>The outcome of an adaptive integration.</summary>
public enum IntegrationStatus
{
    /// <summary>A default-initialized result.</summary>
    NotStarted,

    /// <summary>The solver accepted the estimate, and its estimated absolute error met the tolerance.</summary>
    Converged,

    /// <summary>Refinement would exceed the subinterval limit. The estimated error can still be within the
    /// tolerance.</summary>
    IntervalLimit,

    /// <summary>The remaining budget cannot cover a complete quadrature step. The estimated error can still be within
    /// the tolerance.</summary>
    EvaluationLimit,

    /// <summary>The integrand or the quadrature produced a non-finite value.</summary>
    NonFiniteValue,

    /// <summary>Floating-point resolution or repeated failure to reduce the error prevented refinement. The parts that are
    /// too narrow to split can hold more error than the tolerance.</summary>
    RoundoffLimit,
}

/// <summary>An adaptive integral and its diagnostics.</summary>
/// <param name="Value">The last complete estimate, or NaN if there is none or a value was not finite.</param>
/// <param name="EstimatedAbsoluteError">Estimated absolute error, not a guaranteed bound. NaN if the value is NaN.</param>
/// <param name="Evaluations">Actual number of integrand calls.</param>
/// <param name="Subintervals">Number of subintervals in the reported estimate.</param>
/// <param name="Status">Reason for termination.</param>
public readonly record struct IntegrationResult(
    double Value, double EstimatedAbsoluteError, int Evaluations, int Subintervals, IntegrationStatus Status)
{
    /// <summary>Whether the solver accepted the estimate.</summary>
    /// <remarks>
    /// This can be false when the estimated error is within the tolerance. It happens if the two rules disagree on a
    /// first estimate and a work limit leaves no room to split it.
    /// </remarks>
    public bool Converged => Status == IntegrationStatus.Converged;
}

/// <summary>A fixed-rule estimate using two resolutions.</summary>
/// <remarks>The value and the error are both NaN if a sample or either result is not finite.</remarks>
/// <param name="Value">The estimate at the finer resolution.</param>
/// <param name="EstimatedAbsoluteError">Estimated absolute error, not a guaranteed bound.</param>
/// <param name="Evaluations">Number of integrand calls across both resolutions.</param>
public readonly record struct QuadratureEstimate(double Value, double EstimatedAbsoluteError, int Evaluations);
