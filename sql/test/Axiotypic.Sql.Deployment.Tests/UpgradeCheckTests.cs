// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>What an upgrade check passes and refuses, on databases that it creates.</summary>
public sealed class UpgradeCheckTests(SqlProjects projects)
{
    [SqlServerFact]
    public async Task An_additive_change_passes_with_a_row_in_the_table_it_changes()
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        var verdict = await deployment.CheckUpgradeAsync("Base", "Additive");

        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        var check = verdict.UpgradeCheck!;
        Assert.Equal(UpgradeVariant.Upgrade, check.Variant);
        Assert.Equal(["read", "previous", "report", "seed", "publish", "steps", "convergence", "repeat"], check.Stages.Select(stage => stage.Name));
        Assert.Equal(("[dbo].[widget]", SeedOutcome.Seeded), Assert.Single(check.SeedingResults) is var table ? (table.Table, table.Outcome) : default);
        Assert.Equal(1, await deployment.Database.ScalarAsync("select count(*) from dbo.widget"));
    }

    [SqlServerFact]
    public async Task A_new_database_is_installed_and_published_again()
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        var verdict = await deployment.CheckUpgradeAsync(null, "PostSeeds");

        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        Assert.Equal(UpgradeVariant.New, verdict.UpgradeCheck!.Variant);
        Assert.Equal(["read", "install", "steps", "convergence", "repeat"], verdict.UpgradeCheck.Stages.Select(stage => stage.Name));
        Assert.Equal(1, await deployment.Database.ScalarAsync("select count(*) from dbo.widget"));
    }

    [SqlServerFact]
    public async Task A_new_step_runs_once_between_its_fixtures()
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        var verdict = await deployment.CheckUpgradeAsync("Base", "PostStep");

        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        Assert.Equal([new CheckedStep(SqlProjects.PostStepId, StepSide.Post, StepPlanKind.New)], verdict.UpgradeCheck!.Steps);
        Assert.Equal("backfilled", await deployment.Database.ScalarAsync("select note from dbo.widget where id = 901"));
        Assert.Equal(1, await deployment.Database.ScalarAsync("select count(*) from deploy.applied_step"));
    }

    [SqlServerFact]
    public async Task A_step_without_its_fixtures_is_checked_and_noted()
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        var verdict = await deployment.CheckUpgradeAsync("Base", "PostStep", fixtures: false);

        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        Assert.Contains(verdict.UpgradeCheck!.Notes, note => note.Contains(SqlProjects.PostStepId, StringComparison.Ordinal));
    }

    [SqlServerFact]
    public async Task A_step_that_does_not_journal_is_refused()
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        var message = (await deployment.CheckUpgradeAsync("Base", "PostStepDoesNotJournal")).AssertStoppedAt("steps");

        Assert.Contains(SqlProjects.PostStepId, message, StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task A_column_made_not_null_passes_after_a_backfill()
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        var verdict = await deployment.CheckUpgradeAsync("Base", "PreStepBackfillsNoteNotNull");

        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        Assert.Equal(DataLossKind.NullabilityChange, Assert.Single(verdict.Report!.DataLoss).Classification);
        Assert.Equal([new CheckedStep(SqlProjects.PreStepId, StepSide.Pre, StepPlanKind.New)], verdict.UpgradeCheck!.Steps);
        Assert.Equal(0, await deployment.Database.ScalarAsync("select count(*) from dbo.widget where note is null"));
    }

    [SqlServerFact]
    public async Task A_pre_step_that_the_previous_release_carries_is_journaled_once()
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        var verdict = await deployment.CheckUpgradeAsync("PreStepBackfillsNoteNotNull", "PreStepBackfillsNoteNotNull");

        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        Assert.Equal([new CheckedStep(SqlProjects.PreStepId, StepSide.Pre, StepPlanKind.Journaled)], verdict.UpgradeCheck!.Steps);
        Assert.Equal(1, await deployment.Database.ScalarAsync("select count(*) from deploy.applied_step where side = 'pre'"));
    }

    [SqlServerFact]
    public async Task A_new_database_journals_a_pre_step_that_it_skipped()
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        var verdict = await deployment.CheckUpgradeAsync(null, "PreStep");

        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        Assert.Equal([new CheckedStep(SqlProjects.PreStepId, StepSide.Pre, StepPlanKind.Carried)], verdict.UpgradeCheck!.Steps);
        Assert.Equal(1, await deployment.Database.ScalarAsync("select count(*) from deploy.applied_step where side = 'pre'"));
    }

    [SqlServerFact]
    public async Task A_pre_step_that_the_previous_release_has_no_journal_for_is_refused()
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        var message = (await deployment.CheckUpgradeAsync("WithoutJournal", "PreStep")).AssertStoppedAt("seed");

        Assert.Contains("Publish a release that adds the journal first", message, StringComparison.Ordinal);
    }

    [SqlServerTheory]
    [InlineData("PostStepAndJournalRowRewritten", "changed the dacpac_version")]
    [InlineData("PostStepAndJournalRowRemoved", "changed the applied_at")]
    public async Task A_release_that_rewrites_an_earlier_journal_row_is_refused(string project, string expected)
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        var message = (await deployment.CheckUpgradeAsync("PostStep", project)).AssertStoppedAt("steps");

        Assert.Contains($"{expected} of step {SqlProjects.PostStepId}", message, StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task The_gates_use_the_same_profile_as_the_publish()
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);
        using var directory = new TestDirectory();
        var profile = await directory.WriteAsync("test.publish.xml", """
            <Project ToolsVersion="Current" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
              <PropertyGroup><DropObjectsNotInSource>False</DropObjectsNotInSource></PropertyGroup>
            </Project>
            """);
        deployment.Settings = new SqlDeploymentSettings
        {
            Environments = new Dictionary<string, EnvironmentSettings> { ["test"] = new() { PublishProfile = profile } },
        };
        await using var log = new ReactingWriter("/Action:Publish", () => File.Delete(profile));
        deployment.LogTo = log;

        var verdict = await deployment.CheckUpgradeAsync("Base", "Additive");

        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        Assert.True(log.Reacted);
        Assert.Equal("test", verdict.Report!.Profile);
    }

    [SqlServerFact]
    public async Task DACPACs_that_are_replaced_during_a_check_do_not_change_what_is_checked()
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);
        using var directory = new TestDirectory();
        var previous = Path.Combine(directory.FullName, "previous.dacpac");
        var candidate = Path.Combine(directory.FullName, "candidate.dacpac");
        File.Copy(projects["Base"], previous);
        File.Copy(projects["Additive"], candidate);
        // The log first says that sqlpackage publishes once both have been read.
        await using var log = new ReactingWriter("/Action:Publish", () =>
        {
            File.Copy(projects["NoteDropped"], previous, overwrite: true);
            File.Copy(projects["NoteDropped"], candidate, overwrite: true);
        });
        deployment.LogTo = log;

        var verdict = await deployment.CheckUpgradeAsync(previous, candidate, stepDirectory: null);

        Assert.True(log.Reacted);
        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        Assert.IsType<short>(await deployment.Database.ScalarAsync("select col_length('dbo.widget', 'added')"));
    }

    [SqlServerFact]
    public async Task A_new_constraint_that_only_the_generated_row_breaks_passes_with_the_table_empty()
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        var verdict = await deployment.CheckUpgradeAsync("Base", "IdCheckAdded");

        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        var table = Assert.Single(verdict.UpgradeCheck!.SeedingResults);
        Assert.Equal(SeedOutcome.Unseeded, table.Outcome);
        Assert.Contains("ck_widget_id", table.Message, StringComparison.Ordinal);
        Assert.Contains(verdict.UpgradeCheck.Notes, note => note.Contains("[dbo].[widget]", StringComparison.Ordinal));
    }

    [SqlServerFact]
    public async Task A_check_that_compares_with_numbers_too_large_to_hold_is_still_seeded()
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        var verdict = await deployment.CheckUpgradeAsync("HugeNumbersInChecks", "HugeNumbersInChecksAndColumnAdded");

        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        Assert.Equal(SeedOutcome.Seeded, Assert.Single(verdict.UpgradeCheck!.SeedingResults).Outcome);
    }

    [SqlServerFact]
    public async Task A_fixed_length_column_is_seeded_with_a_value_that_its_check_names()
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        var verdict = await deployment.CheckUpgradeAsync("Coded", "CodedAndColumnAdded");

        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        Assert.Equal(SeedOutcome.Seeded, Assert.Single(verdict.UpgradeCheck!.SeedingResults).Outcome);
    }

    [SqlServerFact]
    public async Task A_new_reference_to_the_same_table_that_only_the_generated_row_breaks_passes_with_the_table_empty()
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        var verdict = await deployment.CheckUpgradeAsync("Parent", "ParentReferenced");

        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        var table = Assert.Single(verdict.UpgradeCheck!.SeedingResults);
        Assert.Equal(SeedOutcome.Unseeded, table.Outcome);
        Assert.Contains("fk_widget_parent", table.Message, StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task A_backfill_is_enough_beside_a_new_type_that_sqlpackage_does_not_block()
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        var verdict = await deployment.CheckUpgradeAsync("Priced", "PricedByDateAndNoteNotNull");

        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        Assert.Equal([DataLossKind.TypeChange, DataLossKind.NullabilityChange], verdict.Report!.DataLoss.Select(issue => issue.Classification));
    }

    [SqlServerFact]
    public async Task A_new_constraint_that_a_real_row_breaks_is_refused()
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        var verdict = await deployment.CheckUpgradeAsync("PostSeeds", "NameCheckAdded");

        Assert.Contains("ck_widget_name", verdict.AssertStoppedAt("publish"), StringComparison.Ordinal);
        Assert.Equal(SeedOutcome.Populated, Assert.Single(verdict.UpgradeCheck!.SeedingResults).Outcome);
    }

    [SqlServerTheory]
    [InlineData("Base", "NoteCheckBrokenByPost")]
    [InlineData("NoteCheck", "NoteCheckBrokenByPost")]
    [InlineData("NoteCheck", "NoteCheckBrokenByStep")]
    public async Task A_statement_that_breaks_a_constraint_over_the_generated_row_is_refused(string previous, string project)
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        var verdict = await deployment.CheckUpgradeAsync(previous, project, fixtures: false);

        Assert.Contains("ck_widget_note", verdict.AssertStoppedAt("publish"), StringComparison.Ordinal);
        Assert.Equal(SeedOutcome.Seeded, Assert.Single(verdict.UpgradeCheck!.SeedingResults).Outcome);
        Assert.DoesNotContain("installed again", verdict.UpgradeCheck.Stages.Single(stage => stage.Name is "seed").Message, StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task A_new_constraint_that_still_fails_over_the_empty_table_is_refused()
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        var verdict = await deployment.CheckUpgradeAsync("Base", "IdCheckBrokenByPre");

        Assert.Contains("ck_widget_id", verdict.AssertStoppedAt("publish"), StringComparison.Ordinal);
        Assert.Equal(SeedOutcome.Unseeded, Assert.Single(verdict.UpgradeCheck!.SeedingResults).Outcome);
        Assert.Contains("installed again 1 time", verdict.UpgradeCheck.Stages.Single(stage => stage.Name is "seed").Message, StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task The_previous_release_is_installed_again_at_most_three_times()
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        var verdict = await deployment.CheckUpgradeAsync("FourTables", "FourTablesWithChecks");

        verdict.AssertStoppedAt("publish");
        Assert.Contains("installed again 3 time", verdict.UpgradeCheck!.Stages.Single(stage => stage.Name is "seed").Message, StringComparison.Ordinal);
        Assert.Equal(3, verdict.UpgradeCheck.SeedingResults.Count(table => table.Outcome is SeedOutcome.Unseeded));
    }

    [SqlServerTheory]
    // Nothing allows these, so nothing is published.
    [InlineData("NoteDropped", "report", "[note]")]
    [InlineData("RequiredColumnAdded", "report", "[added]")]
    // An allowance permits these, but they fail over a row.
    [InlineData("Narrowed", "publish", "data loss")]
    [InlineData("NoteNotNull", "publish", "Cannot insert the value NULL into column 'note'")]
    [InlineData("NoteWithDefaultNotNull", "publish", "Cannot insert the value NULL into column 'note'", "NoteWithDefault")]
    // The row is in the table under its old name.
    [InlineData("WidgetRenamedAndNoteNotNull", "publish", "Cannot insert the value NULL into column 'note'")]
    [InlineData("PostFails", "publish", "the post-deployment script fails")]
    [InlineData("PostIsNotRepeatable", "repeat", "[dbo].[color]")]
    public async Task A_change_that_fails_over_rows_is_refused_at_the_stage_that_finds_it(string project, string stage, string expected, string previous = "Base")
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        var message = (await deployment.CheckUpgradeAsync(previous, project)).AssertStoppedAt(stage);

        Assert.True(message.Contains(expected, StringComparison.Ordinal), message);
    }

    [SqlServerTheory]
    [InlineData("Gadget", "Base", "[dbo].[gadget]")]
    [InlineData("Base", "WidgetRenamedWithoutLog", "[dbo].[widget]")]
    public async Task A_table_removed_or_renamed_without_a_record_is_refused(string previous, string project, string expected)
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        Assert.Contains(expected, (await deployment.CheckUpgradeAsync(previous, project)).AssertStoppedAt("convergence"), StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task A_change_to_a_table_that_took_another_ones_name_is_tried_over_its_own_rows()
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        var message = (await deployment.CheckUpgradeAsync("Gadget", "WidgetNameReused")).AssertStoppedAt("publish");

        Assert.Contains("data loss", message, StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task A_renamed_table_with_a_refactor_log_passes()
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        (await deployment.CheckUpgradeAsync("Base", "WidgetRenamed")).AssertOutcome(DeploymentOutcome.Permitted);

        Assert.Equal(DBNull.Value, await deployment.Database.ScalarAsync("select object_id('dbo.widget')"));
    }

    [SqlServerFact]
    public async Task Two_checks_of_one_database_take_turns()
    {
        await using var deployment = Deployment.ForUpgradeCheck(projects);

        var verdicts = await Task.WhenAll(deployment.CheckUpgradeAsync("Base", "Additive"), deployment.CheckUpgradeAsync("Base", "Additive"));

        Assert.All(verdicts, verdict => verdict.AssertOutcome(DeploymentOutcome.Permitted));
    }

    [Theory]
    [InlineData(120, "at most 100")]
    [InlineData(100, "too long")]
    public void A_database_whose_name_would_be_too_long_fails(int length, string expected)
    {
        using var output = new TestDirectory();
        var settings = new SqlDeploymentSettings { UpgradeCheck = new UpgradeCheckSettings { DatabaseSuffix = "-checks-the-upgrade-of-this-one" } };

        var request = new UpgradeCheckRequest
        {
            DatabaseId = new string('a', length),
            Environment = "test",
            Server = "nowhere.invalid",
            SignIn = SqlSignIn.FromAccessToken("token"),
            DacpacPath = "shop.dacpac",
            OutputDirectory = output.FullName,
        };

        var error = Assert.Throws<ArgumentException>("request", () =>
        {
            _ = new SqlDeployer(settings).CheckUpgradeAsync(request, TestContext.Current.CancellationToken);
        });
        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(output.FullName));
    }
}

/// <summary>A writer that does something once, the first time it is given a text.</summary>
internal sealed class ReactingWriter(string text, Action react) : TextWriter
{
    public override Encoding Encoding => Encoding.UTF8;

    /// <summary>Whether it was given the text and did it. A log swallows what a writer throws.</summary>
    public bool Reacted { get; private set; }

    public override void Write(char value)
    {
    }

    public override void Write(char[] buffer, int index, int count) => Write(new string(buffer, index, count));

    public override void Write(string? value)
    {
        if (!Reacted && value?.Contains(text, StringComparison.Ordinal) is true)
        {
            react();
            Reacted = true;
        }
    }

    public override void WriteLine(string? value) => Write(value);
}
