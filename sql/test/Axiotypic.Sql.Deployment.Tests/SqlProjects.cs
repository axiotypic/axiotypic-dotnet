// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Axiotypic.Sql.Deployment.Tests;

[assembly: AssemblyFixture(typeof(SqlProjects))]

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>
/// Small SQL projects, built together with Microsoft.Build.Sql once for each run that has a SQL Server.
/// </summary>
[SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "xUnit creates it for public test classes.")]
public sealed class SqlProjects : IAsyncLifetime
{
    public const string PostStepId = "20270104_backfill_widget_notes";
    public const string PreStepId = "20270105_fill_widget_notes";
    private const string RetirementStepId = "20270106_retire_widget_note";

    private const string Widget = """
        create table dbo.widget
        (
            id   int          not null constraint pk_widget primary key,
            name varchar(50)  not null,
            note varchar(200) null
        );
        """;

    private const string WidgetWithoutNote = """
        create table dbo.widget
        (
            id   int          not null constraint pk_widget primary key,
            name varchar(50)  not null
        );
        """;

    private const string AddedColumn = "note varchar(200) null,\n    added int null";

    private const string NoteCheck = "constraint ck_widget_note check (note is null or len(note) >= 5)";
    private const string HugeNumbers = """
        note varchar(200) null constraint ck_widget_note check ([note] IS NULL OR len([note])>(99999999999.)),
            mass float null constraint ck_widget_mass check ([mass]<(1) AND [mass]>(-99999999999999999999999999999999.) OR [mass]>(79228162514264337593543950335.))
        """;

    private const string Priced = "made datetime null,\n    price money null,\n    size int null,\n    note varchar(200) null";

    private const string ShortNotes = "update dbo.widget set note = 'x' where note is null;";

    private const string FillNotes = "if object_id('dbo.widget') is not null exec sp_executesql N'update dbo.widget set note = N''filled'' where note is null;';";

    private static readonly SqlProjectFiles s_steps = new(new SqlDeploymentSettings());

    private static readonly Dictionary<string, Project> s_projects = new(StringComparer.Ordinal)
    {
        ["Base"] = new(Widget),
        ["Additive"] = new(WithNote(AddedColumn)),
        // sqlpackage can put a column before others only by rebuilding the table.
        ["ColumnInserted"] = new(WithName("color int null,\n    name varchar(50) not null")),
        ["Narrowed"] = new(WithName("name varchar(20) not null")),
        ["NoteNotNull"] = new(WithNote("note varchar(200) not null")),
        ["RequiredColumnAdded"] = new(WithNote("note varchar(200) null,\n    added int not null")),
        ["NoteNotNullAndColumnInserted"] = new(WithNote("note varchar(200) not null").Replace("name varchar(50)  not null", "color int null,\n    name varchar(50) not null", StringComparison.Ordinal)),
        ["NonUtf8Type"] = new(WithName("name varchar(40) collate Latin1_General_CI_AS not null")),
        ["NonUtf8Collation"] = new(WithName("name varchar(50) collate Latin1_General_CI_AS not null")),
        ["OtherUtf8Collation"] = new(WithName("name varchar(50) collate Latin1_General_100_CI_AS_SC_UTF8 not null")),
        ["NoteDropped"] = new(WidgetWithoutNote),
        ["NoteRetired"] = new(
            WidgetWithoutNote,
            Pre: $$"""-- column-retirement: {"column":"[dbo].[widget].[note]","step":"{{RetirementStepId}}"}""",
            Post: $"declare @step_id varchar(128) = '{RetirementStepId}';\nif col_length('dbo.widget', 'note') is not null throw 50000, 'the column is still there', 1;"),
        ["NoteRetiredWithoutStep"] = new(
            WidgetWithoutNote,
            Pre: """-- column-retirement: {"column":"[dbo].[widget].[note]","step":"20270106_no_such_step"}"""),
        ["NoteRenamed"] = new(WithNote("remark varchar(200) null"), RefactorLog: Rename("SqlSimpleColumn", "[dbo].[widget].[note]", "remark")),
        ["NoteRenamedWithoutLog"] = new(WithNote("remark varchar(200) null")),
        ["NoteRenamedAndNotNull"] = new(WithNote("remark varchar(200) not null"), RefactorLog: Rename("SqlSimpleColumn", "[dbo].[widget].[note]", "remark")),
        ["NameRenamedAndNonUtf8"] = new(WithName("label varchar(50) collate Latin1_General_CI_AS not null"), RefactorLog: Rename("SqlSimpleColumn", "[dbo].[widget].[name]", "label")),
        // The log says table, so a publish ignores it.
        ["NoteRenamedWithWrongLog"] = new(WithNote("remark varchar(200) null"), RefactorLog: Rename("SqlTable", "[dbo].[widget].[note]", "remark")),
        ["WidgetRenamed"] = new(Widget.Replace("dbo.widget", "dbo.gizmo", StringComparison.Ordinal), RefactorLog: Rename("SqlTable", "[dbo].[widget]", "gizmo")),
        ["WidgetRenamedAndNoteNotNull"] = new(
            WithNote("note varchar(200) not null").Replace("dbo.widget", "dbo.gizmo", StringComparison.Ordinal),
            RefactorLog: Rename("SqlTable", "[dbo].[widget]", "gizmo")),
        ["WidgetRenamedAndNonUtf8"] = new(
            WithName("name varchar(50) collate Latin1_General_CI_AS not null").Replace("dbo.widget", "dbo.gizmo", StringComparison.Ordinal),
            RefactorLog: Rename("SqlTable", "[dbo].[widget]", "gizmo")),
        ["WidgetMovedAndNoteNotNull"] = new(
            "create schema shop;\ngo\n" + WithNote("note varchar(200) not null").Replace("dbo.widget", "shop.widget", StringComparison.Ordinal),
            RefactorLog: Rename("SqlTable", "[dbo].[widget]", "shop", "Move Schema", "NewSchema")),
        ["WidgetMoved"] = new(
            "create schema shop;\ngo\n" + Widget.Replace("dbo.widget", "shop.widget", StringComparison.Ordinal),
            RefactorLog: Rename("SqlTable", "[dbo].[widget]", "shop", "Move Schema", "NewSchema")),
        ["WidgetRenamedWithoutLog"] = new(Widget.Replace("dbo.widget", "dbo.gizmo", StringComparison.Ordinal).Replace("pk_widget", "pk_gizmo", StringComparison.Ordinal)),
        ["Gadget"] = new(Widget + "\ngo\ncreate table dbo.gadget (id int not null constraint pk_gadget primary key, label varchar(30) not null);"),
        // The widget becomes the gizmo, and the gadget takes its name.
        ["WidgetNameReused"] = new(
            Widget.Replace("dbo.widget", "dbo.gizmo", StringComparison.Ordinal) + "\ngo\ncreate table dbo.widget (id int not null constraint pk_gadget primary key, label varchar(5) not null);",
            RefactorLog: Log(Operation("SqlTable", "[dbo].[widget]", "gizmo"), Operation("SqlTable", "[dbo].[gadget]", "widget"))),
        ["GadgetWithCollation"] = new(Widget + $"\ngo\ncreate table dbo.gadget (id int not null constraint pk_gadget primary key, label varchar(30) collate {SqlServer.Collation} not null);"),
        ["AliasColumnAdded"] = new("create type dbo.email from varchar(320);\ngo\n" + WithNote("note varchar(200) null,\n    mail dbo.email null")),
        ["WithoutJournal"] = new(Widget, Journal: false),
        ["JournalWithRequiredColumn"] = new(Widget, JournalColumn: "[version] varchar(20) not null,"),
        ["JournalWithOptionalColumn"] = new(Widget, JournalColumn: "[version] varchar(20) null,"),
        ["PostFails"] = new(Widget, Post: "throw 50000, 'the post-deployment script fails', 1;"),
        ["PostIsNotRepeatable"] = new(
            Widget + "\ngo\ncreate table dbo.color (id int identity not null constraint pk_color primary key, name varchar(20) not null);",
            Post: "insert into dbo.color (name) values ('red');"),
        ["PostSeeds"] = new(Widget, Post: "insert into dbo.widget (id, name) select 1, 'a' where not exists (select 1 from dbo.widget where id = 1);"),
        ["PostStep"] = new(Widget, PostStep: "update dbo.widget set note = 'backfilled' where note is null;"),
        ["PostStepWithoutVersion"] = new(Widget, PostStep: "update dbo.widget set note = 'backfilled' where note is null;", DeclaresVersion: false),
        ["PostStepDoesNotJournal"] = new(Widget, PostStep: "update dbo.widget set note = 'backfilled' where note is null;", StepJournals: false),
        ["PreStepBackfillsNoteNotNull"] = new(
            WithNote("note varchar(200) not null"),
            PreStep: "if object_id('dbo.widget') is not null\nbegin\n    exec sp_executesql N'update dbo.widget set note = N'''' where note is null;';\nend;"),
        ["PreStep"] = new(Widget, PreStep: FillNotes),
        // It leaves the journal and a row behind.
        ["PreStepAndPostFails"] = new(Widget, PreStep: FillNotes, Post: "insert into dbo.widget (id, name) values (1, 'a');\ngo\nthrow 50000, 'the post-deployment script fails', 1;"),
        ["PostStepAndJournalRowRewritten"] = new(Widget, Post: "update deploy.applied_step set dacpac_version = '9.9.9.9';", PostStep: "update dbo.widget set note = 'backfilled' where note is null;"),
        ["PostStepAndJournalRowRemoved"] = new(Widget, Post: "delete from deploy.applied_step;", PostStep: "update dbo.widget set note = 'backfilled' where note is null;"),
        // The generated row's id is over 100.
        ["IdCheckAdded"] = new(WithNote(AddedColumn + ",\n    constraint ck_widget_id check (id < 100)")),
        ["NameCheckAdded"] = new(WithNote(AddedColumn + ",\n    constraint ck_widget_name check (len(name) >= 3)")),
        // It writes a row that the new constraint rejects, whatever the table held.
        ["IdCheckBrokenByPre"] = new(
            WithNote(AddedColumn + ",\n    constraint ck_widget_id check (id < 100)"),
            Pre: "if object_id('dbo.widget') is not null and not exists (select 1 from dbo.widget where id = 500)\n    insert into dbo.widget (id, name) values (500, 'pre');"),
        ["NoteCheck"] = new(WithNote("note varchar(200) null,\n    " + NoteCheck)),
        ["NoteCheckBrokenByPost"] = new(WithNote($"{AddedColumn},\n    {NoteCheck}"), Post: ShortNotes),
        ["NoteCheckBrokenByStep"] = new(WithNote($"{AddedColumn},\n    {NoteCheck}"), PostStep: ShortNotes),
        // Neither number fits the type that the seed holds it in.
        ["HugeNumbersInChecks"] = new(WithNote(HugeNumbers)),
        ["HugeNumbersInChecksAndColumnAdded"] = new(WithNote(HugeNumbers + ",\n    added int null")),
        ["FourTables"] = new(FourTables("")),
        ["FourTablesWithChecks"] = new(FourTables(", added int null, constraint ck_t{0}_id check (id < 100)")),
        ["LegacyName"] = new(WithName("name varchar(50) collate Latin1_General_CI_AS not null")),
        ["LegacyNameInAnotherCodePage"] = new(WithName("name varchar(50) collate Cyrillic_General_CI_AS not null")),
        ["LegacyNameInTheSameCodePage"] = new(WithName("name varchar(50) collate Latin1_General_CS_AS not null")),
        ["UnicodeName"] = new(WithName("name nvarchar(50) collate Latin1_General_CI_AS not null")),
        ["UnicodeNameNarrowed"] = new(WithName("name nvarchar(40) collate Latin1_General_CI_AS not null")),
        // sqlpackage raises no alert for the first three, which cut a time or an amount.
        ["Priced"] = new(WithNote(Priced)),
        ["PricedByDate"] = new(WithNote(Priced.Replace("datetime", "date", StringComparison.Ordinal))),
        ["PricedInCents"] = new(WithNote(Priced.Replace("money", "decimal(19, 2)", StringComparison.Ordinal))),
        ["PricedByDateAndColumnInserted"] = new(WithNote("added int null,\n    " + Priced.Replace("datetime", "date", StringComparison.Ordinal))),
        ["PricedInMore"] = new(WithNote(Priced.Replace("money", "decimal(19, 4)", StringComparison.Ordinal).Replace("int", "bigint", StringComparison.Ordinal).Replace("varchar(200)", "varchar(300)", StringComparison.Ordinal))),
        ["PricedByDateAndNoteNotNull"] = new(
            WithNote(Priced.Replace("datetime", "date", StringComparison.Ordinal).Replace("varchar(200) null", "varchar(200) not null", StringComparison.Ordinal)),
            PreStep: FillNotes),
        ["Doubled"] = new(WithFunction(2)),
        ["Tripled"] = new(WithFunction(3)),
        ["NoteWithDefault"] = new(WithNote("note varchar(200) null constraint df_widget_note default ('none')")),
        ["NoteWithDefaultNotNull"] = new(WithNote("note varchar(200) not null constraint df_widget_note default ('none')")),
        // The generated row's id is over 100, so it cannot be its own parent. The check gives a table a row only when the table
        // itself is altered, so a column is added too.
        ["Parent"] = new(WithNote("parent int not null constraint ck_widget_parent check (parent < 100)")),
        ["ParentReferenced"] = new(WithNote("parent int not null constraint ck_widget_parent check (parent < 100) constraint fk_widget_parent references dbo.widget (id),\n    added int null")),
        ["Coded"] = new(WithNote("code char(10) not null constraint ck_widget_code check ([code]='old' OR [code]='new')")),
        ["CodedAndColumnAdded"] = new(WithNote("code char(10) not null constraint ck_widget_code check ([code]='old' OR [code]='new'),\n    added int null")),
        ["PostStepRollsBack"] = new(Widget, PostStep: "update dbo.widget set note = 'x';\nrollback transaction;"),
        ["GoInAComment"] = new(WithNote(AddedColumn), Post: "/* A comment\nGO\nthat holds /* a nested */ one\n*/\nprint 'after';"),
    };

    private string _root = "";

    /// <summary>The path of a project's DACPAC.</summary>
    public string this[string name] => Path.Combine(_root, name, "bin", "Release", $"{name}.dacpac");

    public string StepDirectory(string name) => Path.Combine(_root, name, new StepSettings().Directory);

    public string ProjectFile(string name) => Path.Combine(_root, name, $"{name}.sqlproj");

    /// <summary>The file of a project's pre-deployment step.</summary>
    public string PreStep(string name) => Path.Combine(StepDirectory(name), "pre", PreStepId + ".sql");

    /// <summary>The batches that create a project's tables without sqlpackage, which takes seconds to start.</summary>
    public static IEnumerable<string> SchemaBatches(string name) =>
        s_projects[name].SchemaFiles().Values.SelectMany(file => file.Split("\ngo\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    public async ValueTask InitializeAsync()
    {
        if (!SqlServer.IsAvailable)
        {
            return;
        }

        _root = Directory.CreateTempSubdirectory("axiotypic-sql-tests-").FullName;
        // Nothing above the temporary directory may change how these build.
        await WriteAsync("Directory.Build.props", "<Project />");
        await WriteAsync("Directory.Build.targets", "<Project />");
        await WriteAsync("NuGet.config", """<configuration><packageSources><clear /><add key="nuget.org" value="https://api.nuget.org/v3/index.json" /></packageSources></configuration>""");
        foreach (var (name, project) in s_projects)
        {
            foreach (var (path, text) in project.Files(name))
            {
                await WriteAsync(Path.Combine(name, path), text);
            }
        }

        await WriteAsync("tests.slnx", $"<Solution>{string.Concat(s_projects.Keys.Select(name => $"<Project Path=\"{name}/{name}.sqlproj\" Type=\"42ea0dbd-9cf1-443e-919e-be9c484e4577\" />"))}</Solution>");
        using var build = Process.Start(new ProcessStartInfo("dotnet", ["build", "tests.slnx", "--configuration", "Release", "--nologo", "-v", "quiet"])
        {
            WorkingDirectory = _root,
            RedirectStandardOutput = true,
        })!;
        var output = await build.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await build.WaitForExitAsync(TestContext.Current.CancellationToken);
        Assert.True(build.ExitCode is 0, output);
    }

    public ValueTask DisposeAsync()
    {
        try
        {
            if (_root.Length > 0)
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException)
        {
            // A build server can still hold a file. The operating system clears the temporary directory.
        }

        return ValueTask.CompletedTask;
    }

    private static string WithNote(string columns) => Widget.Replace("note varchar(200) null", columns, StringComparison.Ordinal);

    // A publish rebinds the table to the function that its computed column uses.
    private static string WithFunction(int factor) =>
        $"create function dbo.scaled (@size int) returns int with schemabinding as begin return @size * {factor}; end;\ngo\n" + WithNote("note varchar(200) null,\n    scaled as (dbo.scaled(id))");

    private static string WithName(string columns) => Widget.Replace("name varchar(50)  not null", columns, StringComparison.Ordinal);

    private static string FourTables(string more) => string.Join("\ngo\n", Enumerable.Range(1, 4).Select(number =>
        $"create table dbo.t{number} (id int not null constraint pk_t{number} primary key, name varchar(50) not null{more.Replace("{0}", $"{number}", StringComparison.Ordinal)});"));

    private static string Rename(string type, string element, string newName, string operation = "Rename Refactor", string property = "NewName") =>
        Log(Operation(type, element, newName, operation, property));

    private static string Log(params string[] operations) => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <Operations Version="1.0" xmlns="http://schemas.microsoft.com/sqlserver/dac/Serialization/2012/02">
        {string.Join('\n', operations)}
        </Operations>
        """;

    private static string Operation(string type, string element, string newName, string operation = "Rename Refactor", string property = "NewName") => $"""
          <Operation Name="{operation}" Key="{Guid.NewGuid()}" ChangeDateTime="01/04/2027 09:00:00">
            <Property Name="ElementName" Value="{element}" />
            <Property Name="ElementType" Value="{type}" />
            <Property Name="ParentElementName" Value="[dbo]" />
            <Property Name="ParentElementType" Value="SqlSchema" />
            <Property Name="{property}" Value="[{newName}]" />
          </Operation>
        """;

    private async Task WriteAsync(string path, string text)
    {
        var full = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await File.WriteAllTextAsync(full, text, TestContext.Current.CancellationToken);
    }

    private sealed record Project(
        string Schema, string? Pre = null, string? Post = null, string? PreStep = null, string? PostStep = null, bool StepJournals = true,
        string? RefactorLog = null, bool Journal = true, string? JournalColumn = null, bool DeclaresVersion = true)
    {
        public Dictionary<string, string> SchemaFiles()
        {
            var files = new Dictionary<string, string>(StringComparer.Ordinal) { ["schema.sql"] = Schema + "\ngo\n" };
            if (Journal)
            {
                foreach (var (path, text) in new JournalSettings().CreateModelScripts())
                {
                    files[path] = JournalColumn is null ? text : text.Replace("[commit_sha]", $"{JournalColumn} [commit_sha]", StringComparison.Ordinal);
                }
            }

            return files;
        }

        public Dictionary<string, string> Files(string name)
        {
            var files = SchemaFiles();
            var pre = Pre ?? "";
            var post = Post ?? "";
            if (PreStep is { } preBody)
            {
                files[$"deploy-steps/pre/{PreStepId}.sql"] = s_steps.CreateStep(PreStepId, StepSide.Pre, preBody);
                pre += $"\n:r ./deploy-steps/pre/{PreStepId}.sql\n";
            }

            if (PostStep is { } postBody)
            {
                var step = s_steps.CreateStep(PostStepId, StepSide.Post, postBody);
                files[$"deploy-steps/post/{PostStepId}.sql"] = StepJournals ? step : step.Replace("values (@step_id, @step_side, @step_version, @step_hash);", "select @step_id, @step_side, @step_version, @step_hash where 1 = 0;", StringComparison.Ordinal);
                files[$"deploy-steps/post/{PostStepId}.seed.sql"] = "insert into dbo.widget (id, name, note) values (901, 'seeded', null);\nGO -- a comment after GO\ninsert into dbo.widget (id, name, note) values (902, 'kept', 'mine');\n";
                files[$"deploy-steps/post/{PostStepId}.assert.sql"] = "if (select string_agg(note, ',') within group (order by id) from dbo.widget where id > 900) <> 'backfilled,mine' throw 50000, 'the notes are wrong', 1;\n";
                post += $"\n:r ./deploy-steps/post/{PostStepId}.sql\n";
            }

            var items = string.Concat(files.Keys.Where(file => file.StartsWith("deploy-steps/", StringComparison.Ordinal)).Select(file => $"<None Include=\"{file}\" />"));
            if (pre.Length > 0)
            {
                files["PreDeployment.sql"] = pre + "\ngo\n";
                items += "<PreDeploy Include=\"PreDeployment.sql\" />";
            }

            if (post.Length > 0)
            {
                files["PostDeployment.sql"] = post + "\ngo\n";
                items += "<PostDeploy Include=\"PostDeployment.sql\" />";
            }

            if (RefactorLog is { } log)
            {
                files[$"{name}.refactorlog"] = log;
                items += $"<RefactorLog Include=\"{name}.refactorlog\" />";
            }

            if (DeclaresVersion && (PreStep ?? PostStep) is { })
            {
                items += "<SqlCmdVariable Include=\"DacVersion\"><DefaultValue>0.0.0.0</DefaultValue></SqlCmdVariable>";
            }

            files[$"{name}.sqlproj"] = $"""
                <Project DefaultTargets="Build">
                  <Sdk Name="Microsoft.Build.Sql" Version="2.4.0" />
                  <PropertyGroup>
                    <Name>{name}</Name>
                    <DSP>Microsoft.Data.Tools.Schema.Sql.Sql160DatabaseSchemaProvider</DSP>
                    <ModelCollation>1033,CS</ModelCollation>
                    <DefaultCollation>{SqlServer.Collation}</DefaultCollation>
                  </PropertyGroup>
                  <ItemGroup>{items}</ItemGroup>
                </Project>
                """;
            return files;
        }
    }
}
