// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Modeling;

/// <summary>A finding from checking a regression specification against a graph.</summary>
public enum ModelCode
{
    /// <summary>An endpoint of the question is latent.</summary>
    LatentEndpoint,

    /// <summary>No observed adjustment set exists.</summary>
    NoAdjustmentSet,

    /// <summary>The response does not match the expected graph variable.</summary>
    ResponseMismatch,

    /// <summary>The design has no treatment predictor.</summary>
    TreatmentAbsent,

    /// <summary>A source has no matching variable.</summary>
    UnknownInput,

    /// <summary>An input represents a latent variable.</summary>
    LatentInput,

    /// <summary>The actual adjustment inputs differ from the declared set.</summary>
    SetMismatch,

    /// <summary>A path into the treatment remains open.</summary>
    OpenBackDoor,

    /// <summary>An input opens a path through a collider.</summary>
    OpenedCollider,

    /// <summary>An input lies on a causal path.</summary>
    BlockedCausalPath,

    /// <summary>An input descends from the outcome on a causal path.</summary>
    OutcomeDescendant,

    /// <summary>An input descends from a mediator.</summary>
    MediatorDescendant,

    /// <summary>An input is not a direct parent of the response.</summary>
    UnexpectedInput,

    /// <summary>A direct parent is missing.</summary>
    OmittedParent,

    /// <summary>A required observation is missing.</summary>
    MissingValues,

    /// <summary>A default response name needs an explicit mapping.</summary>
    UnnamedResponse,

    /// <summary>A dependency or encoding cannot be checked.</summary>
    UnsupportedTerm,

    /// <summary>The graph implies a zero total effect.</summary>
    NoCausalPath,

    /// <summary>An admissible input follows treatment.</summary>
    TreatmentDescendant,

    /// <summary>The treatment coefficient depends on the reference for another input.</summary>
    TreatmentInteraction,

    /// <summary>The coefficient on the logit scale describes conditional log odds.</summary>
    ConditionalOddsRatio,

    /// <summary>The treatment has fewer or more than two observed levels.</summary>
    NonBinaryTreatment,

    /// <summary>A baseline stratum lacks one of the two treatment levels.</summary>
    EmptyStratum,

    /// <summary>An input held fixed for the comparison follows treatment in the graph.</summary>
    PostTreatmentInput,

    /// <summary>An additional predictor has sources outside the checked specification.</summary>
    UnverifiedInput,

    /// <summary>An input is likely to make the treatment coefficient less precise in a linear model.</summary>
    PrecisionCost,

    /// <summary>An observed variable outside the model is likely to make the treatment coefficient more precise if added.</summary>
    PrecisionGain,
}
