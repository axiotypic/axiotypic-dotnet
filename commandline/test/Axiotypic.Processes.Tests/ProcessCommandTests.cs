// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Processes.Tests;

/// <summary>What a command accepts, and that it does not give away its arguments.</summary>
public sealed class ProcessCommandTests
{
    [Fact]
    public void An_argument_that_the_program_would_not_get_whole_is_an_error()
    {
        var exception = Assert.Throws<ArgumentException>("arguments", () => new ProcessCommand("git", ["--password", "secret\0rest"]));

        Assert.Contains("Argument 1", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", exception.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("arguments", () => new ProcessCommand("git", [null!]));
    }

    [Theory]
    [InlineData("", "value")]
    [InlineData("A=B", "value")]
    [InlineData("A\0", "value")]
    [InlineData("A", "value\0")]
    public void An_environment_variable_that_would_change_its_meaning_is_an_error(string name, string value) =>
        Assert.Throws<ArgumentException>(() => new ProcessCommand("git") { Environment = new Dictionary<string, string?> { [name] = value } });

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    [InlineData(uint.MaxValue)]
    public void A_time_that_no_run_could_keep_to_is_an_error(long milliseconds)
    {
        var time = TimeSpan.FromMilliseconds(milliseconds);

        Assert.Throws<ArgumentOutOfRangeException>(() => new ProcessCommand("git") { Timeout = time });
        Assert.Throws<ArgumentOutOfRangeException>(() => new ProcessCommand("git") { StopTimeout = time });
    }

    [Fact]
    public void A_stop_always_has_a_limit() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new ProcessCommand("git") { StopTimeout = Timeout.InfiniteTimeSpan });

    [Fact]
    public void A_later_change_to_what_a_command_was_made_from_does_not_reach_it()
    {
        List<string> arguments = ["status"];
        var environment = new Dictionary<string, string?> { ["A"] = "1" };
        var command = new ProcessCommand("git", arguments) { Environment = environment };

        arguments.Add("--short");
        environment["A"] = "2";

        Assert.Equal(["status"], command.Arguments);
        Assert.Equal("1", command.Environment["A"]);
    }

    [Fact]
    public void Its_text_leaves_out_the_arguments() => Assert.Equal("git", new ProcessCommand("git", ["secret"]).ToString());
}
