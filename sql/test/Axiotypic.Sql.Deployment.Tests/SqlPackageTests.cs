// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>What is said of a sqlpackage that failed. Each output is what sqlpackage 170 printed, shortened.</summary>
public sealed class SqlPackageTests
{
    [Fact]
    public void An_error_is_given_without_the_script_that_failed()
    {
        const string Output = """
            Updating database (Start)
            An error occurred while the batch was being executed.
            Updating database (Failed)
            *** Could not deploy package.
            Error SQL72014: Core Microsoft SqlClient Data Provider: Msg 50000, Level 16, State 1, Line 28 Step 20260101_fill ended the transaction that it runs in.
            Time elapsed 0:00:02.09
            Error SQL72045: Script execution error.  The executed script:
            IF NOT EXISTS (SELECT 1
                           FROM   [deploy].[applied_step]
                           WHERE  step_id = N'20260101_fill')
                BEGIN
                    BEGIN TRANSACTION;
                    ROLLBACK;
                    INSERT  INTO [deploy].[applied_step] (step_id, side, dacpac_version, script_hash)
                    VALUES                              (@step_id, @step_side, @step_version, @step_hash);
                    COMMIT TRANSACTION;
                END
            """;

        Assert.Equal(
            "Error SQL72014: Core Microsoft SqlClient Data Provider: Msg 50000, Level 16, State 1, Line 28 Step 20260101_fill ended the transaction that it runs in.",
            SqlPackage.Explain(Output));
    }

    [Fact]
    public void Errors_come_before_warnings_and_keep_every_line_of_their_text()
    {
        const string Output = """
            *** Could not deploy package.
            Warning SQL72015: The column [dbo].[widget].[note] is being dropped, data loss could occur.
            Error SQL72014: Core Microsoft SqlClient Data Provider: Msg 50000, Level 16, State 1, Line 3 Two widgets share a name:
            left and right
            Error SQL72045: Script execution error.  The executed script:
            THROW 50000, @message, 1;
            Error SQL72014: Core Microsoft SqlClient Data Provider: Msg 1802, Level 16, State 4, Line 1 CREATE DATABASE failed
            Time elapsed 0:00:02.09
            """;

        Assert.Equal(
            "Error SQL72014: Core Microsoft SqlClient Data Provider: Msg 50000, Level 16, State 1, Line 3 Two widgets share a name: left and right " +
            "Error SQL72014: Core Microsoft SqlClient Data Provider: Msg 1802, Level 16, State 4, Line 1 CREATE DATABASE failed " +
            "Warning SQL72015: The column [dbo].[widget].[note] is being dropped, data loss could occur.",
            SqlPackage.Explain(Output));
    }

    [Fact]
    public void A_failure_without_an_error_number_is_given_by_its_last_lines()
    {
        const string Output = """
            Publishing to database 'shop' on server 'sql.example.com'.
            *** Could not deploy package.
            Unable to connect to target server 'sql.example.com'. Please verify the connection information such as the server name, login credentials, and firewall rules for the target server.
            Login failed for user 'deployer'.
            Time elapsed 0:00:01.07
            """;

        var explanation = SqlPackage.Explain(Output);

        Assert.Contains("Unable to connect to target server 'sql.example.com'.", explanation, StringComparison.Ordinal);
        Assert.EndsWith("Login failed for user 'deployer'.", explanation, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("*** Argument 'Action' has an invalid value: 'None'.\n", "*** Argument 'Action' has an invalid value: 'None'.")]
    [InlineData("1\n2\n3\n4\n5\n6\n", "2 3 4 5 6.")]
    public void Any_other_output_is_given_by_its_last_lines(string output, string expected) =>
        Assert.Equal(expected, SqlPackage.Explain(output));
}
