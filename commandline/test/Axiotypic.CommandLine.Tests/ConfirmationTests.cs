// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;

namespace Axiotypic.CommandLine.Tests;

public sealed class ConfirmationTests
{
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

        Assert.Equal(expected, await Confirmation.AskAsync(parsed, "Drop 'x\n\u001B\u202Ey'?", yes, allowNonInteractive: true,
            inputRedirected: false, errorRedirected: false, input, TestContext.Current.CancellationToken));

        Assert.Equal(@"Drop 'x\n\u001B\u202Ey'? [y/N] ", error.ToString());
        Assert.Empty(output.ToString());
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task A_script_needs_the_option_unless_the_tool_allows_it_to_proceed(bool inputRedirected, bool errorRedirected)
    {
        using var input = new StringReader("yes");
        using var error = new StringWriter();
        var yes = new Option<bool>("--agree");
        var parsed = new RootCommand { yes }.Parse(Array.Empty<string>());
        parsed.InvocationConfiguration.Error = error;
        var token = TestContext.Current.CancellationToken;

        var exception = await Assert.ThrowsAsync<ConfirmationRequiredException>(() =>
            Confirmation.AskAsync(parsed, "Proceed?", yes, false, inputRedirected, errorRedirected, input, token));
        Assert.Contains("--agree", exception.Message, StringComparison.Ordinal);
        Assert.True(await Confirmation.AskAsync(parsed, "Proceed?", yes, true, inputRedirected, errorRedirected, input, token));
        Assert.Equal("yes", await input.ReadLineAsync(token));
        Assert.Empty(error.ToString());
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

        Assert.Equal(expected, await Confirmation.AskAsync(parsed, "Proceed?", yes, false, false, false, input, token));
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
            Confirmation.AskAsync(parsed, "Proceed?", yes, false, true, false, input, token));
        Assert.False(await Confirmation.AskAsync(parsed, "Proceed?", yes, false, false, false, input, token));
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
                var pending = Confirmation.AskAsync(parsed, "Proceed?", yes, false, false, false, input, stop.Token);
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
            await Confirmation.AskAsync(parsed, "Proceed?", yes, false, false, false, input, default) ? 0 : 1);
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
