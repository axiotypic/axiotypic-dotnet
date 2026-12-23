// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>Which lines of a pre-deployment script retire a column, and so let a release drop it.</summary>
public sealed class ColumnRetirementTests
{
    private const string Marker = """-- column-retirement: {"column":"[dbo].[widget].[note]","step":"20270106_retire_widget_note"}""";

    [Theory]
    [InlineData("{0}\n", true)]
    [InlineData("print 'one';\ngo\n{0}\nprint 'two';\n", true)]
    // Each of these ends before the marker.
    [InlineData("/* It's over\n here */ print 'and\n here';\n{0}\n", true)]
    [InlineData("-- It's one line.\n{0}\n", true)]
    [InlineData(":setvar owner \"it's\n{0}\n", true)]
    [InlineData("print N'To retire a column, write\n{0}\n';\n", false)]
    [InlineData("/* Not yet:\n/* nested */\n{0}\n*/\n", false)]
    [InlineData("select 1 as [a\n{0}\n];\n", false)]
    [InlineData("print 'one'; {0}\n", false)]
    public async Task A_retirement_is_a_comment_line_and_not_text_that_looks_like_one(string script, bool retires)
    {
        ArgumentNullException.ThrowIfNull(script);
        using var directory = new TestDirectory();
        var path = await DacpacFile.WriteAsync(
            directory.FullName,
            "",
            ("predeploy.sql", script.Replace("{0}", Marker, StringComparison.Ordinal)),
            ("postdeploy.sql", "declare @step_id varchar(128) = '20270106_retire_widget_note';\n"));

        var columns = ColumnRetirements.Read(await Dacpac.OpenAsync(path, TestContext.Current.CancellationToken), "-- column-retirement: ");

        Assert.Equal(retires ? ["[dbo].[widget].[note]"] : [], columns);
    }

    [Theory]
    [InlineData("[dbo].[widget].[unit price]", true)]
    [InlineData("[dbo].[widget].[größe]", true)]
    [InlineData("[dbo].[order-line].[a]]b.c]", true)]
    [InlineData("[dbo].[widget]", false)]
    [InlineData("[dbo].[widget].[a]b]", false)]
    [InlineData("dbo.widget.note", false)]
    public async Task A_retirement_can_name_any_column_in_brackets(string column, bool valid)
    {
        using var directory = new TestDirectory();
        var path = await DacpacFile.WriteAsync(
            directory.FullName,
            "",
            ("predeploy.sql", $$"""-- column-retirement: {"column":"{{column}}","step":"20270106_retire"}"""),
            ("postdeploy.sql", "declare @step_id varchar(128) = '20270106_retire';\n"));
        var dacpac = await Dacpac.OpenAsync(path, TestContext.Current.CancellationToken);

        if (valid)
        {
            Assert.Equal([column], ColumnRetirements.Read(dacpac, "-- column-retirement: "));
        }
        else
        {
            Assert.Throws<SqlDeploymentException>(() => ColumnRetirements.Read(dacpac, "-- column-retirement: "));
        }
    }
}
