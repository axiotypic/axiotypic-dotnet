// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// The report that was reviewed before a publish: the verdict and script an approver read. Each thing it says about its
/// request must match the publish's own, and every difference is named at once.
/// </summary>
internal sealed record ReviewedReport(string Script, bool UsesDeployScriptPath)
{
    /// <exception cref="SqlDeploymentException">The directory holds no report, or one of another request.</exception>
    public static async Task<ReviewedReport> ReadAsync(
        string directory, DeploymentVerdict request, ReleaseSection release, PublishSection publish, CancellationToken cancellationToken)
    {
        var verdictPath = Path.Combine(directory, DeploymentVerdict.FileName);
        var scriptPath = Path.Combine(directory, DeploymentGates.ScriptFile);
        if (!File.Exists(verdictPath) || !File.Exists(scriptPath))
        {
            throw new SqlDeploymentException(
                $"{directory} holds no {DeploymentVerdict.FileName} and {DeploymentGates.ScriptFile} from a report, so there is no reviewed report to publish.");
        }

        DeploymentVerdict reviewed;
        try
        {
            reviewed = JsonSerializer.Deserialize(
                await File.ReadAllTextAsync(verdictPath, cancellationToken).ConfigureAwait(false), DeploymentJsonContext.Default.DeploymentVerdict)
                ?? throw new SqlDeploymentException($"{verdictPath} is null, not a verdict.");
        }
        catch (JsonException exception)
        {
            throw new SqlDeploymentException($"{verdictPath} is not a verdict this version reads: {exception.Message}", exception);
        }

        var mismatches = new List<string>();
        void Check(string field, object? actual, object? expected)
        {
            if (!Equals(actual, expected))
            {
                mismatches.Add($"{field}: the report says '{actual}', this publish says '{expected}'");
            }
        }

        Check("schemaVersion", reviewed.SchemaVersion, request.SchemaVersion);
        Check("command", reviewed.Command, "report");
        Check("outcome", reviewed.Outcome, DeploymentOutcome.Permitted);
        Check("database", reviewed.Database, request.Database);
        Check("environment", reviewed.Environment, request.Environment);
        Check("target.server", reviewed.Target.Server, request.Target.Server);
        Check("target.databaseName", reviewed.Target.DatabaseName, request.Target.DatabaseName);
        Check("sqlpackageVersion", reviewed.SqlpackageVersion, request.SqlpackageVersion);
        // A report on a DACPAC alone has no release, so it approves none.
        Check("release.repository", reviewed.Release?.Repository, release.Repository);
        Check("release.release", reviewed.Release?.Release, release.Release);
        Check("release.commit", reviewed.Release?.Commit, release.Commit);
        Check("release.bundleFormat", reviewed.Release?.BundleFormat, release.BundleFormat);
        Check("release.dacpac.sha256", reviewed.Release?.Dacpac.Sha256, release.Dacpac.Sha256);
        Check("report.dacpac.sha256", reviewed.Report?.Dacpac.Sha256, release.Dacpac.Sha256);
        Check("report.profile", reviewed.Report?.Profile, publish.Profile);
        Check("report.profileSha256", reviewed.Report?.ProfileSha256, publish.ProfileSha256);
        if (reviewed.Report?.PropertyOverrides is not { } overrides || !overrides.SequenceEqual(publish.PropertyOverrides, StringComparer.Ordinal))
        {
            // Arguments can contain spaces and sensitive values. Keep the boundaries and leave values out of the verdict.
            mismatches.Add("report.propertyOverrides: the sqlpackage arguments differ");
        }
        Check("report.allowDestructive", reviewed.Report?.AllowDestructive, publish.AllowDestructive);
        Check("report.allowDataLoss", reviewed.Report?.AllowDataLoss, publish.AllowDataLoss);
        return mismatches.Count is 0
            ? new ReviewedReport(await File.ReadAllTextAsync(scriptPath, cancellationToken).ConfigureAwait(false), reviewed.Report!.UsesDeployScriptPath)
            : throw new SqlDeploymentException(
                $"The reviewed report in {directory} is not this publish's:" + string.Concat(mismatches.Select(mismatch => Environment.NewLine + "  " + mismatch)) +
                Environment.NewLine + "Take a report with the same request, bundle, settings and sqlpackage, and have that reviewed.");
    }
}
