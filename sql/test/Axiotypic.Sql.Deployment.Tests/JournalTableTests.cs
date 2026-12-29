// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment.Tests;

public sealed class JournalTableTests
{
    [Theory]
    [InlineData("""<Element Type="SqlComputedColumn" Name="[deploy].[journal].[id]" />""")]
    [InlineData("""<Element Type="SqlSimpleColumn" Name="[deploy].[journal].[id]"><Property Name="IsIdentity" Value="True" /></Element>""")]
    public async Task A_generated_column_can_be_read_but_cannot_be_written(string column)
    {
        using var directory = new TestDirectory();
        var path = await DacpacFile.WriteAsync(directory.FullName, $"""
            <Element Type="SqlTable" Name="[deploy].[journal]">
              <Relationship Name="Columns">
                <Entry>{column}</Entry>
                <Entry><Element Type="SqlSimpleColumn" Name="[deploy].[journal].[name]" /></Entry>
              </Relationship>
            </Element>
            """);
        var dacpac = await Dacpac.OpenAsync(path, TestContext.Current.CancellationToken);

        Assert.Null(JournalTable.Problem(dacpac, "[deploy].[journal]", ["name"], ["id"], "a publish"));
        var problem = JournalTable.Problem(dacpac, "[deploy].[journal]", ["name", "id"], [], "a publish");
        Assert.Contains("column(s) id", problem, StringComparison.Ordinal);
    }
}
