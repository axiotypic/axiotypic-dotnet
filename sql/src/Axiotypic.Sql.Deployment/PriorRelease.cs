// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Sql.Deployment;

/// <summary>The journal row a release was ordered against.</summary>
public sealed record PriorRelease
{
    /// <summary>How the release orders against it.</summary>
    public required ReleaseOrder Order { get; init; }

    /// <summary>The row's repository.</summary>
    public string? Repository { get; init; }

    /// <summary>The row's release.</summary>
    [JsonPropertyName("release")]
    public string? Tag { get; init; }

    /// <summary>When it was applied.</summary>
    public DateTimeOffset? AppliedAt { get; init; }

    /// <summary>The comparison in words.</summary>
    public required string Message { get; init; }
}
