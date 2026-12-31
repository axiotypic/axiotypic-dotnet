// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// One publish. Nothing is written to the database until every check has passed. It keeps what it has found and how far
/// it has got as it goes, so that a verdict can be made of a publish that failed or was canceled.
/// </summary>
internal sealed class PublishOperation(
    SqlDeploymentSettings settings, SqlPackage sqlPackage, PublishRequest request, string output, Func<Exception, Task<string>> describe)
{
    private const string PublishLogFile = "publish.log";
    private const string ConfirmReportFile = "confirm-report.xml";
    public const string JournalFile = "journal-row.sql";

    /// <summary>What a publish writes, beside its verdict.</summary>
    public static readonly IReadOnlyList<string> OutputFiles = [JournalFile, PublishLogFile, ConfirmReportFile, DeploymentGates.ScriptFile, DeploymentGates.ReportFile];

    private readonly List<GateResult> _gates = [];
    private readonly Dictionary<string, string> _artifacts = new(StringComparer.Ordinal);
    private ReleaseSection? _release;
    private ReportSection? _report;
    private PublishSection? _publish;
    // What to add to the failure of a publish that ended before its skipped steps could be recorded.
    private string _unrecorded = "";

    /// <summary>
    /// Renames the statement that an earlier publish left in the directory, unless its verdict says that the publish was
    /// recorded. That statement can be the only way to record it, or a step that it skipped.
    /// </summary>
    public static void KeepUnrecorded(string output)
    {
        var statement = new FileInfo(Path.Combine(output, JournalFile));
        if (!statement.Exists || IsRecorded(Path.Combine(output, DeploymentVerdict.FileName)))
        {
            return;
        }

        statement.MoveTo(Path.Combine(output, $"{Path.GetFileNameWithoutExtension(JournalFile)}-{statement.LastWriteTimeUtc:yyyyMMddHHmmssfff}.sql"), overwrite: false);
    }

    private static bool IsRecorded(string verdict)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(verdict));
            return document.RootElement.GetProperty("publish").GetProperty("phase").GetString() == "recorded";
        }
        catch (Exception exception) when (exception is IOException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return false;
        }
    }

    private bool Refused => _gates.Any(gate => gate.Outcome is GateOutcome.Refused);

    /// <summary>The verdict as things stand: failed when there is a <paramref name="failure"/>, and otherwise as the gates say.</summary>
    public DeploymentVerdict Conclude(DeploymentVerdict verdict, string? failure) => verdict with
    {
        Outcome = failure is null ? DeploymentVerdict.OutcomeOf(_gates) : DeploymentOutcome.Failed,
        Gates = _gates,
        Failure = failure is null ? null : failure + _unrecorded + Recovery(),
        Artifacts = _artifacts.Where(artifact => File.Exists(Path.Combine(output, artifact.Value))).ToDictionary(StringComparer.Ordinal),
        Release = _release,
        Report = _report,
        Publish = _publish,
    };

    public async Task RunAsync(DeploymentVerdict verdict, string scratch, CancellationToken cancellationToken)
    {
        var target = request.Target;

        // The report made these checks before the review. A review can take hours, and another release may have been
        // published in that time.
        var check = await ReleaseChecks.RunAsync(settings, target, request.Release, request.DatabaseId, request.Environment, scratch, cancellationToken).ConfigureAwait(false);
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
        await CompareWithReviewedAsync(dacpac, profile, reviewed, cancellationToken).ConfigureAwait(false);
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
        catch (Exception exception)
        {
            _unrecorded = await RecordAfterFailureAsync(skipped, exception).ConfigureAwait(false);
            throw;
        }

        // Before anything else can fail or write a row.
        var unrecorded = await TryRecordAsync(skipped).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            throw new SqlDeploymentException($"sqlpackage /Action:Publish failed: {SqlPackage.Explain(result.Output)}{unrecorded}");
        }

        var journal = new ReleaseJournal(settings.Journal);
        var applied = new AppliedRelease(check.Section.Repository, check.Section.Tag, check.Section.Commit, dacpac.Sha256, DateTimeOffset.UtcNow, request.RunUrl);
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

        // A step whose transaction was still open when sqlpackage disconnected is rolled back without an error.
        var lost = await FindUnjournaledAsync(dacpac).ConfigureAwait(false);
        if (lost.Count > 0)
        {
            Advance(PublishPhase.Mismatched);
            throw new SqlDeploymentException(
                $"sqlpackage said the publish succeeded, but {settings.Journal.Steps} has no row for {string.Join(", ", lost)}. The change that each makes may have been rolled back, " +
                "and the next publish runs it again.");
        }

        Advance(PublishPhase.Journaling);
        await journal.InsertAsync(target, applied, CancellationToken.None).ConfigureAwait(false);
        Advance(PublishPhase.Recorded);
        _publish = _publish with { Applied = applied };
    }

    // The steps of the DACPAC that the publish neither found nor left in the journal.
    private async Task<IReadOnlyList<string>> FindUnjournaledAsync(Dacpac dacpac)
    {
        var steps = OnceOnlySteps.InDacpac(dacpac);
        if (steps.Count is 0)
        {
            return [];
        }

        var connection = await request.Target.OpenConnectionAsync(CancellationToken.None).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            var journaled = await new StepJournalReader(settings.Journal).ReadAsync(connection, CancellationToken.None).ConfigureAwait(false);
            return [.. steps.Select(step => step.Id).Where(id => !journaled.Rows.ContainsKey(id))];
        }
    }

    // While sqlpackage may still be running, it can yet create the journal. The statement does nothing before that, and gives
    // no error, so the steps would look recorded.
    internal async Task<string> RecordAfterFailureAsync(SkippedSteps skipped, Exception failure) =>
        !SqlPackage.MayStillRun(failure) ? await TryRecordAsync(skipped).ConfigureAwait(false)
        : skipped.InsertStatements() is { Length: > 0 } statement
            ? $" The pre-deployment steps that the publish skipped are not recorded yet. Once it has ended, and before anything writes to the database, run this on it: {statement}"
        : "";

    // A publish that failed can have created the journal, and its other scripts can have written rows. So the steps that it
    // skipped are recorded all the same. Returns what to add to the failure when they could not be, whatever the reason:
    // signing in runs the caller's own code, which can throw anything.
    [SuppressMessage("Design", "CA1031:Do not catch general exception types",
        Justification = "A step that is not recorded runs again, so any failure to record one has to be reported.")]
    internal async Task<string> TryRecordAsync(SkippedSteps skipped)
    {
        try
        {
            await skipped.RecordAsync(request.Target, CancellationToken.None).ConfigureAwait(false);
            return "";
        }
        catch (Exception exception)
        {
            return $" The pre-deployment steps that the publish skipped could not be recorded ({await describe(exception).ConfigureAwait(false)}). Before anything writes to the database, run this on it: {skipped.InsertStatements()}";
        }
    }

    // Runs the report's own gates again, and compares the script with the one that was read.
    private async Task CompareWithReviewedAsync(Dacpac dacpac, PublishProfile profile, ReviewedReport reviewed, CancellationToken cancellationToken)
    {
        var result = await DeploymentGates.RunAsync(
            settings, sqlPackage, dacpac, request.Target, profile, request.AllowDestructive, request.AllowDataLoss, output, cancellationToken,
            useSingleFileOutput: !reviewed.UsesDeployScriptPath).ConfigureAwait(false);
        _report = result.Report;
        _gates.AddRange(result.Gates);
        foreach (var (key, file) in DeploymentGates.Artifacts())
        {
            _artifacts[key] = file;
        }

        var comparison = PublishScripts.Compare(reviewed.Script, result.Script);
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
