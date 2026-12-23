// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>Which table of the release before it each table of a release was.</summary>
public sealed class PreviousTableNamesTests
{
    private const string First = "11111111-1111-1111-1111-111111111111";
    private const string Second = "22222222-2222-2222-2222-222222222222";

    [Fact]
    public async Task A_table_that_no_operation_names_keeps_its_name() =>
        Assert.Equal(["[dbo].[a]<-[dbo].[a]"], await NamesAsync(["[dbo].[a]"], "", null));

    [Fact]
    public async Task A_table_that_takes_the_name_another_gave_up_is_traced_to_its_own() =>
        Assert.Equal(
            ["[dbo].[b]<-[dbo].[a]", "[dbo].[c]<-[dbo].[b]"],
            await NamesAsync(["[dbo].[a]", "[dbo].[b]"], "", Rename(First, "[dbo].[b]", "c") + Rename(Second, "[dbo].[a]", "b")));

    [Fact]
    public async Task Two_tables_that_swap_names_are_told_apart() =>
        Assert.Equal(
            ["[dbo].[a]<-[dbo].[b]", "[dbo].[b]<-[dbo].[a]"],
            await NamesAsync(
                ["[dbo].[a]", "[dbo].[b]"], "",
                Rename(First, "[dbo].[a]", "c") + Rename(Second, "[dbo].[b]", "a") + Rename("33333333-3333-3333-3333-333333333333", "[dbo].[c]", "b")));

    // The earlier release renamed a to b and has since had a new a, which keeps its name. Its log writes the key its own way.
    [Fact]
    public async Task An_operation_that_the_earlier_release_records_is_not_applied_again() =>
        Assert.Equal(
            ["[dbo].[a]<-[dbo].[a]", "[dbo].[b]<-[dbo].[b]"],
            await NamesAsync(["[dbo].[a]", "[dbo].[b]"], Rename("{aaaaaaaa-1111-1111-1111-111111111111}", "[dbo].[a]", "b"), Rename("AAAAAAAA-1111-1111-1111-111111111111", "[dbo].[a]", "b")));

    private static async Task<IEnumerable<string>> NamesAsync(string[] previousTables, string previousLog, string? candidateLog)
    {
        using var before = new TestDirectory();
        using var after = new TestDirectory();
        var elements = string.Concat(previousTables.Select(table => $"<Element Type=\"SqlTable\" Name=\"{table}\" />"));
        var previous = await Dacpac.OpenAsync(await DacpacFile.WriteAsync(before.FullName, elements, Log(previousLog)), TestContext.Current.CancellationToken);
        var candidate = await Dacpac.OpenAsync(
            candidateLog is null ? await DacpacFile.WriteAsync(after.FullName) : await DacpacFile.WriteAsync(after.FullName, "", Log(candidateLog)),
            TestContext.Current.CancellationToken);
        return RefactorLogs.PreviousTableNames(previous, candidate).Select(pair => $"{pair.Key}<-{pair.Value}").Order(StringComparer.Ordinal);
    }

    private static (string Entry, string Text) Log(string operations) =>
        ("refactor.xml", $"<Operations Version=\"1.0\" xmlns=\"http://schemas.microsoft.com/sqlserver/dac/Serialization/2012/02\">{operations}</Operations>");

    private static string Rename(string key, string element, string newName) => $"""
        <Operation Name="Rename Refactor" Key="{key}" ChangeDateTime="01/04/2027 09:00:00">
          <Property Name="ElementName" Value="{element}" />
          <Property Name="ElementType" Value="SqlTable" />
          <Property Name="NewName" Value="[{newName}]" />
        </Operation>
        """;
}
