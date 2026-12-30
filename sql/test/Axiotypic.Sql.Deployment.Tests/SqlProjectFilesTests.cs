// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>The checks of a project's step files and refactor log, and the generated step wrapper.</summary>
public sealed class SqlProjectFilesTests
{
    private const string StepId = "20270104_backfill_notes";
    private const string Body = "update dbo.widget\nset note = 'none'\nwhere note is null;";
    private const string Rename = """
        <?xml version="1.0" encoding="utf-8"?>
        <Operations Version="1.0" xmlns="http://schemas.microsoft.com/sqlserver/dac/Serialization/2012/02">
          <Operation Name="Rename Refactor" Key="7d1f3c3e-3f0f-4a5b-8a53-0d4c1a0c5b11" ChangeDateTime="01/04/2027 09:00:00">
            <Property Name="ElementName" Value="[dbo].[widget].[note]" />
            <Property Name="ElementType" Value="SqlSimpleColumn" />
            <Property Name="NewName" Value="[remark]" />
          </Operation>
        </Operations>
        """;

    private const string Remark = "<Element Type=\"SqlSimpleColumn\" Name=\"[dbo].[widget].[remark]\" />";

    private static readonly SqlProjectFiles s_files = new(new SqlDeploymentSettings());

    [Fact]
    public void A_step_hash_covers_the_whole_body_even_when_a_string_mentions_the_end_marker()
    {
        var body = $"print '{OnceOnlySteps.BodyEnd}';\n{Body}";
        var step = s_files.CreateStep(StepId, StepSide.Post, body);
        var edited = s_files.RegenerateStep(StepId, StepSide.Post, step.Replace("'none'", "'n/a'", StringComparison.Ordinal));

        static string HashLine(string text) => text.Split('\n').Single(line => line.StartsWith("declare @step_hash", StringComparison.Ordinal));
        Assert.NotEqual(HashLine(step), HashLine(edited));
        Assert.Equal(step, s_files.RegenerateStep(StepId, StepSide.Post, step));
    }

    [Fact]
    public void A_carriage_return_in_a_comment_cannot_end_the_comment()
    {
        var step = s_files.CreateStep(StepId, StepSide.Post, Body, "Notes\rprint 1;");

        Assert.Contains("-- Notes\n-- print 1;", step, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_DACPAC_cannot_use_one_journal_row_for_two_steps(bool bothPost)
    {
        using var directory = new TestDirectory();
        var first = s_files.CreateStep(StepId, bothPost ? StepSide.Post : StepSide.Pre, Body);
        var second = s_files.CreateStep(StepId, StepSide.Post, "print 1;");
        var path = await DacpacFile.WriteAsync(directory.FullName, Journal(),
            ("predeploy.sql", bothPost ? "" : first), ("postdeploy.sql", bothPost ? first + second : second));
        var dacpac = await Dacpac.OpenAsync(path, TestContext.Current.CancellationToken);

        var error = Assert.Throws<SqlDeploymentException>(() => OnceOnlySteps.InDacpac(dacpac));

        Assert.Contains($"declares the step id '{StepId}' more than once", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(StepSide.Pre)]
    [InlineData(StepSide.Post)]
    public void A_step_generated_again_is_unchanged_until_its_body_is_edited(StepSide side)
    {
        var step = s_files.CreateStep(StepId, side, Body, "Fills in the notes.\n\nThey were optional once.");
        var edited = step.Replace("'none'", "'n/a'", StringComparison.Ordinal);

        Assert.Equal(step, s_files.RegenerateStep(StepId, side, step.Replace("\n", "\r\n", StringComparison.Ordinal)));
        Assert.NotEqual(edited, s_files.RegenerateStep(StepId, side, edited));
        Assert.Contains("'n/a'", s_files.RegenerateStep(StepId, side, edited), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(StepSide.Pre)]
    [InlineData(StepSide.Post)]
    public void A_journal_named_by_reserved_words_is_written_in_brackets(StepSide side)
    {
        var journal = new JournalSettings { Schema = "order", ReleaseTable = "table", StepTable = "group" };

        var step = new SqlProjectFiles(new SqlDeploymentSettings { Journal = journal }).CreateStep(StepId, side, Body);

        Assert.Contains("[order].[group]", step, StringComparison.Ordinal);
        Assert.DoesNotContain("order.group", step, StringComparison.Ordinal);
        Assert.NotEmpty(SqlCmdScript.Parse(step, "the step").ToList());
    }

    [Fact]
    public async Task The_hash_that_a_pre_step_would_journal_is_read_from_the_DACPAC()
    {
        using var directory = new TestDirectory();
        var step = s_files.CreateStep(StepId, StepSide.Pre, Body);
        var dacpac = await Dacpac.OpenAsync(await DacpacFile.WriteAsync(directory.FullName, "", ("predeploy.sql", step)), TestContext.Current.CancellationToken);
        var edited = await DacpacFile.CopyWithAsync(dacpac.Path, Directory.CreateDirectory(Path.Combine(directory.FullName, "edited")).FullName, "predeploy.sql", step.Replace("@step_hash char(64) =", "@step_hash char(64); --", StringComparison.Ordinal));

        var (id, hash) = Assert.Single(OnceOnlySteps.PreStepHashes(dacpac));

        Assert.Equal(StepId, id);
        Assert.Contains($"declare @step_hash char(64) = '{hash}';", step, StringComparison.Ordinal);
        var unhashed = await Dacpac.OpenAsync(edited, TestContext.Current.CancellationToken);
        Assert.Contains("Generate its file again", Assert.Throws<SqlDeploymentException>(() => OnceOnlySteps.PreStepHashes(unhashed)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_DACPAC_opened_with_a_copy_keeps_the_bytes_that_were_hashed()
    {
        using var directory = new TestDirectory();
        var original = await DacpacFile.WriteAsync(directory.FullName);
        var bytes = await File.ReadAllBytesAsync(original, TestContext.Current.CancellationToken);

        var dacpac = await Dacpac.OpenAsync(original, TestContext.Current.CancellationToken, copyTo: Path.Combine(directory.FullName, "copy"));
        await File.WriteAllTextAsync(original, "another build", TestContext.Current.CancellationToken);

        Assert.NotEqual(original, dacpac.Path);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(dacpac.Path, TestContext.Current.CancellationToken));
        Assert.Equal(dacpac.Sha256, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)));
    }

    [Theory]
    [InlineData("backfill_notes")]
    [InlineData("20270104_Backfill")]
    [InlineData("20270104_it's")]
    public void A_step_with_an_invalid_id_is_not_generated(string id) =>
        Assert.Throws<ArgumentException>(() => s_files.CreateStep(id, StepSide.Post, Body));

    [Fact]
    public void A_step_with_an_unknown_side_is_not_generated_or_regenerated()
    {
        const StepSide Unknown = (StepSide)2;
        var step = s_files.CreateStep(StepId, StepSide.Pre, Body);

        Assert.Throws<ArgumentOutOfRangeException>("side", () => s_files.CreateStep(StepId, Unknown, Body));
        Assert.Throws<ArgumentOutOfRangeException>("side", () => s_files.RegenerateStep(StepId, Unknown, step));
    }

    [Theory]
    [InlineData("update dbo.widget set note = 'Dear reader,\nThank you' where id = 1;")]
    [InlineData("exec sp_executesql N'update dbo.widget\r\nset note = 1;';")]
    [InlineData("print 'one'; select 1 as [two\nlines];")]
    [InlineData("print 'one\rtwo';")]
    public void A_step_is_not_generated_from_a_literal_that_its_indentation_would_change(string body) =>
        Assert.Contains("Line 2 of the body starts inside a literal", Assert.Throws<ArgumentException>(() => s_files.CreateStep(StepId, StepSide.Post, body)).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData("if not exists (select 1 from dbo.widget)\n    return;\nupdate dbo.widget set note = 'x';", "returns from the step 20270104_backfill_notes")]
    [InlineData("update dbo.widget set note = 'x';\ngo\nupdate dbo.widget set note = 'y';", "not one batch")]
    [InlineData("update dbo.widget sett note = 'x';", "not one batch")]
    [InlineData("commit transaction;\nend try", "not one batch")]
    public void A_step_is_not_generated_from_a_body_that_would_leave_its_wrapper(string body, string expected) =>
        Assert.Contains(expected, Assert.Throws<ArgumentException>(() => s_files.CreateStep(StepId, StepSide.Post, body)).Message, StringComparison.Ordinal);

    [Fact]
    public async Task A_step_edited_to_return_is_a_problem_in_its_file_and_in_the_DACPAC()
    {
        using var project = await ProjectAsync();
        var step = s_files.RegenerateStep(StepId, StepSide.Post, s_files.CreateStep(StepId, StepSide.Post, Body).Replace("where note is null;", "where note is null;\n        if @@rowcount = 0 return;", StringComparison.Ordinal));
        await project.WriteAsync($"deploy-steps/post/{StepId}.sql", step);
        var dacpac = await Dacpac.OpenAsync(await DacpacFile.WriteAsync(project.FullName, Journal(), ("postdeploy.sql", $"create table #t (id int);\ngo\nif 1 = 0 return;\ngo\n{step}")), TestContext.Current.CancellationToken);

        Assert.Contains("returns from the step", Assert.Single(await CheckAsync(project)).Message, StringComparison.Ordinal);
        Assert.Contains($"postdeploy.sql returns from the step {StepId}", OnceOnlySteps.Problem(dacpac, new JournalSettings()), StringComparison.Ordinal);
    }

    [Fact]
    public void A_comment_over_two_lines_and_a_step_file_with_such_a_literal_are_kept()
    {
        var step = s_files.CreateStep(StepId, StepSide.Post, "/* It's\nhere */ print 'one line';");
        var edited = s_files.RegenerateStep(StepId, StepSide.Post, step.Replace("'one line'", "'two\n        lines'", StringComparison.Ordinal));

        Assert.Contains("'two\n        lines'", edited, StringComparison.Ordinal);
        Assert.Equal(edited, s_files.RegenerateStep(StepId, StepSide.Post, edited));
    }

    [Fact]
    public void Extra_separators_after_the_current_directory_keep_a_project_path_relative() =>
        Assert.Equal("deploy-steps/post", MsBuildProject.NormalizeRelativePath(".//deploy-steps/post"));

    [Fact]
    public async Task A_project_with_a_wired_step_and_refactor_log_has_no_problems()
    {
        using var project = await ProjectAsync();

        Assert.Empty(await CheckAsync(project));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_step_is_included_only_once_and_only_on_its_own_side(bool bothPost)
    {
        using var project = await ProjectAsync();
        var include = $":r ./deploy-steps/post/{StepId}.sql\ngo\n";
        if (bothPost)
        {
            await project.WriteAsync("PostDeployment.sql", include + include);
        }
        else
        {
            var projectFile = Path.Combine(project.FullName, "shop.sqlproj");
            var text = await File.ReadAllTextAsync(projectFile, TestContext.Current.CancellationToken);
            await project.WriteAsync("shop.sqlproj", text.Replace("<PostDeploy", "<PreDeploy Include=\"PreDeployment.sql\" /><PostDeploy", StringComparison.Ordinal));
            await project.WriteAsync("PreDeployment.sql", include);
        }

        Assert.Contains(bothPost ? "more than once" : "PreDeployment.sql", Assert.Single(await CheckAsync(project)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_step_whose_wrapper_was_edited_is_a_problem()
    {
        using var project = await ProjectAsync();
        var path = Path.Combine(project.FullName, "deploy-steps", "post", StepId + ".sql");
        await File.WriteAllTextAsync(path, (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Replace("rollback transaction", "commit transaction", StringComparison.Ordinal), TestContext.Current.CancellationToken);

        Assert.Contains("the wrapper is not what is generated", Assert.Single(await CheckAsync(project)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_step_that_never_runs_or_runs_too_early_is_a_problem()
    {
        using var project = await ProjectAsync();
        await project.WriteAsync("PostDeployment.sql", ":r ./seed.sql\ngo\n");
        var missing = await CheckAsync(project);
        await project.WriteAsync("PostDeployment.sql", $":r ./deploy-steps/post/{StepId}.sql\ngo\n:r ./seed.sql\ngo\n");
        var early = await CheckAsync(project);

        Assert.Contains("never runs", Assert.Single(missing).Message, StringComparison.Ordinal);
        Assert.Contains("Post steps go last", Assert.Single(early).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/*\n:r ./deploy-steps/post/{0}.sql\n*/\n")]
    [InlineData("print '\n:r ./deploy-steps/post/{0}.sql\n';\n")]
    [InlineData("-- :r ./deploy-steps/post/{0}.sql\n")]
    public async Task A_step_whose_include_is_not_code_never_runs(string script)
    {
        ArgumentNullException.ThrowIfNull(script);
        using var project = await ProjectAsync();
        await project.WriteAsync("PostDeployment.sql", script.Replace("{0}", StepId, StringComparison.Ordinal));

        Assert.Contains("never runs", Assert.Single(await CheckAsync(project)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_step_included_through_other_scripts_runs_where_they_put_it()
    {
        using var project = await ProjectAsync();
        // Each include is relative to the file that it is in, and one that only includes others writes nothing itself.
        await project.WriteAsync("deploy-steps/all.sql", $":r ./post/{StepId}.sql\ngo\n");
        await project.WriteAsync("later.sql", "-- Nothing yet.\n:r ./deploy-steps/none.sql\nGO\n");
        await project.WriteAsync("deploy-steps/none.sql", "print 'none';\n");
        await project.WriteAsync("PostDeployment.sql", ":r ./seed.sql\ngo\n:r ./deploy-steps/all.sql\n:r ./later.sql\n");
        var wired = await CheckAsync(project);
        await project.WriteAsync("later.sql", ":r ./later.sql\n:r ./seed.sql\n");
        var early = await CheckAsync(project);

        Assert.Empty(wired);
        Assert.Contains("'later.sql' after this step", Assert.Single(early).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(":r ./deploy-steps/post/{0}.sql\ngo\nprint 'after';\ngo\n", "PostDeployment.sql")]
    [InlineData("print 'before';\ngo\n:r ./deploy-steps/post/{0}.sql\ngo\n/* Nothing\nmore */\n-- here\n", null)]
    [InlineData(":r ./wrapper.sql\n", "wrapper.sql")]
    [InlineData(":r ./deploy-steps/post/{0}.sql\ngo\n:r ./deploy-steps/after.sql\n", null)]
    public async Task A_statement_after_a_post_step_in_the_script_that_includes_it_is_a_problem(string script, string? expected)
    {
        ArgumentNullException.ThrowIfNull(script);
        using var project = await ProjectAsync();
        await project.WriteAsync("deploy-steps/after.sql", "drop fulltext catalog notes;\n");
        await project.WriteAsync("wrapper.sql", $":r ./deploy-steps/post/{StepId}.sql\nprint 'after';\n");
        await project.WriteAsync("PostDeployment.sql", script.Replace("{0}", StepId, StringComparison.Ordinal));

        var problems = await CheckAsync(project);

        if (expected is null)
        {
            Assert.Empty(problems);
            return;
        }

        var message = Assert.Single(problems).Message;
        Assert.StartsWith($"PostDeployment.sql runs statements of '{expected}' after this step. Post steps go last", message, StringComparison.Ordinal);
        Assert.EndsWith("goes in a file of its own in deploy-steps.", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_a_post_step_includes_is_part_of_the_step()
    {
        using var project = await ProjectAsync();
        await project.WriteAsync("data/notes.sql", "print 'notes';\n");
        await project.WriteAsync($"deploy-steps/post/{StepId}.sql", s_files.CreateStep(StepId, StepSide.Post, ":r ../../data/notes.sql"));
        var last = await CheckAsync(project);
        await project.WriteAsync("PostDeployment.sql", $":r ./deploy-steps/post/{StepId}.sql\ngo\n:r ./data/notes.sql\ngo\n");
        var early = await CheckAsync(project);

        Assert.Empty(last);
        Assert.Contains("'data/notes.sql' after this step", Assert.Single(early).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("deploy-steps/**/*.sql", "", 0)]
    [InlineData("deploy-steps/*/*.sql", "", 0)]
    [InlineData("deploy-steps\\post\\*.sql", "", 0)]
    [InlineData("**/????????_*", "", 0)]
    [InlineData("deploy-steps/*.sql", "", 3)]
    [InlineData("missing/**/*.sql", "", 3)]
    [InlineData("deploy-steps/**/*.sql", "**/*.seed.sql", 1)]
    public async Task A_step_can_be_in_the_project_by_a_wildcard(string include, string exclude, int problems)
    {
        using var project = await ProjectAsync();
        await project.WriteAsync("shop.sqlproj", $"""
            <Project>
              <ItemGroup>
                <None Include="{include}" Exclude="{exclude}" />
                <PostDeploy Include="PostDeployment.sql" />
                <RefactorLog Include="*.refactorlog" />
              </ItemGroup>
            </Project>
            """);

        var found = await CheckAsync(project);

        Assert.Equal(problems, found.Count);
        Assert.All(found, problem => Assert.Contains("not a <None> item", problem.Message, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Items_in_a_build_target_do_not_change_the_project_items()
    {
        using var project = await ProjectAsync();
        var file = await project.WriteAsync("shop.sqlproj", """
            <Project>
              <ItemGroup>
                <None Include="deploy.sql" />
              </ItemGroup>
              <Target Name="Cleanup" AfterTargets="Build">
                <ItemGroup>
                  <None Remove="deploy.sql" />
                  <None Include="temporary.sql" />
                </ItemGroup>
              </Target>
            </Project>
            """);

        Assert.Equal(["deploy.sql"], MsBuildProject.ReadItems(file, "None"));
    }

    [Fact]
    public async Task A_remove_applies_only_to_earlier_items_of_the_same_type()
    {
        using var project = await ProjectAsync();
        await project.WriteAsync("shop.sqlproj", """
            <Project>
              <ItemGroup>
                <None Include="deploy-steps/**/*.sql" />
                <PostDeploy Include="PostDeployment.sql" />
                <RefactorLog Include="shop.refactorlog" />
                <None Remove="**/*.seed.sql;**/*.assert.sql;PostDeployment.sql" />
                <None Include="deploy-steps\post\*.assert.sql" />
                <refactorlog Remove="./shop.refactorlog" />
              </ItemGroup>
            </Project>
            """);

        var problems = await CheckAsync(project);

        Assert.Collection(problems,
            problem => Assert.Contains(".seed.sql is not a <None> item", problem.Message, StringComparison.Ordinal),
            problem => Assert.Contains("the build ignores it", problem.Message, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_step_without_fixtures_or_with_a_retired_id_is_a_problem()
    {
        using var project = await ProjectAsync();
        File.Delete(Path.Combine(project.FullName, "deploy-steps", "post", StepId + ".seed.sql"));
        await project.WriteAsync("deploy-steps/retired.txt", $"# Applied everywhere.\n{StepId}\n");

        var problems = await CheckAsync(project);

        Assert.Contains(problems, problem => problem.Message.Contains(".seed.sql", StringComparison.Ordinal));
        Assert.Contains(problems, problem => problem.Message.Contains("retired.txt", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("xmlns=\"http://schemas.microsoft.com/sqlserver/dac/Serialization/2012/02\"", "", "no namespace")]
    [InlineData("Rename Refactor", "Rename", "Name='Rename'")]
    [InlineData("7d1f3c3e-3f0f-4a5b-8a53-0d4c1a0c5b11", "1", "not a GUID")]
    [InlineData("\"NewName\"", "\"NewNam\"", "NewNam")]
    [InlineData("[remark]", "[dbo].[remark]", "NewName")]
    [InlineData("[remark]", "[remark]more", "NewName")]
    [InlineData("[remark]", "rem[ark]", "NewName")]
    [InlineData("[remark]", "remark]", "NewName")]
    [InlineData("<Operations", "<Operation", "not well-formed")]
    public async Task A_refactor_log_that_a_build_or_publish_would_ignore_is_a_problem(string from, string to, string expected)
    {
        using var project = await ProjectAsync();
        await project.WriteAsync("shop.refactorlog", Rename.Replace(from, to, StringComparison.Ordinal));

        Assert.Contains(expected, Assert.Single(await CheckAsync(project)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refactor_log_that_is_not_in_the_project_or_did_not_reach_the_DACPAC_is_a_problem()
    {
        using var project = await ProjectAsync();
        var without = await DacpacFile.WriteAsync(Directory.CreateDirectory(Path.Combine(project.FullName, "bin")).FullName);
        var stale = await CheckAsync(project, without);
        var projectFile = Path.Combine(project.FullName, "shop.sqlproj");
        await File.WriteAllTextAsync(projectFile, (await File.ReadAllTextAsync(projectFile, TestContext.Current.CancellationToken)).Replace("RefactorLog", "Content", StringComparison.Ordinal), TestContext.Current.CancellationToken);

        Assert.Contains("Build the project again", Assert.Single(stale).Message, StringComparison.Ordinal);
        Assert.Contains("the build ignores it", Assert.Single(await CheckAsync(project)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[remark]", "[comment]", "[comment]")]
    [InlineData("[dbo].[widget].[note]", "[dbo].[gizmo].[note]", "[dbo].[gizmo]")]
    [InlineData("SqlSimpleColumn", "SqlComputedColumn", "SqlComputedColumn")]
    [InlineData("Value=\"[remark]\"", "Value=\"remark\"", null)]
    public async Task An_operation_edited_after_the_build_is_a_problem_when_it_does_something_else(string from, string to, string? expected)
    {
        using var project = await ProjectAsync();
        var built = await DacpacFile.WriteAsync(Directory.CreateDirectory(Path.Combine(project.FullName, "bin")).FullName, Remark, ("refactor.xml", Rename));
        var same = await CheckAsync(project, built);
        await project.WriteAsync("shop.refactorlog", Rename.Replace(from, to, StringComparison.Ordinal));

        var problems = await CheckAsync(project, built);

        Assert.Empty(same);
        if (expected is null)
        {
            Assert.Empty(problems);
            return;
        }

        var message = Assert.Single(problems).Message;
        Assert.Contains(expected, message, StringComparison.Ordinal);
        Assert.Contains("Build the project again", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_operation_whose_element_the_model_does_not_have_is_a_problem()
    {
        using var project = await ProjectAsync();
        var log = Rename.Replace("[dbo].[widget].[note]", "[dbo].[wigdet].[note]", StringComparison.Ordinal);
        await project.WriteAsync("shop.refactorlog", log);
        var built = await DacpacFile.WriteAsync(Directory.CreateDirectory(Path.Combine(project.FullName, "bin")).FullName, Remark, ("refactor.xml", log));

        var message = Assert.Single(await CheckAsync(project, built)).Message;

        Assert.Contains("no SqlSimpleColumn called [dbo].[wigdet].[remark]", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Renaming_an_alias_type_does_not_move_a_column_of_a_same_named_table()
    {
        using var project = await ProjectAsync();
        var log = Rename.Replace("</Operations>", """
              <Operation Name="Rename Refactor" Key="591dd4a4-0b7d-4c2d-8e3f-9a0b1c2d3e4f">
                <Property Name="ElementName" Value="[dbo].[widget]" />
                <Property Name="ElementType" Value="SqlUserDefinedDataType" />
                <Property Name="NewName" Value="[widget_id]" />
              </Operation>
            </Operations>
            """, StringComparison.Ordinal);
        const string Model = """
            <Element Type="SqlTable" Name="[dbo].[widget]" />
            <Element Type="SqlSimpleColumn" Name="[dbo].[widget].[remark]" />
            <Element Type="SqlUserDefinedDataType" Name="[dbo].[widget_id]" />
            """;
        await project.WriteAsync("shop.refactorlog", log);
        var built = await DacpacFile.WriteAsync(project.FullName, Model, ("refactor.xml", log));

        Assert.Empty(await CheckAsync(project, built));
    }

    [Fact]
    public async Task A_column_and_an_index_can_share_a_name_while_they_are_renamed()
    {
        using var project = await ProjectAsync();
        var log = Rename.Replace("</Operations>", """
              <Operation Name="Rename Refactor" Key="591dd4a4-0b7d-4c2d-8e3f-9a0b1c2d3e4f">
                <Property Name="ElementName" Value="[dbo].[widget].[remark]" />
                <Property Name="ElementType" Value="SqlIndex" />
                <Property Name="NewName" Value="[by_remark]" />
              </Operation>
              <Operation Name="Rename Refactor" Key="c38a1b95-0b7d-4c2d-8e3f-9a0b1c2d3e4f">
                <Property Name="ElementName" Value="[dbo].[widget]" />
                <Property Name="ElementType" Value="SqlTable" />
                <Property Name="NewName" Value="[gizmo]" />
              </Operation>
            </Operations>
            """, StringComparison.Ordinal);
        const string Model = """
            <Element Type="SqlTable" Name="[dbo].[gizmo]" />
            <Element Type="SqlSimpleColumn" Name="[dbo].[gizmo].[remark]" />
            <Element Type="SqlIndex" Name="[dbo].[gizmo].[by_remark]" />
            """;
        await project.WriteAsync("shop.refactorlog", log);
        var built = await DacpacFile.WriteAsync(project.FullName, Model, ("refactor.xml", log));

        Assert.Empty(await CheckAsync(project, built));
    }

    [Fact]
    public async Task A_DACPAC_with_a_step_needs_the_journal_that_records_it()
    {
        using var directory = new TestDirectory();
        var step = s_files.CreateStep(StepId, StepSide.Post, Body);
        async Task<string?> ProblemAsync(string name, string elements, JournalSettings journal) => OnceOnlySteps.Problem(
            await Dacpac.OpenAsync(await DacpacFile.WriteAsync(Directory.CreateDirectory(Path.Combine(directory.FullName, name)).FullName, elements, ("postdeploy.sql", step)), TestContext.Current.CancellationToken), journal);
        var journal = Journal();

        Assert.Null(await ProblemAsync("whole", journal, new JournalSettings()));
        Assert.Contains($"declares no table [deploy].[applied_step], so the once-only step(s) {StepId} could not be recorded", await ProblemAsync("none", "", new JournalSettings()), StringComparison.Ordinal);
        Assert.Contains("declares no table [deploy].[steps]", await ProblemAsync("other", journal, new JournalSettings { StepTable = "steps" }), StringComparison.Ordinal);
        Assert.Contains("without the column(s) script_hash", await ProblemAsync("older", journal.Replace("[script_hash]", "[hash]", StringComparison.Ordinal), new JournalSettings()), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[dbo].[widget]", "[shop].[gizmo]", "[dbo].[widget]")]
    [InlineData("[dbo].[gizmo]", "[shop].[gizmo]", "[dbo].[gizmo]")]
    [InlineData("[shop].[gizmo]", "[shop].[gizmo]", "[shop].[gizmo]")]
    [InlineData("[dbo].[widget]", "[dbo].[new]", "[dbo].[new]")]
    public async Task A_table_is_found_under_the_name_it_had_in_the_previous_release(string previousTable, string table, string expected)
    {
        using var first = new TestDirectory();
        using var second = new TestDirectory();
        var previous = await DacpacFile.WriteAsync(first.FullName, $"<Element Type=\"SqlTable\" Name=\"{previousTable}\" />");
        var candidate = await DacpacFile.WriteAsync(second.FullName, $"<Element Type=\"SqlTable\" Name=\"{table}\" />", ("refactor.xml", """
            <Operations Version="1.0" xmlns="http://schemas.microsoft.com/sqlserver/dac/Serialization/2012/02">
              <Operation Name="Rename Refactor" Key="8a1c2f5e-0b7d-4c39-9e62-1f4d5a6b7c80" ChangeDateTime="01/04/2027 09:00:00">
                <Property Name="ElementName" Value="[dbo].[widget]" />
                <Property Name="ElementType" Value="SqlTable" />
                <Property Name="NewName" Value="[gizmo]" />
              </Operation>
              <Operation Name="Move Schema" Key="3d5e7f90-6a1b-4c2d-8e3f-9a0b1c2d3e4f" ChangeDateTime="01/05/2027 09:00:00">
                <Property Name="ElementName" Value="[dbo].[gizmo]" />
                <Property Name="ElementType" Value="SqlTable" />
                <Property Name="NewSchema" Value="[shop]" />
              </Operation>
            </Operations>
            """));

        Assert.Equal(expected, RefactorLogs.PreviousTableNames(
            await Dacpac.OpenAsync(previous, TestContext.Current.CancellationToken), await Dacpac.OpenAsync(candidate, TestContext.Current.CancellationToken)).GetValueOrDefault(table, table));
    }

    // The step journal, as a build puts it in a model.
    private static string Journal() => $"""
        <Element Type="SqlTable" Name="[deploy].[applied_step]">
          <Relationship Name="Columns">
            {string.Concat("step_id side dacpac_version script_hash applied_at applied_by".Split(' ').Select(column => $"<Entry><Element Type=\"SqlSimpleColumn\" Name=\"[deploy].[applied_step].[{column}]\" /></Entry>"))}
          </Relationship>
        </Element>
        """;

    private static Task<IReadOnlyList<SqlProjectProblem>> CheckAsync(TestDirectory project, string? dacpac = null) =>
        s_files.CheckAsync(Path.Combine(project.FullName, "shop.sqlproj"), dacpac, TestContext.Current.CancellationToken);

    private static async Task<TestDirectory> ProjectAsync()
    {
        var project = new TestDirectory();
        await project.WriteAsync("shop.sqlproj", $"""
            <Project>
              <ItemGroup>
                <None Include="deploy-steps\post\{StepId}.sql" />
                <None Include="deploy-steps/post/{StepId}.seed.sql;deploy-steps/post/{StepId}.assert.sql" />
                <PostDeploy Include="PostDeployment.sql" />
                <RefactorLog Include="shop.refactorlog" />
              </ItemGroup>
            </Project>
            """);
        await project.WriteAsync("shop.refactorlog", Rename);
        await project.WriteAsync("seed.sql", "print 'seed';\n");
        await project.WriteAsync("PostDeployment.sql", $":r ./seed.sql\ngo\n:r ./deploy-steps/post/{StepId}.sql\ngo\n");
        await project.WriteAsync($"deploy-steps/post/{StepId}.sql", s_files.CreateStep(StepId, StepSide.Post, Body));
        await project.WriteAsync($"deploy-steps/post/{StepId}.seed.sql", "print 'seed';\n");
        await project.WriteAsync($"deploy-steps/post/{StepId}.assert.sql", "print 'assert';\n");
        return project;
    }
}
