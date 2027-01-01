// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>Something that a <see cref="PublicReport"/> leaves out.</summary>
public enum WithheldPart
{
    /// <summary>The rows of the study and their keys. The record does not have them either.</summary>
    Rows,

    /// <summary>The hashes of the rows and of the observed cells, for this study and for one that it replicates.</summary>
    Fingerprints,

    /// <summary>The later digits of each estimate, limit and other number that a method gave.</summary>
    Digits,

    /// <summary>The grid of rows that the study planned to have.</summary>
    ExpectedGrid,

    /// <summary>The words of each note in the record, which can quote numbers from the study.</summary>
    NoteMessages,

    /// <summary>Why the study is independent of the one that it replicates.</summary>
    Evidence,

    /// <summary>Why the plan differs from that of the earlier run.</summary>
    PlanChangeReason,

    /// <summary>Why a method failed or was blocked.</summary>
    Reason,

    /// <summary>Other values that a method gave, such as diagnostics.</summary>
    Details,

    /// <summary>What the other attempts at the study answered.</summary>
    OtherAttempts,

    /// <summary>Why there was another attempt at the study.</summary>
    AttemptReason,
}
