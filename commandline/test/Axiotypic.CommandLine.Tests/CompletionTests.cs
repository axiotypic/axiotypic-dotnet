// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using System.CommandLine.Completions;
using System.CommandLine.Invocation;
using Axiotypic.Content;

namespace Axiotypic.CommandLine.Tests;

public sealed class CompletionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Completion_offers_commands_options_and_values_without_running_the_command(bool allowsResponseFiles)
    {
        var ran = false;
        var writer = new ResultWriter<string> { Content = (text, _) => RichContent.Create(new ParagraphBlock(text)) };
        var city = new Option<string>("--city");
        city.CompletionSources.Add(_ => [new CompletionItem("Austin"), new CompletionItem("Albany")]);
        var work = new Command("work") { writer.CreateOption(OutputFormat.Text), city };
        work.SetAction(_ => ran = true);
        var runner = new CommandLineRunner(new RootCommand { work })
        {
            ParseErrorExitCode = 64,
            FailureExitCode = 70,
            CancellationExitCode = 75,
            AllowsResponseFiles = allowsResponseFiles,
        };

        Assert.Equal(["work"], await CompleteAsync("wo"));
        Assert.Equal(["--output"], await CompleteAsync("work --ou"));
        Assert.Equal(["html", "markdown", "text"], await CompleteAsync("work --output "));
        Assert.Equal(["markdown"], await CompleteAsync("work --output ma"));
        Assert.Equal(["Albany", "Austin"], await CompleteAsync("work --city A"));
        Assert.False(ran);

        async Task<string[]> CompleteAsync(string line)
        {
            using var output = new StringWriter();
            using var error = new StringWriter();
            // The shell passes the cursor position and the entire line after the executable as one argument.
            string[] args = [FormattableString.Invariant($"[suggest:{line.Length}]"), line];
            Assert.Equal(0, await runner.RunAsync(args, output, error, TestContext.Current.CancellationToken));
            Assert.Empty(error.ToString());
            return output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        }
    }

    [Fact]
    public async Task Completion_needs_no_value_that_a_validator_reads()
    {
        var ran = false;
        var writer = new ResultWriter<string> { Content = (text, _) => RichContent.Create(new ParagraphBlock(text)) };
        var format = writer.CreateOption(OutputFormat.Text);
        var first = new Option<int>("--first") { Required = true };
        var between = new Command("between") { first, format };
        between.Validators.Add(result =>
        {
            if (result.GetRequiredValue(first) > 3 && result.GetValue(format) == OutputFormat.Text)
            {
                result.AddError("Too many for text.");
            }
        });
        between.SetAction(_ => ran = true);
        var runner = new CommandLineRunner(new RootCommand { between }) { ParseErrorExitCode = 64, FailureExitCode = 70, CancellationExitCode = 75 };

        Assert.Equal((0, "--first", ""), await RunAsync("[suggest:13]", "between --fir"));
        Assert.Equal((0, "markdown", ""), await RunAsync("[suggest:28]", "between --first 5 --output ma"));
        Assert.False(ran);

        // The validator is back, and one that throws is still a failure.
        Assert.Equal((64, "", "Too many for text."), await RunAsync("between", "--first", "5", "-o", "text"));
        between.Validators.Add(_ => throw new InvalidOperationException("No rows."));
        Assert.Equal(70, (await RunAsync("between", "--first", "1")).ExitCode);
        Assert.Equal((0, "--first", ""), await RunAsync("[suggest:13]", "between --fir"));

        async Task<(int ExitCode, string Output, string Error)> RunAsync(params string[] args)
        {
            using var output = new StringWriter();
            using var error = new StringWriter();
            var code = await runner.RunAsync(args, output, error, TestContext.Current.CancellationToken);
            return (code, output.ToString().TrimEnd(), error.ToString().TrimEnd());
        }
    }

    [Fact]
    public async Task A_completion_source_that_throws_is_still_a_failure()
    {
        var city = new Option<string>("--city");
        city.CompletionSources.Add(_ => throw new InvalidOperationException("No cities."));
        var runner = new CommandLineRunner(new RootCommand { city }) { ParseErrorExitCode = 64, FailureExitCode = 70, CancellationExitCode = 75 };
        using var output = new StringWriter();
        using var error = new StringWriter();

        Assert.Equal(70, await runner.RunAsync(["[suggest:7]", "--city "], output, error, TestContext.Current.CancellationToken));

        Assert.Empty(output.ToString());
        Assert.EndsWith("InvalidOperationException: No cities.", error.ToString().TrimEnd(), StringComparison.Ordinal);
    }

    // The unfinished line has a validator that throws, so it is parsed without validators. The source must not notice.
    [Theory]
    [InlineData("the same thread")]
    [InlineData("another thread")]
    [InlineData("another root")]
    public async Task A_command_that_a_completion_source_runs_keeps_its_validator(string how)
    {
        var ran = false;
        var code = 0;
        CommandLineRunner? runner = null;
        var work = new Command("work");
        work.SetAction(_ => ran = true);
        work.Validators.Add(result => result.AddError("Never."));
        var city = new Option<string>("--city");
        var token = TestContext.Current.CancellationToken;
        city.CompletionSources.Add(_ =>
        {
            var other = how == "another root" ? Runner(new RootCommand { work }) : runner!;
            var run = how == "the same thread" ? other.RunAsync(["work"], TextWriter.Null, TextWriter.Null, token)
                : Task.Run(() => other.RunAsync(["work"], TextWriter.Null, TextWriter.Null, token), token);
            code = run.WaitAsync(TimeSpan.FromSeconds(30), token).GetAwaiter().GetResult();
            return [new CompletionItem("Austin")];
        });
        var root = new RootCommand { work, city };
        root.Validators.Add(_ => throw new InvalidOperationException("No rows."));
        runner = Runner(root);
        using var output = new StringWriter();

        Assert.Equal(0, await runner.RunAsync(["[suggest:7]", "--city "], output, TextWriter.Null, token));

        Assert.Equal("Austin", output.ToString().TrimEnd());
        Assert.Equal(64, code);
        Assert.False(ran);
    }

    [Fact]
    public async Task The_tools_own_completion_runs_only_if_the_user_asks_for_it()
    {
        var handler = new OwnAction();
        var root = new RootCommand { Action = handler };
        root.Validators.Add(_ => throw new InvalidOperationException("No rows."));
        root.Directives.OfType<SuggestDirective>().Single().Action = handler;

        Assert.Equal((70, ""), await RunAsync());
        Assert.Equal((42, "own"), await RunAsync("[suggest:2]", "--"));

        async Task<(int ExitCode, string Output)> RunAsync(params string[] args)
        {
            using var output = new StringWriter();
            var code = await Runner(root).RunAsync(args, output, TextWriter.Null, TestContext.Current.CancellationToken);
            return (code, output.ToString().TrimEnd());
        }
    }

    [Theory]
    [InlineData(true, "--city")]
    [InlineData(false, "")]
    public async Task Completion_reads_a_response_file_only_if_the_tool_allows_it(bool isAllowed, string expected)
    {
        var directory = Directory.CreateTempSubdirectory("axiotypic-commandline-test-");
        try
        {
            var token = TestContext.Current.CancellationToken;
            var file = Path.Combine(directory.FullName, "a.txt");
            await File.WriteAllTextAsync(file, "work\n", token);
            var runner = new CommandLineRunner(new RootCommand { new Command("work") { new Option<string>("--city") } })
            {
                ParseErrorExitCode = 64,
                FailureExitCode = 70,
                CancellationExitCode = 75,
                AllowsResponseFiles = isAllowed,
            };
            using var output = new StringWriter();
            var line = $"\"@{file}\" --ci";

            Assert.Equal(0, await runner.RunAsync([FormattableString.Invariant($"[suggest:{line.Length}]"), line], output, TextWriter.Null, token));

            Assert.Equal(expected, output.ToString().TrimEnd());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private sealed class OwnAction : SynchronousCommandLineAction
    {
        public override bool ClearsParseErrors => true;

        public override int Invoke(ParseResult parseResult)
        {
            parseResult.InvocationConfiguration.Output.WriteLine("own");
            return 42;
        }
    }

    private static CommandLineRunner Runner(RootCommand root) =>
        new(root) { ParseErrorExitCode = 64, FailureExitCode = 70, CancellationExitCode = 75 };

    // The other run cannot start until the output lets this one go on.
    [Fact]
    public async Task Completion_does_not_hold_up_another_run_while_it_writes()
    {
        var work = new Command("work");
        work.SetAction(_ => 3);
        var runner = new CommandLineRunner(new RootCommand { work }) { ParseErrorExitCode = 64, FailureExitCode = 70, CancellationExitCode = 75 };
        var token = TestContext.Current.CancellationToken;
        var other = 0;
        using var output = new CallingWriter(() => other = Task.Run(() => runner.RunAsync(["work"], TextWriter.Null, TextWriter.Null, token), token)
            .WaitAsync(TimeSpan.FromSeconds(30), token).GetAwaiter().GetResult());

        Assert.Equal(0, await runner.RunAsync(["[suggest:2]", "wo"], output, TextWriter.Null, token));

        Assert.Equal(3, other);
        Assert.Equal("work", output.ToString().TrimEnd());
    }

    private sealed class CallingWriter(Action call) : StringWriter
    {
        public override void Write(string? value)
        {
            call();
            base.Write(value);
        }

        public override void WriteLine(string? value)
        {
            call();
            base.WriteLine(value);
        }
    }
}
