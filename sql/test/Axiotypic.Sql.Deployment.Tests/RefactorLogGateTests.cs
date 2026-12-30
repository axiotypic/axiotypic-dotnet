// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>Which logged renames the <c>refactorLog</c> gate lets through, by what the database has and what the publish would rename.</summary>
public sealed class RefactorLogGateTests
{
    private const string MoveKey = "3d5e7f90-6a1b-4c2d-8e3f-9a0b1c2d3e4f";
    private const string Applied = $"create table dbo.__RefactorLog (OperationKey uniqueidentifier not null primary key); insert into dbo.__RefactorLog values ('{MoveKey}');";

    [SqlServerTheory]
    [InlineData("SqlRole", "create role old_name;", true, "would record as done without making them: SqlRole [old_name] to [new_name]")]
    [InlineData("SqlRole", "create role old_name;", false, "the model has no SqlRole called [new_name]")]
    [InlineData("SqlRole", "create role old_name; create role new_name;", true, null)]
    [InlineData("SqlRole", "select 1;", true, null)]
    [InlineData("SqlRole", "select 1;", false, null)]
    [InlineData("SqlUser", "create user old_name without login;", true, "SqlUser [old_name] to [new_name]")]
    [InlineData("SqlSchema", "create schema old_name;", true, "SqlSchema [old_name] to [new_name]")]
    [InlineData("SqlPartitionFunction", "create partition function old_name (int) as range left for values (1);", true, "SqlPartitionFunction [old_name] to [new_name]")]
    [InlineData("SqlDatabaseDdlTrigger", "exec ('create trigger old_name on database for create_table as print 1;');", true, "SqlDatabaseDdlTrigger [old_name] to [new_name]")]
    [InlineData("SqlDatabaseDdlTrigger", "select 1;", true, null)]
    [InlineData("SqlFullTextCatalog", "select 1;", true, null)]
    public async Task A_rename_outside_any_schema_is_refused_while_the_database_has_only_the_old_name(string type, string setup, bool inModel, string? expected)
    {
        var gate = await GateAsync(setup, inModel ? $"<Element Type=\"{type}\" Name=\"[new_name]\" />" : "", Operation("Rename Refactor", "[old_name]", type, "NewName", "new_name"));

        AssertGate(gate, expected);
    }

    [SqlServerTheory]
    [InlineData("SqlXmlSchemaCollection", "create xml schema collection dbo.old_name as N'<xsd:schema xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\"><xsd:element name=\"a\" /></xsd:schema>';", "[dbo].[old_name]", "[dbo].[new_name]")]
    [InlineData("SqlStatistic", "create table dbo.widget (id int); create statistics old_name on dbo.widget (id);", "[dbo].[widget].[old_name]", "[dbo].[widget].[new_name]")]
    [InlineData("SqlTableTypeSimpleColumn", "create type dbo.widgets as table (old_name int);", "[dbo].[widgets].[old_name]", "[dbo].[widgets].[new_name]")]
    public async Task A_rename_that_a_publish_does_not_make_is_refused_while_the_database_has_only_the_old_name(string type, string setup, string oldName, string newName)
    {
        var elements = $"<Element Type=\"{type}\" Name=\"{newName}\" />";
        var operation = Operation("Rename Refactor", oldName, type, "NewName", "new_name");

        AssertGate(await GateAsync(setup, elements, operation), $"{type} {oldName} to {newName}");
        AssertGate(await GateAsync(setup, elements, [(type, newName)], operation), null);
        AssertGate(await GateAsync("select 1;", elements, operation), null);
    }

    [SqlServerTheory]
    [InlineData("SqlTable", "create table dbo.old_name (id int); create type dbo.new_name from int;")]
    [InlineData("SqlUserDefinedDataType", "create type dbo.old_name from int; create table dbo.new_name (id int);")]
    public async Task A_table_and_a_type_with_the_same_name_are_distinct(string type, string setup)
    {
        var gate = await GateAsync(setup, $"<Element Type=\"{type}\" Name=\"[dbo].[new_name]\" />",
            Operation("Rename Refactor", "[dbo].[old_name]", type, "NewName", "new_name"));

        AssertGate(gate, $"{type} [dbo].[old_name] to [dbo].[new_name]");
    }

    [SqlServerTheory]
    [InlineData("SqlSimpleColumn", "create table dbo.widget (old_name int); create index new_name on dbo.widget (old_name);", true)]
    [InlineData("SqlIndex", "create table dbo.widget (new_name int); create index old_name on dbo.widget (new_name);", true)]
    [InlineData("SqlStatistic", "create table dbo.widget (new_name int); create statistics old_name on dbo.widget (new_name);", true)]
    [InlineData("SqlSimpleColumn", "create table dbo.widget (id int); create index old_name on dbo.widget (id);", false)]
    [InlineData("SqlIndex", "create table dbo.widget (old_name int);", false)]
    public async Task A_pending_rename_looks_for_the_right_kind_of_table_member(string type, string setup, bool pending)
    {
        const string OldName = "[dbo].[widget].[old_name]";
        const string NewName = "[dbo].[widget].[new_name]";
        var gate = await GateAsync(setup, $"<Element Type=\"{type}\" Name=\"{NewName}\" />",
            Operation("Rename Refactor", OldName, type, "NewName", "new_name"));

        AssertGate(gate, pending ? $"{type} {OldName} to {NewName}" : null);
    }

    [SqlServerTheory]
    [InlineData("create table dbo.widget (id int);", null)]
    [InlineData("create table dbo.widget (id int); insert into dbo.widget values (1);", "what neither this database nor the model has")]
    public async Task An_operation_that_names_nothing_is_refused_only_on_a_database_with_rows(string setup, string? expected)
    {
        // The old name is wrong, so the column that it was meant for would be dropped.
        var gate = await GateAsync(
            setup, "<Element Type=\"SqlSimpleColumn\" Name=\"[dbo].[widget].[remark]\" />",
            Operation("Rename Refactor", "[dbo].[wigdet].[note]", "SqlSimpleColumn", "NewName", "remark"));

        AssertGate(gate, expected);
    }

    [SqlServerTheory]
    // The table is still under the name from before the move.
    [InlineData("create table dbo.widget (id int);", "SqlView", "the model has no SqlView called [shop].[gizmo]")]
    [InlineData("create table dbo.widget (id int);", "SqlTable", null)]
    // The move was applied, so this table is another one.
    [InlineData(Applied + " create table dbo.widget (id int);", "SqlView", null)]
    [InlineData("select 1;", "SqlView", null)]
    public async Task A_wrong_entry_is_refused_after_another_entry_for_the_same_object(string setup, string type, string? expected)
    {
        var gate = await GateAsync(
            setup,
            "<Element Type=\"SqlTable\" Name=\"[shop].[gizmo]\" />",
            [("SqlTable", "[shop].[gizmo]")],
            Operation("Move Schema", "[dbo].[widget]", "SqlTable", "NewSchema", "shop", MoveKey),
            Operation("Rename Refactor", "[shop].[widget]", type, "NewName", "gizmo"));

        AssertGate(gate, expected);
    }

    private static void AssertGate(GateResult gate, string? expected)
    {
        Assert.True((expected is null ? GateOutcome.Passed : GateOutcome.Refused) == gate.Outcome, gate.Message);
        Assert.Contains(expected ?? "", gate.Message, StringComparison.Ordinal);
    }

    private static Task<GateResult> GateAsync(string setup, string elements, params string[] operations) => GateAsync(setup, elements, [], operations);

    // The renames are what sqlpackage's report says that the publish would rename.
    private static async Task<GateResult> GateAsync(string setup, string elements, (string Type, string Value)[] renames, params string[] operations)
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.ExecuteAsync(setup);
        using var directory = new TestDirectory();
        var dacpac = await DacpacFile.WriteAsync(
            directory.FullName, elements,
            ("refactor.xml", $"<Operations Version=\"1.0\" xmlns=\"http://schemas.microsoft.com/sqlserver/dac/Serialization/2012/02\">{string.Concat(operations)}</Operations>"));
        return await RefactorLogs.GateAsync(await Dacpac.OpenAsync(dacpac, TestContext.Current.CancellationToken), database.Target,
            [new ReportOperation("Rename", false, [.. renames.Select(rename => new ReportItem(rename.Value, rename.Type))])],
            TestContext.Current.CancellationToken);
    }

    private static string Operation(string name, string element, string type, string property, string value, string? key = null) => $"""
        <Operation Name="{name}" Key="{key ?? Guid.NewGuid().ToString()}" ChangeDateTime="01/04/2027 09:00:00">
          <Property Name="ElementName" Value="{element}" />
          <Property Name="ElementType" Value="{type}" />
          <Property Name="{property}" Value="[{value}]" />
        </Operation>
        """;
}
