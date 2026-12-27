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
