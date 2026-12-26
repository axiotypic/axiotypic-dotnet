// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>What is said of a sqlpackage that failed. Each output is what sqlpackage 170 printed, shortened.</summary>
public sealed class SqlPackageTests
{
    // sqlpackage writes its progress to another stream than its errors, so where these land varies.
    private const string TimeElapsed = "Time elapsed 0:00:02.09";
    private const string Failed = "Updating database (Failed)";

    // The script has the words of its error, so finding them in an explanation does not show that the error is there.
    private static readonly string[] s_failedStep =
    [
        "*** Could not deploy package.",
        "Error SQL72014: Core Microsoft SqlClient Data Provider: Msg 50000, Level 16, State 1, Line 28 Step 20260101_fill ended the transaction that it runs in.",
        "Error SQL72045: Script execution error.  The executed script:",
        "BEGIN TRANSACTION;",
        "ROLLBACK;",
        "IF @@trancount <> 1",
        "    BEGIN",
        "        THROW 50000, 'Step 20260101_fill ended the transaction that it runs in.', 1;",
        "    END",
        "INSERT  INTO [deploy].[applied_step] (step_id, side, dacpac_version, script_hash)",
        "VALUES                              (@step_id, @step_side, @step_version, @step_hash);",
        "COMMIT TRANSACTION;",
    ];

    /// <summary>Each progress line that can come late, at every place in an error and its script.</summary>
    public static MatrixTheoryData<string, int> LateProgress => new([TimeElapsed, Failed], Enumerable.Range(0, s_failedStep.Length + 1));

    [Theory]
    [MemberData(nameof(LateProgress))]
    public void An_error_is_given_without_its_script_wherever_a_progress_line_lands(string progress, int place) => Assert.Equal(
        "Error SQL72014: Core Microsoft SqlClient Data Provider: Msg 50000, Level 16, State 1, Line 28 Step 20260101_fill ended the transaction that it runs in.",
        SqlPackage.Explain(string.Join('\n', [
            "Updating database (Start)",
            "An error occurred while the batch was being executed.",
            .. s_failedStep[..place],
            progress,
            .. s_failedStep[place..]])));

    [Fact]
    public void What_a_script_prints_is_not_taken_for_an_error()
    {
        const string Output = """
            Updating database (Start)
            Msg 1, printed by the script
            *** Filling widgets ***
            An error occurred while the batch was being executed.
            Updating database (Failed)
            *** Could not deploy package.
            Error SQL72014: Core Microsoft SqlClient Data Provider: Msg 50000, Level 16, State 1, Line 3 It failed
            Error SQL72045: Script execution error.  The executed script:
            PRINT 'Msg 1, printed by the script';
            Time elapsed 0:00:02.09
            """;

        Assert.Equal("Error SQL72014: Core Microsoft SqlClient Data Provider: Msg 50000, Level 16, State 1, Line 3 It failed.", SqlPackage.Explain(Output));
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
    public void Only_the_first_three_errors_are_given_with_all_their_continuation_lines()
    {
        var lines = Enumerable.Repeat("The next line.", 2_048).ToArray();
        var output = string.Join('\n', [
            "Warning SQL72015: Data loss.",
            "Error SQL72014: First.", .. lines,
            "Error SQL72014: Second.",
            "Error SQL72014: Third.",
            "Error SQL72014: Fourth."]);

        Assert.Equal($"Error SQL72014: First. {string.Join(' ', lines)} Error SQL72014: Second. Error SQL72014: Third.", SqlPackage.Explain(output));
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
