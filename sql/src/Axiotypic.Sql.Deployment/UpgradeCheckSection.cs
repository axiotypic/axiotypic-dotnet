// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Sql.Deployment;

/// <summary>What an upgrade check starts from.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<UpgradeVariant>))]
public enum UpgradeVariant
{
    /// <summary>An empty database, because no release carried it before.</summary>
    [JsonStringEnumMemberName("new")]
    New,

    /// <summary>The release before.</summary>
    [JsonStringEnumMemberName("upgrade")]
    Upgrade,
}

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

    /// <summary>Each table that the publish changes, and whether it held a row when the publish ran.</summary>
    public IReadOnlyList<SeededTable> Seed { get; init; } = [];

    /// <summary>Each once-only step in the DACPAC, and what the check did with it.</summary>
    public IReadOnlyList<CheckedStep> Steps { get; init; } = [];

    /// <summary>What the check could not test, and why.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];
}

/// <summary>One stage of an upgrade check.</summary>
/// <param name="Name">
/// The stage: <c>read</c>, <c>previous</c> or <c>install</c>, <c>report</c>, <c>seed</c>, <c>publish</c>,
/// <c>steps</c>, <c>convergence</c> or <c>repeat</c>.
/// </param>
/// <param name="Outcome">Refused when the change fails the check, and failed when the check could not be made.</param>
/// <param name="Message">What it found.</param>
public sealed record UpgradeStage(string Name, DeploymentOutcome Outcome, string Message);

/// <summary>How a table came to hold a row, or why it did not.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SeedOutcome>))]
public enum SeedOutcome
{
    /// <summary>No row could be generated, so the publish ran over it empty.</summary>
    [JsonStringEnumMemberName("unseeded")]
    Unseeded,

    /// <summary>It held rows already.</summary>
    [JsonStringEnumMemberName("populated")]
    Populated,

    /// <summary>The check inserted a row, and one in each parent table that needed it.</summary>
    [JsonStringEnumMemberName("seeded")]
    Seeded,
}

/// <summary>A table that the publish changes.</summary>
/// <param name="Table">The table.</param>
/// <param name="Outcome">Whether it held a row when the publish ran.</param>
/// <param name="Message">Why, or how.</param>
public sealed record SeededTable(string Table, SeedOutcome Outcome, string Message);

/// <summary>What an upgrade check does with a once-only step.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<StepPlanKind>))]
public enum StepPlanKind
{
    /// <summary>The release adds it. Its fixtures run before and after the publish, and it must run once.</summary>
    [JsonStringEnumMemberName("new")]
    New,

    /// <summary>The database was installed with it. Its fixtures do not run, but it must be journaled once.</summary>
    [JsonStringEnumMemberName("carried")]
    Carried,

    /// <summary>It was journaled before the publish, so it must not run again.</summary>
    [JsonStringEnumMemberName("journaled")]
    Journaled,
}

/// <summary>A once-only step in the DACPAC being checked.</summary>
/// <param name="Id">The step's id.</param>
/// <param name="Side">When it runs.</param>
/// <param name="Plan">What the check does with it.</param>
public sealed record CheckedStep(string Id, StepSide Side, StepPlanKind Plan);
