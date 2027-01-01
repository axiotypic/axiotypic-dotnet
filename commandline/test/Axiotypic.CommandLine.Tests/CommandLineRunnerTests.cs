// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using System.CommandLine.Help;
using System.CommandLine.Invocation;
using System.Text;

namespace Axiotypic.CommandLine.Tests;

/// <summary>Whole command lines in memory. The tool's codes are 64, 70 and 75.</summary>
public sealed class CommandLineRunnerTests : IDisposable
{
    // Far longer than a command needs, so that only one that hangs reaches it.
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(30);

    private readonly StringWriter _output = new();
    private readonly ErrorWriter _error = new();

    [Fact]
    public async Task A_command_returns_its_own_code_and_writes_to_the_writers_of_the_run()
    {
        var name = new Argument<string>("name");
        var greet = new Command("greet") { name };
        greet.SetAction(parsed =>
        {
            parsed.InvocationConfiguration.Output.WriteLine($"Hello {parsed.GetValue(name)}");
            parsed.InvocationConfiguration.Error.WriteLine("A warning");
            return 3;
        });

        Assert.Equal(3, await RunAsync(Tool(greet), "greet", "Ada"));

        AssertWrote("Hello Ada", "A warning");
    }

    [Fact]
    public async Task A_bad_command_line_shows_each_error_and_runs_nothing()
    {
        var ran = false;
        var count = new Option<int>("--count") { Required = true };
        var add = new Command("add") { count };
        add.SetAction(_ => ran = true);

        Assert.Equal(64, await RunAsync(Tool(add), "add", "--coumt", "1"));

        Assert.StartsWith(string.Join(Environment.NewLine, "Unrecognized command or argument '--coumt'.",
            "Unrecognized command or argument '1'.", "Option '--count' is required.", ""), _error.ToString(), StringComparison.Ordinal);
        Assert.Contains("--count", _error.ToString().Split(Environment.NewLine));
        Assert.Empty(_output.ToString());
        Assert.False(ran);
    }

    [Theory]
    [InlineData("wrok", "work", "wrok")]
    [InlineData("--ouput", "--output", "--ouput")]
    [InlineData("--out\u001Bput", "--output", @"--out\u001Bput")]
    public async Task A_typo_suggests_a_name_on_standard_error_only(string typo, string suggestion, string displayed)
    {
        var ran = false;
        var work = new Command("work") { new Option<bool>("--output") };
        work.SetAction(_ => ran = true);

        Assert.Equal(64, await RunAsync(Tool(work), typo == "wrok" ? [typo] : ["work", typo]));

        var lines = _error.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Contains($"Unrecognized command or argument '{displayed}'.", lines);
        Assert.Contains(displayed, lines[^2], StringComparison.Ordinal);
        Assert.Equal(suggestion, lines[^1]);
        Assert.DoesNotContain('\u001B', _error.ToString());
        Assert.Empty(_output.ToString());
        Assert.False(ran);
    }

    [Theory]
    [InlineData("unrelated")]
    [InlineData("hiden")]
    [InlineData("--secre")]
    public async Task A_name_with_no_visible_match_adds_nothing(string name)
    {
        var work = new Command("work") { new Option<bool>("--secret") { Hidden = true } };
        var runner = Tool(work, new Command("hidden") { Hidden = true });
        var option = name == "--secre";

        Assert.Equal(64, await RunAsync(runner, option ? ["work", name] : [name]));

        var required = option ? "" : "Required command was not provided." + Environment.NewLine;
        Assert.Empty(_output.ToString());
        Assert.Equal($"{required}Unrecognized command or argument '{name}'.{Environment.NewLine}", _error.ToString());
    }

    [Fact]
    public async Task A_command_line_without_a_command_is_bad()
    {
        Assert.Equal(64, await RunAsync(Tool(new Command("add"))));

        AssertWrote("", "Required command was not provided.");
    }

    // System.CommandLine runs a validator before it reports a value that the validator cannot read.
    [Theory]
    [InlineData("Cannot parse argument 'abc' for option '--first' as expected type 'System.Int32'.", "--first", "abc", "--last", "3")]
    [InlineData("Cannot parse argument 'abc' for option '--last' as expected type 'System.Int32'.", "--first", "1", "--last", "abc")]
    [InlineData("Required argument missing for option: '--last'.", "--first", "1", "--last")]
    [InlineData("Option '--last' is required.", "--first", "1")]
    [InlineData("The first is after the last.", "--first", "5", "--last", "3")]
    [InlineData("", "--first", "1", "--last", "3")]
    public async Task A_validator_does_not_hide_a_bad_value(string error, params string[] args)
    {
        var tool = Tool(Between());
        var isBad = !string.IsNullOrEmpty(error);

        // The second run shows that the first left the validators in place.
        for (var run = 0; run < 2; run++)
        {
            Assert.Equal(isBad ? 64 : 3, await RunAsync(tool, ["between", .. args]));
            AssertWrote("", isBad ? [error] : []);
            _ = _error.GetStringBuilder().Clear();
        }
    }

    [Fact]
    public async Task Runs_at_the_same_time_keep_their_validators()
    {
        var tool = Tool(Between());
        var token = TestContext.Current.CancellationToken;

        await Task.WhenAll(Enumerable.Range(0, 200).Select(number => Task.Run(async () =>
        {
            await using var error = new StringWriter();
            var first = number % 2 == 0 ? "abc" : "5";
            Assert.Equal(64, await tool.RunAsync(["between", "--first", first, "--last", "3"], TextWriter.Null, error, token));
            Assert.StartsWith(number % 2 == 0 ? "Cannot parse argument 'abc'" : "The first is after the last.", error.ToString(), StringComparison.Ordinal);
        }, token)));
    }

    [Fact]
    public async Task A_bug_in_a_validator_is_still_a_failure()
    {
        var command = new Command("add");
        command.SetAction((_, _) => Task.FromResult(3));
        command.Validators.Add(_ => throw new InvalidOperationException("No rows."));

        Assert.Equal(70, await RunAsync(Tool(command), "add"));

        AssertWrote("", "test-tool failed: InvalidOperationException: No rows.");
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("--first", "abc", "--help")]
    [InlineData("--first", "5", "--last", "3", "--help")]
    public async Task Help_needs_no_value_that_a_validator_reads(params string[] args)
    {
        var tool = Tool(Between());

        Assert.Equal(0, await RunAsync(tool, ["between", .. args]));

        Assert.Contains("--first <first> (REQUIRED)", _output.ToString(), StringComparison.Ordinal);
        Assert.Empty(_error.ToString());

        // The validators are back.
        Assert.Equal(64, await RunAsync(tool, "between", "--first", "5", "--last", "3"));
        Assert.Equal("The first is after the last.", _error.ToString().TrimEnd());
    }

    [Theory]
    [InlineData("--version")]
    [InlineData("--help")]
    [InlineData("[suggest:3]", "--n")]
    public async Task Information_about_the_root_needs_no_value_that_its_validator_reads(params string[] args)
    {
        var ran = false;
        var name = new Option<string>("--name") { Required = true };
        var root = new RootCommand { name };
        // Without the option the value is null, so this throws another type than GetRequiredValue does.
        root.Validators.Add(result =>
        {
            if (result.GetValue(name)!.Length > 3)
            {
                result.AddError("The name is too long.");
            }
        });
        root.SetAction(_ => ran = true);

        Assert.Equal(0, await RunAsync(Runner(root), args));

        Assert.NotEmpty(_output.ToString().Trim());
        Assert.Empty(_error.ToString());
        Assert.False(ran);
    }

    [Fact]
    public async Task The_version_still_takes_no_other_argument()
    {
        var name = new Option<string>("--name") { Required = true };
        var root = new RootCommand { name };
        root.Validators.Add(_ => throw new InvalidOperationException("No rows."));

        Assert.Equal(64, await RunAsync(Runner(root), "--version", "--name", "Ada"));

        AssertWrote("", "--version option cannot be combined with other arguments.");
    }

    [Fact]
    public async Task A_bug_in_a_validator_is_reported_before_one_in_a_parser()
    {
        var day = new Option<int>("--day") { CustomParser = _ => throw new NotSupportedException("No days.") };
        var command = new Command("add") { day };
        command.SetAction(_ => { });
        command.Validators.Add(_ => throw new ArgumentException("No rows."));

        Assert.Equal(70, await RunAsync(Tool(command), "add", "--day", "3"));

        AssertWrote("", "test-tool failed: ArgumentException: No rows.");
    }

    [Fact]
    public async Task Another_type_of_exception_in_a_validator_is_a_failure_even_if_a_value_is_missing()
    {
        var command = Between();
        command.Validators.Insert(0, _ => throw new NotSupportedException("No rows."));

        Assert.Equal(70, await RunAsync(Tool(command), "between"));

        AssertWrote("", "test-tool failed: NotSupportedException: No rows.");
    }

    [Theory]
    [InlineData("option")]
    [InlineData("argument")]
    [InlineData("command")]
    public async Task Help_works_whatever_has_the_validator_that_throws(string owner)
    {
        var day = new Option<int>("--day");
        var file = new Argument<string>("file");
        var show = new Command("show") { day, file };
        show.SetAction(_ => 3);
        switch (owner)
        {
            case "option":
                day.Validators.Add(_ => throw new InvalidOperationException("No rows."));
                break;
            case "argument":
                file.Validators.Add(_ => throw new InvalidOperationException("No rows."));
                break;
            default:
                show.Validators.Add(_ => throw new InvalidOperationException("No rows."));
                break;
        }

        Assert.Equal(0, await RunAsync(Tool(show), "show", "a.txt", "--day", "3", "-h"));
        Assert.Contains("--day", _output.ToString(), StringComparison.Ordinal);
        Assert.Empty(_error.ToString());
        Assert.Equal(70, await RunAsync(Tool(show), "show", "a.txt", "--day", "3"));
    }

    [Theory]
    [InlineData(0, "", "--version")]
    [InlineData(64, "--version option cannot be combined with other arguments.", "--version", "--name", "Ada")]
    public async Task A_validator_that_the_tool_adds_to_the_version_option_cannot_stop_it(int exitCode, string error, params string[] args)
    {
        var name = new Option<string>("--name") { Required = true };
        var root = new RootCommand { name };
        root.Options.OfType<VersionOption>().Single().Validators.Insert(0, result => _ = result.GetRequiredValue(name).Length > 3 ? 0 : throw new InvalidOperationException("Short."));

        Assert.Equal(exitCode, await RunAsync(Runner(root), args));

        Assert.Equal(error, _error.ToString().TrimEnd());
        Assert.Equal(exitCode == 0, _output.ToString().Length > 0);
    }

    // The user asks for information by typing the option. Whose handler answers says nothing.
    [Theory]
    [InlineData(70, "work")]
    [InlineData(70, "work", "--go")]
    [InlineData(42, "work", "--help")]
    [InlineData(42, "work", "--go", "--help")]
    public async Task A_command_that_shares_its_handler_with_help_still_needs_its_validator(int exitCode, params string[] args)
    {
        var handler = new ClearingAction(() => { }, 42);
        var work = new Command("work") { new Option<bool>("--go") { Action = handler } };
        work.Action = handler;
        work.Validators.Add(_ => throw new InvalidOperationException("No rows."));
        var root = new RootCommand { work };
        root.Options.OfType<HelpOption>().Single().Action = handler;

        Assert.Equal(exitCode, await RunAsync(Runner(root), args));
    }

    [Fact]
    public async Task A_command_that_shares_its_handler_with_the_version_still_needs_its_validator()
    {
        var handler = new ClearingAction(() => { }, 42);
        var root = new RootCommand { Action = handler };
        root.Validators.Add(_ => throw new InvalidOperationException("No rows."));
        root.Options.OfType<VersionOption>().Single().Action = handler;

        Assert.Equal(70, await RunAsync(Runner(root)));
        Assert.Equal(42, await RunAsync(Runner(root), "--version"));
    }

    // The last option decides which action runs, so --help is typed and yet help does not run.
    [Fact]
    public async Task An_option_after_help_does_not_run_after_a_validator_failed()
    {
        var ran = false;
        var work = new Command("work") { new Option<bool>("--go") { Action = new ClearingAction(() => ran = true) } };
        work.SetAction(_ => { });
        work.Validators.Add(_ => throw new InvalidOperationException("No rows."));

        Assert.Equal(70, await RunAsync(Tool(work), "work", "--help", "--go"));

        AssertWrote("", "test-tool failed: InvalidOperationException: No rows.");
        Assert.False(ran);
    }

    [Fact]
    public async Task Help_before_the_command_works_after_its_validator_failed()
    {
        var work = new Command("work", "Works.");
        work.SetAction(_ => 3);
        work.Validators.Add(_ => throw new InvalidOperationException("No rows."));

        Assert.Equal(0, await RunAsync(Tool(work), "--help", "work"));

        Assert.Contains("Works.", _output.ToString(), StringComparison.Ordinal);
        Assert.Empty(_error.ToString());
    }

    // System.CommandLine adds a required option to the result even if the user did not type it.
    [Fact]
    public async Task A_version_option_that_nobody_typed_does_not_hide_a_failed_validator()
    {
        var handler = new ClearingAction(() => { }, 42);
        var root = new RootCommand { Action = handler };
        root.Validators.Add(_ => throw new NotSupportedException("No rows."));
        var version = root.Options.OfType<VersionOption>().Single();
        version.Action = handler;
        version.Required = true;

        Assert.Equal(70, await RunAsync(Runner(root)));
    }

    [Fact]
    public async Task A_validator_is_wrapped_once_however_often_it_fails()
    {
        var command = new Command("add");
        command.SetAction(_ => 3);
        command.Validators.Add(_ => throw new InvalidOperationException("No rows."));
        var runner = Tool(command, new Command("other"));

        Assert.Equal(70, await RunAsync(runner, "add"));
        var first = Assert.Single(command.Validators);
        Assert.Equal(70, await RunAsync(runner, "add"));

        Assert.Same(first, Assert.Single(command.Validators));
    }

    // The inner run also parses again, in the middle of the outer parse that ignores validators.
    [Fact]
    public async Task Help_works_if_a_parser_runs_a_command_whose_validator_fails()
    {
        var codes = new List<int>();
        CommandLineRunner? runner = null;
        var work = new Command("work");
        work.SetAction(_ => 3);
        work.Validators.Add(_ => throw new InvalidOperationException("No work."));
        var day = new Option<int>("--day")
        {
            CustomParser = _ =>
            {
                codes.Add(runner!.RunAsync(["work"], TextWriter.Null, TextWriter.Null).GetAwaiter().GetResult());
                return 3;
            },
        };
        var month = new Option<int>("--month");
        month.Validators.Add(_ => throw new InvalidOperationException("No rows."));
        runner = Runner(new RootCommand { work, new Command("show") { day, month } });

        Assert.Equal(0, await RunAsync(runner, "show", "--day", "3", "--month", "4", "--help"));

        Assert.Equal([70, 70], codes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Help_of_the_tool_that_keeps_parse_errors_does_not_run_after_a_validator_failed(bool throws)
    {
        var ran = false;
        var work = new Command("work");
        work.SetAction(_ => { });
        work.Validators.Add(result =>
        {
            if (throws)
            {
                throw new InvalidOperationException("No rows.");
            }

            result.AddError("No rows.");
        });
        var root = new RootCommand { work };
        root.Options.OfType<HelpOption>().Single().Action = new KeepingAction(() => ran = true);

        Assert.Equal(throws ? 70 : 64, await RunAsync(Runner(root), "work", "--help"));
        Assert.False(ran);
    }

    [Theory]
    [InlineData(false, "work", "--log", "--help")]
    [InlineData(true, "work", "--log", "--help")]
    [InlineData(true, "work", "--help")] // System.CommandLine also runs the action of an option that has only its default.
    public async Task Help_after_a_validator_failed_runs_no_action_before_it(bool isAsync, params string[] args)
    {
        var ran = false;
        CommandLineAction first = isAsync ? new FirstAction((_, _) => Task.FromResult(Run())) : new FirstSynchronousAction(Run);
        var work = new Command("work", "Works.") { new Option<bool>("--log") { Action = first, DefaultValueFactory = _ => false } };
        work.SetAction(_ => Run());
        work.Validators.Add(_ => throw new InvalidOperationException("No rows."));

        Assert.Equal(0, await RunAsync(Tool(work), args));

        Assert.Contains("Works.", _output.ToString(), StringComparison.Ordinal);
        Assert.False(ran);

        int Run()
        {
            ran = true;
            return 11;
        }
    }

    // The tool's own code runs in the middle of the parse that ignores validators. No other parse may ignore them.
    [Theory]
    [InlineData("the runner")]
    [InlineData("another thread")]
    [InlineData("System.CommandLine")]
    [InlineData("another root")]
    public async Task A_command_that_a_parser_runs_while_help_ignores_validators_keeps_its_own(string how)
    {
        var ran = false;
        var codes = new List<int>();
        CommandLineRunner? runner = null;
        var work = new Command("work");
        work.SetAction(_ => ran = true);
        work.Validators.Add(result => result.AddError("Never."));
        var root = new RootCommand();
        var day = new Option<int>("--day")
        {
            CustomParser = _ =>
            {
                codes.Add(how switch
                {
                    "the runner" => runner!.RunAsync(["work"], TextWriter.Null, TextWriter.Null).GetAwaiter().GetResult(),
                    "another thread" => Task.Run(() => runner!.RunAsync(["work"], TextWriter.Null, TextWriter.Null)).WaitAsync(s_timeout).GetAwaiter().GetResult(),
                    "another root" => Runner(new RootCommand { work }).RunAsync(["work"], TextWriter.Null, TextWriter.Null).GetAwaiter().GetResult(),
                    _ => root.Parse(["work"]).Errors.Count > 0 ? 64 : 42,
                });
                return 3;
            },
        };
        var month = new Option<int>("--month") { Required = true };
        month.Validators.Add(_ => throw new InvalidOperationException("No rows."));
        root.Add(work);
        root.Add(new Command("show") { day, month });
        runner = Runner(root);

        Assert.Equal(0, await RunAsync(runner, "show", "--day", "3", "--month", "4", "--help"));

        // The parser runs in the first parse and again in the one without validators.
        Assert.Equal([64, 64], codes);
        Assert.False(ran);
    }

    [Fact]
    public async Task Two_tools_that_share_a_command_never_run_it_without_its_validator()
    {
        var ran = false;
        var work = new Command("work");
        work.SetAction(_ => ran = true);
        work.Validators.Add(_ => throw new InvalidOperationException("No rows."));
        var first = Runner(new RootCommand { work });
        var second = Runner(new RootCommand { work });
        var token = TestContext.Current.CancellationToken;

        await Parallel.ForAsync(0, 2000, token, async (i, cancellationToken) =>
        {
            var isHelp = i % 2 == 0;
            await using var error = new StringWriter();
            var code = await (i % 3 == 0 ? first : second).RunAsync(isHelp ? ["work", "--help"] : ["work"], TextWriter.Null, error, cancellationToken);
            Assert.Equal(
                isHelp ? (0, "") : (70, $"{RootCommand.ExecutableName} failed: InvalidOperationException: No rows."),
                (code, error.ToString().TrimEnd()));
        });

        Assert.False(ran);
    }

    [Fact]
    public async Task A_command_does_not_start_after_a_directive_before_it_ends_with_a_cancellation()
    {
        var ran = false;
        using var cancellation = new CancellationTokenSource();
        var root = new RootCommand();
        root.Directives.Add(new Directive("log")
        {
            Action = new FirstSynchronousAction(() =>
            {
                cancellation.Cancel();
                return 0;
            }),
        });
        root.SetAction(_ => ran = true);

        Assert.Equal(75, await Runner(root).RunAsync(["[log]"], _output, _error, cancellation.Token));

        AssertWrote("", "Canceled.");
        Assert.False(ran);
    }

    // An action can clear parse errors too. That does not make its command a request for information.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_bug_in_a_validator_is_a_failure_even_if_the_action_clears_parse_errors(bool isOption)
    {
        var ran = false;
        var action = new ClearingAction(() => ran = true);
        var command = new Command("add") { new Option<bool>("--list") { Action = isOption ? action : null } };
        command.Action = isOption ? null : action;
        command.Validators.Add(_ => throw new InvalidOperationException("No rows."));

        Assert.Equal(70, await RunAsync(Tool(command), isOption ? ["add", "--list"] : ["add"]));

        AssertWrote("", "test-tool failed: InvalidOperationException: No rows.");
        Assert.False(ran);
    }

    /// <summary>A command whose validator compares two options.</summary>
    private static Command Between()
    {
        var first = new Option<int>("--first") { Required = true };
        var last = new Option<int>("--last") { Required = true };
        var command = new Command("between") { first, last };
        command.SetAction((_, _) => Task.FromResult(3));
        command.Validators.Add(result =>
        {
            if (result.GetRequiredValue(first) > result.GetRequiredValue(last))
            {
                result.AddError("The first is after the last.");
            }
        });
        return command;
    }

    [Fact]
    public async Task Help_goes_to_the_output()
    {
        Assert.Equal(0, await RunAsync(Tool(new Command("add", "Adds numbers.")), "--help"));

        Assert.Contains("Adds numbers.", _output.ToString(), StringComparison.Ordinal);
        Assert.Empty(_error.ToString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_expected_exception_shows_only_its_message(bool isAsync)
    {
        Assert.Equal(70, await RunAsync(Tool(Throwing(new FormatException("The file has no rows."), isAsync)), "throw", "--trace"));

        AssertWrote("", "The file has no rows.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Any_other_exception_shows_its_type_too(bool isAsync)
    {
        Assert.Equal(70, await RunAsync(Tool(Throwing(new InvalidOperationException("No such row."), isAsync)), "throw"));

        AssertWrote("", "test-tool failed: InvalidOperationException: No such row.");
    }

    [Theory]
    [InlineData("The server said \u001B[2J\u0007 and \u202E.", @"The server said \u001B[2J\u0007 and \u202E.")]
    [InlineData("50%\rdone\u2028next\u0085", @"50%\rdone\u2028next\u0085")]
    [InlineData("Two lines:\n\tone\r\n\ttwo", "Two lines:\n\tone\r\n\ttwo")]
    [InlineData("Ends with \r\r\n\r", "Ends with \\r\r\n\\r")]
    [InlineData("←東京 é", "←東京 é")]
    [InlineData("\u061C\u200E\u200F", @"\u061C\u200E\u200F")]
    public async Task A_message_cannot_act_on_the_terminal_and_keeps_its_lines_and_tabs(string message, string expected)
    {
        Assert.Equal(70, await RunAsync(Tool(Throwing(new FormatException(message))), "throw"));
        Assert.Equal(70, await RunAsync(Tool(Throwing(new InvalidOperationException(message))), "throw"));

        Assert.Equal(
            $"{expected}{Environment.NewLine}test-tool failed: InvalidOperationException: {expected}{Environment.NewLine}", _error.ToString());
    }

    [Fact]
    public async Task The_message_of_a_cancellation_and_a_stack_trace_cannot_act_on_the_terminal()
    {
        var command = new Command("copy");
        command.SetAction(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            throw new CopyCanceledException("Copied \u001B[31m.");
        });

        Assert.Equal(75, await CancelAsync(Tool(command), "copy"));
        Assert.Equal(70, await RunAsync(Tool(Throwing(new InvalidOperationException("No \u001B[31m."))), "throw", "--trace"));

        var errors = _error.ToString();
        Assert.StartsWith(@"Copied \u001B[31m.", errors, StringComparison.Ordinal);
        Assert.Contains(@"System.InvalidOperationException: No \u001B[31m.", errors, StringComparison.Ordinal);
        Assert.Contains($"{Environment.NewLine}   at {typeof(CommandLineRunnerTests).FullName}.", errors, StringComparison.Ordinal);
        Assert.DoesNotContain('\u001B', errors);
    }

    [Fact]
    public async Task An_argument_that_an_error_quotes_cannot_act_on_the_terminal()
    {
        var format = new Option<string>("--format").AcceptOnlyFromAmong("text", "json");
        var list = new Command("list") { format };
        list.SetAction(_ => { });

        Assert.Equal(64, await RunAsync(Tool(list), "list", "--format", "\u001B[2J"));

        // System.CommandLine puts each value that it takes on a line of its own, after a tab.
        Assert.Contains(@"\u001B[2J", _error.ToString(), StringComparison.Ordinal);
        Assert.Contains("\n\t'text'", _error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain('\u001B', _error.ToString());
    }

    [Fact]
    public async Task No_character_of_a_message_becomes_a_control_character_in_the_encoding_of_the_console()
    {
        var encoding = CodePagesEncodingProvider.Instance.GetEncoding(437)!;
        using var bytes = new MemoryStream();
        await using (var error = new StreamWriter(bytes, encoding) { NewLine = "\n" })
        {
            var runner = Tool(Throwing(new FormatException("a←[31mred♪over\n\té 東")));
            Assert.Equal(70, await runner.RunAsync(["throw"], _output, error, TestContext.Current.CancellationToken));
        }

        Assert.Equal("a\\u2190[31mred\\u266Aover\n\té ?\n", encoding.GetString(bytes.ToArray()));
    }

    [Theory]
    [InlineData(64, @"Unrecognized command or argument '\u00E9\uD83D\uDE00'.", "\u00E9\U0001F600")]
    [InlineData(70, @"Bad \u00E9\uD83D\uDE00\uFFFD.", "throw")]
    public async Task A_console_that_refuses_a_character_changes_neither_the_code_nor_the_rest_of_the_message(int code, string expected, string argument)
    {
        var strict = Encoding.GetEncoding("us-ascii", EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        using var bytes = new MemoryStream();
        await using (var error = new StreamWriter(bytes, strict) { NewLine = "\n" })
        {
            var command = Throwing(new FormatException("Bad \u00E9\U0001F600\uD800."));
            Assert.Equal(code, await Tool(command).RunAsync([argument], _output, error, TestContext.Current.CancellationToken));
        }

        Assert.Contains($"{expected}\n", strict.GetString(bytes.ToArray()), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unpaired_surrogate_in_an_error_does_not_break_a_strict_UTF_8_writer()
    {
        using var bytes = new MemoryStream();
        await using (var error = new StreamWriter(bytes, new UTF8Encoding(false, true)) { AutoFlush = true, NewLine = "\n" })
        {
            var command = Throwing(new FormatException("A\uD800B\U0001F600\uDC00"));
            Assert.Equal(70, await Tool(command).RunAsync(["throw"], _output, error, TestContext.Current.CancellationToken));
        }

        Assert.Equal("A\uFFFDB\U0001F600\uFFFD\n", Encoding.UTF8.GetString(bytes.ToArray()));
    }

    [Fact]
    public async Task The_stack_trace_shows_when_the_tool_asks_for_it()
    {
        Assert.Equal(70, await RunAsync(Tool(Throwing(new InvalidOperationException("No such row."))), "throw", "--trace"));

        Assert.StartsWith("test-tool failed: System.InvalidOperationException: No such row.", _error.ToString(), StringComparison.Ordinal);
        Assert.Contains($"   at {typeof(CommandLineRunnerTests).FullName}.", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_cancellation_has_a_code_of_its_own()
    {
        Assert.Equal(75, await CancelAsync(Tool(Waiting()), "wait"));

        AssertWrote("", "Canceled.");
    }

    // A busy computer can take long to run a new thread. That time must not count against the writer, which has a second.
    [Fact]
    public async Task The_last_message_is_not_lost_while_its_thread_waits_for_a_processor()
    {
        var clock = new StopClock();
        var threads = new List<Thread>();
        var runner = new CommandLineRunner(new RootCommand { Waiting() })
        {
            ParseErrorExitCode = 64,
            FailureExitCode = 70,
            CancellationExitCode = 75,
            Clock = clock,
            StartThread = threads.Add,
        };

        var run = runner.RunAsync(["wait"], _output, _error, new CancellationToken(canceled: true));
        var priorityAfterRun = run.ContinueWith(
            _ => Thread.CurrentThread.Priority, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

        // The run has gone as far as it can without the thread. The clock has no timer yet, so no time can run out.
        Assert.False(run.IsCompleted);
        Assert.False(clock.Notice.Task.IsCompleted);
        var thread = Assert.Single(threads);
        Assert.Equal(ThreadPriority.AboveNormal, thread.Priority);

        thread.Start();
        Assert.Equal(75, await run.WaitAsync(s_timeout, TestContext.Current.CancellationToken));
        AssertWrote("", "Canceled.");
        // The writer had its limit, and the caller does not go on with the priority of that thread.
        Assert.True(clock.Notice.Task.IsCompleted);
        Assert.Equal(ThreadPriority.Normal, await priorityAfterRun);
    }

    [Fact]
    public async Task A_cancellation_that_is_expected_shows_its_message()
    {
        var copy = new Command("copy");
        copy.SetAction(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            throw new CopyCanceledException("Canceled after 2 of 5 files.");
        });

        Assert.Equal(75, await CancelAsync(Tool(copy), "copy"));

        AssertWrote("", "Canceled after 2 of 5 files.");
    }

    [Fact]
    public async Task A_command_that_ends_in_its_own_way_after_a_cancellation_keeps_its_code()
    {
        var copy = new Command("copy");
        copy.SetAction(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            return 3;
        });

        Assert.Equal(3, await CancelAsync(Tool(copy), "copy"));

        AssertWrote("");
    }

    [Fact]
    public async Task A_command_that_does_not_end_in_time_is_left_behind()
    {
        var end = new TaskCompletionSource<int>();
        var copy = new Command("copy");
        copy.SetAction((_, _) => end.Task);

        // The limit here only has to be far shorter than the default.
        Assert.Equal(75, await CancelAsync(Tool(TimeSpan.FromMilliseconds(100), copy), "copy").WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));

        AssertWrote("", "Canceled before the command had ended.");
        end.SetResult(3);
    }

    [Theory]
    [InlineData(false, 300, "Canceling. Waiting up to 5 minutes for the command to stop.")]
    [InlineData(true, 60, "Canceling. Waiting up to 1 minute for the command to stop.")]
    [InlineData(false, 0, "Canceling. Waiting for the command to stop.")]
    public async Task An_action_that_takes_time_to_stop_gets_one_notice(bool isOption, int seconds, string notice)
    {
        var clock = new StopClock();
        var timeout = seconds == 0 ? Timeout.InfiniteTimeSpan : TimeSpan.FromSeconds(seconds);
        var copy = new Command("copy");
        if (isOption)
        {
            copy.Add(new Option<bool>("--log") { Action = new FirstAction(WaitAsync) });
            copy.SetAction(int (_) => throw new InvalidOperationException("The command must not start."));
        }
        else
        {
            copy.SetAction(WaitAsync);
        }

        var run = CancelAsync(Tool(clock, timeout, copy), isOption ? ["copy", "--log"] : ["copy"]);
        await clock.ReachNoticeAsync();
        Assert.Equal(75, await run.WaitAsync(s_timeout, TestContext.Current.CancellationToken));
        AssertWrote("", notice, "Canceled.");

        async Task<int> WaitAsync(ParseResult parsed, CancellationToken cancellationToken)
        {
            var writer = parsed.InvocationConfiguration.Error;
            Assert.Same(writer, TextWriter.Synchronized(writer));
            await _error.Notice.Task.WaitAsync(s_timeout, TestContext.Current.CancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return 0;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_notice_does_not_restart_the_deadline_even_if_the_writer_is_closed(bool closed)
    {
        var clock = new StopClock();
        var hang = new Command("hang");
        hang.SetAction((_, _) => Task.Delay(Timeout.InfiniteTimeSpan, CancellationToken.None));
        if (closed)
        {
            await _error.DisposeAsync();
        }

        var run = CancelAsync(Tool(clock, TimeSpan.FromSeconds(15), hang), "hang");
        await clock.ReachNoticeAsync();
        await _error.Notice.Task.WaitAsync(s_timeout, TestContext.Current.CancellationToken);
        Assert.Equal(TimeSpan.FromSeconds(15), clock.Limit);
        clock.ReachLimit();

        Assert.Equal(75, await run.WaitAsync(s_timeout, TestContext.Current.CancellationToken));
        if (!closed)
        {
            AssertWrote("", "Canceling. Waiting up to 15 seconds for the command to stop.", "Canceled before the command had ended.");
        }
    }

    [Fact]
    public async Task A_writer_that_refuses_the_notice_does_not_prevent_the_run_from_ending()
    {
        var clock = new StopClock();
        var hang = new Command("hang");
        hang.SetAction((_, _) => Task.Delay(Timeout.InfiniteTimeSpan, CancellationToken.None));
        _error.RefuseNotice = true;

        var run = CancelAsync(Tool(clock, TimeSpan.FromSeconds(15), hang), "hang");
        await clock.ReachNoticeAsync();
        await _error.Notice.Task.WaitAsync(s_timeout, TestContext.Current.CancellationToken);
        clock.ReachLimit();

        Assert.Equal(75, await run.WaitAsync(s_timeout, TestContext.Current.CancellationToken));
        AssertWrote("", "Canceled before the command had ended.");
    }

    [Fact]
    public async Task An_action_that_stops_before_the_notice_writes_only_the_last_line()
    {
        var clock = new StopClock();
        var end = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var copy = new Command("copy");
        copy.SetAction((_, _) => end.Task);
        var run = CancelAsync(Tool(clock, s_timeout, copy), "copy");
        await clock.Notice.Task.WaitAsync(s_timeout, TestContext.Current.CancellationToken);
        end.SetCanceled(TestContext.Current.CancellationToken);

        Assert.Equal(75, await run.WaitAsync(s_timeout, TestContext.Current.CancellationToken));
        AssertWrote("", "Canceled.");
    }

    [Theory]
    [InlineData(false, "copy")]
    [InlineData(true, "copy")]
    [InlineData(true, "copy", "--log")]
    [InlineData(true, "copy", "--unknown")]
    [InlineData(true, "copy", "--help")]
    public async Task Nothing_runs_if_the_caller_has_already_canceled(bool isAsync, params string[] args)
    {
        var ran = false;
        var copy = new Command("copy") { new Option<bool>("--log") { Action = new FirstAction((_, _) => Run()) } };
        copy.Validators.Add(_ => ran = true);
        if (isAsync)
        {
            copy.SetAction((_, _) => Run());
        }
        else
        {
            copy.SetAction(_ => Run().Result);
        }

        Assert.Equal(75, await Tool(copy).RunAsync(args, _output, _error, new CancellationToken(canceled: true)));
        AssertWrote("", "Canceled.");
        Assert.False(ran);

        Task<int> Run()
        {
            ran = true;
            return Task.FromResult(11);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task No_action_starts_after_a_cancellation_while_the_command_line_is_read(bool isAsync)
    {
        var ran = false;
        using var cancellation = new CancellationTokenSource();
        var copy = new Command("copy") { new Option<bool>("--log") { Action = new FirstAction((_, _) => Run()) } };
        copy.Validators.Add(_ => cancellation.Cancel());
        if (isAsync)
        {
            copy.SetAction((_, _) => Run());
        }
        else
        {
            copy.SetAction(_ => Run().Result);
        }

        Assert.Equal(75, await Tool(copy).RunAsync(["copy", "--log"], _output, _error, cancellation.Token));

        AssertWrote("", "Canceled.");
        Assert.False(ran);

        Task<int> Run()
        {
            ran = true;
            return Task.FromResult(11);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task No_action_starts_after_an_option_before_it_ends_with_a_cancellation(bool isOptionAsync, bool isAsync)
    {
        var ran = false;
        using var cancellation = new CancellationTokenSource();
        CommandLineAction first = isOptionAsync ? new FirstAction((_, _) => Task.FromResult(Cancel())) : new FirstSynchronousAction(Cancel);
        var copy = new Command("copy")
        {
            new Option<bool>("--log") { Action = first },
            new Option<bool>("--next") { Action = new FirstSynchronousAction(Run) },
        };
        if (isAsync)
        {
            copy.SetAction((_, _) => Task.FromResult(Run()));
        }
        else
        {
            copy.SetAction(_ => Run());
        }

        Assert.Equal(75, await Tool(copy).RunAsync(["copy", "--log", "--next"], _output, _error, cancellation.Token));

        AssertWrote("", "Canceled.");
        Assert.False(ran);

        int Cancel()
        {
            cancellation.Cancel();
            return 0;
        }

        int Run()
        {
            ran = true;
            return 11;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_option_before_the_command_can_give_up_without_a_cancellation(bool isAsync)
    {
        var timeout = new TaskCanceledException("The request took too long.");
        CommandLineAction first = isAsync ? new FirstAction((_, _) => throw timeout) : new FirstSynchronousAction(() => throw timeout);
        var copy = new Command("copy") { new Option<bool>("--log") { Action = first } };
        copy.SetAction(_ => { });

        Assert.Equal(70, await RunAsync(Tool(copy), "copy", "--log"));

        AssertWrote("", "test-tool failed: TaskCanceledException: The request took too long.");
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public async Task A_command_that_ends_just_after_its_time_never_gives_a_code_that_nobody_chose()
    {
        // Each run waits for other threads a few times. One run after another would add all those waits up, which takes many
        // minutes when every processor is busy.
        var options = new ParallelOptions { MaxDegreeOfParallelism = 64, CancellationToken = TestContext.Current.CancellationToken };
        await Parallel.ForAsync(0, 2000, options, async (i, cancellationToken) =>
        {
            var isRunning = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var end = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            var copy = new Command("copy");
            copy.SetAction((_, _) =>
            {
                isRunning.SetResult();
                return end.Task;
            });
            using var cancellation = new CancellationTokenSource();
            var run = Tool(TimeSpan.Zero, copy).RunAsync(["copy"], TextWriter.Null, TextWriter.Null, cancellation.Token);
            await isRunning.Task.WaitAsync(s_timeout, cancellationToken);

#pragma warning disable CA1849 // CancelAsync would give the run time to end before the next line.
            cancellation.Cancel();
#pragma warning restore CA1849
            end.SetResult(3);

            var exitCode = await run;
            Assert.True(exitCode is 3 or 75, $"Run {i} gave {exitCode}.");
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_command_does_not_start_after_a_cancellation_of_the_option_before_it(bool endsInTime)
    {
        var ran = false;
        var isRunning = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var end = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var option = new FirstAction((_, _) =>
        {
            isRunning.SetResult();
            return end.Task;
        });
        var copy = new Command("copy") { new Option<bool>("--log") { Action = option } };
        copy.SetAction(_ => ran = true);
        using var cancellation = new CancellationTokenSource();
        var run = Tool(endsInTime ? s_timeout : TimeSpan.FromMilliseconds(100), copy).RunAsync(["copy", "--log"], _output, _error, cancellation.Token);
        await isRunning.Task.WaitAsync(s_timeout, TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();
        if (endsInTime)
        {
            end.SetResult(0);
        }

        Assert.Equal(75, await run.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));

        AssertWrote("", endsInTime ? "Canceled." : "Canceled before the command had ended.");
        end.TrySetResult(0);
        // Long enough for a command that would still start.
        await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
        Assert.False(ran);
    }

    [Fact]
    public async Task A_failure_after_a_cancellation_is_a_failure()
    {
        var copy = new Command("copy");
        copy.SetAction(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            throw new FormatException("Could not delete the half of a file.");
        });

        Assert.Equal(70, await CancelAsync(Tool(copy), "copy"));

        AssertWrote("", "Could not delete the half of a file.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_cancellation_that_the_user_did_not_ask_for_is_a_failure(bool isAsync)
    {
        // What HttpClient throws when a request takes too long.
        var timeout = new TaskCanceledException("The request took too long.");

        Assert.Equal(70, await RunAsync(Tool(Throwing(timeout, isAsync)), "throw"));

        AssertWrote("", "test-tool failed: TaskCanceledException: The request took too long.");
    }

    [Fact]
    public async Task A_synchronous_command_can_end_early_when_the_caller_cancels()
    {
        using var cancellation = new CancellationTokenSource();
        var copy = new Command("copy");
        copy.SetAction(_ =>
        {
            cancellation.Cancel();
            cancellation.Token.ThrowIfCancellationRequested();
        });

        Assert.Equal(75, await Tool(copy).RunAsync(["copy"], _output, _error, cancellation.Token));

        AssertWrote("", "Canceled.");
    }

    [Fact]
    public async Task An_option_that_runs_before_the_command_leaves_the_code_to_the_command()
    {
        using var cancellation = new CancellationTokenSource();
        var copy = new Command("copy") { new Option<bool>("--log") { Action = new FirstAction(WriteAsync) } };
        copy.SetAction(_ =>
        {
            cancellation.Cancel();
            return 3;
        });

        Assert.Equal(3, await Tool(copy).RunAsync(["copy", "--log"], _output, _error, cancellation.Token));

        AssertWrote("Started the log.");

        static async Task<int> WriteAsync(ParseResult parsed, CancellationToken cancellationToken)
        {
            await parsed.InvocationConfiguration.Output.WriteLineAsync("Started the log.", cancellationToken).ConfigureAwait(false);
            return 0;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_response_file_is_read_only_if_the_tool_allows_it(bool isAllowed)
    {
        var directory = Directory.CreateTempSubdirectory("axiotypic-commandline-test-");
        try
        {
            var file = Path.Combine(directory.FullName, "arguments.txt");
            await File.WriteAllTextAsync(file, "one\ntwo\n", TestContext.Current.CancellationToken);
            var words = new Argument<string[]>("words");
            var say = new Command("say") { words };
            say.SetAction(parsed => parsed.InvocationConfiguration.Output.WriteLine(string.Join(' ', parsed.GetValue(words)!)));

            Assert.Equal(0, await RunAsync(Tool(isAllowed, s_timeout, say), "say", $"@{file}"));

            AssertWrote(isAllowed ? "one two" : $"@{file}");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task An_error_that_cannot_be_shown_leaves_the_code()
    {
        await using var closed = new ClosedWriter();

        Assert.Equal(64, await Tool(new Command("add")).RunAsync(["ad"], _output, closed, TestContext.Current.CancellationToken));
        Assert.Equal(70, await Tool(Throwing(new InvalidOperationException())).RunAsync(["throw"], _output, closed, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_disposed_error_writer_leaves_the_exit_code()
    {
        var closed = new StringWriter();
        await closed.DisposeAsync();

        Assert.Equal(64, await Tool(new Command("add")).RunAsync(["ad"], _output, closed, TestContext.Current.CancellationToken));
        Assert.Equal(70, await Tool(Throwing(new InvalidOperationException())).RunAsync(["throw"], _output, closed, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task One_runner_can_run_many_command_lines_at_the_same_time()
    {
        var code = new Argument<int>("code");
        var end = new Command("end") { code };
        end.SetAction(async (parsed, cancellationToken) =>
        {
            await Task.Yield();
            await parsed.InvocationConfiguration.Output.WriteAsync($"{parsed.GetValue(code)}", cancellationToken).ConfigureAwait(false);
            return parsed.GetValue(code);
        });
        var runner = Tool(end, Waiting());
        using var cancellation = new CancellationTokenSource();
        var waiting = runner.RunAsync(["wait"], _output, _error, cancellation.Token);

        await Parallel.ForAsync(0, 100, TestContext.Current.CancellationToken, async (i, cancellationToken) =>
        {
            await using var output = new StringWriter();
            Assert.Equal(i, await runner.RunAsync(["end", $"{i}"], output, TextWriter.Null, cancellationToken));
            Assert.Equal($"{i}", output.ToString());
        });

        await cancellation.CancelAsync();
        Assert.Equal(75, await waiting);
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(int.MaxValue + 1L)]
    public void A_time_that_no_timer_takes_is_refused(long milliseconds) =>
        Assert.Throws<ArgumentOutOfRangeException>("value", () => new CommandLineRunner(new RootCommand())
        {
            ParseErrorExitCode = 64,
            FailureExitCode = 70,
            CancellationExitCode = 75,
            CancellationTimeout = TimeSpan.FromMilliseconds(milliseconds),
        });

    public void Dispose()
    {
        _output.Dispose();
        _error.Dispose();
    }

    private static CommandLineRunner Tool(params Command[] commands) => Tool(allowsResponseFiles: false, s_timeout, commands);

    private static CommandLineRunner Tool(TimeSpan timeout, params Command[] commands) => Tool(allowsResponseFiles: false, timeout, commands);

    private static CommandLineRunner Tool(TimeProvider clock, TimeSpan timeout, params Command[] commands) =>
        Tool(clock, allowsResponseFiles: false, timeout, commands);

    private static CommandLineRunner Tool(bool allowsResponseFiles, TimeSpan timeout, params Command[] commands) =>
        Tool(TimeProvider.System, allowsResponseFiles, timeout, commands);

    private static CommandLineRunner Tool(TimeProvider clock, bool allowsResponseFiles, TimeSpan timeout, params Command[] commands)
    {
        var trace = new Option<bool>("--trace") { Recursive = true };
        var root = new RootCommand("A tool for these tests.") { trace };
        root.HelpName = "test-tool";
        foreach (var command in commands)
        {
            root.Add(command);
        }

        return new(root)
        {
            ParseErrorExitCode = 64,
            FailureExitCode = 70,
            CancellationExitCode = 75,
            IsExpected = exception => exception is FormatException or CopyCanceledException,
            ShowsStackTrace = parsed => parsed.GetValue(trace),
            CancellationTimeout = timeout,
            Clock = clock,
            AllowsResponseFiles = allowsResponseFiles,
        };
    }

    private static CommandLineRunner Runner(RootCommand root) =>
        new(root) { ParseErrorExitCode = 64, FailureExitCode = 70, CancellationExitCode = 75 };

    private static Command Throwing(Exception exception, bool isAsync = false)
    {
        var command = new Command("throw");
        if (isAsync)
        {
            command.SetAction(async (_, _) =>
            {
                await Task.Yield();
                throw exception;
            });
        }
        else
        {
            command.SetAction(int (_) => throw exception);
        }

        return command;
    }

    private static Command Waiting()
    {
        var command = new Command("wait");
        command.SetAction((_, cancellationToken) => Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken));
        return command;
    }

    private Task<int> RunAsync(CommandLineRunner runner, params string[] args) =>
        runner.RunAsync(args, _output, _error, TestContext.Current.CancellationToken);

    /// <summary>Runs a command line, and cancels it when the command is waiting.</summary>
    private async Task<int> CancelAsync(CommandLineRunner runner, params string[] args)
    {
        using var cancellation = new CancellationTokenSource();
        var run = runner.RunAsync(args, _output, _error, cancellation.Token);
        Assert.False(run.IsCompleted);
        await cancellation.CancelAsync();
        return await run;
    }

    private void AssertWrote(string output, params string[] errors)
    {
        Assert.Equal(output, _output.ToString().TrimEnd());
        Assert.Equal(errors, _error.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>An option's action that runs before the command.</summary>
    private sealed class FirstAction(Func<ParseResult, CancellationToken, Task<int>> run) : AsynchronousCommandLineAction
    {
        public override bool Terminating => false;

        public override Task<int> InvokeAsync(ParseResult parseResult, CancellationToken cancellationToken = default) => run(parseResult, cancellationToken);
    }

    /// <summary>The same without a token.</summary>
    private sealed class FirstSynchronousAction(Func<int> run) : SynchronousCommandLineAction
    {
        public override bool Terminating => false;

        public override int Invoke(ParseResult parseResult) => run();
    }

    private sealed class KeepingAction(Action run) : SynchronousCommandLineAction
    {
        public override int Invoke(ParseResult parseResult)
        {
            run();
            return 0;
        }
    }

    private sealed class ClearingAction(Action run, int exitCode = 0) : SynchronousCommandLineAction
    {
        public override bool ClearsParseErrors => true;

        public override int Invoke(ParseResult parseResult)
        {
            run();
            return exitCode;
        }
    }

    private sealed class CopyCanceledException(string message) : OperationCanceledException(message);

    private sealed class ErrorWriter : StringWriter
    {
        public bool RefuseNotice { get; set; }

        public TaskCompletionSource Notice { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override void WriteLine(string? value)
        {
            if (value?.StartsWith("Canceling.", StringComparison.Ordinal) == true)
            {
                Notice.TrySetResult();
                if (RefuseNotice)
                {
                    throw new NotSupportedException();
                }
            }

            base.WriteLine(value);
        }
    }

    /// <summary>What is left to write to when whoever read it has gone.</summary>
    private sealed class ClosedWriter : StringWriter
    {
        public override void WriteLine(string? value) => throw new IOException("The pipe is closed.");

        public override Task WriteLineAsync(string? value) => Task.FromException(new IOException("The pipe is closed."));
    }
}
