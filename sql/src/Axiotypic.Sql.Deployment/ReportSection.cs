// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>What a publish would do to a database, and the request it was read under.</summary>
public sealed record ReportSection
{
    /// <summary>
    /// Whether sqlpackage wrote the script and report in one run. When its script would span two files, it is
    /// written again as one, whose section comments differ.
    /// </summary>
    public required bool UsesDeployScriptPath { get; init; }

    /// <summary>The DACPAC.</summary>
    public required DacpacSummary Dacpac { get; init; }

    /// <summary>The profile's name.</summary>
    public required string Profile { get; init; }

    /// <summary>The SHA-256 of the profile's text, with LF line endings.</summary>
    public required string ProfileSha256 { get; init; }

    /// <summary>The <c>/p:</c> and <c>/v:</c> arguments that sqlpackage took beside the profile.</summary>
    public required IReadOnlyList<string> PropertyOverrides { get; init; }

    /// <summary>Whether the request allowed drops and table rebuilds.</summary>
    public required bool AllowDestructive { get; init; }

    /// <summary>Whether the request allowed changes that can lose data.</summary>
    public required bool AllowDataLoss { get; init; }

    /// <summary>The operations in sqlpackage's report.</summary>
    public required IReadOnlyList<ReportOperation> Operations { get; init; }

    /// <summary>The alerts in sqlpackage's report.</summary>
    public required IReadOnlyList<ReportAlert> Alerts { get; init; }

    /// <summary>Each change that can lose data.</summary>
    public required IReadOnlyList<DataLossIssue> DataLoss { get; init; }

    /// <summary>The database's default collation against the model's.</summary>
    public required CollationCheck Collation { get; init; }
}
