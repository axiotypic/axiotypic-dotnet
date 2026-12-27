// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Observations;

/// <summary>Case, source and timing information for a single result or missing response.</summary>
public sealed record ObservationContext
{
    /// <summary>Creates a context. Supply nonblank opaque keys and omit unknown information.</summary>
    /// <remarks>The effective, result and recording times are independent. No clock or time zone is inferred.</remarks>
    /// <exception cref="ArgumentException">The case key is null or a supplied key is blank.</exception>
    public ObservationContext(string caseKey, string? recordKey = null, EffectiveTime? effective = null,
        string? sourceKey = null, string? targetKey = null, string? procedureKey = null,
        DateTimeOffset? resultAt = null, DateTimeOffset? recordedAt = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(caseKey);
        if (recordKey is not null) ArgumentException.ThrowIfNullOrWhiteSpace(recordKey);
        if (sourceKey is not null) ArgumentException.ThrowIfNullOrWhiteSpace(sourceKey);
        if (targetKey is not null) ArgumentException.ThrowIfNullOrWhiteSpace(targetKey);
        if (procedureKey is not null) ArgumentException.ThrowIfNullOrWhiteSpace(procedureKey);

        CaseKey = caseKey;
        RecordKey = recordKey;
        Effective = effective;
        SourceKey = sourceKey;
        TargetKey = targetKey;
        ProcedureKey = procedureKey;
        ResultAt = resultAt;
        RecordedAt = recordedAt;
    }

    /// <summary>The subject, specimen or local case reference.</summary>
    public string CaseKey { get; }

    /// <summary>The record identifier within the source, if known.</summary>
    public string? RecordKey { get; }

    /// <summary>When the result applies, if known.</summary>
    public EffectiveTime? Effective { get; }

    /// <summary>The source namespace or instrument.</summary>
    public string? SourceKey { get; }

    /// <summary>The particular item addressed by the observation.</summary>
    public string? TargetKey { get; }

    /// <summary>The method or procedure used.</summary>
    public string? ProcedureKey { get; }

    /// <summary>When the result became available.</summary>
    public DateTimeOffset? ResultAt { get; }

    /// <summary>When the result was entered into a recording system.</summary>
    public DateTimeOffset? RecordedAt { get; }
}
