// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

namespace Axiotypic.Processes.Tests;

/// <summary>What the tests use to read from a program.</summary>
[Trait("Tier", "Functional")]
public sealed class ProgramReadingTests
{
    // A test that waited for a line from a paused program used to hang, and the whole test run with it. The paused one is below
    // the program in the first case. In the second, its starter has ended, so only the session links the two.
    [Theory]
    [InlineData("(kill -STOP $BASHPID; echo late) & echo id $!; wait")]
    [InlineData("((kill -STOP $BASHPID; echo late) & echo id $!); sleep 30")]
    public async Task A_read_from_a_paused_program_fails_and_leaves_nothing_behind(string script)
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux shows the state of a process in a file.");
        using var program = Process.Start(new ProcessStartInfo("bash", ["-c", script]) { StartDetached = true, RedirectStandardOutput = true })!;
        var paused = TestProgram.Id((await program.ReadLineInTimeAsync())!);
        Assert.True(SpinWait.SpinUntil(() => LinuxProcess.Find(paused) is { State: 'T' }, TimeSpan.FromSeconds(20)));

        var exception = await Assert.ThrowsAsync<TimeoutException>(() => program.ReadLineInTimeAsync(TimeSpan.FromMilliseconds(100)));

        Assert.Contains($"{paused} (bash) T", exception.Message, StringComparison.Ordinal);
        await TestProgram.AssertEndedAsync(program.Id, paused);
    }
}
