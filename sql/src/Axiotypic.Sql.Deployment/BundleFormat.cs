// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>A manifest format.</summary>
public sealed record BundleFormat
{
    /// <summary>The value of the manifest's <c>format</c> member.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// Members that each database's entry has in this format beyond the standard ones. Each must be present, as a
    /// string or null. Their values are not used.
    /// </summary>
    public IReadOnlyList<string> AdditionalDatabaseMembers { get; init; } = [];
}
