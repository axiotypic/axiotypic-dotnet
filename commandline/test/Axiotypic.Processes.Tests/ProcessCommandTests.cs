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
    [InlineData("A=secret", "value")]
    [InlineData("A\0", "value")]
    [InlineData("A", "secret\0")]
    public void An_environment_variable_that_would_change_its_meaning_is_an_error(string name, string value)
    {
        var exception = Assert.Throws<ArgumentException>(nameof(value), () => new ProcessCommand("git") { Environment = new Dictionary<string, string?> { [name] = value } });

        Assert.DoesNotContain("secret", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_command_keeps_the_environment_variables_that_it_checked()
    {
        var command = new ProcessCommand("git") { Environment = new ChangingEnvironment { ["A"] = "first" } };

        Assert.Equal("first", command.Environment["A"]);
    }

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
    public void A_stop_always_has_a_limit()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ProcessCommand("git") { StopTimeout = Timeout.InfiniteTimeSpan });
        Assert.Throws<ArgumentOutOfRangeException>(() => new ProcessCommand("git") { GracePeriod = Timeout.InfiniteTimeSpan });
        Assert.Throws<ArgumentOutOfRangeException>(() => new ProcessCommand("git") { GracePeriod = TimeSpan.FromMilliseconds(uint.MaxValue) });
        Assert.Equal(TimeSpan.Zero, new ProcessCommand("git") { GracePeriod = TimeSpan.Zero }.GracePeriod);
    }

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
    public void A_command_and_its_result_keep_their_copies_private()
    {
        var command = new ProcessCommand("git", ["status"]) { Environment = new Dictionary<string, string?> { ["A"] = "one" } };
        var result = new ProcessTextResult("git", 0, [new("one", standardError: false)]);

        Assert.Multiple(
            () => Check(command.Arguments),
            () => Check(command.Environment),
            () => Check(result.Lines));

        static void Check(object values)
        {
            if (values is System.Collections.ICollection collection)
            {
                try
                {
                    Assert.False(collection.SyncRoot is System.Collections.IList { IsReadOnly: false } or System.Collections.IDictionary { IsReadOnly: false });
                }
                catch (NotSupportedException)
                {
                    // The collection has no synchronization object.
                }
            }
        }
    }

    [Fact]
    public void Names_that_differ_only_in_case_are_the_same_variable_only_on_Windows()
    {
        var variables = new Dictionary<string, string?> { ["Name"] = "one", ["NAME"] = "two" };
        var command = new ProcessCommand("git") { Environment = variables };

        Assert.Equal(OperatingSystem.IsWindows() ? "two" : "one", command.Environment["Name"]);
        Assert.Equal("two", command.Environment["NAME"]);
    }

    [Fact]
    public void Its_text_leaves_out_the_arguments() => Assert.Equal("git", new ProcessCommand("git", ["secret"]).ToString());

    // A second pass would copy a value that the command never checked.
    private sealed class ChangingEnvironment : Dictionary<string, string?>, IEnumerable<KeyValuePair<string, string?>>
    {
        IEnumerator<KeyValuePair<string, string?>> IEnumerable<KeyValuePair<string, string?>>.GetEnumerator()
        {
            yield return new("A", this["A"]);
            this["A"] = "second\0";
        }
    }
}
