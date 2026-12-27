// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Processes.Tests;

/// <summary>Linux process records can be read without starting a program or using /proc.</summary>
public sealed class LinuxProcessTests
{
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
    [InlineData("41 (sleep) S 1 41 40 0 -1 4194304 0 0 0 0 0 0 0 0 20 0 1 0 5", true)]
    // The name can look like the end of itself.
    [InlineData("41 (a) Z 1 1 1) S 1 41 40 0 -1 4194304 0 0 0 0 0 0 0 0 20 0 1 0 5", true)]
    [InlineData("41 (sleep) S 1 40 41 0 -1 4194304 0 0 0 0 0 0 0 0 20 0 1 0 5", false)]
    [InlineData("41 (sleep) Z 1 41 40 0 -1 4194304 0 0 0 0 0 0 0 0 20 0 1 0 5", false)]
    // Its first thread has ended, and another goes on.
    [InlineData("41 (server) Z 1 41 40 0 -1 4194304 0 0 0 0 0 0 0 0 20 0 2 0 5", true)]
    public void Only_a_running_process_in_the_session_belongs_to_it(string status, bool expected) =>
        Assert.Equal(expected, LinuxProcess.Parse(41, Encoding.UTF8.GetBytes(status)) is { Parent: 1, Session: 40, IsRunning: true });

    [Theory]
    [InlineData("")]
    [InlineData("41 (sleep) S 1 41 40")]
    [InlineData("41 (sleep) S 1 41 ? 0 -1 4194304 0 0 0 0 0 0 0 0 20 0 1 0 5")]
    [InlineData("41 (sleep) S 1 41 40 0 -1 4194304 0 0 0 0 0 0 0 0 20 0 2147483648")]
    public void An_incomplete_or_invalid_record_gives_no_process(string status) =>
        Assert.Null(LinuxProcess.Parse(41, Encoding.UTF8.GetBytes(status)));
}
