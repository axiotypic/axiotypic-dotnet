// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Sql.Deployment.Tool;

namespace Axiotypic.Sql.Deployment.Tests;

public sealed class ReportCommandTests
{
    [Theory]
    [InlineData("--dacpac", "")]
    [InlineData("--dacpac", "  ")]
    [InlineData("--bundle", "", "--repository", "example/shop", "--release", "v1.0", "--commit", "abc")]
    [InlineData("--repository", " ", "--bundle", "bundle", "--release", "v1.0", "--commit", "abc")]
    public void An_empty_source_value_is_a_parse_error(string option, string value, params string[] rest)
    {
        var command = ReportCommand.Create();
        var parsed = command.Parse(["--database", "shop", "--environment", "test", "--server", "localhost", "--database-name", "shop", "--azure-cli", option, value, .. rest]);

        Assert.Contains(parsed.Errors, error => error.Message.Contains(option, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData()]
    [InlineData("--dacpac", "shop.dacpac", "--bundle", "bundle", "--repository", "example/shop", "--release", "v1.0", "--commit", "abc")]
    public void A_report_needs_exactly_one_source_before_it_can_clear_the_output(params string[] source)
    {
        var command = ReportCommand.Create();
        var parsed = command.Parse(["--database", "shop", "--environment", "test", "--server", "localhost", "--database-name", "shop", "--azure-cli", .. source]);

        Assert.Contains(parsed.Errors, error => error.Message.Contains("--dacpac", StringComparison.Ordinal) && error.Message.Contains("--bundle", StringComparison.Ordinal));
    }
}
