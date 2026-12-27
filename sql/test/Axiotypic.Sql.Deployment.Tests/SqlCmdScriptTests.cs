// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>Where a script's batches end.</summary>
public sealed class SqlCmdScriptTests
{
    [Theory]
    [InlineData("select 1;\ngo\nselect 2;", new[] { "select 1;", "select 2;" })]
    [InlineData("select 1;\r\n  GO -- done\r\nselect 2;", new[] { "select 1;", "select 2;" })]
    [InlineData("select 1;\rGO\rselect 2;", new[] { "select 1;", "select 2;" })]
    [InlineData("select '$(note)';\ngo 2 /* continued\n*/ select 2;", new[] { "select '$(note)';", "select '$(note)';", "/*\n*/ select 2;" })]
    [InlineData("select 1;\ngo 2\n", new[] { "select 1;", "select 1;" })]
    [InlineData("select '\ngo\n';", new[] { "select '\ngo\n';" })]
    [InlineData("/* /* */\ngo\n*/ select 1;", new[] { "/* /* */\ngo\n*/ select 1;" })]
    [InlineData("select [a]]\ngo\n];", new[] { "select [a]]\ngo\n];" })]
    [InlineData("-- it's\ngo\nselect 1;", new[] { "-- it's", "select 1;" })]
    [InlineData("goto done;\ndone:", new[] { "goto done;\ndone:" })]
    public void A_script_is_split_at_GO_lines_in_code_only(string script, string[] expected) =>
        Assert.Equal(expected, SqlCmdScript.Batches(script, "the script").Select(batch => batch.Trim()));

    [Fact]
    public void A_fixture_keeps_line_breaks_inside_sql_values()
    {
        const string Sql = "select 'one\rtwo\r\nthree\nfour', [a\rb];";

        Assert.Equal(Sql, Assert.Single(SqlCmdScript.Batches(Sql + "\rGO\r", "the fixture")).TrimEnd());
    }

    [Fact]
    public void A_batch_that_does_not_parse_names_its_line_in_the_script()
    {
        var exception = Assert.Throws<SqlDeploymentException>(() => SqlCmdScript.Parse("select 1;\ngo\n\nselect from;\ngo\n", "the script").ToList());

        Assert.Contains("Line 4 of the script", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_repeated_batch_is_parsed_once_and_the_next_keeps_its_line_number()
    {
        const string Script = ":setvar table widget\rselect * from [$(table)];\rGO 2 /* continued\r*/ select 1;";

        Assert.Equal([1, 3], SqlCmdScript.Parse(Script, "the script").Select(batch => batch.StartLine));
    }
}
