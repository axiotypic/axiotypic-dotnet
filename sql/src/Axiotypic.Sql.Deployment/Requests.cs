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

/// <summary>A publish of a reviewed release.</summary>
public sealed record PublishRequest
{
    /// <summary>The database's id, which names its DACPAC in the release bundle.</summary>
    public required string Database { get; init; }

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

    /// <summary>The URL of the run that publishes, for the journal, or <see langword="null"/>.</summary>
    public string? RunUrl { get; init; }

    /// <summary>The directory to write the logs, reports and verdict to. It must not be the reviewed one.</summary>
    public required string OutputDirectory { get; init; }
}

/// <summary>
/// A check that a DACPAC can be published over the release before it. It works on a database of its own.
/// </summary>
public sealed record UpgradeCheckRequest
{
    /// <summary>
    /// The database's id. The check <b>drops and recreates</b> the database whose name is this id and the settings'
    /// throwaway suffix.
    /// </summary>
    public required string Database { get; init; }

    /// <summary>The environment whose profiles the check uses.</summary>
    public required string Environment { get; init; }

    /// <summary>The server to make the throwaway database on. Never use a production server.</summary>
    public required string Server { get; init; }

    /// <summary>How to sign in. The account must be able to create and drop databases.</summary>
    public required SqlSignIn SignIn { get; init; }

    /// <summary>The DACPAC to check.</summary>
    public required string DacpacPath { get; init; }

    /// <summary>The DACPAC of the release before it, or <see langword="null"/> for a new database.</summary>
    public string? PreviousDacpacPath { get; init; }

    /// <summary>
    /// The step directory beside the SQL project, whose fixtures test each new once-only step. Without it, the check
    /// tests only that each step runs once.
    /// </summary>
    public string? StepDirectory { get; init; }

    /// <summary>The directory to write the logs, reports and verdict to.</summary>
    public required string OutputDirectory { get; init; }
}
