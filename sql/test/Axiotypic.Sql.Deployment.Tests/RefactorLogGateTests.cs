// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>Which logged renames the <c>refactorLog</c> gate lets through, on databases that have or lack the old name.</summary>
public sealed class RefactorLogGateTests
{
    private const string MoveKey = "3d5e7f90-6a1b-4c2d-8e3f-9a0b1c2d3e4f";
    private const string Applied = $"create table dbo.__RefactorLog (OperationKey uniqueidentifier not null primary key); insert into dbo.__RefactorLog values ('{MoveKey}');";

    [SqlServerTheory]
    [InlineData("SqlRole", "create role old_name;", true, "without renaming or creating anything: SqlRole [old_name] to [new_name]")]
    [InlineData("SqlRole", "create role old_name;", false, "the model has no SqlRole called [new_name]")]
    [InlineData("SqlRole", "create role old_name; create role new_name;", true, null)]
    [InlineData("SqlRole", "select 1;", true, null)]
    [InlineData("SqlRole", "select 1;", false, null)]
    [InlineData("SqlUser", "create user old_name without login;", true, "SqlUser [old_name] to [new_name]")]
    [InlineData("SqlSchema", "create schema old_name;", true, "SqlSchema [old_name] to [new_name]")]
    [InlineData("SqlPartitionFunction", "create partition function old_name (int) as range left for values (1);", true, "SqlPartitionFunction [old_name] to [new_name]")]
    public async Task A_rename_outside_any_schema_is_refused_while_the_database_has_only_the_old_name(string type, string setup, bool inModel, string? expected)
    {
        var gate = await GateAsync(setup, inModel ? $"<Element Type=\"{type}\" Name=\"[new_name]\" />" : "", Operation("Rename Refactor", "[old_name]", type, "NewName", "new_name"));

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
            Operation("Move Schema", "[dbo].[widget]", "SqlTable", "NewSchema", "shop", MoveKey),
            Operation("Rename Refactor", "[shop].[widget]", type, "NewName", "gizmo"));

        AssertGate(gate, expected);
    }

    private static void AssertGate(GateResult gate, string? expected)
    {
        Assert.True((expected is null ? GateOutcome.Passed : GateOutcome.Refused) == gate.Outcome, gate.Message);
        Assert.Contains(expected ?? "", gate.Message, StringComparison.Ordinal);
    }

    private static async Task<GateResult> GateAsync(string setup, string elements, params string[] operations)
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.ExecuteAsync(setup);
        using var directory = new TestDirectory();
        var dacpac = await DacpacFile.WriteAsync(
            directory.FullName, elements,
            ("refactor.xml", $"<Operations Version=\"1.0\" xmlns=\"http://schemas.microsoft.com/sqlserver/dac/Serialization/2012/02\">{string.Concat(operations)}</Operations>"));
        return await RefactorLogs.GateAsync(await Dacpac.OpenAsync(dacpac, TestContext.Current.CancellationToken), database.Target, TestContext.Current.CancellationToken);
    }

    private static string Operation(string name, string element, string type, string property, string value, string? key = null) => $"""
        <Operation Name="{name}" Key="{key ?? Guid.NewGuid().ToString()}" ChangeDateTime="01/04/2027 09:00:00">
          <Property Name="ElementName" Value="{element}" />
          <Property Name="ElementType" Value="{type}" />
          <Property Name="{property}" Value="[{value}]" />
        </Operation>
        """;
}
