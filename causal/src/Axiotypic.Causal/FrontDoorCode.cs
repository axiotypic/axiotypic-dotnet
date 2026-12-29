// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>Identifies a finding about the front-door rule for a total effect.</summary>
public enum FrontDoorCode
{
    /// <summary>The treatment or outcome is unobserved.</summary>
    LatentEndpoint,

    /// <summary>The treatment cannot reach the outcome. The graph implies zero total effect.</summary>
    NoCausalPath,

    /// <summary>A member of the supplied set is unobserved.</summary>
    LatentInput,

    /// <summary>A directed path from treatment to outcome misses the whole set.</summary>
    UninterceptedCausalPath,

    /// <summary>An open path starts with an arrow into the treatment and reaches a member of the set.</summary>
    TreatmentBackDoor,

    /// <summary>A back-door path from the set to the outcome remains open given the treatment.</summary>
    OutcomeBackDoor,

    /// <summary>No observed set satisfies the front-door rule.</summary>
    NoFrontDoorSet,
}
