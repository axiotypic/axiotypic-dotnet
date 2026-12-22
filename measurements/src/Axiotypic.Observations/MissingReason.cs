// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Observations;

/// <summary>Why a recorded observation has no value.</summary>
public enum MissingReason
{
    /// <summary>An uninitialised reason. Invalid for a missing result.</summary>
    Unspecified = 0,

    /// <summary>The reason for the absence is unknown.</summary>
    Unknown = 1,

    /// <summary>The respondent declined to answer.</summary>
    Declined = 2,

    /// <summary>The variable does not apply to this case.</summary>
    NotApplicable = 3,

    /// <summary>No result was collected.</summary>
    NotCollected = 4,
}
