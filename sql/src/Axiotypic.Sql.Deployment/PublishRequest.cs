// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>A publish of a reviewed release.</summary>
public sealed record PublishRequest
{
    /// <summary>The database's id, which names its DACPAC in the release bundle.</summary>
    public required string DatabaseId { get; init; }

    /// <summary>The environment, which selects the profile.</summary>
    public required string Environment { get; init; }

    /// <summary>The database to publish to. It must already exist.</summary>
    public required SqlServerTarget Target { get; init; }

    /// <summary>The release to publish.</summary>
    public required ReleaseRequest Release { get; init; }

    /// <summary>The output directory of the report that was reviewed.</summary>
    public required string ReviewedDirectory { get; init; }

    /// <summary>Whether to allow drops and table rebuilds, as the reviewed report did.</summary>
    public bool AllowDestructive { get; init; }

    /// <summary>Whether to allow the data loss that the reviewed report did.</summary>
    public bool AllowDataLoss { get; init; }

    /// <summary>The run's absolute URL for the journal, up to 256 characters, or <see langword="null"/>.</summary>
    public string? RunUrl { get; init; }

    /// <summary>The directory to write the logs, reports and verdict to. It must not be the reviewed one.</summary>
    public required string OutputDirectory { get; init; }
}
