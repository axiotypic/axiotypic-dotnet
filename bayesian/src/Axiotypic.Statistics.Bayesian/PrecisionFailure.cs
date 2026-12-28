// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>What prevented an estimate of Monte Carlo precision.</summary>
public enum PrecisionFailure
{
    /// <summary>Importance weights require a different error calculation.</summary>
    WeightedDraws,

    /// <summary>Selected particles are no longer ordered sampler steps.</summary>
    UnorderedDraws,

    /// <summary>Fewer than two chains or fewer than twelve draws per chain.</summary>
    InsufficientDraws,

    /// <summary>Too few occurrences of the event or its complement.</summary>
    InsufficientEvents,

    /// <summary>The draws cannot resolve the requested tail or distinguish the quantile from ties.</summary>
    UnresolvedQuantile,

    /// <summary>The statistic has no measurable variation within split chains.</summary>
    NoVariation,

    /// <summary>A draw or a required calculation is outside the finite range.</summary>
    NumericalFailure,

    /// <summary>The runs used some of the same random streams.</summary>
    StreamOverlap,

    /// <summary>A study has no verifiable stream assignment.</summary>
    StreamIdentityUnknown,

    /// <summary>The supplied draws do not match the recorded study effect.</summary>
    DrawMismatch,

    /// <summary>The records do not support an independent comparison of this effect.</summary>
    StudyMismatch,

    /// <summary>A study has no successful estimate.</summary>
    EstimateUnavailable,
}
