// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Processes.Tests;

/// <summary>Linux process records can be read without starting a program or using /proc.</summary>
public sealed class LinuxProcessTests
{
    // What comes after the time of the start in a record: the size, addresses and signals that wait. Then come the signals that
    // are held back, ignored and handled.
    private const string Memory = " 2928640 365 18446744073709551615 0 0 0 0 0 0";
    private const string Rest = Memory + " 0 0 0 0";

    [Fact]
    public void A_thread_that_cannot_be_read_is_distinct_from_one_that_ended()
    {
        using var tasks = new TestDirectory();
        var thread = Directory.CreateDirectory(Path.Combine(tasks.FullName, "41"));
        Assert.Equal(StopProgress.AtRest, LinuxProcess.GetStopProgress(41, tasks.FullName));

        // Opening a directory as a file fails even when the tests run as root.
        thread.CreateSubdirectory("stat");
        Assert.Throws<UnauthorizedAccessException>(() => LinuxProcess.GetStopProgress(41, tasks.FullName));
    }

    [Theory]
    [InlineData("41 (sleep) S 1 41 40 0 -1 4194304 0 0 0 0 0 0 0 0 20 0 1 0 5" + Rest, true)]
    // The name can look like the end of itself.
    [InlineData("41 (a) Z 1 1 1) S 1 41 40 0 -1 4194304 0 0 0 0 0 0 0 0 20 0 1 0 5" + Rest, true)]
    [InlineData("41 (sleep) S 1 40 41 0 -1 4194304 0 0 0 0 0 0 0 0 20 0 1 0 5" + Rest, false)]
    [InlineData("41 (sleep) Z 1 41 40 0 -1 4194304 0 0 0 0 0 0 0 0 20 0 1 0 5" + Rest, false)]
    // Its first thread has ended, and another goes on.
    [InlineData("41 (server) Z 1 41 40 0 -1 4194304 0 0 0 0 0 0 0 0 20 0 2 0 5" + Rest, true)]
    public void Only_a_running_process_in_the_session_belongs_to_it(string status, bool expected) =>
        Assert.Equal(expected, LinuxProcess.Parse(41, Encoding.UTF8.GetBytes(status)) is { Parent: 1, Session: 40, IsRunning: true });

    // 2147221247 is every signal but SIGKILL and SIGSTOP, and 16384 is SIGTERM.
    [Theory]
    [InlineData("S", " 2147221247 0 0 0", true, false, false)]
    [InlineData("T", " 2147221247 0 0 0", false, false, false)]
    [InlineData("S", " 2147221246 0 0 0", false, false, false)]
    [InlineData("S", " 0 16384 0 0", false, true, false)]
    [InlineData("S", " 0 0 16384 0", false, false, true)]
    [InlineData("S", " 0 8192 32768 0", false, false, false)]
    public void A_record_shows_what_a_signal_does(string state, string signals, bool isAsleepHoldingSignals, bool ignoresRequest, bool handlesRequest)
    {
        var status = $"41 (sleep) {state} 1 41 40 0 -1 4194304 0 0 0 0 0 0 0 0 20 0 1 0 5{Memory}{signals}";

        var process = Assert.NotNull(LinuxProcess.Parse(41, Encoding.UTF8.GetBytes(status)));

        Assert.Equal(isAsleepHoldingSignals, process.IsAsleepHoldingSignals);
        Assert.Equal(ignoresRequest, process.IsIgnoring(UnixSignal.Terminate));
        Assert.Equal(handlesRequest, process.IsHandling(UnixSignal.Terminate));
        Assert.Equal(!ignoresRequest && !handlesRequest, process.IsOpenTo(UnixSignal.Terminate));
    }

    [Theory]
    [InlineData(4194304, false)]
    [InlineData(4194304 + 64, true)]
    public void A_record_shows_whether_a_process_has_run_a_program(int flags, bool isCopy)
    {
        var status = $"41 (sleep) S 1 41 40 0 -1 {flags} 0 0 0 0 0 0 0 0 20 0 1 0 5{Rest}";

        Assert.Equal(isCopy, Assert.NotNull(LinuxProcess.Parse(41, Encoding.UTF8.GetBytes(status))).IsCopy);
    }

    // 16384 is SIGTERM, and the times are in hundredths of a second.
    [Theory]
    [InlineData("R", 64, "2 3", 16384, true)]
    [InlineData("T", 64, "0 0", 16384, true)]
    [InlineData("D", 64, "0 0", 16384, true)]
    [InlineData("S", 64, "0 0", 16384, false)]
    [InlineData("Z", 64, "0 0", 16384, false)]
    [InlineData("R", 0, "0 0", 16384, false)]
    [InlineData("R", 64, "3 3", 16384, false)]
    [InlineData("R", 64, "0 0", 0, false)]
    public void A_record_shows_whether_a_process_may_be_about_to_run_a_program(string state, int flags, string times, int handled, bool isStarting)
    {
        var status = $"41 (sh) {state} 1 41 40 0 -1 {flags} 0 0 0 0 {times} 0 0 20 0 1 0 5{Memory} 0 0 {handled} 0";

        var process = Assert.NotNull(LinuxProcess.Parse(41, Encoding.UTF8.GetBytes(status)));

        Assert.Equal(isStarting, process.IsStarting(TimeSpan.FromMilliseconds(50)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("41 (sleep) S 1 41 40")]
    [InlineData("41 (sleep) S 1 41 ? 0 -1 4194304 0 0 0 0 0 0 0 0 20 0 1 0 5" + Rest)]
    [InlineData("41 (sleep) S 1 41 40 0 -1 4194304 0 0 0 0 0 0 0 0 20 0 2147483648 0 5" + Rest)]
    [InlineData("41 (sleep) S 1 41 40 0 -1 4194304 0 0 0 0 0 0 0 0 20 0 1 0 5" + Memory + " 0 0")]
    [InlineData("41 (sleep) S 1 41 40 0 -1 4194304 0 0 0 0 0 0 0 0 20 0 1 0 5" + Memory + " ? 0 0 0")]
    public void An_incomplete_or_invalid_record_gives_no_process(string status) =>
        Assert.Null(LinuxProcess.Parse(41, Encoding.UTF8.GetBytes(status)));
}
