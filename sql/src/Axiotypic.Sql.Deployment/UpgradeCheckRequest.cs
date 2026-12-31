// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// A check that a DACPAC can be published over the release before it. It works on a database of its own.
/// </summary>
public sealed record UpgradeCheckRequest
{
    /// <summary>
    /// The database's id. The check <b>drops and recreates</b> the database whose name is this id and the settings'
    /// throwaway suffix.
    /// </summary>
    public required string DatabaseId { get; init; }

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
