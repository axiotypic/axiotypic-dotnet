// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.Data.SqlClient;

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>What a report permits and refuses, over a real database.</summary>
public sealed class ReportTests(SqlProjects projects)
{
    private const string Row = "insert into dbo.widget (id, name, note) values (1, 'a name that is over twenty characters', 'a note');";

    [SqlServerFact]
    public async Task A_new_column_is_permitted_and_nothing_is_changed()
    {
        await using var deployment = await InstalledAsync();

        var verdict = await deployment.ReportAsync("Additive");

        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        Assert.Equal(["collation", "destructive", "dataLoss", "refactorLog", "stepJournal"], verdict.Gates.Select(gate => gate.Name));
        Assert.Contains("[added]", await File.ReadAllTextAsync(Path.Combine(deployment.Output, verdict.Artifacts["script"]), TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(DBNull.Value, await deployment.Database.ScalarAsync("select col_length('dbo.widget', 'added')"));
    }

    [SqlServerFact]
    public async Task A_table_rebuild_is_refused_unless_it_is_allowed()
    {
        await using var deployment = await InstalledAsync(Row);

        (await deployment.ReportAsync("ColumnInserted")).AssertRefusedBy("destructive");
        (await deployment.ReportAsync("ColumnInserted", allowDestructive: true)).AssertOutcome(DeploymentOutcome.Permitted);
    }

    [SqlServerFact]
    public async Task A_dropped_table_is_refused_even_when_drops_and_data_loss_are_allowed()
    {
        await using var deployment = await Deployment.CreateAsync(projects);
        await deployment.InstallAsync("Gadget");
        await deployment.Database.ExecuteAsync("insert into dbo.gadget (id, label) values (1, 'a');");
        using var directory = new TestDirectory();
        var profile = await directory.WriteAsync(
            "drops.publish.xml",
            """
            <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
              <PropertyGroup><DropObjectsNotInSource>True</DropObjectsNotInSource></PropertyGroup>
            </Project>
            """);
        deployment.Settings = new SqlDeploymentSettings { Environments = new Dictionary<string, EnvironmentSettings> { ["test"] = new() { PublishProfile = profile } } };

        var verdict = await deployment.ReportAsync("Base");

        verdict.AssertOutcome(DeploymentOutcome.Refused);
        Assert.Contains("[dbo].[gadget]", verdict.Gates.Single(gate => gate.Name is "destructive").Message, StringComparison.Ordinal);
        Assert.Equal(DataLossKind.ObjectDrop, Assert.Single(verdict.Report!.DataLoss).Classification);
        (await deployment.ReportAsync("Base", allowDestructive: true, allowDataLoss: true)).AssertRefusedBy("dataLoss");
    }

    [SqlServerFact]
    public async Task The_built_in_profile_keeps_a_table_that_the_model_does_not_have()
    {
        await using var deployment = await Deployment.CreateAsync(projects);
        await deployment.InstallAsync("Gadget");

        var verdict = await deployment.ReportAsync("Base");

        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        Assert.Empty(verdict.Report!.Operations);
    }

    [SqlServerTheory]
    [InlineData("Base", "Narrowed", DataLossKind.TypeChange)]
    [InlineData("UnicodeName", "UnicodeNameNarrowed", DataLossKind.TypeChange)]
    [InlineData("Priced", "PricedByDate", DataLossKind.TypeChange)]
    [InlineData("Priced", "PricedInCents", DataLossKind.TypeChange)]
    [InlineData("Priced", "PricedByDateAndColumnInserted", DataLossKind.TypeChange)]
    [InlineData("Base", "NoteNotNull", DataLossKind.NullabilityChange)]
    [InlineData("Base", "NoteNotNullAndColumnInserted", DataLossKind.NullabilityChange)]
    [InlineData("Base", "NoteRenamedAndNotNull", DataLossKind.NullabilityChange)]
    [InlineData("Base", "WidgetRenamedAndNoteNotNull", DataLossKind.NullabilityChange)]
    [InlineData("Base", "WidgetMovedAndNoteNotNull", DataLossKind.NullabilityChange)]
    [InlineData("Base", "NoteRetired", DataLossKind.ColumnDrop)]
    public async Task Data_loss_that_can_be_intended_needs_an_allowance(string current, string project, DataLossKind kind)
    {
        await using var deployment = await InstalledAsync(Row, current);

        var refused = await deployment.ReportAsync(project, allowDestructive: true);
        var allowed = await deployment.ReportAsync(project, allowDestructive: true, allowDataLoss: true);

        refused.AssertRefusedBy("dataLoss");
        Assert.Equal((kind, true), Assert.Single(refused.Report!.DataLoss) is var issue ? (issue.Classification, issue.CanBeAuthorized) : default);
        allowed.AssertOutcome(DeploymentOutcome.Permitted);
    }

    [SqlServerFact]
    public async Task A_new_type_that_holds_every_value_needs_no_allowance()
    {
        await using var deployment = await InstalledAsync(Row, "Priced");

        var verdict = await deployment.ReportAsync("PricedInMore");

        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        Assert.Empty(verdict.Report!.DataLoss);
    }

    [SqlServerFact]
    public async Task A_change_to_a_function_that_a_table_is_bound_to_is_permitted()
    {
        await using var deployment = await InstalledAsync(Row, "Doubled");

        var verdict = await deployment.ReportAsync("Tripled");

        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        Assert.Contains(verdict.Report!.Operations, operation => operation.Name is "RebindTable");
    }

    [SqlServerFact]
    public async Task A_DACPAC_that_is_replaced_during_a_report_does_not_change_what_is_reported()
    {
        await using var deployment = await InstalledAsync(Row);
        using var directory = new TestDirectory();
        var dacpac = Path.Combine(directory.FullName, "shop.dacpac");
        File.Copy(projects["Additive"], dacpac);
        await using var log = new ReactingWriter("/Action:", () => File.Copy(projects["NoteDropped"], dacpac, overwrite: true));
        deployment.LogTo = log;

        var verdict = await deployment.ReportFileAsync(dacpac);

        Assert.True(log.Reacted);
        verdict.AssertOutcome(DeploymentOutcome.Permitted);
    }

    [SqlServerTheory]
    [InlineData("NoteDropped", DataLossKind.ColumnDrop)]
    [InlineData("NoteRenamedWithoutLog", DataLossKind.ColumnDrop)]
    [InlineData("NonUtf8Type", DataLossKind.NonUtf8TypeChange)]
    [InlineData("NonUtf8Collation", DataLossKind.NonUtf8CollationChange)]
    [InlineData("NameRenamedAndNonUtf8", DataLossKind.NonUtf8CollationChange)]
    [InlineData("WidgetRenamedAndNonUtf8", DataLossKind.NonUtf8CollationChange)]
    public async Task Other_data_loss_is_refused_whatever_is_allowed(string project, DataLossKind kind)
    {
        await using var deployment = await InstalledAsync(Row);

        var verdict = await deployment.ReportAsync(project, allowDestructive: true, allowDataLoss: true);

        verdict.AssertRefusedBy("dataLoss");
        Assert.Equal((kind, false), Assert.Single(verdict.Report!.DataLoss) is var issue ? (issue.Classification, issue.CanBeAuthorized) : default);
    }

    [SqlServerTheory]
    [InlineData("Base", "OtherUtf8Collation")]
    [InlineData("LegacyName", "LegacyNameInTheSameCodePage")]
    [InlineData("LegacyName", "Base")]
    public async Task A_change_of_collation_that_keeps_every_character_is_permitted(string current, string project)
    {
        await using var deployment = await Deployment.CreateAsync(projects);
        await deployment.InstallAsync(current);

        (await deployment.ReportAsync(project)).AssertOutcome(DeploymentOutcome.Permitted);
    }

    [SqlServerFact]
    public async Task A_change_between_two_legacy_code_pages_is_refused_whatever_is_allowed()
    {
        await using var deployment = await Deployment.CreateAsync(projects);
        await deployment.InstallAsync("LegacyName");

        var verdict = await deployment.ReportAsync("LegacyNameInAnotherCodePage", allowDestructive: true, allowDataLoss: true);

        verdict.AssertRefusedBy("dataLoss");
        Assert.Equal(DataLossKind.NonUtf8CollationChange, Assert.Single(verdict.Report!.DataLoss).Classification);
    }

    [SqlServerFact]
    public async Task A_script_with_GO_lines_in_a_comment_is_read_as_sqlpackage_reads_it()
    {
        await using var deployment = await InstalledAsync();

        (await deployment.ReportAsync("GoInAComment")).AssertOutcome(DeploymentOutcome.Permitted);
    }

    [SqlServerTheory]
    [InlineData(SqlServer.Collation)]
    [InlineData("Latin1_General_CI_AS")]
    public async Task A_script_that_does_not_parse_is_never_permitted(string collation)
    {
        await using var deployment = await Deployment.CreateAsync(projects, collation);
        await deployment.InstallAsync("Base");
        using var directory = new TestDirectory();
        // A build checks the syntax of deployment scripts, so the DACPAC is changed after it. sqlpackage ignores a
        // script added to a DACPAC that was built without one.
        var dacpac = await DacpacFile.CopyWithAsync(projects["PostFails"], directory.FullName, "postdeploy.sql", "select from;\ngo\n");

        var verdict = await deployment.ReportFileAsync(dacpac);

        Assert.NotEqual(DeploymentOutcome.Permitted, verdict.Outcome);
        Assert.Contains("does not parse", verdict.Failure + string.Concat(verdict.Gates.Select(gate => gate.Message)), StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task A_password_with_special_characters_reaches_sqlpackage_and_is_not_written()
    {
        await using var deployment = await InstalledAsync();
        Assert.SkipUnless(
            await deployment.Database.ScalarAsync("select value_in_use from sys.configurations where name = 'contained database authentication'") is 1,
            "The server does not allow contained database users.");
        // A user of the database alone, so nothing outside it is made.
        var password = "Aa1! \"Quote\" 'Tick' #\\\\" + Guid.NewGuid().ToString("N") + "\\";
        await deployment.Database.ExecuteAsync($"""
            alter database current set containment = partial;
            create user reviewer with password = N'{password.Replace("'", "''", StringComparison.Ordinal)}';
            alter role db_owner add member reviewer;
            """);
        using var directory = new TestDirectory();
        using var log = new StringWriter();
        var signIn = SqlSignIn.FromConnectionString(new SqlConnectionStringBuilder { UserID = "reviewer", Password = password, TrustServerCertificate = true, Pooling = false }.ConnectionString);

        var verdict = await new SqlDeployer(new SqlDeploymentSettings(), log).ReportAsync(
            new ReportRequest
            {
                DatabaseId = deployment.Database.Id,
                Environment = "test",
                Target = new SqlServerTarget(SqlServer.Name, deployment.Database.Name, signIn),
                DacpacPath = projects["Additive"],
                OutputDirectory = directory.FullName,
            },
            TestContext.Current.CancellationToken);

        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        Assert.DoesNotContain(password, log.ToString(), StringComparison.Ordinal);
        foreach (var file in Directory.EnumerateFiles(directory.FullName))
        {
            Assert.DoesNotContain(password, await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }
    }

    [SqlServerFact]
    public async Task A_step_whose_project_does_not_declare_the_version_fails_before_a_publish_can_start()
    {
        await using var deployment = await InstalledAsync();

        var verdict = await deployment.ReportAsync("PostStepWithoutVersion");

        verdict.AssertOutcome(DeploymentOutcome.Failed);
        Assert.Contains("<SqlCmdVariable Include=\"DacVersion\">", verdict.Failure, StringComparison.Ordinal);
        Assert.Contains(
            await new SqlProjectFiles(new SqlDeploymentSettings()).CheckAsync(projects.ProjectFile("PostStepWithoutVersion"), projects["PostStepWithoutVersion"], TestContext.Current.CancellationToken),
            problem => problem.Message.Contains("DacVersion", StringComparison.Ordinal));
    }

    [SqlServerFact]
    public async Task A_built_project_with_a_step_and_its_fixtures_has_no_problems() =>
        Assert.Empty(await new SqlProjectFiles(new SqlDeploymentSettings()).CheckAsync(projects.ProjectFile("PostStep"), projects["PostStep"], TestContext.Current.CancellationToken));

    [SqlServerFact]
    public async Task A_column_retirement_without_its_completion_step_fails()
    {
        await using var deployment = await InstalledAsync(Row);

        var verdict = await deployment.ReportAsync("NoteRetiredWithoutStep", allowDataLoss: true);

        verdict.AssertOutcome(DeploymentOutcome.Failed);
        Assert.Contains("completion step", verdict.Failure, StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task A_column_that_would_take_the_databases_other_collation_is_refused()
    {
        await using var deployment = await Deployment.CreateAsync(projects, "Latin1_General_CI_AS");
        await deployment.InstallAsync("Base");

        var message = (await deployment.ReportAsync("Gadget")).AssertRefusedBy("collation");

        Assert.Contains("label", message, StringComparison.Ordinal);
        (await deployment.ReportAsync("GadgetWithCollation")).AssertOutcome(DeploymentOutcome.Permitted);
        message = (await deployment.ReportAsync("AliasColumnAdded")).AssertRefusedBy("collation");
        Assert.Contains("[mail]", message, StringComparison.Ordinal);
        Assert.Contains("alias type", message, StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task A_timeout_that_the_caller_did_not_ask_for_is_a_failed_verdict()
    {
        await using var deployment = await Deployment.CreateAsync(projects);
        using var output = new TestDirectory();
        var signIn = SqlSignIn.FromAccessTokenProvider(_ => throw new TaskCanceledException());
        var deployer = new SqlDeployer(new SqlDeploymentSettings());

        var report = await deployer.ReportAsync(
            new ReportRequest
            {
                DatabaseId = deployment.Database.Id,
                Environment = "test",
                Target = new SqlServerTarget(SqlServer.Name, deployment.Database.Name, signIn),
                DacpacPath = projects["Base"],
                OutputDirectory = output.FullName,
            },
            TestContext.Current.CancellationToken);
        var check = await deployer.CheckUpgradeAsync(
            new UpgradeCheckRequest
            {
                DatabaseId = deployment.Database.Id,
                Environment = "test",
                Server = SqlServer.Name,
                SignIn = signIn,
                DacpacPath = projects["Base"],
                OutputDirectory = output.FullName,
            },
            TestContext.Current.CancellationToken);

        report.AssertOutcome(DeploymentOutcome.Failed);
        check.AssertOutcome(DeploymentOutcome.Failed);
        Assert.Contains("not by the caller", report.Failure, StringComparison.Ordinal);
        Assert.Contains("not by the caller", check.Failure, StringComparison.Ordinal);
    }

    [SqlServerTheory]
    [InlineData("NoteRenamed", "Rename", "sp_rename")]
    [InlineData("WidgetRenamed", "Rename", "sp_rename")]
    [InlineData("WidgetMoved", "MoveSchema", "TRANSFER")]
    public async Task A_rename_with_a_refactor_log_is_permitted(string project, string operation, string statement)
    {
        await using var deployment = await InstalledAsync(Row);

        var verdict = await deployment.ReportAsync(project);

        verdict.AssertOutcome(DeploymentOutcome.Permitted);
        var found = Assert.Single(verdict.Report!.Operations);
        Assert.Equal((operation, false), (found.Name, found.IsDestructive));
        Assert.Contains(statement, await File.ReadAllTextAsync(Path.Combine(deployment.Output, verdict.Artifacts["script"]), TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task A_refactor_log_that_a_publish_would_ignore_is_refused()
    {
        await using var deployment = await InstalledAsync();

        var verdict = await deployment.ReportAsync("NoteRenamedWithWrongLog", allowDataLoss: true);

        verdict.AssertOutcome(DeploymentOutcome.Refused);
        var gate = verdict.Gates.Single(result => result.Name is "refactorLog");
        Assert.Equal(GateOutcome.Refused, gate.Outcome);
        Assert.Contains("[dbo].[widget].[note]", gate.Message, StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task A_database_that_cannot_be_opened_fails_and_no_password_is_written()
    {
        await using var deployment = await InstalledAsync();
        const string Password = "p;w'd=\"5t!";
        var signIn = SqlSignIn.FromConnectionString(new SqlConnectionStringBuilder { UserID = "axiotypic_no_such_login", Password = Password, TrustServerCertificate = true }.ConnectionString);
        using var log = new StringWriter();
        using var output = new TestDirectory();

        var verdict = await new SqlDeployer(new SqlDeploymentSettings(), log).ReportAsync(
            new ReportRequest
            {
                DatabaseId = deployment.Database.Id,
                Environment = "test",
                Target = new SqlServerTarget(SqlServer.Name, deployment.Database.Name, signIn),
                DacpacPath = projects["Base"],
                OutputDirectory = output.FullName,
            },
            TestContext.Current.CancellationToken);

        verdict.AssertOutcome(DeploymentOutcome.Failed);
        Assert.Contains("axiotypic_no_such_login", verdict.Failure, StringComparison.Ordinal);
        Assert.DoesNotContain(Password, log.ToString() + verdict.ToJson(), StringComparison.Ordinal);
        foreach (var file in Directory.EnumerateFiles(output.FullName))
        {
            Assert.DoesNotContain(Password, await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }
    }

    private async Task<Deployment> InstalledAsync(string? sql = null, string project = "Base")
    {
        var deployment = await Deployment.CreateAsync(projects);
        await deployment.InstallAsync(project);
        if (sql is { })
        {
            await deployment.Database.ExecuteAsync(sql);
        }

        return deployment;
    }
}
