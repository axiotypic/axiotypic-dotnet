// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.Data.SqlClient;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// One publish. Nothing is written to the database until every check has passed. It keeps what it has found and how far
/// it has got as it goes, so that a verdict can be made of a publish that failed or was canceled.
/// </summary>
internal sealed class PublishOperation(SqlDeploymentSettings settings, SqlPackage sqlPackage, PublishRequest request, string output)
{
    private const string PublishLogFile = "publish.log";
    private const string ConfirmReportFile = "confirm-report.xml";
    private const string JournalFile = "journal-row.sql";

    /// <summary>What a publish writes, beside its verdict.</summary>
    public static readonly IReadOnlyList<string> OutputFiles = [JournalFile, PublishLogFile, ConfirmReportFile, DeploymentGates.ScriptFile, DeploymentGates.ReportFile];

    private readonly List<GateResult> _gates = [];
    private readonly Dictionary<string, string> _artifacts = new(StringComparer.Ordinal);
    private ReleaseSection? _release;
    private ReportSection? _report;
    private PublishSection? _publish;

    private bool Refused => _gates.Any(gate => gate.Outcome is GateOutcome.Refused);

    /// <summary>The verdict as things stand: failed when there is a <paramref name="failure"/>, and otherwise as the gates say.</summary>
    public DeploymentVerdict Conclude(DeploymentVerdict verdict, string? failure) => verdict with
    {
        Outcome = failure is null ? DeploymentVerdict.OutcomeOf(_gates) : DeploymentOutcome.Failed,
        Gates = _gates,
        Failure = failure is null ? null : failure + Recovery(),
        Artifacts = _artifacts,
        Release = _release,
        Report = _report,
        Publish = _publish,
    };

    public async Task RunAsync(DeploymentVerdict verdict, string scratch, CancellationToken cancellationToken)
    {
        var target = request.Target;

        // The report made these checks before the review. A review can take hours, and another release may have been
        // published in that time.
        var check = await ReleaseChecks.RunAsync(settings, target, request.Release, request.Database, request.Environment, scratch, cancellationToken).ConfigureAwait(false);
        _gates.AddRange(check.Gates);
        _release = check.Section;
        if (check.Dacpac is not { } dacpac || check.Refused)
        {
            return;
        }

        var profile = await PublishProfile.ForPublishAsync(settings, request.Environment, scratch, cancellationToken).ConfigureAwait(false);
        var overrides = sqlPackage.Overrides(dacpac, request.AllowDataLoss);
        _publish = new PublishSection
        {
            Profile = profile.Name,
            ProfileSha256 = profile.Sha256,
            PropertyOverrides = overrides,
            AllowDestructive = request.AllowDestructive,
            AllowDataLoss = request.AllowDataLoss,
            Phase = PublishPhase.Checking,
        };
        var reviewed = await ReviewedReport.ReadAsync(request.ReviewedDirectory, verdict, check.Section, _publish, cancellationToken).ConfigureAwait(false);
        await CompareWithReviewedAsync(dacpac, reviewed, cancellationToken).ConfigureAwait(false);
        if (Refused)
        {
            return;
        }

        var skipped = await SkippedSteps.FindAsync(settings.Journal, dacpac, target, cancellationToken).ConfigureAwait(false);

        // From here the database may have changed, so each failure says how far the publish got. Nothing after
        // sqlpackage observes cancellation, because a publish that landed must still be recorded.
        Advance(PublishPhase.Publishing);
        _artifacts["publishLog"] = PublishLogFile;
        PublishRunResult result;
        try
        {
            result = await sqlPackage.PublishAsync(dacpac.Path, profile.Path, target, overrides, Path.Combine(output, PublishLogFile), cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            _ = await TryRecordAsync(skipped).ConfigureAwait(false);
            throw;
        }

        // Before anything else can fail or write a row.
        var unrecorded = await TryRecordAsync(skipped).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            throw new SqlDeploymentException($"sqlpackage /Action:Publish failed: {SqlPackage.LastLines(result.Output)}{unrecorded}");
        }

        var journal = new ReleaseJournal(settings.Journal);
        var applied = new AppliedRelease(check.Section.Repository, check.Section.Release, check.Section.Commit, dacpac.Sha256, DateTimeOffset.UtcNow, request.RunUrl);
        Advance(PublishPhase.Recording);
        await File.WriteAllTextAsync(Path.Combine(output, JournalFile), journal.InsertStatement(applied) + skipped.InsertStatements(), CancellationToken.None).ConfigureAwait(false);
        _artifacts["journalRow"] = JournalFile;

        Advance(PublishPhase.Confirming);
        if (unrecorded.Length > 0)
        {
            throw new SqlDeploymentException(unrecorded.TrimStart());
        }

        var confirmPath = Path.Combine(output, ConfirmReportFile);
        await sqlPackage.RunActionAsync("DeployReport", dacpac.Path, profile.Path, target, overrides, confirmPath, CancellationToken.None).ConfigureAwait(false);
        _artifacts["confirmReport"] = ConfirmReportFile;
        var confirm = DeploymentReport.Load(confirmPath, dacpac);
        if (confirm.Operations.Count > 0)
        {
            Advance(PublishPhase.Mismatched);
            throw new SqlDeploymentException(
                $"sqlpackage said the publish succeeded, but a report taken straight after it still has {string.Join(", ", confirm.Operations.Select(operation => operation.Name))}.");
        }

        Advance(PublishPhase.Journaling);
        await journal.InsertAsync(target, applied, CancellationToken.None).ConfigureAwait(false);
        Advance(PublishPhase.Recorded);
        _publish = _publish with { Applied = applied };
    }

    // A publish that failed can have created the journal, and its other scripts can have written rows. So the steps that it
    // skipped are recorded all the same. Returns what to add to the failure when they could not be.
    private async Task<string> TryRecordAsync(SkippedSteps skipped)
    {
        try
        {
            await skipped.RecordAsync(request.Target, CancellationToken.None).ConfigureAwait(false);
            return "";
        }
        catch (Exception exception) when (exception is SqlException or SqlDeploymentException)
        {
            return $" The pre-deployment steps that the publish skipped could not be recorded ({exception.Message}). Before anything writes to the database, run this on it: {skipped.InsertStatements()}";
        }
    }

    // Runs the report's own gates again, and compares the script with the one that was read.
    private async Task CompareWithReviewedAsync(Dacpac dacpac, ReviewedReport reviewed, CancellationToken cancellationToken)
    {
        (_report, var gates) = await DeploymentGates.RunAsync(
            settings, sqlPackage, dacpac, request.Target, request.Environment, request.AllowDestructive, request.AllowDataLoss, output, cancellationToken,
            useSingleFileOutput: !reviewed.UsesDeployScriptPath).ConfigureAwait(false);
        _gates.AddRange(gates);
        foreach (var (key, file) in DeploymentGates.Artifacts())
        {
            _artifacts[key] = file;
        }

        var fresh = await File.ReadAllTextAsync(Path.Combine(output, DeploymentGates.ScriptFile), cancellationToken).ConfigureAwait(false);
        var comparison = PublishScripts.Compare(reviewed.Script, fresh);
        _publish = _publish! with { ReviewedScript = comparison };
        _gates.Add(comparison.Equal
            ? GateResult.Pass("reviewedScript", comparison.RefreshRunsSorted
                ? "The script is the reviewed one, except that some runs of module refreshes are in another order."
                : "")
            : GateResult.Refuse("reviewedScript",
                $"The script a publish would run now is not the one that was reviewed. They first differ at line {comparison.FirstDifference!.Line} of {DeploymentGates.ScriptFile}. " +
                "Take a new report and have that reviewed."));
    }

    private void Advance(PublishPhase phase) => _publish = _publish! with { Phase = phase };

    // What to do next, which depends on how far the publish got.
    private string Recovery() => _publish?.Phase switch
    {
        PublishPhase.Publishing =>
            $" A publish is not one transaction, so the database may hold part of it. Read {PublishLogFile}. Then take a new report of the same release and publish it again.",
        PublishPhase.Recording =>
            $" The publish landed, but {JournalFile} could not be written. Take a report by hand. If it has no operations, add the release's row to {settings.Journal.Releases}.",
        PublishPhase.Confirming =>
            $" The publish landed, but nothing has confirmed it. Take a report by hand. If it has no operations, run {JournalFile} on the database.",
        PublishPhase.Mismatched =>
            $" What landed is not what was approved, so no row was added to {settings.Journal.Releases}. Read {ConfirmReportFile} and {PublishLogFile} before you record anything.",
        PublishPhase.Journaling =>
            $" The publish is confirmed, and only its row in {settings.Journal.Releases} is missing. Check that it is not there, then run {JournalFile} on the database.",
        _ => "",
    };
}
