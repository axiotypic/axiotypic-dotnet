// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

namespace Axiotypic.Processes.Tests;

/// <summary>What the tests use to read from a program that they started themselves.</summary>
[Trait("Tier", "Functional")]
public sealed class ProgramReadingTests
{
    private const string Pausing = "(kill -STOP $BASHPID; echo late) & echo id $!";

    // A test that waited for a line from a paused program used to hang, and the whole test run with it.
    [Theory]
    // The paused one is below the program.
    [InlineData(Pausing + "; wait")]
    // Its starter has ended, so it is not below the program any more.
    [InlineData("(" + Pausing + "); sleep 30")]
    // Its starter led another session, so the program's session does not show it either.
    [InlineData("setsid bash -c '" + Pausing + "'; sleep 30")]
    // The program has ended too.
    [InlineData("setsid bash -c '" + Pausing + "'")]
    public async Task A_read_from_a_paused_program_fails_and_leaves_nothing_behind(string script)
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux shows what has a file open.");
        using var program = Process.Start(new ProcessStartInfo("bash", ["-c", script]) { StartDetached = true, RedirectStandardOutput = true })!;
        var paused = TestProgram.Id((await program.ReadLineInTimeAsync())!);
        using var handle = LinuxProcess.Open(paused, out _);
        try
        {
            Assert.True(SpinWait.SpinUntil(() => LinuxProcess.Find(paused) is { State: 'T' }, TimeSpan.FromSeconds(20)));

            var exception = await Assert.ThrowsAsync<TimeoutException>(() => program.ReadLineInTimeAsync(TimeSpan.FromMilliseconds(500)));

            Assert.Contains($"{paused} (bash) T", exception.Message, StringComparison.Ordinal);
            await TestProgram.AssertEndedAsync(program.Id, paused);
        }
        finally
        {
            // If the read did not do it. This does nothing to what has ended.
            program.Kill(entireProcessTree: true);
            _ = LinuxProcess.Signal(handle, UnixSignal.Kill);
        }
    }
}
