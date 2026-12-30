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

    // The limit also covers the time that both programs take to start, which has been more than ten seconds on a busy
    // machine. The last limit is less than the minute that the programs wait, so that the first does not end by itself.
    private static readonly TimeSpan s_firstLimit = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan s_lastLimit = TimeSpan.FromSeconds(40);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AProgramThatHangsIsStoppedAtTheLimit()
    {
        // A run that is stopped before both programs have written their number does not show that both are stopped.
        List<int> ids = [];
        for (var limit = s_firstLimit; ids.Count < 2 && limit <= s_lastLimit; limit *= 2)
        {
            var timeout = await Assert.ThrowsAsync<ProcessTimeoutException>(
                () => SampleProgram.RunAsync(TestProgram.FullPath, limit, Token, s_hang));

            ids = await AssertAllEndedAsync(timeout.Result);
        }

        Assert.Equal(2, ids.Count);
    }

    [Fact]
    public async Task AProgramThatHangsIsStoppedByACancellation()
    {
        using var directory = new TestDirectory();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        // Each program makes a file after it has written its number.
        var file = $"id-in:{directory.FullName}";

        var run = SampleProgram.RunAsync(
            TestProgram.FullPath, TimeSpan.FromMinutes(2), cancellation.Token, "id", file, "start-and-wait", "id", file, "wait");
        while (!run.IsCompleted && Directory.GetFiles(directory.FullName).Length < 2)
        {
            await Task.Delay(20, Token);
        }

        await cancellation.CancelAsync();
        var canceled = await Assert.ThrowsAsync<ProcessCanceledException>(() => run);

        var ids = await AssertAllEndedAsync(canceled.Result);
        Assert.Equal(2, ids.Count);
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

    /// <summary>Fails if anything is still running, and gives the numbers that the programs wrote.</summary>
    private static async Task<List<int>> AssertAllEndedAsync(ProcessResult result)
    {
        Assert.False(result.IsStopIncomplete);
        var ids = TestProgram.Ids(result);
        await TestProgram.AssertEndedAsync(ids);
        return ids;
    }
}
