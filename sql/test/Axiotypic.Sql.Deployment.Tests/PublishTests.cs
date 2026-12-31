// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Processes;
using Microsoft.Data.SqlClient;

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>What a publish does, records and refuses, over a real database.</summary>
public sealed class PublishTests(SqlProjects projects)
{
    [SqlServerFact]
    public async Task A_reviewed_release_is_published_confirmed_and_recorded_with_its_tag_and_hash()
    {
        await using var deployment = await InstalledAsync();
        var release = await deployment.BundleAsync("Additive", "1.2.0");

        var verdict = await deployment.ReportAndPublishAsync(release);

        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        Assert.Equal(["bundle", "release", "collation", "destructive", "dataLoss", "refactorLog", "stepJournal", "reviewedScript"], verdict.Gates.Select(gate => gate.Name));
        Assert.Equal(PublishPhase.Recorded, verdict.Publish!.Phase);
        Assert.Equal(ReleaseOrder.First, verdict.Release!.Prior!.Order);
        Assert.IsType<short>(await deployment.Database.ScalarAsync("select col_length('dbo.widget', 'added')"));

        var status = await deployment.StatusAsync();
        var row = Assert.Single(status.Releases);
        Assert.Equal((Deployment.Repository, "v1.2.0", Deployment.Commit, Deployment.RunUrl), (row.Repository, row.Tag, row.Commit, row.RunUrl));
        Assert.Equal(Hash(projects["Additive"]), row.DacpacSha256);
        Assert.InRange(row.AppliedAt, DateTimeOffset.UtcNow.AddMinutes(-10), DateTimeOffset.UtcNow.AddMinutes(1));
    }

    [SqlServerFact]
    public async Task The_statement_kept_for_recovery_records_the_same_release()
    {
        await using var deployment = await InstalledAsync();
        await deployment.ReportAndPublishAsync(await deployment.BundleAsync("Additive", "1.2.0"));
        var recorded = Assert.Single((await deployment.StatusAsync()).Releases);
        var statement = await File.ReadAllTextAsync(Path.Combine(deployment.Output, "journal-row.sql"), TestContext.Current.CancellationToken);

        await deployment.Database.ExecuteAsync("delete from deploy.applied_schema;");
        await deployment.Database.ExecuteAsync(statement);

        Assert.Equal(recorded, Assert.Single((await deployment.StatusAsync()).Releases));
    }

    [SqlServerFact]
    public async Task A_publish_whose_script_is_not_the_reviewed_one_is_refused_before_it_writes()
    {
        await using var deployment = await InstalledAsync();
        var release = await deployment.BundleAsync("Additive", "1.2.0");
        await deployment.ReportAsync(release);
        // Someone changes the database between the review and the publish.
        await deployment.Database.ExecuteAsync("drop table dbo.widget;");

        var verdict = await deployment.PublishAsync(release);

        var message = verdict.AssertRefusedBy("reviewedScript");
        Assert.Contains("line", message, StringComparison.Ordinal);
        Assert.False(verdict.Publish!.ReviewedScript!.Equal);
        Assert.Equal(PublishPhase.Checking, verdict.Publish.Phase);
        Assert.Equal(DBNull.Value, await deployment.Database.ScalarAsync("select object_id('dbo.widget')"));
        Assert.Empty((await deployment.StatusAsync()).Releases);
    }

    [SqlServerFact]
    public async Task A_report_of_another_request_approves_nothing()
    {
        await using var deployment = await InstalledAsync();
        var release = await deployment.BundleAsync("Additive", "1.2.0");
        await deployment.ReportAsync("Additive");
        var withoutRelease = await deployment.PublishAsync(release);
        await deployment.ReportAsync(release);
        var reviewed = deployment.Output;

        var otherEnvironment = await deployment.PublishAsync(release, environment: "production", reviewed: reviewed);
        var otherAllowance = await deployment.PublishAsync(release, allowDataLoss: true, reviewed: reviewed);
        var otherRelease = await deployment.PublishAsync(await deployment.BundleAsync("Base", "1.3.0"), reviewed: reviewed);

        AssertNotApproved(withoutRelease, "release.release");
        AssertNotApproved(otherEnvironment, "environment");
        AssertNotApproved(otherAllowance, "report.allowDataLoss");
        AssertNotApproved(otherRelease, "report.dacpac.sha256");
        Assert.Empty((await deployment.StatusAsync()).Releases);
        Assert.Equal(DBNull.Value, await deployment.Database.ScalarAsync("select col_length('dbo.widget', 'added')"));
    }

    [SqlServerFact]
    public async Task A_refused_report_approves_nothing()
    {
        await using var deployment = await InstalledAsync("insert into dbo.widget (id, name) values (1, 'a');");
        var release = await deployment.BundleAsync("NoteDropped", "1.2.0");
        (await deployment.ReportAsync(release)).AssertRefusedBy("dataLoss");

        AssertNotApproved(await deployment.PublishAsync(release), "outcome");

        Assert.IsType<short>(await deployment.Database.ScalarAsync("select col_length('dbo.widget', 'note')"));
    }

    [SqlServerFact]
    public async Task An_older_release_is_refused_and_a_retry_and_a_newer_one_are_not()
    {
        await using var deployment = await InstalledAsync();
        var newer = await deployment.BundleAsync("Additive", "1.10.0");
        await deployment.ReportAndPublishAsync(newer);

        var older = (await deployment.ReportAsync(await deployment.BundleAsync("Base", "1.9.0"))).AssertRefusedBy("release");
        var retry = await deployment.ReportAndPublishAsync(newer);
        var next = await deployment.ReportAsync(await deployment.BundleAsync("Additive", "1.11.0"));

        Assert.Contains("v1.9.0", older, StringComparison.Ordinal);
        Assert.Contains("v1.10.0", older, StringComparison.Ordinal);
        retry.AssertOutcome(DeploymentOutcome.Permitted);
        Assert.Equal(ReleaseOrder.Retry, retry.Release!.Prior!.Order);
        Assert.Equal(ReleaseOrder.Newer, next.Release!.Prior!.Order);
        Assert.Equal(2, (await deployment.StatusAsync()).Releases.Count);
    }

    [SqlServerFact]
    public async Task A_release_overtaken_after_its_review_is_refused_at_the_publish()
    {
        await using var deployment = await InstalledAsync();
        var release = await deployment.BundleAsync("Additive", "1.2.0");
        await deployment.ReportAsync(release);
        var reviewed = deployment.Output;
        await deployment.ReportAndPublishAsync(await deployment.BundleAsync("Base", "1.3.0"));

        var verdict = await deployment.PublishAsync(release, reviewed: reviewed);

        verdict.AssertRefusedBy("release");
        Assert.Equal("v1.3.0", Assert.Single((await deployment.StatusAsync()).Releases).Tag);
    }

    [SqlServerFact]
    public async Task The_same_release_from_another_file_is_refused()
    {
        await using var deployment = await InstalledAsync();
        await deployment.ReportAndPublishAsync(await deployment.BundleAsync("Additive", "1.2.0"));

        var message = (await deployment.ReportAsync(await deployment.BundleAsync("Base", "1.2.0"))).AssertRefusedBy("release");

        Assert.Contains(Hash(projects["Additive"]), message, StringComparison.Ordinal);
        Assert.Contains(Hash(projects["Base"]), message, StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task A_bundle_that_is_not_the_requested_release_is_refused_and_nothing_is_read_from_it()
    {
        await using var deployment = await InstalledAsync();
        var release = await deployment.BundleAsync("Additive", "1.2.0");

        var otherTag = await deployment.ReportAsync(release with { Tag = "v1.3.0" });
        var otherRepository = await deployment.ReportAsync(release with { Repository = "example/other" });
        var otherCommit = await deployment.ReportAsync(release with { Commit = new string('a', 40) });
        await File.AppendAllTextAsync(Path.Combine(release.BundleDirectory, $"{deployment.Database.Id}.dacpac"), "x", TestContext.Current.CancellationToken);
        var otherFile = await deployment.ReportAsync(release);

        Assert.Contains("v1.3.0", otherTag.AssertRefusedBy("bundle"), StringComparison.Ordinal);
        Assert.Contains("example/other", otherRepository.AssertRefusedBy("bundle"), StringComparison.Ordinal);
        Assert.Contains(new string('a', 40), otherCommit.AssertRefusedBy("bundle"), StringComparison.Ordinal);
        Assert.Contains(Hash(projects["Additive"]), otherFile.AssertRefusedBy("bundle"), StringComparison.Ordinal);
        Assert.All((DeploymentVerdict[])[otherTag, otherRepository, otherCommit, otherFile], verdict => Assert.Null(verdict.Report));
    }

    [SqlServerFact]
    public async Task A_database_that_moved_to_another_repository_is_refused_until_the_request_says_it_returns()
    {
        await using var deployment = await InstalledAsync();
        await deployment.ReportAndPublishAsync(await deployment.BundleAsync("Base", "3.0.0"));
        var moved = await deployment.ReportAndPublishAsync(await deployment.BundleAsync("Base", "1.0.0", repository: "example/other"));
        var release = await deployment.BundleAsync("Additive", "3.1.0");

        var refused = await deployment.ReportAsync(release);
        var returned = await deployment.ReportAsync(release with { ReturnedFrom = "example/other" });

        Assert.Equal(ReleaseOrder.MovedHere, moved.Release!.Prior!.Order);
        Assert.Contains("example/other", refused.AssertRefusedBy("release"), StringComparison.Ordinal);
        Assert.Equal(ReleaseOrder.MovedBack, returned.Release!.Prior!.Order);
        returned.AssertOutcome(DeploymentOutcome.Permitted);
    }

    [SqlServerTheory]
    [InlineData("WithoutJournal", "Add the journal's tables")]
    [InlineData("JournalWithRequiredColumn", "version")]
    public async Task A_release_that_could_not_record_itself_fails_before_anything_is_written(string project, string expected)
    {
        await using var deployment = await InstalledAsync();

        var verdict = await deployment.ReportAsync(await deployment.BundleAsync(project, "1.2.0"));

        verdict.AssertOutcome(DeploymentOutcome.Failed);
        Assert.Contains(expected, verdict.Failure, StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task A_journal_with_a_column_of_the_projects_own_is_still_written()
    {
        await using var deployment = await Deployment.CreateAsync(projects);
        await deployment.InstallAsync("WithoutJournal");

        // The release creates the journal that then records it.
        (await deployment.ReportAndPublishAsync(await deployment.BundleAsync("JournalWithOptionalColumn", "1.2.0"))).AssertOutcome(DeploymentOutcome.Permitted);

        Assert.Equal("v1.2.0", Assert.Single((await deployment.StatusAsync()).Releases).Tag);
    }

    [SqlServerFact]
    public async Task A_publish_that_fails_says_so_and_records_nothing()
    {
        await using var deployment = await InstalledAsync();

        var verdict = await deployment.ReportAndPublishAsync(await deployment.BundleAsync("PostFails", "1.2.0"));

        verdict.AssertOutcome(DeploymentOutcome.Failed);
        Assert.Equal(PublishPhase.Publishing, verdict.Publish!.Phase);
        Assert.Contains("the post-deployment script fails", verdict.Failure, StringComparison.Ordinal);
        Assert.Contains("publish.log", verdict.Failure, StringComparison.Ordinal);
        Assert.Empty((await deployment.StatusAsync()).Releases);
    }

    [SqlServerFact]
    public async Task A_publish_canceled_during_its_checks_leaves_the_database_as_it_was()
    {
        await using var deployment = await InstalledAsync();
        var release = await deployment.BundleAsync("Additive", "1.2.0");
        (await deployment.ReportAsync(release)).AssertOutcome(DeploymentOutcome.Permitted);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var runner = new ProcessRunner();
        var published = false;
        deployment.Runner = new StandInRunner(async (command, token) =>
        {
            published |= command.Arguments.Contains("/Action:Publish");
            if (!command.Arguments.Contains("/Version"))
            {
                await cancellation.CancelAsync();
            }

            return await runner.RunAsync(command, token);
        });

        var verdict = await deployment.PublishAsync(release, cancellationToken: cancellation.Token);

        verdict.AssertOutcome(DeploymentOutcome.Failed);
        Assert.Equal(PublishPhase.Checking, verdict.Publish!.Phase);
        Assert.Equal("The publish was canceled.", verdict.Failure);
        Assert.False(published);
        Assert.Equal(DBNull.Value, await deployment.Database.ScalarAsync("select col_length('dbo.widget', 'added')"));
    }

    [SqlServerFact]
    public async Task A_publish_canceled_while_sqlpackage_runs_keeps_what_it_had_changed()
    {
        await using var deployment = await InstalledAsync();
        var release = await deployment.BundleAsync("Additive", "1.2.0");
        (await deployment.ReportAsync(release)).AssertOutcome(DeploymentOutcome.Permitted);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var runner = new ProcessRunner();
        deployment.Runner = new StandInRunner(async (command, token) =>
        {
            if (!command.Arguments.Contains("/Action:Publish"))
            {
                return await runner.RunAsync(command, token);
            }

            // It has made one change when it is stopped.
            await deployment.Database.ExecuteAsync("create table dbo.partial (id int not null);");
            await cancellation.CancelAsync();
            throw new ProcessCanceledException(new ProcessTextResult(command.Program, -1, []), token);
        });

        var verdict = await deployment.PublishAsync(release, cancellationToken: cancellation.Token);

        verdict.AssertOutcome(DeploymentOutcome.Failed);
        Assert.Equal(PublishPhase.Publishing, verdict.Publish!.Phase);
        Assert.StartsWith("The publish was canceled. A publish is not one transaction, so the database may hold part of it.", verdict.Failure, StringComparison.Ordinal);
        Assert.IsType<int>(await deployment.Database.ScalarAsync("select object_id('dbo.partial')"));
        Assert.Empty((await deployment.StatusAsync()).Releases);
    }

    [SqlServerFact]
    public async Task A_publish_canceled_once_sqlpackage_has_finished_is_confirmed_and_recorded()
    {
        await using var deployment = await InstalledAsync();
        var release = await deployment.BundleAsync("Additive", "1.2.0");
        (await deployment.ReportAsync(release)).AssertOutcome(DeploymentOutcome.Permitted);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var runner = new ProcessRunner();
        var afterwards = new List<string>();
        deployment.Runner = new StandInRunner(async (command, token) =>
        {
            if (cancellation.IsCancellationRequested)
            {
                afterwards.Add(command.Arguments.Single(argument => argument.StartsWith("/Action:", StringComparison.Ordinal)));
            }

            var result = await runner.RunAsync(command, token);
            if (command.Arguments.Contains("/Action:Publish"))
            {
                await cancellation.CancelAsync();
            }

            return result;
        });

        var verdict = await deployment.PublishAsync(release, cancellationToken: cancellation.Token);

        Assert.True(cancellation.IsCancellationRequested);
        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        Assert.Equal(PublishPhase.Recorded, verdict.Publish!.Phase);
        Assert.Equal(["/Action:DeployReport"], afterwards);
        Assert.Equal("v1.2.0", Assert.Single((await deployment.StatusAsync()).Releases).Tag);
    }

    [SqlServerFact]
    public async Task A_publish_that_lands_and_cannot_be_recorded_says_which_statement_to_run()
    {
        await using var deployment = await InstalledAsync("create trigger deploy.no_rows on deploy.applied_schema after insert as throw 50000, 'no rows today', 1;");

        var verdict = await deployment.ReportAndPublishAsync(await deployment.BundleAsync("Additive", "1.2.0"));

        verdict.AssertOutcome(DeploymentOutcome.Failed);
        Assert.Equal(PublishPhase.Journaling, verdict.Publish!.Phase);
        Assert.Contains("no rows today", verdict.Failure, StringComparison.Ordinal);
        Assert.Contains("journal-row.sql", verdict.Failure, StringComparison.Ordinal);
        Assert.IsType<short>(await deployment.Database.ScalarAsync("select col_length('dbo.widget', 'added')"));
    }

    [SqlServerFact]
    public async Task A_publish_is_recorded_when_its_log_fails_and_its_DACPAC_is_read_only()
    {
        await using var deployment = await InstalledAsync();
        var release = await deployment.BundleAsync("Additive", "1.2.0");
        await deployment.ReportAsync(release);
        var dacpac = new FileInfo(Path.Combine(release.BundleDirectory, $"{deployment.Database.Id}.dacpac")) { IsReadOnly = true };
        await using var log = new FailingWriter("/Action:Publish");
        deployment.LogTo = log;

        var verdict = await deployment.PublishAsync(release);

        dacpac.IsReadOnly = false;
        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        Assert.Equal("v1.2.0", Assert.Single((await deployment.StatusAsync()).Releases).Tag);
        Assert.Equal(1, log.Failures);
        Assert.Contains("Successfully published", await File.ReadAllTextAsync(Path.Combine(deployment.Output, "publish.log"), TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task A_publish_that_lands_is_recorded_and_returned_when_its_verdict_cannot_be_written()
    {
        await using var deployment = await InstalledAsync();
        var release = await deployment.BundleAsync("Additive", "1.2.0");
        await deployment.ReportAsync(release);
        // The log says that sqlpackage publishes, and a directory then takes the file's name.
        await using var log = new ReactingWriter("/Action:Publish", () => Directory.CreateDirectory(Path.Combine(deployment.Output, DeploymentVerdict.FileName)));
        deployment.LogTo = log;

        var verdict = await deployment.PublishAsync(release);

        Assert.True(log.Reacted);
        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        Assert.Equal(PublishPhase.Recorded, verdict.Publish!.Phase);
        Assert.Null(verdict.Failure);
        Assert.StartsWith("verdict.json could not be written", verdict.VerdictWriteError, StringComparison.Ordinal);
        Assert.Equal("v1.2.0", Assert.Single((await deployment.StatusAsync()).Releases).Tag);
    }

    [SqlServerFact]
    public async Task A_step_that_returns_is_refused_before_anything_is_written()
    {
        await using var deployment = await InstalledAsync("insert into dbo.widget (id, name) values (1, 'a');");
        using var directory = new TestDirectory();
        var script = await File.ReadAllTextAsync(Path.Combine(projects.StepDirectory("PostStep"), "post", SqlProjects.PostStepId + ".sql"), TestContext.Current.CancellationToken);
        var dacpac = await DacpacFile.CopyWithAsync(
            projects["PostStep"], directory.FullName, "postdeploy.sql", script.Replace("where note is null;", "where note is null;\n        return;", StringComparison.Ordinal));

        var report = await deployment.ReportAsync(await deployment.BundleFileAsync(dacpac, "1.2.0"));

        report.AssertOutcome(DeploymentOutcome.Failed);
        Assert.Contains($"returns from the step {SqlProjects.PostStepId}", report.Failure, StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task A_step_that_a_publish_does_not_journal_fails_it()
    {
        await using var deployment = await InstalledAsync("insert into dbo.widget (id, name) values (1, 'a');");

        var verdict = await deployment.ReportAndPublishAsync(await deployment.BundleAsync("PostStepDoesNotJournal", "1.2.0"));

        verdict.AssertOutcome(DeploymentOutcome.Failed);
        Assert.Equal(PublishPhase.Mismatched, verdict.Publish!.Phase);
        Assert.Contains($"has no row for {SqlProjects.PostStepId}", verdict.Failure, StringComparison.Ordinal);
        Assert.Empty((await deployment.StatusAsync()).Releases);
    }

    [SqlServerFact]
    public async Task A_step_that_rolls_its_transaction_back_is_not_journaled()
    {
        await using var deployment = await InstalledAsync("insert into dbo.widget (id, name) values (1, 'a');");

        var verdict = await deployment.ReportAndPublishAsync(await deployment.BundleAsync("PostStepRollsBack", "1.2.0"));

        verdict.AssertOutcome(DeploymentOutcome.Failed);
        Assert.Contains("ended the transaction that it runs in", verdict.Failure, StringComparison.Ordinal);
        Assert.Empty((await deployment.StatusAsync()).Steps);
        Assert.Equal(DBNull.Value, await deployment.Database.ScalarAsync("select note from dbo.widget where id = 1"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_sign_in_that_fails_while_skipped_steps_are_recorded_leaves_their_statement(bool canceled)
    {
        using var directory = new TestDirectory();
        var step = new SqlProjectFiles(new SqlDeploymentSettings()).CreateStep(SqlProjects.PreStepId, StepSide.Pre, "print 'filled';");
        var dacpac = await Dacpac.OpenAsync(await DacpacFile.WriteAsync(directory.FullName, "", ("predeploy.sql", step)), TestContext.Current.CancellationToken);
        var settings = new SqlDeploymentSettings();
        var signIn = SqlSignIn.FromAccessTokenProvider(_ => throw (canceled ? new TaskCanceledException() : new HttpRequestException("The identity service is unavailable.")));
        await using var log = new StringWriter();
        var operation = new PublishOperation(
            settings,
            new SqlPackage(settings.SqlPackage, log, new ProcessRunner()),
            new PublishRequest
            {
                DatabaseId = "shop",
                Environment = "test",
                Target = new SqlServerTarget("nowhere.invalid", "shop", signIn),
                Release = new ReleaseRequest { BundleDirectory = directory.FullName, Repository = Deployment.Repository, Tag = "v1.0.0", Commit = Deployment.Commit },
                ReviewedDirectory = directory.FullName,
                OutputDirectory = directory.FullName,
            },
            directory.FullName,
            exception => Task.FromResult(exception.GetType().Name));

        var failure = await operation.TryRecordAsync(SkippedSteps.OnEmptyDatabase(settings.Journal, dacpac));

        Assert.Contains(canceled ? "(TaskCanceledException)" : "(HttpRequestException)", failure, StringComparison.Ordinal);
        Assert.Contains($"insert into {settings.Journal.Steps}", failure, StringComparison.Ordinal);
        Assert.Contains(SqlProjects.PreStepId, failure, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Skipped_steps_are_not_recorded_while_sqlpackage_may_still_run(bool isCanceled)
    {
        using var directory = new TestDirectory();
        var step = new SqlProjectFiles(new SqlDeploymentSettings()).CreateStep(SqlProjects.PreStepId, StepSide.Pre, "print 'filled';");
        var dacpac = await Dacpac.OpenAsync(await DacpacFile.WriteAsync(directory.FullName, "", ("predeploy.sql", step)), TestContext.Current.CancellationToken);
        var settings = new SqlDeploymentSettings();
        var signIns = 0;
        var signIn = SqlSignIn.FromAccessTokenProvider(_ =>
        {
            signIns++;
            throw new HttpRequestException("The identity service is unavailable.");
        });
        var operation = new PublishOperation(
            settings,
            new SqlPackage(settings.SqlPackage, TextWriter.Null, new ProcessRunner()),
            new PublishRequest
            {
                DatabaseId = "shop",
                Environment = "test",
                Target = new SqlServerTarget("nowhere.invalid", "shop", signIn),
                Release = new ReleaseRequest { BundleDirectory = directory.FullName, Repository = Deployment.Repository, Tag = "v1.0.0", Commit = Deployment.Commit },
                ReviewedDirectory = directory.FullName,
                OutputDirectory = directory.FullName,
            },
            directory.FullName,
            exception => Task.FromResult(exception.GetType().Name));
        var result = new ProcessTextResult("sqlpackage", -1, []) { IsStopIncomplete = true };
        Exception stop = isCanceled ? new ProcessCanceledException(result, CancellationToken.None) : new ProcessStopException(result, new IOException());
        var skipped = SkippedSteps.OnEmptyDatabase(settings.Journal, dacpac);

        var unrecorded = await operation.RecordAfterFailureAsync(skipped, stop);

        Assert.Equal(0, signIns);
        Assert.Contains("Once it has ended, and before anything writes to the database, run this on it: ", unrecorded, StringComparison.Ordinal);
        Assert.EndsWith(skipped.InsertStatements(), unrecorded, StringComparison.Ordinal);
        // One that was stopped can be recorded at once.
        await operation.RecordAfterFailureAsync(skipped, new ProcessCanceledException(new ProcessTextResult("sqlpackage", -1, []), CancellationToken.None));
        Assert.Equal(1, signIns);
    }

    [SqlServerFact]
    public async Task A_pre_step_skipped_by_a_publish_that_could_not_be_stopped_is_recorded_once_it_has_ended()
    {
        await using var deployment = await Deployment.CreateAsync(projects);
        using var directory = new TestDirectory();
        var release = await deployment.BundleAsync("PreStep", "1.0.0");
        (await deployment.ReportAsync(release)).AssertOutcome(DeploymentOutcome.Permitted);
        var runner = new ProcessRunner();
        ProcessCommand? publish = null;
        deployment.Runner = new StandInRunner((command, token) =>
        {
            if (!command.Arguments.Contains("/Action:Publish"))
            {
                return runner.RunAsync(command, token);
            }

            // The files that it reads are deleted when the publish returns.
            publish = new ProcessCommand(command.Program, command.Arguments.Select(argument => Keep(argument, "/SourceFile:", "/Profile:", "@")));
            return Task.FromResult(new ProcessTextResult(command.Program, 0, []) { IsStopIncomplete = true });
        });
        string Keep(string argument, params string[] prefixes)
        {
            if (prefixes.FirstOrDefault(prefix => argument.StartsWith(prefix, StringComparison.Ordinal)) is not { } prefix)
            {
                return argument;
            }

            var copy = Path.Combine(directory.FullName, Path.GetFileName(argument[prefix.Length..]));
            File.Copy(argument[prefix.Length..], copy);
            return prefix + copy;
        }

        var verdict = await deployment.PublishAsync(release);
        // It goes on, and creates the journal only now.
        (await runner.RunAsync(publish!, TestContext.Current.CancellationToken)).EnsureSuccess();
        var before = await deployment.StatusAsync();
        var start = verdict.Failure!.IndexOf("if object_id(", StringComparison.Ordinal);
        await deployment.Database.ExecuteAsync(verdict.Failure[start..verdict.Failure.IndexOf(" A publish is not one transaction", StringComparison.Ordinal)]);

        verdict.AssertOutcome(DeploymentOutcome.Failed);
        Assert.Contains("First check that it has ended.", verdict.Failure, StringComparison.Ordinal);
        Assert.Empty(before.Steps);
        Assert.Equal(SqlProjects.PreStepId, Assert.Single((await deployment.StatusAsync()).Steps).Id);
    }

    [SqlServerFact]
    public async Task A_once_only_step_runs_once_across_two_releases()
    {
        await using var deployment = await InstalledAsync("insert into dbo.widget (id, name) values (1, 'a');");
        await deployment.ReportAndPublishAsync(await deployment.BundleAsync("PostStep", "1.2.0"));
        await deployment.Database.ExecuteAsync("insert into dbo.widget (id, name) values (2, 'b');");

        (await deployment.ReportAndPublishAsync(await deployment.BundleAsync("PostStep", "1.3.0"))).AssertOutcome(DeploymentOutcome.Permitted);

        Assert.Equal("backfilled", await deployment.Database.ScalarAsync("select note from dbo.widget where id = 1"));
        Assert.Equal(DBNull.Value, await deployment.Database.ScalarAsync("select note from dbo.widget where id = 2"));
        var status = await deployment.StatusAsync();
        var step = Assert.Single(status.Steps);
        Assert.Equal((SqlProjects.PostStepId, StepSide.Post), (step.Id, step.Side));
        Assert.Equal(["v1.3.0", "v1.2.0"], status.Releases.Select(row => row.Tag));
    }

    [SqlServerFact]
    public async Task A_pre_step_skipped_on_a_new_database_does_not_run_over_the_rows_that_follow()
    {
        await using var deployment = await Deployment.CreateAsync(projects);
        (await deployment.ReportAndPublishAsync(await deployment.BundleAsync("PreStep", "1.0.0"))).AssertOutcome(DeploymentOutcome.Permitted);
        var recorded = Assert.Single((await deployment.StatusAsync()).Steps);
        var statement = await File.ReadAllTextAsync(Path.Combine(deployment.Output, "journal-row.sql"), TestContext.Current.CancellationToken);
        await deployment.Database.ExecuteAsync("insert into dbo.widget (id, name) values (1, 'a');");

        (await deployment.ReportAndPublishAsync(await deployment.BundleAsync("PreStep", "1.1.0"))).AssertOutcome(DeploymentOutcome.Permitted);

        Assert.Equal((SqlProjects.PreStepId, StepSide.Pre), (recorded.Id, recorded.Side));
        Assert.Equal(DBNull.Value, await deployment.Database.ScalarAsync("select note from dbo.widget where id = 1"));
        Assert.Equal(recorded, Assert.Single((await deployment.StatusAsync()).Steps));
        // The file for recovery records it too.
        await deployment.Database.ExecuteAsync("delete from deploy.applied_step;");
        await deployment.Database.ExecuteAsync(statement);
        Assert.Equal(recorded with { AppliedAt = default }, Assert.Single((await deployment.StatusAsync()).Steps) with { AppliedAt = default });
    }

    [SqlServerFact]
    public async Task A_pre_step_is_refused_on_a_database_that_has_rows_and_no_journal()
    {
        await using var deployment = await Deployment.CreateAsync(projects);
        await deployment.InstallAsync("WithoutJournal");
        await deployment.Database.ExecuteAsync("insert into dbo.widget (id, name) values (1, 'a');");

        var message = (await deployment.ReportAsync("PreStep")).AssertRefusedBy("stepJournal");
        // The step refuses too, for a publish that has no report.
        var step = await File.ReadAllTextAsync(projects.PreStep("PreStep"), TestContext.Current.CancellationToken);
        var exception = await Assert.ThrowsAsync<SqlException>(() => deployment.Database.ExecuteAsync(step.Replace("\ngo\n", "\n", StringComparison.Ordinal)));

        Assert.Contains(SqlProjects.PreStepId, message, StringComparison.Ordinal);
        Assert.Contains("Publish a release that adds the journal first", exception.Message, StringComparison.Ordinal);
        Assert.Equal(DBNull.Value, await deployment.Database.ScalarAsync("select note from dbo.widget where id = 1"));
    }

    [SqlServerFact]
    public async Task A_pre_step_skipped_by_a_publish_that_fails_later_is_still_recorded()
    {
        await using var deployment = await Deployment.CreateAsync(projects);

        var verdict = await deployment.ReportAndPublishAsync(await deployment.BundleAsync("PreStepAndPostFails", "1.0.0"));

        verdict.AssertOutcome(DeploymentOutcome.Failed);
        Assert.Contains("the post-deployment script fails", verdict.Failure, StringComparison.Ordinal);
        Assert.Equal(1, await deployment.Database.ScalarAsync("select count(*) from dbo.widget where note is null"));
        Assert.Equal(SqlProjects.PreStepId, Assert.Single((await deployment.StatusAsync()).Steps).Id);
    }

    [SqlServerFact]
    public async Task The_status_of_a_database_without_journals_is_empty()
    {
        await using var deployment = await Deployment.CreateAsync(projects);

        var status = await deployment.StatusAsync();

        Assert.False(status.HasReleaseJournal);
        Assert.False(status.HasStepJournal);
        Assert.Empty(status.Releases);
        Assert.Empty(status.Steps);
    }

    [SqlServerFact]
    public async Task A_publish_cannot_write_over_the_report_it_was_reviewed_from()
    {
        await using var deployment = await Deployment.CreateAsync(projects);
        var request = new PublishRequest
        {
            DatabaseId = deployment.Database.Id,
            Environment = "test",
            Target = deployment.Database.Target,
            Release = await deployment.BundleAsync("Base", "1.0.0"),
            ReviewedDirectory = "reviewed",
            OutputDirectory = "reviewed",
        };

        await Assert.ThrowsAsync<SqlDeploymentException>(() => new SqlDeployer(new SqlDeploymentSettings()).PublishAsync(request, TestContext.Current.CancellationToken));
    }

    [SqlServerFact]
    public async Task Journals_with_other_names_are_declared_written_and_read()
    {
        await using var deployment = await Deployment.CreateAsync(projects);
        var journal = new JournalSettings { Schema = "order", ReleaseTable = "table", StepTable = "group" };
        foreach (var statement in journal.CreateModelScripts().Values)
        {
            await deployment.Database.ExecuteAsync(statement);
        }

        var releases = new ReleaseJournal(journal);
        var applied = new AppliedRelease(Deployment.Repository, "v1.0.0", Deployment.Commit, new string('b', 64), DateTimeOffset.UtcNow, null);
        await releases.InsertAsync(deployment.Database.Target, applied, TestContext.Current.CancellationToken);
        await deployment.Database.ExecuteAsync(releases.InsertStatement(applied with { Tag = "it's v1.0.1" }));
        var step = new SqlProjectFiles(new SqlDeploymentSettings { Journal = journal }).CreateStep("20270104_do_nothing", StepSide.Pre, "print 'nothing';");
        await deployment.Database.ExecuteAsync(step.Replace("$(DacVersion)", "1.0.0.0", StringComparison.Ordinal).Replace("\ngo\n", "\n", StringComparison.Ordinal));
        deployment.Settings = new SqlDeploymentSettings { Journal = journal };

        var status = await deployment.StatusAsync();

        Assert.Equal(["it's v1.0.1", "v1.0.0"], status.Releases.Select(row => row.Tag));
        Assert.Equal(applied, status.Releases[1]);
        Assert.Equal(("20270104_do_nothing", StepSide.Pre, "1.0.0.0"), Assert.Single(status.Steps) is var row ? (row.Id, row.Side, row.DacpacVersion) : default);
        await Assert.ThrowsAsync<SqlException>(() => deployment.Database.ScalarAsync("select 1 from deploy.applied_schema"));
    }

    private static void AssertNotApproved(DeploymentVerdict verdict, string field)
    {
        verdict.AssertOutcome(DeploymentOutcome.Failed);
        Assert.Contains($"{field}: the report says", verdict.Failure, StringComparison.Ordinal);
    }

    private static string Hash(string path) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));

    private async Task<Deployment> InstalledAsync(string? sql = null)
    {
        var deployment = await Deployment.CreateAsync(projects);
        await deployment.InstallAsync("Base");
        if (sql is { })
        {
            await deployment.Database.ExecuteAsync(sql);
        }

        return deployment;
    }
}
