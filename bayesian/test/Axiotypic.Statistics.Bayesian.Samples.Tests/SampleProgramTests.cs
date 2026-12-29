// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Processes;
using Axiotypic.Processes.Tests;

namespace Axiotypic.Statistics.Bayesian.Samples;

/// <summary>A sample that hangs must fail its test in time, and leave nothing running.</summary>
[Trait("Tier", "Functional")]
public sealed class SampleProgramTests
{
    // The program and its child each write their number, then wait for a minute.
    private static readonly string[] s_hang = ["id", "start-and-wait", "id", "wait"];

    // Long enough for both programs to start on a busy machine.
    private static readonly TimeSpan s_startup = TimeSpan.FromSeconds(10);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AProgramThatHangsIsStoppedAtTheLimit()
    {
        var timeout = await Assert.ThrowsAsync<ProcessTimeoutException>(
            () => SampleProgram.RunAsync(TestProgram.FullPath, s_startup, Token, s_hang));

        await AssertAllEndedAsync(timeout.Result);
    }

    [Fact]
    public async Task AProgramThatHangsIsStoppedByACancellation()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        cancellation.CancelAfter(s_startup);

        var canceled = await Assert.ThrowsAsync<ProcessCanceledException>(
            () => SampleProgram.RunAsync(TestProgram.FullPath, TimeSpan.FromMinutes(2), cancellation.Token, s_hang));

        await AssertAllEndedAsync(canceled.Result);
    }

    [Fact]
    public async Task AFullErrorStreamDoesNotBlockTheProgram()
    {
        // More than a pipe holds, which is 65,536 bytes on Linux and less on Windows. The program cannot go on until
        // something reads them. Windows limits a command to 32,767 characters.
        var steps = Enumerable.Repeat("error:" + new string('x', 1000), OperatingSystem.IsWindows() ? 20 : 100);
        var result = await SampleProgram.RunAsync(TestProgram.FullPath, TimeSpan.FromMinutes(2), Token, [.. steps, "out:done"]);

        Assert.Equal("done", result.StandardOutput);
    }

    private static async Task AssertAllEndedAsync(ProcessResult result)
    {
        Assert.False(result.IsStopIncomplete);
        var ids = TestProgram.Ids(result);
        Assert.Equal(2, ids.Count);
        await TestProgram.AssertEndedAsync(ids);
    }
}
