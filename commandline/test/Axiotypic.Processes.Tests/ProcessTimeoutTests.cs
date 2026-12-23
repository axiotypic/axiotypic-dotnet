// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Processes.Tests;

/// <summary>What is left of a run that took too long.</summary>
[Trait("Tier", "Functional")]
public sealed class ProcessTimeoutTests
{
    // Long enough for the program to start and write on a busy machine.
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(5);

    private static readonly ProcessRunner s_runner = new();

    [Fact]
    public async Task A_timeout_keeps_the_output_so_far()
    {
        var steps = TestProgram.Command("id", "out:before", "error:problem", "wait");

        var exception = await Assert.ThrowsAsync<ProcessTimeoutException>(() => s_runner.RunAsync(
            new ProcessCommand(steps.Program, steps.Arguments) { Timeout = s_timeout }, TestContext.Current.CancellationToken).InTime());

        var result = Assert.IsType<ProcessTextResult>(exception.Result);
        Assert.EndsWith("\nbefore", result.StandardOutput, StringComparison.Ordinal);
        Assert.Equal("problem", result.StandardError);
        Assert.NotEqual(0, result.ExitCode);
        Assert.False(result.IsStopIncomplete);
        Assert.Equal(s_timeout, exception.Timeout);
        Assert.Equal($"{TestProgram.FullPath} did not end within 00:00:05, and was stopped.", exception.Message);
        await TestProgram.AssertEndedAsync(TestProgram.Ids(result));
    }

    [Fact]
    public async Task A_timeout_keeps_the_bytes_so_far()
    {
        var steps = TestProgram.Command("bytes:0102", "error-bytes:03", "wait");

        var exception = await Assert.ThrowsAsync<ProcessTimeoutException>(() => s_runner.RunForBytesAsync(
            new ProcessCommand(steps.Program, steps.Arguments) { Timeout = s_timeout }, TestContext.Current.CancellationToken).InTime());

        var result = Assert.IsType<ProcessBytesResult>(exception.Result);
        Assert.Equal([1, 2], result.StandardOutput.ToArray());
        Assert.Equal([3], result.StandardError.ToArray());
    }

    [Fact]
    public async Task A_cancellation_during_the_stop_does_not_hide_the_timeout()
    {
        using var cancellation = new CancellationTokenSource();
        var steps = TestProgram.Command("id", "wait");

        var exception = await Assert.ThrowsAsync<ProcessTimeoutException>(() => s_runner.RunAsync(
            new ProcessCommand(steps.Program, steps.Arguments)
            {
                Timeout = s_timeout,
                OnLine = line =>
                {
                    var id = int.Parse(line.Content[3..], CultureInfo.InvariantCulture);
                    Assert.True(SpinWait.SpinUntil(() => !TestProgram.IsRunning(id), TimeSpan.FromSeconds(20)));
                    cancellation.Cancel();
                },
            },
            cancellation.Token).InTime());

        Assert.True(cancellation.IsCancellationRequested);
        Assert.False(exception.Result.IsStopIncomplete);
    }
}
