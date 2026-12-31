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

    /// <summary>Each recorded release, newest first. An unrecorded publish can have changed the database since.</summary>
    public required IReadOnlyList<AppliedRelease> Releases { get; init; }

    /// <summary>Whether the database has the step journal.</summary>
    public required bool HasStepJournal { get; init; }

    /// <summary>Each once-only step applied, newest first.</summary>
    public required IReadOnlyList<AppliedStep> Steps { get; init; }

    /// <summary>The status as JSON, with camel-case names.</summary>
    public string ToJson() => JsonSerializer.Serialize(this, JsonTypeInfo);
}
