// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;

namespace Axiotypic.CommandLine.Tests;

public sealed class ConfirmationTests
{
    private static readonly NonInteractiveConfirmationHandling[] s_policies = Enum.GetValues<NonInteractiveConfirmationHandling>();
    private static readonly bool[] s_either = [false, true];

    public static MatrixTheoryData<NonInteractiveConfirmationHandling, bool> PoliciesAndAnswers => new(s_policies, s_either);

    public static MatrixTheoryData<NonInteractiveConfirmationHandling, string, bool> PoliciesAndConsoles =>
        new(s_policies, ["input", "error", "input and error"], s_either);

    public static MatrixTheoryData<NonInteractiveConfirmationHandling, string, bool> PoliciesAndLines =>
        new(s_policies, ["y\n", "YES\r\n", "yes", "n\n", "\n", ""], s_either);

    [Theory]
    [InlineData("y", true)]
    [InlineData("Y", true)]
    [InlineData("yes", true)]
    [InlineData("YeS", true)]
    [InlineData("no", false)]
    [InlineData(" yes", false)]
    [InlineData("yesterday", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public async Task Only_an_explicit_yes_gives_consent(string? answer, bool expected)
    {
        using var input = new StringReader(answer is null ? "" : answer + "\n");
        using var error = new StringWriter();
        using var output = new StringWriter();
        var yes = new Option<bool>("--yes");
        var parsed = new RootCommand { yes }.Parse(Array.Empty<string>());
        parsed.InvocationConfiguration.Error = error;
        parsed.InvocationConfiguration.Output = output;

        Assert.Equal(expected, await Confirmation.AskAsync(parsed, "Drop 'x\n\u001B\u202Ey'?", yes, NonInteractiveConfirmationHandling.AssumeYes,
            inputRedirected: false, errorRedirected: false, input, TestContext.Current.CancellationToken));

        Assert.Equal(@"Drop 'x\n\u001B\u202Ey'? [y/N] ", error.ToString());
        Assert.Empty(output.ToString());
    }

    [Theory]
    [MemberData(nameof(PoliciesAndConsoles))]
    public async Task Without_the_option_or_a_terminal_the_policy_decides(NonInteractiveConfirmationHandling policy, string redirected, bool defaultsToYes)
    {
        var inputRedirected = redirected is "input" or "input and error";
        var errorRedirected = redirected is "error" or "input and error";
        using var input = new StringReader("yes");
        using var error = new StringWriter();
        var yes = new Option<bool>("--agree") { DefaultValueFactory = _ => defaultsToYes };
        var parsed = new RootCommand { yes }.Parse(Array.Empty<string>());
        parsed.InvocationConfiguration.Error = error;
        var token = TestContext.Current.CancellationToken;

        if (policy == NonInteractiveConfirmationHandling.RequireExplicitYes)
        {
            var exception = await Assert.ThrowsAsync<ConfirmationRequiredException>(() =>
                Confirmation.AskAsync(parsed, "Proceed?", yes, policy, inputRedirected, errorRedirected, input, token));
            Assert.Contains("--agree", exception.Message, StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal(policy == NonInteractiveConfirmationHandling.AssumeYes,
                await Confirmation.AskAsync(parsed, "Proceed?", yes, policy, inputRedirected, errorRedirected, input, token));
        }

        Assert.Equal("yes", await input.ReadLineAsync(token));
        Assert.Empty(error.ToString());
    }

    [Theory]
    [InlineData(NonInteractiveConfirmationHandling.RequireExplicitYes, 70)]
    [InlineData(NonInteractiveConfirmationHandling.Decline, 1)]
    [InlineData(NonInteractiveConfirmationHandling.AssumeYes, 0)]
    public async Task Custom_writers_without_a_reader_leave_the_answer_to_the_policy(NonInteractiveConfirmationHandling policy, int expected)
    {
        foreach (var input in new[] { null, Console.In })
        {
            using var error = new StringWriter();
            using var output = new StringWriter();
            var token = TestContext.Current.CancellationToken;
            var runner = Asking(policy);

            Assert.Equal(expected, await (input is null ? runner.RunAsync([], output, error, token)
                : runner.RunAsync([], input, output, error, token)));
            Assert.Equal(expected == 70 ? "Cannot ask for confirmation without a terminal. Pass --yes to proceed." + Environment.NewLine : "",
                error.ToString());
            Assert.Empty(output.ToString());
        }
    }

    [Theory]
    [MemberData(nameof(PoliciesAndLines))]
    public async Task A_supplied_reader_answers_under_every_policy(
        NonInteractiveConfirmationHandling policy, string text, bool defaultsToYes)
    {
        using var input = new StringReader(text);
        using var error = new StringWriter();
        using var output = new StringWriter();

        Assert.Equal(text is "y\n" or "YES\r\n" or "yes" ? 0 : 1,
            await Asking(policy, defaultsToYes).RunAsync([], input, output, error, TestContext.Current.CancellationToken));
        Assert.Equal("Proceed? [y/N] ", error.ToString());
        Assert.Empty(output.ToString());
    }

    [Theory]
    [MemberData(nameof(PoliciesAndAnswers))]
    public async Task The_option_overrules_every_policy_and_a_supplied_reader(NonInteractiveConfirmationHandling policy, bool answer)
    {
        using var input = new StringReader(answer ? "no" : "yes");
        using var error = new StringWriter();
        using var output = new StringWriter();
        var token = TestContext.Current.CancellationToken;
        var runner = Asking(policy);

        Assert.Equal(answer ? 0 : 1, await runner.RunAsync([$"--yes={answer}"], input, output, error, token));
        Assert.Equal(answer ? 0 : 1, await runner.RunAsync([$"--yes={answer}"], output, error, token));
        Assert.Equal(answer ? "no" : "yes", await input.ReadLineAsync(token));
        Assert.Empty(error.ToString());
        Assert.Empty(output.ToString());
    }

    [Fact]
    public async Task Each_question_takes_one_line_of_a_supplied_reader()
    {
        using var input = new StringReader("yes\nno\nrest");
        using var error = new StringWriter();
        var yes = new Option<bool>("--yes");
        var root = new RootCommand { yes };
        root.SetAction(async (parsed, token) =>
            (await Confirmation.AskAsync(parsed, "First?", yes, cancellationToken: token) ? 1 : 0) +
            (await Confirmation.AskAsync(parsed, "Second?", yes, allowNonInteractive: true, token) ? 2 : 0));
        var runner = new CommandLineRunner(root) { ParseErrorExitCode = 64, FailureExitCode = 70, CancellationExitCode = 75 };

        Assert.Equal(1, await runner.RunAsync([], input, TextWriter.Null, error, TestContext.Current.CancellationToken));
        Assert.Equal("First? [y/N] Second? [y/N] ", error.ToString());
        Assert.Equal("rest", await input.ReadLineAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("yes", 0)]
    [InlineData("no", 1)]
    public async Task A_supplied_reader_can_answer_with_an_asynchronous_read_only(string answer, int expected)
    {
        using var input = new AsynchronousReader(answer);
        using var error = new StringWriter();

        Assert.Equal(expected, await Asking(NonInteractiveConfirmationHandling.RequireExplicitYes)
            .RunAsync([], input, TextWriter.Null, error, TestContext.Current.CancellationToken));
        Assert.Equal("Proceed? [y/N] ", error.ToString());
    }

    [Fact]
    public async Task Cancellation_stops_waiting_for_a_supplied_reader()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var input = new WaitingReader(stop.Cancel);
        using var error = new StringWriter();
        using var output = new StringWriter();
        try
        {
            Assert.Equal(75, await Asking(NonInteractiveConfirmationHandling.AssumeYes).RunAsync([], input, output, error, stop.Token));
            Assert.StartsWith("Proceed? [y/N] ", error.ToString(), StringComparison.Ordinal);
            Assert.Empty(output.ToString());
        }
        finally
        {
            input.Finish.TrySetResult("yes");
        }
    }

    [Fact]
    public async Task Calls_to_the_overload_with_a_Boolean_keep_their_meaning()
    {
        using var error = new StringWriter();
        var yes = new Option<bool>("--yes");
        var parsed = new RootCommand { yes }.Parse(Array.Empty<string>());
        parsed.InvocationConfiguration.Error = error;
        var token = TestContext.Current.CancellationToken;

        // Without the priority of the overloads, the calls with a bare default would not compile.
        Func<Task<bool>>[] refusals =
        [
            () => Confirmation.AskAsync(parsed, "Proceed?", yes),
            () => Confirmation.AskAsync(parsed, "Proceed?", yes, default),
            () => Confirmation.AskAsync(parsed, "Proceed?", yes, default, token),
            () => Confirmation.AskAsync(parsed, "Proceed?", yes, false, token),
            () => Confirmation.AskAsync(parsed, "Proceed?", yes, cancellationToken: token),
            () => Confirmation.AskAsync(parsed, "Proceed?", yes, nonInteractive: NonInteractiveConfirmationHandling.RequireExplicitYes, token),
        ];
        foreach (var refusal in refusals)
        {
            await Assert.ThrowsAsync<ConfirmationRequiredException>(refusal);
        }

        Assert.True(await Confirmation.AskAsync(parsed, "Proceed?", yes, true, token));
        Assert.True(await Confirmation.AskAsync(parsed, "Proceed?", yes, allowNonInteractive: true, cancellationToken: token));
        Assert.True(await Confirmation.AskAsync(parsed, "Proceed?", yes, nonInteractive: NonInteractiveConfirmationHandling.AssumeYes, cancellationToken: token));
        Assert.False(await Confirmation.AskAsync(parsed, "Proceed?", yes, NonInteractiveConfirmationHandling.Decline, token));
        Assert.Empty(error.ToString());
    }

    [Fact]
    public async Task A_policy_without_a_name_and_a_missing_reader_are_refused()
    {
        var yes = new Option<bool>("--yes");
        var parsed = new RootCommand { yes }.Parse(["--yes"]);
        var token = TestContext.Current.CancellationToken;

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>("nonInteractive",
            () => Confirmation.AskAsync(parsed, "Proceed?", yes, (NonInteractiveConfirmationHandling)3, token));
        await Assert.ThrowsAsync<ArgumentNullException>("input",
            () => Asking(NonInteractiveConfirmationHandling.Decline).RunAsync([], null!, TextWriter.Null, TextWriter.Null, token));
    }

    [Theory]
    [InlineData("--yes", true)]
    [InlineData("--yes=true", true)]
    [InlineData("--yes=false", false)]
    public async Task The_option_answers_without_reading_or_writing(string argument, bool expected)
    {
        using var input = new StringReader(expected ? "no" : "yes");
        using var error = new StringWriter();
        var yes = new Option<bool>("--yes");
        var parsed = new RootCommand { yes }.Parse([argument]);
        parsed.InvocationConfiguration.Error = error;
        var token = TestContext.Current.CancellationToken;

        Assert.Equal(expected, await Confirmation.AskAsync(parsed, "Proceed?", yes, NonInteractiveConfirmationHandling.RequireExplicitYes, false, false, input, token));
        Assert.Equal(expected, await Confirmation.AskAsync(parsed, "Proceed?", yes, cancellationToken: token));
        Assert.Equal(expected ? "no" : "yes", await input.ReadLineAsync(token));
        Assert.Empty(error.ToString());
    }

    [Fact]
    public async Task A_default_of_true_cannot_give_consent()
    {
        using var input = new StringReader("no");
        using var error = new StringWriter();
        var yes = new Option<bool>("--yes") { DefaultValueFactory = _ => true };
        var parsed = new RootCommand { yes }.Parse(Array.Empty<string>());
        parsed.InvocationConfiguration.Error = error;
        var token = TestContext.Current.CancellationToken;

        Assert.True(parsed.GetValue(yes));
        await Assert.ThrowsAsync<ConfirmationRequiredException>(() =>
            Confirmation.AskAsync(parsed, "Proceed?", yes, NonInteractiveConfirmationHandling.RequireExplicitYes, true, false, input, token));
        Assert.False(await Confirmation.AskAsync(parsed, "Proceed?", yes, NonInteractiveConfirmationHandling.RequireExplicitYes, false, false, input, token));
        Assert.Equal("Proceed? [y/N] ", error.ToString());
    }

    [Fact]
    public async Task Cancellation_stops_waiting_even_while_the_console_is_reading()
    {
        using var input = new WaitingReader();
        using var error = new StringWriter();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var yes = new Option<bool>("--yes");
        var parsed = new RootCommand { yes }.Parse(Array.Empty<string>());
        parsed.InvocationConfiguration.Error = error;
        var limit = TimeSpan.FromSeconds(15);
        try
        {
            var canceled = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            {
                var pending = Confirmation.AskAsync(parsed, "Proceed?", yes, NonInteractiveConfirmationHandling.RequireExplicitYes, false, false, input, stop.Token);
                await input.Started.Task.WaitAsync(limit, TestContext.Current.CancellationToken);
                await stop.CancelAsync();
                await pending.WaitAsync(limit, TestContext.Current.CancellationToken);
            });
            Assert.Equal(stop.Token, canceled.CancellationToken);
            Assert.Equal("Proceed? [y/N] ", error.ToString());
        }
        finally
        {
            input.Finish.TrySetResult("yes");
        }
    }

    [Fact]
    public async Task An_action_without_an_explicit_token_still_stops_waiting_when_the_runner_is_canceled()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var input = new WaitingReader(stop.Cancel);
        using var error = new StringWriter();
        using var output = new StringWriter();
        var yes = new Option<bool>("--yes");
        var root = new RootCommand { yes };
        root.SetAction(async (parsed, _) =>
            await Confirmation.AskAsync(parsed, "Proceed?", yes, NonInteractiveConfirmationHandling.RequireExplicitYes, false, false, input, default) ? 0 : 1);
        var runner = new CommandLineRunner(root) { ParseErrorExitCode = 64, FailureExitCode = 70, CancellationExitCode = 75 };
        try
        {
            Assert.Equal(75, await runner.RunAsync([], output, error, stop.Token));
            Assert.DoesNotContain("before the command had ended", error.ToString(), StringComparison.Ordinal);
            Assert.Empty(output.ToString());
        }
        finally
        {
            input.Finish.TrySetResult("yes");
        }
    }

    [Fact]
    public async Task A_command_that_cannot_ask_says_only_what_to_do()
    {
        using var error = new StringWriter();
        var yes = new Option<bool>("--yes");
        var root = new RootCommand { yes };
        root.SetAction(async (parsed, token) => await Confirmation.AskAsync(parsed, "Proceed?", yes, cancellationToken: token) ? 0 : 1);
        var runner = new CommandLineRunner(root)
        {
            ParseErrorExitCode = 64,
            FailureExitCode = 70,
            CancellationExitCode = 75,
            ShowsStackTrace = _ => true,
        };

        Assert.Equal(70, await runner.RunAsync([], TextWriter.Null, error, TestContext.Current.CancellationToken));

        Assert.Equal("Cannot ask for confirmation without a terminal. Pass --yes to proceed." + Environment.NewLine, error.ToString());
    }

    /// <summary>A tool that returns 0 for a yes and 1 for a no.</summary>
    private static CommandLineRunner Asking(NonInteractiveConfirmationHandling policy, bool defaultsToYes = false)
    {
        var yes = new Option<bool>("--yes") { DefaultValueFactory = _ => defaultsToYes };
        var root = new RootCommand { yes };
        root.SetAction(async (parsed, token) => await Confirmation.AskAsync(parsed, "Proceed?", yes, policy, token) ? 0 : 1);
        return new(root) { ParseErrorExitCode = 64, FailureExitCode = 70, CancellationExitCode = 75 };
    }

    private sealed class AsynchronousReader(string answer) : TextReader
    {
        public override string ReadLine() => throw new NotSupportedException();

        public override async Task<string?> ReadLineAsync()
        {
            await Task.Yield();
            return answer;
        }

        public override async ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken) => await ReadLineAsync();
    }

    private sealed class WaitingReader(Action? onRead = null) : TextReader
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<string> Finish { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override string ReadLine()
        {
            Started.SetResult();
            onRead?.Invoke();
            return Finish.Task.WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
        }
    }
}
