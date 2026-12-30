// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>A database's entry in a bundle.</summary>
public sealed record BundleDatabase
{
    /// <summary>The database's id: letters, digits, <c>.</c>, <c>_</c> and <c>-</c>. It names the DACPAC.</summary>
    public required string Id { get; init; }

    /// <summary>The path of the SQL project in the repository, with forward slashes.</summary>
    public required string Project { get; init; }

    /// <summary>The DACPAC beside the manifest: the id, then <c>.dacpac</c>.</summary>
    public required string File { get; init; }

    /// <summary>The DACPAC's SHA-256, in lower-case hex.</summary>
    public required string Sha256 { get; init; }

    /// <summary>
    /// The once-only steps the release adds, for a reader's information. <see cref="BundleManifest.CreateAsync"/> leaves
    /// this empty. Each id must be unique within the database, across both sides. A publish reads the DACPAC's own.
    /// </summary>
    public IReadOnlyList<BundleStep> AddedSteps { get; init; } = [];
}
