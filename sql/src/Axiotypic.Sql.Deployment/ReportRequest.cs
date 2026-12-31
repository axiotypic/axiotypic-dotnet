// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>A report on what a publish would do to a database.</summary>
public sealed record ReportRequest
{
    /// <summary>Creates a request to inspect a DACPAC. A publish requires a separate report on a release.</summary>
    /// <param name="databaseId">The logical database id, such as <c>shop</c>.</param>
    /// <param name="environment">The environment whose publish profile to use.</param>
    /// <param name="target">The server and database to inspect, and how to sign in.</param>
    /// <param name="dacpacPath">The DACPAC to inspect.</param>
    /// <param name="outputDirectory">Where to write the report, script and verdict.</param>
    /// <exception cref="ArgumentException">The id, environment, target or a path is invalid.</exception>
    public static ReportRequest ForDacpac(string databaseId, string environment, SqlServerTarget target, string dacpacPath, string outputDirectory)
    {
        ArgumentNullException.ThrowIfNull(dacpacPath);
        return Validated(new ReportRequest
        {
            DatabaseId = databaseId,
            Environment = environment,
            Target = target,
            DacpacPath = dacpacPath,
            OutputDirectory = outputDirectory,
        });
    }

    /// <summary>Creates a request to check a release and produce a script for review before publishing.</summary>
    /// <param name="databaseId">The id that names the DACPAC in the bundle, such as <c>shop</c>.</param>
    /// <param name="environment">The environment whose publish profile to use.</param>
    /// <param name="target">The server and database to inspect, and how to sign in.</param>
    /// <param name="release">The release to check.</param>
    /// <param name="outputDirectory">Where to write the report, script and verdict.</param>
    /// <exception cref="ArgumentException">The id, environment, target, release or output path is invalid.</exception>
    public static ReportRequest ForRelease(string databaseId, string environment, SqlServerTarget target, ReleaseRequest release, string outputDirectory)
    {
        ArgumentNullException.ThrowIfNull(release);
        return Validated(new ReportRequest
        {
            DatabaseId = databaseId,
            Environment = environment,
            Target = target,
            Release = release,
            OutputDirectory = outputDirectory,
        });
    }

    /// <summary>The database's id, which names its DACPAC in a release bundle.</summary>
    public required string DatabaseId { get; init; }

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

    private static ReportRequest Validated(ReportRequest request)
    {
        // As with an object initializer, relative paths are resolved when the report runs.
        _ = DeploymentRequest.Validate(request, parameterName: null);
        return request;
    }
}
