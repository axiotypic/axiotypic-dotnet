// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

/// <summary>Describes why an optimisation or root search stopped.</summary>
public enum SolverStatus
{
    /// <summary>No search has run. This is the status of a default-initialised result.</summary>
    NotStarted,

    /// <summary>The solver met its stopping criterion.</summary>
    Converged,

    /// <summary>The solver exhausted its iteration budget.</summary>
    IterationLimit,

    /// <summary>The solver exhausted its function evaluation budget.</summary>
    EvaluationLimit,

    /// <summary>The search could not continue with a non-finite value.</summary>
    NonFiniteValue,

    /// <summary>Neither endpoint is a root and the endpoint values have the same sign.</summary>
    InvalidBracket,

    /// <summary>The line search could not find an acceptable step.</summary>
    LineSearchFailed,

    /// <summary>The solver cannot make further progress at the working precision.</summary>
    Stagnation,
}
