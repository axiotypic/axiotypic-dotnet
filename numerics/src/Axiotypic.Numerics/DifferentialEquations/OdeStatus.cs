// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.DifferentialEquations;

/// <summary>Reason integration stopped. A failed solve retains its last accepted state.</summary>
public enum OdeStatus
{
    /// <summary>The requested final time was reached.</summary>
    Converged,
    /// <summary>A terminal event was reached.</summary>
    TerminalEvent,
    /// <summary>The step attempt limit was reached.</summary>
    StepLimit,
    /// <summary>Insufficient derivative calls remain for the next step or initialization.</summary>
    EvaluationLimit,
    /// <summary>No permitted, representable step can make progress at the requested accuracy.</summary>
    StepSizeUnderflow,
    /// <summary>
    /// A derivative, intermediate state or step result was non-finite. An adaptive method first shortens the step,
    /// and stops when it can go no shorter or hardly advances.
    /// </summary>
    NonFiniteDerivative,
    /// <summary>An event function or the state interpolated during event location was non-finite.</summary>
    NonFiniteEvent,
    /// <summary>A bracketed event could not be located.</summary>
    EventLocationFailed,
}
