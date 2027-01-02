// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Processes.Tests;

/// <summary>What is left of a run that took too long.</summary>
[Trait("Tier", "Functional")]
public sealed class ProcessTimeoutTests
{
    // The timeout also covers the time that the program takes to start, which can be many seconds on a busy machine. The last
    // one is less than the 20 seconds that WaitUntilEnded allows.
    private static readonly TimeSpan s_firstTimeout = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan s_lastTimeout = TimeSpan.FromSeconds(16);

    private static readonly ProcessRunner s_runner = new();

    [Fact]
    public async Task A_timeout_keeps_the_output_so_far()
    {
        var exception = await RunUntilTimeoutAsync((ready, timeout) => s_runner.RunAsync(
            new ProcessCommand(TestProgram.FullPath, ["id", "out:before", "error:problem", ready, "wait"]) { Timeout = timeout }, TestContext.Current.CancellationToken).InTime());

        var result = Assert.IsType<ProcessTextResult>(exception.Result);
        Assert.EndsWith("\nbefore", result.StandardOutput, StringComparison.Ordinal);
        Assert.Equal("problem", result.StandardError);
        Assert.NotEqual(0, result.ExitCode);
        Assert.False(result.IsStopIncomplete);
        // It has all that the program wrote before it was killed.
        result.EnsureCompleteOutput();
        Assert.Throws<ProcessFailedException>(result.EnsureSuccess);
        Assert.Equal($"The run of {TestProgram.FullPath} did not end within 00:00:{exception.Timeout.Seconds:00}, and was stopped.", exception.Message);
        await TestProgram.AssertEndedAsync(TestProgram.Ids(result));
    }

    [Fact]
    public async Task A_program_that_had_succeeded_before_a_timeout_can_have_incomplete_output()
    {
        var result = await RunPastSuccessAsync(command => s_runner.RunAsync(command, TestContext.Current.CancellationToken));
        var bytes = await RunPastSuccessAsync(command => s_runner.RunForBytesAsync(command, TestContext.Current.CancellationToken));

        Assert.Equal("before", result.StandardOutput);
        Assert.Equal("before", Encoding.UTF8.GetString(bytes.StandardOutput.Span).TrimEnd());
        Assert.All<ProcessResult>([result, bytes], checkedResult =>
        {
            Assert.True(checkedResult.IsSuccess);
            Assert.False(checkedResult.IsOutputComplete);
            Assert.False(checkedResult.IsStopIncomplete);
            checkedResult.EnsureSuccess();
            Assert.Same(checkedResult, Assert.Throws<ProcessOutputIncompleteException>(checkedResult.EnsureCompleteOutput).Result);
        });
    }

    [Fact]
    public async Task A_timeout_keeps_the_bytes_so_far()
    {
        var exception = await RunUntilTimeoutAsync((ready, timeout) => s_runner.RunForBytesAsync(
            new ProcessCommand(TestProgram.FullPath, ["bytes:0102", "error-bytes:03", ready, "wait"]) { Timeout = timeout }, TestContext.Current.CancellationToken).InTime());

        var result = Assert.IsType<ProcessBytesResult>(exception.Result);
        Assert.Equal([1, 2], result.StandardOutput.ToArray());
        Assert.Equal([3], result.StandardError.ToArray());
    }

    [Fact]
    public async Task A_cancellation_during_the_stop_does_not_hide_the_timeout()
    {
        var isCanceled = false;

        var exception = await RunUntilTimeoutAsync(async (ready, timeout) =>
        {
            // A run can be stopped after the line and before the file, so each needs its own.
            using var cancellation = new CancellationTokenSource();
            isCanceled = false;
            await s_runner.RunAsync(
                new ProcessCommand(TestProgram.FullPath, ["id", ready, "wait"])
                {
                    Timeout = timeout,
                    OnLine = line =>
                    {
                        TestProgram.WaitUntilEnded(line.Content);
                        cancellation.Cancel();
                        isCanceled = true;
                    },
                },
                cancellation.Token).InTime();
        });

        Assert.True(isCanceled);
        Assert.False(exception.Result.IsStopIncomplete);
    }

    /// <summary>
    /// Runs a program that succeeds and leaves another one behind, which holds the output open until the timeout. Runs it
    /// again with twice the timeout if that was too short for the first one to end or the second one to write.
    /// </summary>
    private static async Task<TResult> RunPastSuccessAsync<TResult>(Func<ProcessCommand, Task<TResult>> run)
        where TResult : ProcessResult
    {
        for (var timeout = s_firstTimeout; ; timeout *= 2)
        {
            using var directory = new TestDirectory();
            try
            {
                string[] steps = ["start-and-exit:0", "out:before", $"id-in:{directory.FullName}", "wait"];
                var result = await run(new ProcessCommand(TestProgram.FullPath, steps) { Timeout = timeout }).InTime();
                if (Directory.GetFiles(directory.FullName).Length > 0)
                {
                    return result;
                }
            }
            catch (ProcessTimeoutException) when (timeout < s_lastTimeout)
            {
                continue;
            }

            Assert.True(timeout < s_lastTimeout, "The program did not start.");
        }
    }

    /// <summary>
    /// Runs a program that never ends, and again with twice the timeout if it was stopped before it took the step
    /// <c>ready</c>. That step makes a file. Output that is missing although the file is there was lost by the runner, so it
    /// is no reason to run again.
    /// </summary>
    internal static async Task<ProcessTimeoutException> RunUntilTimeoutAsync(Func<string, TimeSpan, Task> run)
    {
        using var directory = new TestDirectory();
        for (var timeout = s_firstTimeout; ; timeout *= 2)
        {
            var exception = await Assert.ThrowsAsync<ProcessTimeoutException>(() => run($"id-in:{directory.FullName}", timeout));
            Assert.Equal(timeout, exception.Timeout);
            if (Directory.GetFiles(directory.FullName).Length > 0)
            {
                return exception;
            }

            Assert.True(timeout < s_lastTimeout, "The program did not start.");
        }
    }
}
