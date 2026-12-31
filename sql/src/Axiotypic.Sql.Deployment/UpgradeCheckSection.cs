// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Sql.Deployment;

/// <summary>How an upgrade was checked.</summary>
public sealed record UpgradeCheckSection
{
    /// <summary>What the check started from.</summary>
    public required UpgradeVariant Variant { get; init; }

    /// <summary>The previous release's DACPAC, once read.</summary>
    public DacpacSummary? Previous { get; init; }

    /// <summary>The DACPAC checked, once read.</summary>
    public DacpacSummary? Candidate { get; init; }

    /// <summary>Each stage reached, in order. The last is where the check stopped, or <c>repeat</c> when it passed.</summary>
    public required IReadOnlyList<UpgradeStage> Stages { get; init; }

    /// <summary>Each changed local table the check tried to seed, and whether it held a row before the step fixtures ran.</summary>
    [JsonPropertyName("seed")]
    public IReadOnlyList<SeededTable> SeedingResults { get; init; } = [];

    /// <summary>Each once-only step in the DACPAC, and what the check did with it.</summary>
    public IReadOnlyList<CheckedStep> Steps { get; init; } = [];

    /// <summary>What the check could not test, and why.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];
}
