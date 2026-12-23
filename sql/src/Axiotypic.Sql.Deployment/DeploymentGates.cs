// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// Reads what a publish of a DACPAC would do to a database, and runs each gate over it. A report, a publish and an
/// upgrade check all use it, so they refuse alike.
/// </summary>
internal static class DeploymentGates
{
    public const string ReportFile = "publish-report.xml";
    public const string ScriptFile = "publish-script.sql";

    /// <summary>
    /// Writes the deploy report and script to <paramref name="output"/> as <see cref="ReportFile"/> and
    /// <see cref="ScriptFile"/>, and evaluates the gates. It only reads the database.
    /// </summary>
    public static async Task<(ReportSection Report, IReadOnlyList<GateResult> Gates)> RunAsync(
        SqlDeploymentSettings settings,
        SqlPackage sqlPackage,
        Dacpac dacpac,
        SqlServerTarget target,
        string environment,
        bool allowDestructive,
        bool allowDataLoss,
        string output,
        CancellationToken cancellationToken,
        bool useSingleFileOutput = false)
    {
        var overrides = sqlPackage.Overrides(dacpac, allowDataLoss);
        _ = Directory.CreateDirectory(output);
        var reportPath = Path.Combine(output, ReportFile);
        var scriptPath = Path.Combine(output, ScriptFile);
        PublishProfile profile;
        var scratch = Directory.CreateTempSubdirectory("axiotypic-sql-");
        try
        {
            profile = await PublishProfile.ForPublishAsync(settings, environment, scratch.FullName, cancellationToken).ConfigureAwait(false);
            File.Delete(scriptPath);
            var stagedScript = Path.Combine(scratch.FullName, ScriptFile);
            await sqlPackage.RunActionAsync("Script", dacpac.Path, profile.Path, target, overrides, stagedScript, cancellationToken, deployReportPath: reportPath)
                .ConfigureAwait(false);

            // With /DeployScriptPath, sqlpackage can put statements for Azure's master database in a second file. A
            // review needs all of them, so the script is then written again with /OutputPath, which gives one file.
            useSingleFileOutput |= Directory.EnumerateFiles(scratch.FullName, "*.sql").Any(path => path != stagedScript);
            if (useSingleFileOutput)
            {
                await sqlPackage.RunActionAsync("Script", dacpac.Path, profile.Path, target, overrides, scriptPath, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                File.Move(stagedScript, scriptPath);
            }
        }
        finally
        {
            _ = TemporaryFiles.TryDelete(scratch);
        }

        var report = DeploymentReport.Load(reportPath, dacpac);
        var collation = await Collation.CheckAsync(target, dacpac, scriptPath, cancellationToken).ConfigureAwait(false);
        var alerted = DataLoss.Classify(report, () => ColumnRetirements.Read(dacpac, settings.Steps.ColumnRetirementMarker));
        // The collation gate already refuses a script that cannot be parsed, so it is not parsed again here.
        IReadOnlyList<DataLossIssue> recollated = collation.Error is null
            ? await CollationChanges.ReadAsync(target, dacpac, scriptPath, cancellationToken).ConfigureAwait(false)
            : [];
        IReadOnlyList<DataLossIssue> madeRequired = collation.Error is null
            ? await NullabilityChanges.ReadAsync(target, scriptPath, cancellationToken).ConfigureAwait(false)
            : [];
        IReadOnlyList<DataLossIssue> retyped = collation.Error is null
            ? await TypeChanges.ReadAsync(target, dacpac, scriptPath, cancellationToken).ConfigureAwait(false)
            : [];
        List<DataLossIssue> dataLoss = [.. alerted];
        dataLoss.AddRange(recollated.Where(change => !IsReported(change, DataLossKind.NonUtf8TypeChange)));
        // One change is one issue, by the reason that most limits it.
        dataLoss.AddRange(retyped.Where(change =>
            !IsReported(change, DataLossKind.TypeChange) && !IsReported(change, DataLossKind.NonUtf8TypeChange) && !IsReported(change, DataLossKind.NonUtf8CollationChange)).ToList());
        dataLoss.AddRange(madeRequired);
        bool IsReported(DataLossIssue change, DataLossKind kind) => dataLoss.Any(issue =>
            issue.Classification == kind && issue.Table == change.Table && (issue.Column == change.Column || issue.Column == SqlModelName.Bracket(change.Column!)));
        IReadOnlyList<GateResult> gates =
        [
            Collation.Gate(collation),
            report.DestructiveGate(allowDestructive),
            DataLoss.Gate(dataLoss, allowDataLoss),
            await RefactorLogs.GateAsync(dacpac, target, report.Operations, cancellationToken).ConfigureAwait(false),
            await SkippedSteps.GateAsync(settings.Journal, dacpac, target, cancellationToken).ConfigureAwait(false),
        ];
        var section = new ReportSection
        {
            UsesDeployScriptPath = !useSingleFileOutput,
            Dacpac = dacpac.Summary,
            Profile = profile.Name,
            ProfileSha256 = profile.Sha256,
            PropertyOverrides = overrides,
            AllowDestructive = allowDestructive,
            AllowDataLoss = allowDataLoss,
            Operations = report.Operations,
            Alerts = report.Alerts,
            DataLoss = dataLoss,
            Collation = collation,
        };
        return (section, gates);
    }

    public static Dictionary<string, string> Artifacts() =>
        new(StringComparer.Ordinal) { ["deployReport"] = ReportFile, ["script"] = ScriptFile };
}
