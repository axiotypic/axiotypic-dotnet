// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Sql.Deployment;

/// <summary>What a database's journals say has been applied to it.</summary>
public sealed record DatabaseStatus
{
    /// <summary>How <see cref="ToJson"/> writes a status, for code that calls the serializer itself.</summary>
    public static JsonTypeInfo<DatabaseStatus> JsonTypeInfo => DeploymentJsonContext.Default.DatabaseStatus;

    /// <summary>The database.</summary>
    public required VerdictTarget Target { get; init; }

    /// <summary>Whether the database has the release journal.</summary>
    public required bool HasReleaseJournal { get; init; }

    /// <summary>Each release applied, newest first. The first is what the database runs.</summary>
    public required IReadOnlyList<AppliedRelease> Releases { get; init; }

    /// <summary>Whether the database has the step journal.</summary>
    public required bool HasStepJournal { get; init; }

    /// <summary>Each once-only step applied, newest first.</summary>
    public required IReadOnlyList<AppliedStep> Steps { get; init; }

    /// <summary>The status as JSON, with camel-case names.</summary>
    public string ToJson() => JsonSerializer.Serialize(this, JsonTypeInfo);
}

/// <summary>A once-only step that a database's journal says was applied to it.</summary>
/// <param name="Id">The step's id.</param>
/// <param name="Side">When it ran.</param>
/// <param name="AppliedAt">When it was applied.</param>
/// <param name="AppliedBy">The login that applied it.</param>
/// <param name="DacpacVersion">The version of the DACPAC that carried it.</param>
/// <param name="ScriptHash">The hash of its body.</param>
public sealed record AppliedStep(string Id, StepSide Side, DateTimeOffset AppliedAt, string AppliedBy, string DacpacVersion, string ScriptHash);
