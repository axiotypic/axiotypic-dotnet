// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>Identifies a finding about adjustment for a total effect.</summary>
public enum AdjustmentCode
{
    /// <summary>The treatment or outcome cannot be observed.</summary>
    LatentEndpoint,

    /// <summary>No observed adjustment set exists for this question.</summary>
    NoAdjustmentSet,

    /// <summary>An adjustment variable cannot be observed.</summary>
    LatentInput,

    /// <summary>A noncausal path entering the treatment remains open without any collider.</summary>
    OpenBackDoor,

    /// <summary>Conditioning on a collider or its descendant opens a path.</summary>
    OpenedCollider,

    /// <summary>An adjustment variable lies on a directed path from treatment to outcome.</summary>
    BlockedCausalPath,

    /// <summary>An adjustment variable descends from the outcome on a causal path.</summary>
    OutcomeDescendant,

    /// <summary>An adjustment variable descends from a mediator but not from the outcome.</summary>
    MediatorDescendant,

    /// <summary>The treatment cannot reach the outcome. Adjustment can still be checked.</summary>
    NoCausalPath,

    /// <summary>An otherwise admissible adjustment variable descends from the treatment.</summary>
    TreatmentDescendant,
}
