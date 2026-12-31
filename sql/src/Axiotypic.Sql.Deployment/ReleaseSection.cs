// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Sql.Deployment;

/// <summary>The release that was checked, and how it orders against what the database has applied.</summary>
public sealed record ReleaseSection
{
    /// <summary>The bundle's repository.</summary>
    public required string Repository { get; init; }

    /// <summary>The release's tag.</summary>
    [JsonPropertyName("release")]
    public required string Tag { get; init; }

    /// <summary>The release's commit.</summary>
    public required string Commit { get; init; }

    /// <summary>The manifest's format.</summary>
    public required string BundleFormat { get; init; }

    /// <summary>The bundle's file for this database.</summary>
    public required DacpacSummary Dacpac { get; init; }

    /// <summary>What the journal held, or <see langword="null"/> when the bundle was refused.</summary>
    public PriorRelease? Prior { get; init; }
}
