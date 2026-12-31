// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Axiotypic.Processes;
using Microsoft.Data.SqlClient;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// Reports on, publishes and checks SQL Server DACPACs. Each completed run returns a verdict and tries to save it
/// as <c>verdict.json</c> in its output directory.
/// </summary>
/// <remarks>
/// The deployer checks the request and honors prior cancellation before a run changes any files. Use a separate
/// output directory for each run. A cancellation before the start leaves the previous run's files in place.
/// Once a run starts, a refusal or failure appears in its verdict. A report or upgrade check can throw on
/// cancellation or if its verdict cannot be saved. A publish returns its verdict in either case.
/// </remarks>
public sealed class SqlDeployer
{
    private readonly SqlDeploymentSettings _settings;
    private readonly TextWriter _log;
    private readonly SqlPackage _sqlPackage;

    /// <summary>Initializes a deployer with the default settings and no log.</summary>
    public SqlDeployer()
        : this(new SqlDeploymentSettings())
    {
    }

    /// <summary>Initializes a deployer.</summary>
    /// <param name="settings">The project's settings. The deployer copies all collections before validating them.</param>
    /// <param name="log">
    /// Where to write progress and sqlpackage's output, with credentials removed. Nowhere by default. If it throws,
    /// nothing more is written to it and the work goes on.
    /// </param>
    /// <exception cref="SqlDeploymentException">The settings are not valid.</exception>
    public SqlDeployer(SqlDeploymentSettings settings, TextWriter? log = null)
        : this(settings, log, new ProcessRunner())
    {
    }

    internal SqlDeployer(SqlDeploymentSettings settings, TextWriter? log, IProcessRunner runner)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings.ValidatedCopy();
        _log = BestEffortWriter.Over(log);
        _sqlPackage = new SqlPackage(_settings.SqlPackage, _log, runner);
    }

    /// <summary>
    /// Reports what a publish would do to a database, and whether the gates would let it. It only reads the database.
    /// </summary>
    /// <param name="request">The report to make.</param>
    /// <param name="cancellationToken">Cancels the report.</param>
    /// <exception cref="ArgumentException">The request is invalid. Supply exactly one DACPAC path or release.</exception>
    /// <exception cref="SqlDeploymentException">The settings exclude the requested environment.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the report.</exception>
    public Task<DeploymentVerdict> ReportAsync(ReportRequest request, CancellationToken cancellationToken = default)
    {
        request = DeploymentRequest.Validate(request, nameof(request));
        _ = PublishProfile.Find(_settings, request.Environment);
        return RunReportAsync(request, cancellationToken);
    }

    private async Task<DeploymentVerdict> RunReportAsync(ReportRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var output = request.OutputDirectory;
        var verdict = NewVerdict("report", request.DatabaseId, request.Environment, new VerdictTarget(request.Target.Server, request.Target.DatabaseName));
        try
        {
            ClearOutput(output, DeploymentGates.ScriptFile, DeploymentGates.ReportFile);
            verdict = verdict with { SqlPackageVersion = await _sqlPackage.GetVersionAsync(cancellationToken).ConfigureAwait(false) };
            verdict = await InScratchAsync(scratch => ReportAsync(verdict, request, output, scratch, cancellationToken)).ConfigureAwait(false);
        }
        catch (Exception exception) when (IsFailure(cancellationToken))
        {
            verdict = verdict with { Outcome = DeploymentOutcome.Failed, Failure = await DescribeAsync(exception, request.Target.Redact).ConfigureAwait(false) };
        }

        await verdict.WriteAsync(output).ConfigureAwait(false);
        return verdict;
    }

    /// <summary>
    /// Publishes a reviewed release, confirms that the database matches it and records it in the journal. Cancellation
    /// during the checks or the publish returns a failed verdict that says how far it got. The verdict is returned
    /// even if it cannot be saved. In that case <see cref="DeploymentVerdict.VerdictWriteError"/> says why.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Read the verdict's <see cref="DeploymentVerdict.Outcome"/>, then the <see cref="PublishSection.Phase"/> of its
    /// <see cref="DeploymentVerdict.Publish"/> section. With no section, or in <see cref="PublishPhase.Checking"/>, the
    /// publish has not changed the database. In <see cref="PublishPhase.Publishing"/>, the database can hold part of the
    /// change. In a later phase, sqlpackage has finished, and <see cref="DeploymentVerdict.Failure"/> says what is left to do.
    /// </para>
    /// <para>
    /// Canceling a publish does not undo the changes that it has already made. If sqlpackage could have started, check that
    /// it has ended and inspect the database before you publish again.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// DeploymentVerdict verdict = await deployer.PublishAsync(request, cancellationToken);
    /// Console.WriteLine($"Outcome: {verdict.Outcome}. Phase: {verdict.Publish?.Phase.ToString() ?? "none"}.");
    /// if (verdict.Outcome is not DeploymentOutcome.Permitted)
    /// {
    ///     Console.WriteLine(verdict.Publish?.Phase is null or PublishPhase.Checking
    ///         ? "The publish did not change the database."
    ///         : "Inspect the database before you publish again.");
    /// }
    /// </code>
    /// </example>
    /// <param name="request">The publish to make.</param>
    /// <param name="cancellationToken">
    /// Cancels the publish. Once sqlpackage has finished, the publish is confirmed and recorded regardless.
    /// </param>
    /// <exception cref="ArgumentException">The request is invalid.</exception>
    /// <exception cref="SqlDeploymentException">The settings exclude the environment or the output directory is the reviewed one.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled before the publish started.</exception>
    public Task<DeploymentVerdict> PublishAsync(PublishRequest request, CancellationToken cancellationToken = default)
    {
        request = DeploymentRequest.Validate(request);
        _ = PublishProfile.Find(_settings, request.Environment);
        return RunPublishAsync(request, cancellationToken);
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types",
        Justification = "A publish that stops for any reason must say how far it got, because that decides how to recover.")]
    private async Task<DeploymentVerdict> RunPublishAsync(PublishRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var output = request.OutputDirectory;
        if (SameDirectory(output, request.ReviewedDirectory))
        {
            throw new SqlDeploymentException($"{output} is the reviewed report's directory. Publish to another, or the publish would replace the report.");
        }

        var verdict = NewVerdict("publish", request.DatabaseId, request.Environment, new VerdictTarget(request.Target.Server, request.Target.DatabaseName));
        var operation = new PublishOperation(_settings, _sqlPackage, request, output, exception => DescribeAsync(exception, request.Target.Redact));
        string? failure = null;
        try
        {
            ClearOutput(output, PublishOperation.OutputFiles);
            verdict = verdict with { SqlPackageVersion = await _sqlPackage.GetVersionAsync(cancellationToken).ConfigureAwait(false) };
            _ = await InScratchAsync(async scratch =>
            {
                await operation.RunAsync(verdict, scratch, cancellationToken).ConfigureAwait(false);
                return true;
            }).ConfigureAwait(false);
        }
        catch (ProcessCanceledException exception) when (exception.Result.IsStopIncomplete)
        {
            // The advice on how to recover follows this, and holds only once nothing changes the database.
            failure = $"The publish was canceled. {exception.Message} First check that it has ended.";
        }
        catch (ProcessStopException exception)
        {
            var cause = await DescribeAsync(exception.InnerException!, request.Target.Redact).ConfigureAwait(false);
            failure = $"{cause} {exception.Message} First check that it has ended.";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            failure = "The publish was canceled.";
        }
        catch (Exception exception)
        {
            failure = await DescribeAsync(exception, request.Target.Redact).ConfigureAwait(false);
        }

        verdict = operation.Conclude(verdict, failure);
        try
        {
            await verdict.WriteAsync(output).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The publish may have landed, and only this verdict says so and how to recover.
            verdict = verdict with { VerdictWriteError = $"{DeploymentVerdict.FileName} could not be written: {request.Target.Redact(exception.Message)}" };
        }

        return verdict;
    }

    /// <summary>
    /// Checks that a DACPAC can be published over the release before it, on a throwaway database that it
    /// <b>drops and recreates</b>: the id with the settings' suffix. It leaves the database there afterward.
    /// </summary>
    /// <param name="request">The check to make.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <exception cref="ArgumentException">The request is invalid.</exception>
    /// <exception cref="SqlDeploymentException">The settings exclude the requested environment.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the check.</exception>
    public Task<DeploymentVerdict> CheckUpgradeAsync(UpgradeCheckRequest request, CancellationToken cancellationToken = default)
    {
        request = DeploymentRequest.Validate(request, _settings.UpgradeCheck.DatabaseSuffix);
        _ = PublishProfile.Find(_settings, request.Environment);
        return RunUpgradeCheckAsync(request, cancellationToken);
    }

    private async Task<DeploymentVerdict> RunUpgradeCheckAsync(UpgradeCheckRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var output = request.OutputDirectory;
        var target = new SqlServerTarget(request.Server, request.DatabaseId + _settings.UpgradeCheck.DatabaseSuffix, request.SignIn);
        var verdict = NewVerdict("upgrade-check", request.DatabaseId, request.Environment, new VerdictTarget(target.Server, target.DatabaseName));
        try
        {
            ClearOutput(output, UpgradeCheck.OutputFiles);
            verdict = verdict with { SqlPackageVersion = await _sqlPackage.GetVersionAsync(cancellationToken).ConfigureAwait(false) };
            verdict = await InScratchAsync(async scratch =>
            {
                var check = new UpgradeCheck(
                    _settings, _sqlPackage, _log, request, target, output,
                    await PublishProfile.ForPublishAsync(_settings, request.Environment, scratch, cancellationToken).ConfigureAwait(false),
                    await PublishProfile.ForReportAsync(_settings, request.Environment, scratch, cancellationToken).ConfigureAwait(false),
                    scratch);
                return await check.RunAsync(verdict, exception => DescribeAsync(exception, target.Redact), cancellationToken).ConfigureAwait(false);
            }).ConfigureAwait(false);
        }
        catch (Exception exception) when (IsFailure(cancellationToken))
        {
            verdict = verdict with { Outcome = DeploymentOutcome.Failed, Failure = await DescribeAsync(exception, target.Redact).ConfigureAwait(false) };
        }

        await verdict.WriteAsync(output).ConfigureAwait(false);
        return verdict;
    }

    /// <summary>
    /// Reads what a database's journals say has been applied to it. It does not compare the database with anything.
    /// </summary>
    /// <param name="target">The database.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="SqlDeploymentException">The database cannot be read.</exception>
    public async Task<DatabaseStatus> GetStatusAsync(SqlServerTarget target, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var (hasReleases, releases) = await new ReleaseJournal(_settings.Journal).ReadAsync(target, cancellationToken).ConfigureAwait(false);
            var (hasSteps, steps) = await new StepJournalReader(_settings.Journal).ReadStatusAsync(target, cancellationToken).ConfigureAwait(false);
            return new DatabaseStatus
            {
                Target = new VerdictTarget(target.Server, target.DatabaseName),
                HasReleaseJournal = hasReleases,
                Releases = releases,
                HasStepJournal = hasSteps,
                Steps = steps,
            };
        }
        catch (SqlException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new SqlDeploymentException(target.Redact(exception.Message));
        }
    }

    private async Task<DeploymentVerdict> ReportAsync(
        DeploymentVerdict verdict, ReportRequest request, string output, string scratch, CancellationToken cancellationToken)
    {
        IReadOnlyList<GateResult> releaseGates = [];
        Dacpac dacpac;
        if (request.Release is { } release)
        {
            // A release that may not be published is refused here, before anyone is asked to review it.
            var check = await ReleaseChecks.RunAsync(_settings, request.Target, release, request.DatabaseId, request.Environment, scratch, cancellationToken).ConfigureAwait(false);
            verdict = verdict with { Release = check.Section, Gates = check.Gates };
            if (check.Dacpac is not { } checkedDacpac || check.Refused)
            {
                return verdict with { Outcome = DeploymentOutcome.Refused };
            }

            (dacpac, releaseGates) = (checkedDacpac, check.Gates);
        }
        else
        {
            // sqlpackage reads the copy, so a build that replaces the file meanwhile changes nothing here.
            dacpac = await Dacpac.OpenAsync(request.DacpacPath!, cancellationToken, copyTo: Path.Combine(scratch, "dacpac")).ConfigureAwait(false);
            if (OnceOnlySteps.Problem(dacpac, _settings.Journal) is { } problem)
            {
                throw new SqlDeploymentException(problem);
            }
        }

        var profile = await PublishProfile.ForPublishAsync(_settings, request.Environment, scratch, cancellationToken).ConfigureAwait(false);
        var result = await DeploymentGates.RunAsync(
            _settings, _sqlPackage, dacpac, request.Target, profile, request.AllowDestructive, request.AllowDataLoss, output, cancellationToken).ConfigureAwait(false);
        return verdict with
        {
            Outcome = DeploymentVerdict.OutcomeOf(result.Gates),
            Gates = [.. releaseGates, .. result.Gates],
            Artifacts = DeploymentGates.Artifacts(),
            Report = result.Report,
        };
    }

    private static DeploymentVerdict NewVerdict(string command, string database, string environment, VerdictTarget target) => new()
    {
        Command = command,
        Outcome = DeploymentOutcome.Failed,
        DatabaseId = database,
        Environment = environment,
        Target = target,
    };

    // Creates the output directory, and deletes what an earlier run of the same command left in it. Otherwise a run that is
    // canceled part-way leaves its script beside a verdict on another. Files of other commands stay, and so does the
    // statement of a publish that landed and was not recorded, under another name.
    private static void ClearOutput(string output, params IReadOnlyList<string> files)
    {
        _ = Directory.CreateDirectory(output);
        if (files.Contains(PublishOperation.JournalFile))
        {
            PublishOperation.KeepUnrecorded(output);
        }

        foreach (var file in (string[])[DeploymentVerdict.FileName, .. files])
        {
            File.Delete(Path.Combine(output, file));
        }
    }

    private static async Task<T> InScratchAsync<T>(Func<string, Task<T>> work)
    {
        var scratch = Directory.CreateTempSubdirectory("axiotypic-sql-");
        try
        {
            return await work(scratch.FullName).ConfigureAwait(false);
        }
        finally
        {
            _ = TemporaryFiles.TryDelete(scratch);
        }
    }

    // What the caller did not cancel is a failure, even as an OperationCanceledException, which a timeout throws too.
    private static bool IsFailure(CancellationToken cancellationToken) => !cancellationToken.IsCancellationRequested;

    // Messages that are known to be fit to keep are kept. Any other is named by its type, because it can quote what it
    // failed to read, and the whole of it goes to the log.
    private async Task<string> DescribeAsync(Exception exception, Func<string, string> redact)
    {
        if (exception is SqlDeploymentException or SqlException or IOException or UnauthorizedAccessException)
        {
            return redact(exception.Message);
        }

        await _log.WriteLineAsync(redact(exception.ToString())).ConfigureAwait(false);
        return exception is OperationCanceledException
            ? "The work was canceled, but not by the caller. A timeout does this, such as one that signing in meets. The log has the details."
            : $"Unexpected {exception.GetType().Name}. The log has the details.";
    }

    private static bool SameDirectory(string output, string reviewed)
    {
        if (string.Equals(Path.TrimEndingDirectorySeparator(output), Path.TrimEndingDirectorySeparator(reviewed), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Directory.Exists would also return false on access errors, leaving the review unprotected.
        try
        {
            _ = File.GetAttributes(output);
            _ = File.GetAttributes(reviewed);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }

        // Full paths can still coincide through a link in any parent, a mount or another spelling of a name.
        // Check what the file system sees. Only the output directory needs to allow writes.
        var name = Path.GetRandomFileName();
        var path = Path.Combine(output, name);
        using var probe = File.OpenHandle(path, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete, FileOptions.DeleteOnClose);
        _ = File.GetAttributes(path);
        try
        {
            _ = File.GetAttributes(Path.Combine(reviewed, name));
            return true;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
    }
}
