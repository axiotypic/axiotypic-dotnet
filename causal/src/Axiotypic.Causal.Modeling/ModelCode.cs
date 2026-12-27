// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Modeling;

/// <summary>The stable reason for a regression diagnostic. The first codes correspond to <see cref="AdjustmentCode"/>.</summary>
public enum ModelCode
{
    /// <summary>An endpoint of the question is latent.</summary>
    LatentEndpoint = (int)AdjustmentCode.LatentEndpoint,
    /// <summary>No observed adjustment set exists.</summary>
    NoAdjustmentSet = (int)AdjustmentCode.NoAdjustmentSet,
    /// <summary>A source refers to a latent variable.</summary>
    LatentInput = (int)AdjustmentCode.LatentInput,
    /// <summary>An unblocked path enters the treatment.</summary>
    OpenBackDoor = (int)AdjustmentCode.OpenBackDoor,
    /// <summary>Conditioning opens a path through a collider.</summary>
    OpenedCollider = (int)AdjustmentCode.OpenedCollider,
    /// <summary>The adjustment set contains a mediator.</summary>
    BlockedCausalPath = (int)AdjustmentCode.BlockedCausalPath,
    /// <summary>A forbidden input follows the outcome.</summary>
    OutcomeDescendant = (int)AdjustmentCode.OutcomeDescendant,
    /// <summary>A forbidden input follows a mediator.</summary>
    MediatorDescendant = (int)AdjustmentCode.MediatorDescendant,
    /// <summary>The treatment cannot reach the outcome.</summary>
    NoCausalPath = (int)AdjustmentCode.NoCausalPath,
    /// <summary>An eligible input follows the treatment.</summary>
    TreatmentDescendant = (int)AdjustmentCode.TreatmentDescendant,
    /// <summary>The response does not match the requested variable.</summary>
    ResponseMismatch,
    /// <summary>No predictor represents the treatment.</summary>
    TreatmentAbsent,
    /// <summary>A predictor has no graph variable.</summary>
    UnknownInput,
    /// <summary>The actual adjustment set differs from the requested set.</summary>
    SetMismatch,
    /// <summary>An input is not a parent of the response.</summary>
    UnexpectedInput,
    /// <summary>The model omits a parent of the response.</summary>
    OmittedParent,
    /// <summary>The original specification has a missing observation.</summary>
    MissingValues,
    /// <summary>A default response name needs explicit mapping.</summary>
    UnnamedResponse,
    /// <summary>Part of the specification needs assumptions about the observation unit or target.</summary>
    UnsupportedTerm,
    /// <summary>The treatment coefficient depends on the reference values of other inputs.</summary>
    TreatmentInteraction,
    /// <summary>The treatment coefficient is on the conditional log odds scale.</summary>
    ConditionalOddsRatio,
}
