// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using Microsoft.Win32.SafeHandles;

namespace Axiotypic.Processes.Tests;

/// <summary>What a program can do between the request to end and the kill.</summary>
[Trait("Tier", "Functional")]
public sealed class GracePeriodTests
{
    private const int Terminate = 15;

    // Waits in a shell until its last child has stopped itself.
    private const string UntilPaused = "until [ \"$(cut -d ' ' -f 3 /proc/$!/stat)\" = T ]; do :; done";

    // Waits in a shell until a trap has set this.
    private const string UntilAsked = "until [ \"$asked\" ]; do :; done";

    // For a shell that goes on after a signal. Not for ever, so that a test that fails leaves nothing behind for long.
    private const string Loop = "i=0; while [ $i -lt 300 ]; do sleep 0.1; i=$((i + 1)); done";

    // Far longer than a program here takes to clean up, so that only one that never ends reaches it.
    private static readonly TimeSpan s_long = TimeSpan.FromSeconds(20);

    // For a program that uses all of it.
    private static readonly TimeSpan s_short = TimeSpan.FromMilliseconds(300);

    private static readonly ProcessRunner s_runner = new();

    [Fact]
    public async Task A_program_can_clean_up_before_a_cancellation_ends_it()
    {
        SkipOnWindows();

        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => RunUntilReadyAsync(TestProgram.Command("clean-up:300"), s_long));

        // It ends with 0, and still the run was canceled.
        Assert.Equal(["ready", "asked by SIGTERM", "clean"], Lines(exception.Result));
        Assert.Equal(0, exception.Result.ExitCode);
        Assert.False(exception.Result.IsStopIncomplete);
        Assert.False(exception.Result.IsOutputIncomplete);
        // So neither check shows that the program was cut short. Only the exception does.
        exception.Result.EnsureSuccess();
        exception.Result.EnsureCompleteOutput();
    }

    [Fact]
    public async Task A_program_can_clean_up_after_a_timeout()
    {
        SkipOnWindows();
        var command = new ProcessCommand(TestProgram.FullPath, ["clean-up:300"]) { GracePeriod = s_long, Timeout = TimeSpan.FromSeconds(5) };

        var exception = await Assert.ThrowsAsync<ProcessTimeoutException>(() => s_runner.RunAsync(command, TestContext.Current.CancellationToken).InTime());

        Assert.Equal(["ready", "asked by SIGTERM", "clean"], Lines(exception.Result));
    }

    // The one in between has no way to clean up, so it ends first.
    [Fact]
    public async Task What_the_program_started_can_clean_up_too()
    {
        SkipOnWindows();

        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => RunUntilReadyAsync(TestProgram.Command("start-and-wait", "clean-up:300"), s_long));

        Assert.Equal(["ready", "asked by SIGTERM", "clean"], Lines(exception.Result));
        Assert.Equal(128 + Terminate, exception.Result.ExitCode);
        Assert.False(exception.Result.IsStopIncomplete);
    }

    // With job control on, a shell gives each job a process group of its own. The first shell is still running when the run is
    // canceled, and the second has ended.
    [Theory]
    [InlineData("wait", 128 + Terminate)]
    [InlineData("exit 3", 3)]
    public async Task What_moved_to_another_group_can_clean_up_too(string end, int exitCode)
    {
        SkipOnWindows();

        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => RunUntilReadyAsync(
            new ProcessCommand("bash", ["-c", $"set -m; \"$0\" sleep:500 clean-up:300 & {end}", TestProgram.FullPath]), s_long));

        Assert.Equal(["ready", "asked by SIGTERM", "clean"], Lines(exception.Result));
        Assert.Equal(exitCode, exception.Result.ExitCode);
        Assert.False(exception.Result.IsStopIncomplete);
    }

    // It is in another session and its parent has ended, so only its process group links it to the run. The signals for the
    // group reach it. The run used not to wait for it, and could kill the group while it still cleaned up.
    [Fact]
    public async Task What_shares_a_group_with_something_below_the_program_can_clean_up_too()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux is sure to have setsid.");
        const string Group = "(\"$0\" clean-up:300 &); exec sleep 30";

        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => RunUntilReadyAsync(
            new ProcessCommand("/bin/sh", ["-c", "setsid sh -c \"$0\" \"$1\" & wait", Group, TestProgram.FullPath]), s_long));

        Assert.Equal(["ready", "asked by SIGTERM", "clean"], Lines(exception.Result));
        Assert.False(exception.Result.IsStopIncomplete);
    }

    // The same, but it ignores the request. The first shell collects the other one in the group before the kill, so nothing
    // leads to the group then. The run used to leave it running.
    [Fact]
    public async Task What_shares_a_group_with_something_below_the_program_is_killed_after_the_grace_period()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux is sure to have setsid.");
        const string Group = "(sh -c \"$0\" &); exec sleep 30";
        const string Stray = "trap '' TERM; echo id $$; echo ready; exec sleep 30";

        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => RunUntilReadyAsync(
            new ProcessCommand("/bin/sh", ["-c", "trap : TERM; setsid sh -c \"$0\" \"$1\" & wait; wait", Group, Stray]), s_short));

        await TestProgram.AssertEndedAsync(TestProgram.Id(Lines(exception.Result)[0]));
        Assert.False(exception.Result.IsStopIncomplete);
    }

    // This does not depend on when the system collects what has ended.
    [Fact]
    public async Task The_request_finds_what_shares_a_group_with_something_below_the_program_and_what_is_below_that()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux is sure to have setsid.");
        const string Stray = "echo id $$; setsid sleep 30 & echo id $!; wait";
        const string Group = "(sh -c \\\"\\$0\\\" &); exec sleep 30";
        using var program = StartTool($"shell:setsid sh -c \"{Group}\" '{Stray}' & wait");
        int[] expected = [
            await program.ReadIdAsync(),
            await program.ReadIdAsync(),
        ];
        // Until its parent has ended, it is in the tree.
        Assert.True(SpinWait.SpinUntil(
            () => LinuxProcess.Find(expected[0]) is { } stray && LinuxProcess.Find(stray.Parent)?.Group != stray.Group, s_long));

        using var below = new Below(LinuxProcessTree.Ask(program, session: null, isAsked: false, out _));

        Assert.All(expected, id => Assert.Contains(id, below.Ids));
        await TestProgram.AssertEndedAsync(expected);
    }

    // The first program shares a group with something below the run, starts others there, and then a shell in a group of its own.
    // That shell starts one that goes back to the first group. So each group links the other to the session. When one loses its
    // last link while it is still paused, Linux sends it SIGHUP, and that ends most programs before they can clean up.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task What_is_in_groups_that_link_each_other_can_clean_up(bool hasOwnSession)
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux is sure to have setsid.");
        var command = new ProcessCommand("/bin/sh", ["-c", $"{(hasOwnSession ? "setsid " : "")}sh -c \"$FIRST\" & wait"]) { Environment = LinkedGroups() };

        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => RunUntilReadyAsync(command, s_long));

        Assert.Contains("first is clean", Lines(exception.Result));
        Assert.Single(Lines(exception.Result), "asked by SIGTERM");
        Assert.Contains("clean", Lines(exception.Result));
        Assert.False(exception.Result.IsStopIncomplete);
    }

    // The same programs. The last one is below the first, even if only what is between them has another group.
    [Fact]
    public async Task What_the_request_finds_comes_after_its_parent()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux is sure to have setsid.");
        var start = new ProcessStartInfo("/bin/sh", ["-c", "setsid sh -c \"$FIRST\" & wait"]) { RedirectStandardOutput = true, StartDetached = true };
        foreach (var (name, value) in LinkedGroups())
        {
            start.Environment[name] = value;
        }

        using var program = Process.Start(start)!;
        List<int> ids = [];
        while (await program.ReadLineAsync() is { } line && line is not "ready")
        {
            ids.Add(TestProgram.Id(line));
        }

        // Until its parent has ended, the first one is in the tree.
        Assert.True(SpinWait.SpinUntil(
            () => LinuxProcess.Find(ids[0]) is { } first && LinuxProcess.Find(first.Parent)?.Group != first.Group, s_long));
        Assert.Equal(LinuxProcess.Find(ids[0])?.Group, LinuxProcess.Find(ids[2])?.Group);

        using var below = new Below(LinuxProcessTree.Ask(program, session: null, isAsked: false, out _));

        Assert.Equal(ids, below.Ids.Where(ids.Contains));
        await TestProgram.AssertEndedAsync([.. ids]);
    }

    // The group of a program in this one's session can be this one's too. So there, each process gets the signals by itself.
    [Fact]
    public async Task What_is_in_linked_groups_in_the_session_of_this_program_can_clean_up_too()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux shows the group of a process in a file.");
        var start = new ProcessStartInfo("bash", ["-c", "export GROUP=$(cut -d ' ' -f 5 /proc/$$/stat); eval \"$SECOND\""]) { RedirectStandardOutput = true };
        foreach (var (name, value) in LinkedGroups())
        {
            start.Environment[name] = value;
        }

        using var program = Process.Start(start)!;
        List<int> ids = [];
        while (await program.ReadLineAsync() is { } line && line is not "ready")
        {
            ids.Add(TestProgram.Id(line));
        }

        using var below = new Below(LinuxProcessTree.Ask(program, session: null, isAsked: false, out _));

        await TestProgram.AssertEndedAsync([.. ids]);
        var rest = await program.ReadRestAsync();
        Assert.Contains("first is clean", rest, StringComparison.Ordinal);
        Assert.Single(rest.Split('\n'), "asked by SIGTERM");
        Assert.Contains("clean", rest.Split('\n'));
    }

    // Each process is written as its number, its parent, its group and its session.
    [Theory]
    // A shell gives each job a group. The job goes on first, even if the shell started something else in its own group later.
    [InlineData("10,1,10,10 11,10,11,10 12,11,11,10 13,10,10,10", "11 10")]
    // The same, with a shell that is a job of another.
    [InlineData("10,1,10,10 11,10,11,10 12,11,12,10", "12 11 10")]
    // What has a session of its own is not linked to its parent. But a parent that finds it stopped could take it for ended.
    [InlineData("10,1,10,10 11,10,11,11 12,11,12,11", "12 11 10")]
    // The last one goes back to the first group, so neither group can go on before the other. What is below them still can.
    [InlineData("10,1,10,10 11,10,11,10 12,11,10,10 13,12,13,10", "13")]
    // Nor can what they link.
    [InlineData("9,1,9,9 10,9,10,9 11,10,11,9 12,11,10,9", "")]
    public void A_group_goes_on_before_what_links_it(string processes, string expected)
    {
        ArgumentNullException.ThrowIfNull(processes);
        var tree = processes.Split(' ').Select(process => Array.ConvertAll(process.Split(','), int.Parse))
            .Select(numbers => new LinuxProcess(numbers[0], numbers[1], numbers[2], numbers[3], State: 'T', Flags: 0, Time: default, Threads: 1, Held: 0, Ignored: 0, Handled: 0)).ToList();

        Assert.Equal(expected, string.Join(' ', LinuxProcessTree.SortGroups(tree)));
    }

    // Newer C libraries hold back all signals while they start a process. One that was stopped just before that used to start
    // it after the request, and end only then, so nothing showed where the new one came from. This shell holds them back all
    // the time, so it does not matter when it is stopped.
    [Fact]
    public async Task What_holds_back_the_request_starts_nothing_more()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux is sure to have setsid.");
        using var directory = new TestDirectory();
        var (go, late) = (Path.Combine(directory.FullName, "go"), Path.Combine(directory.FullName, "late"));
        const string Script = "until [ -e \"$0\" ]; do :; done; setsid sleep 30 & echo $! > \"$1\"";
        using var program = StartTool("start-holding-signals", "/bin/sh", "-c", Script, go, late);
        var shell = await program.ReadIdAsync();

        using var below = new Below(LinuxProcessTree.Ask(program, session: null, isAsked: false, out _));
        await File.Create(go).DisposeAsync();

        await TestProgram.AssertEndedAsync(program.Id, shell);
        Assert.False(File.Exists(late), "It started a program after the request.");
    }

    // One that has a function for the request can clean up, so it is not killed at once. It is first let go on, and what it
    // starts before it lets signals through is found.
    [Fact]
    public async Task What_is_started_while_signals_are_held_back_is_asked_to_end_too()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux is sure to have setsid.");
        using var program = StartTool("start-once-resumed");
        Assert.Equal("ready", await program.ReadLineAsync());

        using var below = new Below(LinuxProcessTree.Ask(program, session: null, isAsked: false, holdLimit: s_long, out var wasRunning));

        var started = await program.ReadIdAsync();
        Assert.True(wasRunning);
        Assert.Equal([started], below.Ids);
        await TestProgram.AssertEndedAsync(started);
        await program.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(s_long, TestContext.Current.CancellationToken);
        Assert.Equal(0, program.ExitCode);
    }

    [Fact]
    public async Task A_signal_that_is_held_back_is_waiting()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux shows which signals are waiting.");
        using var program = StartTool("start-holding-signals", "sleep", "30");
        var sleeper = await program.ReadIdAsync();
        Assert.False(LinuxProcess.IsSignalWaiting(sleeper, Terminate));

        Assert.True(UnixSignal.Send(sleeper, Terminate));

        Assert.True(LinuxProcess.IsSignalWaiting(sleeper, Terminate));
        Assert.False(LinuxProcess.IsSignalWaiting(sleeper, Terminate - 1));
        program.Kill(entireProcessTree: true);
        await TestProgram.AssertEndedAsync(sleeper);
        Assert.False(LinuxProcess.IsSignalWaiting(sleeper, Terminate + 1));
    }

    // Some programs that look after others never let signals through, and wait for them in another way. One in a session of its
    // own still runs when this first looks, which shows that it sleeps. Another has stopped with the program, and has to go on
    // for a moment to show it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task What_sleeps_while_it_holds_back_signals_is_only_asked(bool hasOwnSession)
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux shows what a process holds back.");
        using var program = hasOwnSession ? StartTool("start-holding-signals", "setsid", "sleep", "30") : StartTool("start-holding-signals", "sleep", "30");
        var sleeper = await program.ReadIdAsync();
        Assert.True(SpinWait.SpinUntil(
            () => LinuxProcess.Find(sleeper) is { IsAsleepHoldingSignals: true } process && process.Session == sleeper == hasOwnSession, s_long));

        var holdLimit = hasOwnSession ? TimeSpan.Zero : s_long;
        using var below = new Below(LinuxProcessTree.Ask(program, session: null, isAsked: false, holdLimit, out _));

        // The program ends at the request, and a kill would have come before that.
        await TestProgram.AssertEndedAsync(program.Id);
        Assert.Equal([sleeper], below.Ids);
        Assert.True(TestProgram.IsRunning(sleeper));
        _ = LinuxProcessTree.Kill(program, below.Processes);
        await TestProgram.AssertEndedAsync(sleeper);
    }

    // The pause reaches a process whose start is under way, but the signal to go on does not. So a process whose start takes
    // longer than the run waits for it used to stay paused, and the run and the program that started it waited for it until the
    // grace period was over. Such a process has not run yet. A program that ignores the request gets the time that it is given,
    // and so does what the program starts to clean up, even if that pauses itself. No start can be held up like that without
    // special rights, so here a new process that has not run a program yet stops itself.
    [Theory]
    [InlineData("(kill -STOP $BASHPID; echo went on) & echo id $!; wait", false, false)]
    [InlineData("(trap '' TERM; kill -STOP $BASHPID; echo went on) & echo id $!; wait", false, true)]
    [InlineData("sleep 0.3; echo went on", false, true)]
    [InlineData("(until [ \"$(cut -d ' ' -f 3 /proc/$$/stat)\" = T ]; do :; done; sleep 0.3; kill -CONT $$) & kill -STOP $$; echo went on", false, true)]
    [InlineData("(kill -STOP $BASHPID; echo went on) & echo id $!; wait", true, false)]
    public async Task What_was_paused_before_it_ran_does_not_hold_up_the_stop(string script, bool hasOwnSession, bool goesOn)
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only on Linux does the run pause programs.");

        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => RunUntilReadyAsync(StartHeldUp(script, hasOwnSession), s_long));

        // The shell also says that its child was killed.
        Assert.Equal(goesOn ? ["ready", "went on", "clean"] : ["ready", "clean"], Lines(exception.Result).Where(line => line is "ready" or "went on" or "clean"));
        Assert.False(exception.Result.IsStopIncomplete);
        await TestProgram.AssertEndedAsync(TestProgram.Ids(exception.Result));
    }

    // It goes on because it ignores the request. Its starter ends, and it is in another session, so nothing shows where it came
    // from. The run still has to wait for it, and to kill it in the end.
    [Fact]
    public async Task What_goes_on_after_it_was_paused_does_not_outlive_the_run()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only on Linux does the run pause programs.");
        const string Script = "(trap '' TERM; kill -STOP $BASHPID; exec sleep 30 > /dev/null 2>&1) & echo id $!; " + UntilPaused;

        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() =>
            RunUntilReadyAsync(StartHeldUp(Script, hasOwnSession: true), TimeSpan.FromSeconds(1)));

        Assert.False(exception.Result.IsStopIncomplete);
        Assert.False(TestProgram.IsRunning(Assert.Single(TestProgram.Ids(exception.Result))));
    }

    // The same, but step by step, because the system can take a while to clear a process that has ended. Until then, the starter
    // would still show the group of the new process. One that does not ignore the request used to stay paused for good.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task What_was_paused_before_it_ran_is_found_after_its_starter_has_ended(bool ignoresRequest)
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only on Linux does the run pause programs.");
        using var program = StartTool($"start-held-up:({(ignoresRequest ? "trap '' TERM; " : "")}kill -STOP $BASHPID; exec sleep 30) & {UntilPaused}; echo id $!");
        Assert.Equal("ready", await program.ReadLineAsync());

        using var unfinished = new UnfinishedStarts();
        using var below = new Below(LinuxProcessTree.Ask(program, session: null, isAsked: false, out _, unfinished));

        var paused = await program.ReadIdAsync();
        await program.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(s_long, TestContext.Current.CancellationToken);
        Assert.True(TestProgram.IsRunning(paused));
        using var found = new Below([]);
        Assert.True(unfinished.End(found.Processes));
        Assert.Equal([paused], found.Ids);
        Assert.False(unfinished.End(found.Processes));
        if (ignoresRequest)
        {
            Assert.True(SpinWait.SpinUntil(() => LinuxProcess.Find(paused) is { State: 'S' }, s_long));
            _ = LinuxProcessTree.Kill(program, found.Processes);
        }

        await TestProgram.AssertEndedAsync(paused);
    }

    // The first pause came from the run, as far as it can tell. The second one is the program's own affair.
    [Fact]
    public async Task What_pauses_itself_after_it_went_on_is_left_alone()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only on Linux does the run pause programs.");
        using var program = StartTool("start-held-up:(trap '' TERM; kill -STOP $BASHPID; echo went on; kill -STOP $BASHPID) & " + UntilPaused + "; echo id $!; wait");
        Assert.Equal("ready", await program.ReadLineAsync());
        using var unfinished = new UnfinishedStarts();
        using var below = new Below(LinuxProcessTree.Ask(program, session: null, isAsked: false, out _, unfinished));
        var paused = await program.ReadIdAsync();
        using var found = new Below([]);

        Assert.True(unfinished.End(found.Processes));
        Assert.Equal("went on", await program.ReadLineAsync());
        Assert.True(SpinWait.SpinUntil(() => LinuxProcess.Find(paused) is { State: 'T' }, s_long));

        Assert.False(unfinished.End(found.Processes));
        Assert.Equal([paused], found.Ids);
        _ = LinuxProcessTree.Kill(program, found.Processes);
        await TestProgram.AssertEndedAsync(program.Id, paused);
    }

    // The limit used to count only the time between two looks at the process, and not the looks, which take far longer. One second
    // was then more than a minute.
    [Fact]
    public async Task What_is_held_up_while_it_holds_back_signals_goes_on_no_longer_than_the_limit()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only on Linux does the run pause programs.");
        using var program = StartTool("start-held-up:true");
        Assert.Equal("ready", await program.ReadLineAsync());
        var watch = Stopwatch.StartNew();

        using var below = new Below(LinuxProcessTree.Ask(program, session: null, isAsked: false, holdLimit: TimeSpan.FromSeconds(1), out _));

        Assert.InRange(watch.Elapsed, TimeSpan.FromSeconds(1), s_long);
        Assert.Contains("clean", await ReadToEndAsync(program));
    }

    // On a busy machine, the new process may not get a processor in the time that it can go on. The run then kills it. The test
    // program used to wait forever for it to open a pipe. Here the new process gets no time at all.
    [Fact]
    public async Task What_was_killed_before_it_ran_does_not_hold_up_its_starter()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only on Linux does the run pause programs.");
        using var program = StartTool("start-held-up:echo went on");
        Assert.Equal("ready", await program.ReadLineAsync());

        using var below = new Below(LinuxProcessTree.Ask(program, session: null, isAsked: false, holdLimit: TimeSpan.Zero, out _));

        Assert.Equal(["went on", "clean"], await ReadToEndAsync(program));
        await TestProgram.AssertEndedAsync([program.Id, .. below.Ids]);
    }

    // In the second case, the program has ended, and what it left behind has its output open.
    [Theory]
    [InlineData("id", "wait")]
    [InlineData("start-and-exit:0", "id", "wait")]
    public async Task A_program_that_is_paused_fails_the_test_that_waits_for_it(params string[] steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux shows what a process does.");
        const int StopSignal = 19;
        using var program = StartTool(steps);
        var id = await program.ReadIdAsync();
        try
        {
            if (id != program.Id)
            {
                await program.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(s_long, TestContext.Current.CancellationToken);
            }

            Assert.True(UnixSignal.Send(id, StopSignal));
            Assert.True(SpinWait.SpinUntil(() => LinuxProcess.GetStopProgress(id) is StopProgress.AtRest, s_long));

            var failure = await Assert.ThrowsAsync<Xunit.Sdk.FailException>(() => program.ReadLineAsync(limit: s_short));

            Assert.Contains($"Process {id}: T in ", failure.Message, StringComparison.Ordinal);
            await TestProgram.AssertEndedAsync(id);
        }
        finally
        {
            // A paused program never ends by itself. The read kills it only when its time is up, and not if the test is canceled.
            if (TestProgram.IsRunning(id))
            {
                _ = UnixSignal.Send(id, UnixSignal.Kill);
            }
        }
    }

    // A new process is a copy of the shell until it runs its program. The function of the shell for the request used to take it
    // there, and the program never got it. This copy has stopped just before it runs its program, so that the request always
    // comes in between.
    [Fact]
    public async Task What_is_about_to_run_its_program_is_asked_after_that()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux shows whether a process has run a program.");
        const string Copy = "(trap : TERM; kill -STOP $BASHPID; exec sleep 30) & ";

        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => RunUntilReadyAsync(
            new ProcessCommand("bash", ["-c", "trap 'echo asked' TERM; " + Copy + UntilPaused + "; echo ready; wait $!; wait $!; echo done"]), s_long));

        // The shell also says that the request ended its "sleep", at any time.
        Assert.Equal(["ready", "asked", "done"], Lines(exception.Result).Where(line => line is "ready" or "asked" or "done"));
        Assert.Equal(0, exception.Result.ExitCode);
    }

    // These copies of a shell run commands of their own. A second request could end what they start to clean up.
    [Theory]
    [InlineData("(trap 'echo asked; exec sh -c \"sleep 0.3; echo clean\"' TERM; echo ready; " + Loop + ") & wait")]
    [InlineData("trap : TERM; (trap 'echo asked; exec sh -c \"sleep 0.3; echo clean\"' TERM; echo ready; " + Loop + ") & wait $!; wait $!")]
    [InlineData("trap : TERM; (trap 'asked=1; echo asked' TERM; echo ready; " + UntilAsked + "; exec sh -c 'sleep 0.3; echo clean') & wait $!; wait $!")]
    [InlineData("trap : TERM; (trap 'asked=1; echo asked' TERM; echo ready; " + UntilAsked + "; sleep 0.2; exec sh -c 'sleep 0.3; echo clean') & wait $!; wait $!")]
    [InlineData("trap : TERM; (trap 'asked=1; echo asked' TERM; echo ready; " + UntilAsked + "; sleep 0.3; echo clean) & wait $!; wait $!")]
    public async Task A_copy_that_cleans_up_is_asked_once(string script)
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux shows whether a process has run a program.");

        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => RunUntilReadyAsync(new ProcessCommand("/bin/sh", ["-c", script]), s_long));

        // The shell also says that the request ended its "sleep", at any time.
        Assert.Equal(["ready", "asked", "clean"], Lines(exception.Result).Where(line => line is "ready" or "asked" or "clean"));
    }

    // The shell ends at once, and each job is then in a process group without a parent in the session. If a job is still paused
    // at that time, Linux sends it SIGHUP, which ends most programs. With many jobs, one of them would be.
    [Fact]
    public async Task What_the_program_started_gets_no_signal_but_the_request()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only on Linux does the run pause programs.");
        const string Job = "trap 'echo hung up' HUP; trap 'exit 0' TERM; echo started; " + Loop;
        const string Shell = "set -m; for job in $(seq 40); do sh -c \"$0\" & done; wait";
        var started = 0;
        using var cancellation = new CancellationTokenSource();

        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => s_runner.RunAsync(
            new ProcessCommand("bash", ["-c", Shell, Job])
            {
                GracePeriod = s_long,
                OnLine = line =>
                {
                    if (line.Content is "started" && Interlocked.Increment(ref started) is 40)
                    {
                        cancellation.Cancel();
                    }
                },
            },
            cancellation.Token).InTime());

        // The shells also say that the request ended their "sleep".
        Assert.DoesNotContain("hung up", Lines(exception.Result));
        Assert.False(exception.Result.IsStopIncomplete);
    }

    // Linux also supports the calls that the runner uses on macOS.
    [Fact]
    public async Task What_macOS_runs_asks_each_group_in_the_session_once()
    {
        SkipOnWindows();
        using var leader = Process.Start(new ProcessStartInfo("bash", ["-c", "set -m; \"$0\" clean-up:100 & wait", TestProgram.FullPath])
        {
            StartDetached = true,
            RedirectStandardOutput = true,
        })!;
        Assert.Equal("ready", await leader.ReadLineAsync());
        var session = new UnixSession(leader.Id);

        Assert.True(UnixSession.IsRunning(leader.Id, isLinux: false));
        Assert.True(session.Ask(hasProgramEnded: false, isLinux: false));

        // The shell in between has no way to clean up, so it ends with the signal.
        Assert.Equal(["asked by SIGTERM", "clean"], await ReadToEndAsync(leader));
        Assert.Equal(128 + Terminate, leader.ExitCode);
        Assert.False(UnixSession.IsRunning(leader.Id, isLinux: false));
    }

    [Fact]
    public async Task What_a_program_that_had_succeeded_left_behind_can_clean_up_too()
    {
        SkipOnWindows();

        var result = await RunUntilReadyAsync(TestProgram.Command("start-and-exit:0", "sleep:500", "clean-up:300"), s_long);

        Assert.Equal(["ready", "asked by SIGTERM", "clean"], Lines(result));
        Assert.Equal(0, result.ExitCode);
        Assert.True(result.IsOutputIncomplete);
        Assert.False(result.IsStopIncomplete);
    }

    [Fact]
    public async Task A_program_that_does_not_end_is_killed_after_its_time()
    {
        SkipOnWindows();
        var watch = Stopwatch.StartNew();

        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => RunUntilReadyAsync(
            new ProcessCommand("/bin/sh", ["-c", "trap 'echo asked' TERM; echo id $$; echo ready; " + Loop]), s_short));

        Assert.True(watch.Elapsed >= s_short);
        Assert.Contains("asked", Lines(exception.Result));
        Assert.Equal(128 + UnixSignal.Kill, exception.Result.ExitCode);
        Assert.False(exception.Result.IsStopIncomplete);
        await TestProgram.AssertEndedAsync(TestProgram.Ids(exception.Result));
    }

    // The program ends at once, and what is below it has a session of its own. So only what the run saw before it asked shows
    // that the two belong together.
    [Fact]
    public async Task What_moved_to_another_session_is_killed_even_if_the_program_ends_first()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux is sure to have setsid.");
        const string Stubborn = "trap '' TERM; echo id $$; echo ready; " + Loop;

        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => RunUntilReadyAsync(
            new ProcessCommand("/bin/sh", ["-c", "setsid sh -c \"$0\" & wait", Stubborn]), s_short));

        Assert.Equal(128 + Terminate, exception.Result.ExitCode);
        Assert.False(exception.Result.IsStopIncomplete);
        await TestProgram.AssertEndedAsync(TestProgram.Ids(exception.Result));
    }

    [Fact]
    public async Task Without_a_grace_period_a_program_is_killed_at_once()
    {
        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => RunUntilReadyAsync(TestProgram.Command("clean-up:0"), TimeSpan.Zero));

        Assert.Equal(["ready"], Lines(exception.Result));
        Assert.Equal(OperatingSystem.IsWindows() ? -1 : 128 + UnixSignal.Kill, exception.Result.ExitCode);
    }

    // The terminal has asked the program already. A second signal ends many programs before they have cleaned up.
    [Fact]
    public async Task Ctrl_C_lets_a_program_in_the_terminal_clean_up_and_asks_it_once()
    {
        // The tool must notice the Ctrl+C before the program has cleaned up and ended with 0. Otherwise the run succeeds, and is
        // not canceled. On a busy computer that can take a second.
        using var tool = StartTool("stop-in-terminal:20000", "press-and-clean-up:3000");

        Assert.Equal(["ready", "asked by SIGINT", "clean", "canceled, exit code 0, complete"], await ReadToEndAsync(tool));
    }

    [Fact]
    public async Task A_program_in_the_terminal_that_got_no_Ctrl_C_is_asked()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux shows what is below a program.");
        using var tool = StartTool("stop-in-terminal:20000", "clean-up:300");
        Assert.Equal("ready", await tool.ReadLineAsync());

        Assert.True(UnixSignal.Send(tool.Id, Terminate));

        Assert.Equal(["asked by SIGTERM", "clean", "canceled, exit code 0, complete"], await ReadToEndAsync(tool));
    }

    // As a shell does with the Ctrl+C that ends what it runs.
    [Fact]
    public async Task A_program_that_went_on_after_Ctrl_C_is_asked_when_the_run_has_to_stop_it()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux shows what is below a program.");
        const string Shell = "trap 'echo interrupted' INT; trap 'echo asked; exit 0' TERM; kill -INT 0; ";
        using var tool = StartTool("time-out-in-terminal:1000", $"shell:{Shell}{Loop}");

        Assert.Equal(["interrupted", "asked", "timed out, exit code 143"], await ReadToEndAsync(tool));
    }

    [Fact]
    public async Task What_a_program_in_the_terminal_leaves_behind_is_killed()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux shows what is below a program.");
        using var tool = StartTool("stop-in-terminal:300", "shell:trap '' TERM; echo id $$; " + Loop);
        var shell = await tool.ReadIdAsync();

        Assert.True(UnixSignal.Send(tool.Id, Terminate));

        Assert.Equal(["canceled, exit code 143, complete"], await ReadToEndAsync(tool));
        await TestProgram.AssertEndedAsync(shell);
    }

    /// <summary>The scripts of a program whose parent has ended, a shell below it in a group of its own, and one below that.</summary>
    private static Dictionary<string, string?> LinkedGroups() => new()
    {
        ["TOOL"] = TestProgram.FullPath,
        ["FIRST"] = "export GROUP=$(cut -d ' ' -f 5 /proc/$$/stat); (bash -c \"$SECOND\" &); exec sleep 30",
        ["SECOND"] = "trap 'sleep 0.2; echo first is clean; exit' TERM; echo id $$; set -m; for i in $(seq 40); do sleep 30 & done; sh -c \"$THIRD\" & wait",
        ["THIRD"] = "echo id $$; \"$TOOL\" id join-group:$GROUP clean-up:200 & wait",
    };

    private static void SkipOnWindows() => Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no signal that asks a program to end.");

    private static string[] Lines(ProcessResult result) => [.. Assert.IsType<ProcessTextResult>(result).Lines.Select(line => line.Content)];

    /// <summary>Runs a program, and cancels the run when a line says that the program is ready.</summary>
    private static async Task<ProcessTextResult> RunUntilReadyAsync(ProcessCommand command, TimeSpan gracePeriod)
    {
        using var cancellation = new CancellationTokenSource();
        return await s_runner.RunAsync(
            new ProcessCommand(command.Program, command.Arguments)
            {
                Environment = command.Environment,
                GracePeriod = gracePeriod,
                OnLine = line =>
                {
                    if (line.Content is "ready")
                    {
                        cancellation.Cancel();
                    }
                },
            },
            cancellation.Token).InTime();
    }

    /// <summary>Runs the test program, which is held up while it starts something, and then runs a script.</summary>
    private static ProcessCommand StartHeldUp(string script, bool hasOwnSession) => hasOwnSession
        ? new ProcessCommand("/bin/sh", ["-c", "setsid \"$0\" \"$1\" & wait", TestProgram.FullPath, $"start-held-up:{script}"])
        : TestProgram.Command($"start-held-up:{script}");

    /// <summary>Starts the test program as a tool that has a terminal, or at least its Ctrl+C, to itself.</summary>
    private static Process StartTool(params string[] steps)
    {
        var start = new ProcessStartInfo(TestProgram.FullPath, steps) { RedirectStandardOutput = true, CreateNoWindow = true };
        if (!OperatingSystem.IsWindows())
        {
            start.StartDetached = true;
        }

        return Process.Start(start)!;
    }

    private static async Task<string[]> ReadToEndAsync(Process tool)
    {
        try
        {
            var text = await tool.ReadRestAsync();
            return text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        }
        finally
        {
            // Does nothing if it has ended.
            tool.Kill(entireProcessTree: true);
        }
    }

    /// <summary>What a request found below a program.</summary>
    private sealed class Below(List<(int Id, SafeFileHandle Handle)>? found) : IDisposable
    {
        public List<(int Id, SafeFileHandle Handle)> Processes { get; } = found ?? throw new ArgumentException("Not all of it was found.", nameof(found));

        public IEnumerable<int> Ids => Processes.Select(process => process.Id);

        public void Dispose() => Processes.ForEach(process => process.Handle.Dispose());
    }
}
