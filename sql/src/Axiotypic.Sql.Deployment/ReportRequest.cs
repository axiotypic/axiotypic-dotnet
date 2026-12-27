// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>A report on what a publish would do to a database.</summary>
public sealed record ReportRequest
{
    /// <summary>The database's id, which names its DACPAC in a release bundle.</summary>
    public required string Database { get; init; }

    /// <summary>The environment, which selects the profile.</summary>
    public required string Environment { get; init; }

    /// <summary>The database to report on.</summary>
    public required SqlServerTarget Target { get; init; }

    /// <summary>
    /// The DACPAC to report on. Give this or <see cref="Release"/>. Only a report on a release can be published.
    /// </summary>
    public string? DacpacPath { get; init; }

    /// <summary>The release to report on. The report then makes the publish's own checks of it first.</summary>
    public ReleaseRequest? Release { get; init; }

    /// <summary>Whether to allow drops and table rebuilds.</summary>
    public bool AllowDestructive { get; init; }

    /// <summary>
    /// Whether to allow narrowing conversions, nullable columns made NOT NULL and declared column retirements.
    /// This does not override a refusal for an undeclared drop or a lossy code page change.
    /// </summary>
    public bool AllowDataLoss { get; init; }

    /// <summary>The directory to write the report, script and verdict to.</summary>
    public required string OutputDirectory { get; init; }
}
