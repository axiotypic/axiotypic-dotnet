// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>Where a script's batches end.</summary>
public sealed class SqlCmdScriptTests
{
    [Theory]
    [InlineData("select 1;\ngo\nselect 2;", new[] { "select 1;", "select 2;" })]
    [InlineData("select 1;\r\n  GO -- done\r\nselect 2;", new[] { "select 1;", "select 2;" })]
    [InlineData("select 1;\ngo 2\n", new[] { "select 1;", "select 1;" })]
    [InlineData("select '\ngo\n';", new[] { "select '\ngo\n';" })]
    [InlineData("/* /* */\ngo\n*/ select 1;", new[] { "/* /* */\ngo\n*/ select 1;" })]
    [InlineData("select [a]]\ngo\n];", new[] { "select [a]]\ngo\n];" })]
    [InlineData("-- it's\ngo\nselect 1;", new[] { "-- it's", "select 1;" })]
    [InlineData("goto done;\ndone:", new[] { "goto done;\ndone:" })]
    public void A_script_is_split_at_GO_lines_in_code_only(string script, string[] expected) =>
        Assert.Equal(expected, SqlCmdScript.Batches(script, "the script").Select(batch => batch.Trim()));

    [Fact]
    public void A_batch_that_does_not_parse_names_its_line_in_the_script()
    {
        var exception = Assert.Throws<SqlDeploymentException>(() => SqlCmdScript.Parse("select 1;\ngo\n\nselect from;\ngo\n", "the script").ToList());

        Assert.Contains("Line 4 of the script", exception.Message, StringComparison.Ordinal);
    }
}
