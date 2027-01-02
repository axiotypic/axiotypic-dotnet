// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Axiotypic.Processes.Tests;

/// <summary>How a run ends: by itself or by the caller.</summary>
[Trait("Tier", "Functional")]
public sealed class ProcessEndingTests
{
    // A stop took up to 0.9 seconds with 48 other programs busy on four cores. A caller that never returns uses all of it.
    private static readonly TimeSpan s_longStop = TimeSpan.FromSeconds(5);
    private static readonly ProcessRunner s_runner = new();

    [Fact]
    public async Task A_nonzero_exit_code_is_a_result()
    {
        var result = await RunAsync(TestProgram.Command("out:partial", "error:It broke.", "exit:3"));

        Assert.Equal(3, result.ExitCode);
        Assert.Equal("partial", result.StandardOutput);
    }

    [Fact]
    public async Task A_failure_names_the_program_and_never_its_arguments()
    {
        var result = await RunAsync(TestProgram.Command("error:It broke.", "exit:3", "s3cret"));
        var bytes = await s_runner.RunForBytesAsync(TestProgram.Command("error-bytes:4F6F7073", "exit:4", "s3cret"), TestContext.Current.CancellationToken).InTime();

        var failure = Assert.Throws<ProcessFailedException>(result.EnsureSuccess);

        Assert.Equal($"{TestProgram.FullPath} failed with exit code 3: It broke.", failure.Message);
        Assert.Same(result, failure.Result);
        Assert.Equal($"{TestProgram.FullPath} failed with exit code 4: Oops", Assert.Throws<ProcessFailedException>(bytes.EnsureSuccess).Message);
        Assert.Equal("git failed with exit code 1.", new ProcessFailedException(new ProcessResult("git", 1)).Message);
        Assert.DoesNotContain("s3cret", failure.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bytes_that_are_not_text_do_not_hide_a_failure()
    {
        var strict = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        var result = await s_runner.RunForBytesAsync(new ProcessCommand(TestProgram.FullPath, ["error-bytes:4FFF6B", "exit:4"]) { Encoding = strict }, TestContext.Current.CancellationToken).InTime();

        var failure = Assert.Throws<ProcessFailedException>(result.EnsureSuccess);
        Assert.Equal($"{TestProgram.FullPath} failed with exit code 4: O\uFFFDk", failure.Message);
        Assert.Equal([0x4F, 0xFF, 0x6B], Assert.IsType<ProcessBytesResult>(failure.Result).StandardError.ToArray());
    }

    // The second and third leave a program running whose own starter has ended, so nothing links it to the run but its job
    // or its session.
    [Theory]
    [InlineData("start-and-wait", "id", "out:ready", "wait")]
    [InlineData("start-and-wait", "start-and-exit:0", "id", "sleep:500", "out:ready", "wait")]
    [InlineData("start-and-exit:7", "start-and-exit:0", "id", "sleep:500", "out:ready", "wait")]
    public async Task A_cancellation_stops_everything_that_the_program_started(params string[] steps)
    {
        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => RunUntilReadyAsync(["id", .. steps]));

        var ids = TestProgram.Ids(exception.Result);
        Assert.Equal(2, ids.Count);
        await TestProgram.AssertEndedAsync(ids);
        Assert.False(exception.Result.IsStopIncomplete);
        Assert.False(exception.Result.IsOutputIncomplete);
        Assert.True(exception.CancellationToken.IsCancellationRequested);
        Assert.Equal($"The run of {TestProgram.FullPath} was canceled, and was stopped.", exception.Message);
    }

    [Fact]
    public async Task A_run_in_the_terminal_stops_what_the_program_started()
    {
        using var directory = new TestDirectory();
        using var cancellation = new CancellationTokenSource();
        var step = $"id-in:{directory.FullName}";

        var run = s_runner.RunInTerminalAsync(TestProgram.Command(step, "start-and-wait", step, "wait"), cancellation.Token);
        var watch = Stopwatch.StartNew();
        while (Directory.GetFiles(directory.FullName).Length < 2)
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), "The programs did not start.");
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        await cancellation.CancelAsync();
        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => run.InTime());

        Assert.False(exception.Result.IsStopIncomplete);
        // Nothing was captured, so nothing is missing.
        exception.Result.EnsureCompleteOutput();
        await TestProgram.AssertEndedAsync(Directory.GetFiles(directory.FullName).Select(file => int.Parse(Path.GetFileName(file), CultureInfo.InvariantCulture)));
    }

    // Windows shows the exit code before it has taken back the memory. The libraries of the program are open until then.
    [Fact]
    public async Task A_run_waits_until_the_program_has_ended()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows shows the exit code before the program has ended.");
        SafeProcessHandle? program = null;

        // The run cannot return before the line is dealt with, so the number still belongs to the program.
        var result = await RunAsync(new ProcessCommand(TestProgram.FullPath, ["id", "fill:1024"])
        {
            OnLine = line => program = SafeProcessHandle.Open(TestProgram.Id(line.Content)),
        });

        using (program)
        {
            Assert.True(program!.TryWaitForExit(TimeSpan.Zero, out _));
        }

        Assert.Equal(0, result.ExitCode);
    }

    // Windows takes a while to end a program that has a lot of memory, and closes its files in that time.
    [Fact]
    public async Task A_stop_waits_until_what_the_program_started_has_closed_its_files()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to delete an open file.");
        using var directory = new TestDirectory();
        using var cancellation = new CancellationTokenSource();

        var run = s_runner.RunInTerminalAsync(TestProgram.Command("start-and-wait", "fill:1024", $"hold-in:{directory.FullName}", "wait"), cancellation.Token);
        var file = await WaitForFileAsync(directory);
        using var child = SafeProcessHandle.Open(int.Parse(Path.GetFileName(file), CultureInfo.InvariantCulture));
        await cancellation.CancelAsync();
        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => run.InTime());

        Assert.True(child.TryWaitForExit(TimeSpan.Zero, out _));
        File.Delete(file);
        Assert.False(exception.Result.IsStopIncomplete);
    }

    // A program can use jobs too. Once its own job is killed, the job that it is in no longer lists what was in there.
    [Fact]
    [SupportedOSPlatform("windows")]
    public async Task A_stop_waits_for_what_the_program_was_stopping_itself()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows has jobs.");
        using var directory = new TestDirectory();
        var process = Process.Start(new ProcessStartInfo(TestProgram.FullPath, ["start-and-wait", "fill:1024", $"hold-in:{directory.FullName}", "wait"]) { StartSuspended = true })!;
        using var program = new RunningProgram(process, WindowsJob.TryCreate(process.SafeHandle), session: null);
        using var inner = WindowsJob.TryCreate(process.SafeHandle);
        process.SafeHandle.Resume();
        var file = await WaitForFileAsync(directory);
        using var child = SafeProcessHandle.Open(int.Parse(Path.GetFileName(file), CultureInfo.InvariantCulture));

        _ = inner!.Kill();
        _ = program.Kill();
        var isStopped = await program.HasStoppedAsync(TestContext.Current.CancellationToken).InTime();

        Assert.True(child.TryWaitForExit(TimeSpan.Zero, out _));
        File.Delete(file);
        Assert.True(isStopped);
    }

    // Another user's program, for example. The run also has a handle to the first of the two, which keeps its number in use.
    [Fact]
    public async Task A_stop_waits_for_what_it_may_not_open()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows has jobs.");
        using var directory = new TestDirectory();

        var result = await RunAsync(TestProgram.Command($"stop-denied:{directory.FullName}"));

        Assert.Equal("denied\ncomplete, ended", result.StandardOutput);
        // It could delete the file.
        Assert.Equal("", result.StandardError);
        Assert.Equal(0, result.ExitCode);
    }

    [Fact]
    public async Task A_program_that_had_succeeded_is_not_canceled()
    {
        // Windows shows the exit code a little before the program has ended, which one run alone can miss.
        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => CancelAfterSuccessAsync()));
    }

    private static async Task CancelAfterSuccessAsync()
    {
        using var cancellation = new CancellationTokenSource();

        // It has ended by the time its first line is dealt with, but its output has not been read to the end.
        var result = await s_runner.RunAsync(
            new ProcessCommand(TestProgram.FullPath, ["id", "out:done", "error:warning"])
            {
                OnLine = line =>
                {
                    if (line.Content.StartsWith("id ", StringComparison.Ordinal))
                    {
                        TestProgram.WaitUntilEnded(line.Content);
                        cancellation.Cancel();
                    }
                },
            },
            cancellation.Token).InTime();

        Assert.True(cancellation.IsCancellationRequested);
        Assert.Equal(0, result.ExitCode);
        Assert.EndsWith("\ndone", result.StandardOutput, StringComparison.Ordinal);
        Assert.Equal("warning", result.StandardError);
        Assert.False(result.IsOutputIncomplete);
        result.EnsureCompleteOutput();
    }

    [Fact]
    public async Task A_success_says_when_the_caller_was_too_slow_to_get_all_of_the_output()
    {
        using var cancellation = new CancellationTokenSource();
        using var release = new ManualResetEventSlim();

        var result = await s_runner.RunAsync(
            new ProcessCommand(TestProgram.FullPath, ["id", "out:second"])
            {
                StopTimeout = s_longStop,
                OnLine = line =>
                {
                    TestProgram.WaitUntilEnded(line.Content);
                    cancellation.Cancel();
                    release.Wait(TimeSpan.FromMinutes(1));
                },
            },
            cancellation.Token).InTime();
        release.Set();

        Assert.Equal(0, result.ExitCode);
        Assert.Single(result.Lines);
        Assert.True(result.IsOutputIncomplete);
        Assert.False(result.IsStopIncomplete);
        result.EnsureSuccess();
        Assert.Same(result, Assert.Throws<ProcessOutputIncompleteException>(result.EnsureCompleteOutput).Result);
    }

    // The system can give the number of a program that has ended to another one, while the run waits for what it left behind.
    [Fact]
    public async Task A_program_that_later_gets_the_same_number_is_not_stopped()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "A job has no number.");
        using var other = Process.Start(new ProcessStartInfo(TestProgram.FullPath, ["wait"]) { StartDetached = true })!;
        var session = new UnixSession(other.Id);

        var hadAny = session.Kill(hasProgramEnded: true);

        Assert.False(hadAny);
        // The system can give the number away after the first look at it, too.
        Assert.False(session.KillMembers(hasProgramEnded: true, OperatingSystem.IsLinux()));
        Assert.False(session.KillMembers(hasProgramEnded: true, isLinux: false));
        Assert.False(session.HasOther(hasProgramEnded: true, isLinux: false));
        Assert.True(TestProgram.IsRunning(other.Id));
        _ = session.Kill(hasProgramEnded: false);
        await TestProgram.AssertEndedAsync(other.Id);
    }

    [Fact]
    public async Task What_a_program_that_had_succeeded_left_behind_is_stopped()
    {
        var result = await RunUntilReadyAsync("start-and-exit:0", "id", "sleep:500", "out:ready", "wait");

        Assert.Equal(0, result.ExitCode);
        Assert.False(result.IsStopIncomplete);
        // It could have written more.
        Assert.True(result.IsOutputIncomplete);
        Assert.Throws<ProcessOutputIncompleteException>(result.EnsureCompleteOutput);
        await TestProgram.AssertEndedAsync(TestProgram.Ids(result));
    }

    [Fact]
    public async Task A_run_goes_on_while_something_can_still_write_to_its_output()
    {
        var result = await RunAsync(TestProgram.Command("start-and-exit:2", "sleep:500", "out:late"));

        Assert.Equal(2, result.ExitCode);
        Assert.Equal("late", result.StandardOutput);
    }

    [Fact]
    public async Task A_run_goes_on_while_a_program_that_closed_its_output_is_running()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no shell that closes its output.");

        var result = await RunAsync(new ProcessCommand("/bin/sh", ["-c", "echo last; exec >&- 2>&-; sleep 0.3; exit 4"]));

        Assert.Equal(4, result.ExitCode);
        Assert.Equal("last", result.StandardOutput);
    }

    [Fact]
    public async Task A_caller_that_never_returns_does_not_hold_up_a_cancellation()
    {
        using var cancellation = new CancellationTokenSource();
        using var release = new ManualResetEventSlim();
        var calls = 0;

        var run = s_runner.RunAsync(
            new ProcessCommand(TestProgram.FullPath, ["id", "out:second", "wait"])
            {
                StopTimeout = s_longStop,
                OnLine = _ =>
                {
                    calls++;
                    cancellation.Cancel();
                    release.Wait(TimeSpan.FromMinutes(1));
                },
            },
            cancellation.Token);
        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => run.InTime());
        release.Set();

        // It says that everything ended, because the caller is what the run waited for.
        Assert.False(exception.Result.IsStopIncomplete);
        await TestProgram.AssertEndedAsync(TestProgram.Ids(exception.Result));
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.Equal(1, calls);
    }

    // With job control on, a shell gives each job a process group of its own in the same session.
    [Fact]
    public async Task A_cancellation_stops_what_moved_to_another_group()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows stops a job, which has no groups.");
        using var cancellation = new CancellationTokenSource();
        string[] arguments = ["-c", "set -m; sh -c 'sleep 1; echo id $$; exec sleep 30' & exit 3"];

        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => s_runner.RunAsync(
            new ProcessCommand("bash", arguments) { OnLine = _ => cancellation.Cancel() }, cancellation.Token).InTime());

        await TestProgram.AssertEndedAsync(Assert.Single(TestProgram.Ids(exception.Result)));
        Assert.False(exception.Result.IsStopIncomplete);
        Assert.Equal(3, exception.Result.ExitCode);
    }

    [Theory]
    // The shell has ended, and only a look through /proc finds what it left in a process group of its own.
    [InlineData("set -m; sh -c 'sleep 1; echo id $$; exec sleep 30' & exit 3", "exit code 3, complete")]
    // The shell is running, and the look through its process tree fails. So the run cannot know that this was all.
    [InlineData("set -m; sleep 30 & echo id $!; wait", "exit code 137, incomplete")]
    // The same, in the terminal.
    [InlineData("", "exit code 137, incomplete")]
    public async Task A_stop_that_cannot_open_a_file_stops_what_the_program_started(string script, string expected)
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux shows processes as files.");

        var result = await RunAsync(new ProcessCommand("/bin/sh", ["-c", "ulimit -n 200; exec \"$0\" \"$1\"", TestProgram.FullPath, $"stop-with-no-files:{script}"]));

        Assert.Equal(expected, result.Lines[^1].Content);
        await TestProgram.AssertEndedAsync(TestProgram.Ids(result));
    }

    // Linux also supports the calls that the runner uses on macOS.
    [Fact]
    public async Task What_macOS_runs_stops_each_group_in_the_session()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no sessions of this kind.");
        using var leader = Process.Start(new ProcessStartInfo("bash", ["-c", "set -m; sleep 30 & echo $!; wait"]) { StartDetached = true, RedirectStandardOutput = true })!;
        var other = int.Parse((await leader.ReadLineInTimeAsync())!, CultureInfo.InvariantCulture);
        Assert.True(TestProgram.IsRunning(other));

        var session = new UnixSession(leader.Id);
        var hasOther = session.HasOther(hasProgramEnded: false, isLinux: false);
        var hadAny = session.KillMembers(hasProgramEnded: false, isLinux: false);

        Assert.True(hasOther);
        Assert.True(hadAny);
        await TestProgram.AssertEndedAsync(leader.Id, other);
    }

    [Fact]
    public async Task A_stop_without_a_job_is_never_complete_on_Windows()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows has jobs.");
        using var program = new RunningProgram(Process.Start(new ProcessStartInfo(TestProgram.FullPath, ["wait"]))!, job: null, session: null);
        var id = program.Process.Id;

        var (isInReach, _) = program.Kill();

        Assert.False(isInReach);
        await TestProgram.AssertEndedAsync(id);
    }

    // Each program has a session of its own, so only its starter links it to the run. If one were left, it would hold the
    // output.
    [Fact]
    public async Task A_cancellation_stops_what_is_started_during_the_stop()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux is sure to have setsid.");
        using var cancellation = new CancellationTokenSource();
        const string Starter = "i=0; while [ $i -lt 500 ]; do setsid sleep 30 & i=$((i + 1)); done; wait";
        string[] arguments = ["-c", "for i in 1 2 3 4; do sh -c \"$0\" & done; sleep 0.02; echo ready; wait", Starter];

        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => s_runner.RunAsync(
            new ProcessCommand("/bin/sh", arguments) { StopTimeout = TimeSpan.FromSeconds(20), OnLine = _ => cancellation.Cancel() }, cancellation.Token).InTime());

        Assert.False(exception.Result.IsStopIncomplete);
    }

    // A disk can hold up a process while it starts another, which then first shows up after the last look at the tree. The
    // system passes a signal on to that one, but only a signal for the whole group. No test can hold a process there, so the
    // next two use one whose starter has ended. The tree does not show that either, and only such a signal reaches it.
    [Fact]
    public async Task What_the_tree_does_not_show_starts_nothing_during_the_stop()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux is sure to have setsid.");
        using var directory = new TestDirectory();
        var (go, late) = (Path.Combine(directory.FullName, "go"), Path.Combine(directory.FullName, "late"));
        const string Hidden = "echo $$; until [ -e \"$0\" ]; do sleep 0.01; done; setsid sleep 30 & echo $! > \"$1\"";
        using var program = Process.Start(new ProcessStartInfo("/bin/sh", ["-c", "sh -c 'sh -c \"$0\" \"$1\" \"$2\" &' \"$0\" \"$1\" \"$2\"; exec sleep 30", Hidden, go, late])
        {
            StartDetached = true,
            RedirectStandardOutput = true,
        })!;
        var hidden = int.Parse((await program.ReadLineInTimeAsync())!, CultureInfo.InvariantCulture);

        var isInReach = LinuxProcessTree.Kill(program, [], Progress, limit: TimeSpan.FromSeconds(20));

        Assert.True(isInReach);
        await TestProgram.AssertEndedAsync(program.Id, hidden);
        Assert.False(File.Exists(late), "It started a program that nothing links to the run.");

        // The stop takes long enough for the hidden one to go on, if it can.
        StopProgress Progress(int id)
        {
            if (!File.Exists(go))
            {
                File.Create(go).Dispose();
                _ = SpinWait.SpinUntil(() => File.Exists(late), TimeSpan.FromMilliseconds(500));
            }

            return LinuxProcess.GetStopProgress(id);
        }
    }

    // It is in another session, so a signal for the program's own session does not reach it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_cancellation_reaches_what_the_tree_does_not_show_in_another_session(bool isAsked)
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux is sure to have setsid.");
        using var directory = new TestDirectory();
        using var cancellation = new CancellationTokenSource();
        var asked = Path.Combine(directory.FullName, "asked");
        const string Hidden = "trap \"echo asked > \\\"$0\\\"; exit\" TERM; echo id $$; while :; do sleep 0.05; done";
        // The run waits for this one, so the hidden one has the time to answer.
        const string Leader = "trap 'until [ -e \"$1\" ]; do sleep 0.05; done; exit' TERM; sh -c 'sh -c \"$0\" \"$1\" &' \"$0\" \"$1\"; while :; do sleep 0.05; done";

        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => s_runner.RunAsync(
            new ProcessCommand("/bin/sh", ["-c", "setsid sh -c \"$0\" \"$1\" \"$2\" & wait", Leader, Hidden, asked])
            {
                GracePeriod = isAsked ? TimeSpan.FromSeconds(10) : TimeSpan.Zero,
                StopTimeout = s_longStop,
                // Its number, so it is ready.
                OnLine = _ => cancellation.Cancel(),
            },
            cancellation.Token).InTime());

        await TestProgram.AssertEndedAsync(Assert.Single(TestProgram.Ids(exception.Result)));
        Assert.Equal(isAsked, File.Exists(asked));
        Assert.False(exception.Result.IsStopIncomplete);
    }

    [Fact]
    public void A_process_is_at_rest_once_all_of_its_threads_have_stopped()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux shows processes as files.");
        const int StopSignal = 19;
        using var process = Process.Start(new ProcessStartInfo(TestProgram.FullPath, ["wait"]))!;

        var before = LinuxProcess.GetStopProgress(process.Id);
        Assert.True(UnixSignal.Send(process.Id, StopSignal));
        var isAtRest = SpinWait.SpinUntil(() => LinuxProcess.GetStopProgress(process.Id) is StopProgress.AtRest, TimeSpan.FromSeconds(20));
        process.Kill();
        process.WaitForExitInTime();

        Assert.Equal(StopProgress.Running, before);
        Assert.True(isAtRest);
        Assert.Equal(StopProgress.AtRest, LinuxProcess.GetStopProgress(process.Id));
    }

    // One that is not at rest can start another process after the last look, which then runs on.
    [Fact]
    public async Task A_kill_waits_for_a_process_that_needs_a_processor()
    {
        using var program = StartWithTwoChildren();
        var (blocked, starved) = await ReadTwoNumbersAsync(program);
        var progress = new SlowProgress { [blocked] = (StopProgress.Blocked, Timeout.InfiniteTimeSpan), [starved] = (StopProgress.Running, TimeSpan.FromMilliseconds(500)) };

        var isInReach = LinuxProcessTree.Kill(program, [], progress.Get, limit: TimeSpan.FromSeconds(20));

        Assert.True(isInReach);
        Assert.Contains(starved, progress.AtRest);
        await TestProgram.AssertEndedAsync(program.Id, blocked, starved);
    }

    [Fact]
    public async Task The_time_to_look_at_processes_does_not_shorten_the_wait_for_one_that_is_blocked()
    {
        using var program = StartWithTwoChildren();
        var (blocked, other) = await ReadTwoNumbersAsync(program);
        var checks = 0;

        var isInReach = LinuxProcessTree.Kill(program, [], Progress, limit: TimeSpan.FromSeconds(20));

        Assert.True(isInReach);
        Assert.Equal(3, checks);
        await TestProgram.AssertEndedAsync(program.Id, blocked, other);

        StopProgress Progress(int id)
        {
            if (id != blocked || ++checks == 3)
            {
                return StopProgress.AtRest;
            }

            // One inspection lasts longer than the 200 ms allowed for waiting between inspections.
            Thread.Sleep(300);
            return StopProgress.Blocked;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_denied_inspection_reports_an_incomplete_stop_and_releases_the_tree(bool denyParent)
    {
        using var program = StartWithTwoChildren();
        var (first, second) = await ReadTwoNumbersAsync(program);
        var denied = denyParent ? program.Id : first;

        var isInReach = LinuxProcessTree.Kill(program, [], Inspect, limit: TimeSpan.FromSeconds(20));

        Assert.False(isInReach);
        await TestProgram.AssertEndedAsync(program.Id, first, second);

        StopProgress Inspect(int id) => id == denied ? throw new UnauthorizedAccessException() : LinuxProcess.GetStopProgress(id);
    }

    [Fact]
    public async Task A_kill_is_not_complete_if_a_process_never_comes_to_rest()
    {
        using var program = StartWithTwoChildren();
        var (running, other) = await ReadTwoNumbersAsync(program);
        var progress = new SlowProgress { [running] = (StopProgress.Running, Timeout.InfiniteTimeSpan) };

        var isInReach = LinuxProcessTree.Kill(program, [], progress.Get, limit: TimeSpan.FromMilliseconds(50));

        Assert.False(isInReach);
        await TestProgram.AssertEndedAsync(program.Id, running, other);
    }

    [Fact]
    public async Task A_caller_that_cancels_does_not_wait_for_the_programs_to_be_killed()
    {
        using var program = RunningProgram.Start(TestProgram.FullPath, TestProgram.Command("wait"), isCaptured: true);
        var clock = new StopClock(program.Process);

        // The caller has a thread of its own, so what runs on a thread of the pool does not hold it up.
        _ = await Task.Factory.StartNew(
            () => ProcessRunner.StopAsync(program, reading: Task.CompletedTask, readingEnd: Task.CompletedTask, gracePeriod: TimeSpan.Zero, s_longStop, clock),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default).Unwrap().InTime();

        Assert.True(clock.IsOnPoolThread);
    }

    // On macOS, to kill many programs can take tens of seconds on a busy machine.
    [Fact]
    public async Task The_time_that_a_stop_can_take_starts_once_the_program_has_been_killed()
    {
        using var program = RunningProgram.Start(TestProgram.FullPath, TestProgram.Command("wait"), isCaptured: true);
        var clock = new StopClock(program.Process);

        var (isStopped, _, _) = await ProcessRunner.StopAsync(
            program, reading: Task.CompletedTask, readingEnd: Task.CompletedTask, gracePeriod: TimeSpan.Zero, TimeSpan.FromSeconds(20), clock).InTime();

        Assert.True(clock.HadEnded);
        Assert.True(isStopped);
    }

    [Fact]
    public async Task What_could_not_be_stopped_is_reported()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux is sure to have setsid.");
        using var cancellation = new CancellationTokenSource();
        // A session of its own, and a starter that has ended. Nothing links it to the run but the output that it holds.
        string[] arguments = ["-c", "setsid sh -c 'sleep 1; echo id $$; sleep 30' & exit 3"];

        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => s_runner.RunAsync(
            new ProcessCommand("/bin/sh", arguments) { StopTimeout = TimeSpan.FromMilliseconds(300), OnLine = _ => cancellation.Cancel() }, cancellation.Token).InTime());

        using var left = Process.GetProcessById(Assert.Single(TestProgram.Ids(exception.Result)));
        left.Kill(entireProcessTree: true);
        Assert.True(exception.Result.IsStopIncomplete);
        Assert.True(exception.Result.IsOutputIncomplete);
        Assert.Equal(3, exception.Result.ExitCode);
        Assert.Equal("The run of /bin/sh was canceled. The program, or something that it started, could not be stopped and may still be running.", exception.Message);
        Assert.Throws<ProcessFailedException>(exception.Result.EnsureSuccess);
        Assert.Throws<ProcessOutputIncompleteException>(exception.Result.EnsureCompleteOutput);
    }

    [Fact]
    public async Task A_success_says_what_could_not_be_stopped()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux is sure to have setsid.");
        using var cancellation = new CancellationTokenSource();
        // As above, but the program succeeds. It writes its own number first, so that the run is canceled only after it has ended.
        string[] arguments = ["-c", "echo id $$; setsid sh -c 'echo id $$; sleep 30' & exit 0"];
        var hasEnded = false;

        var result = await s_runner.RunAsync(
            new ProcessCommand("/bin/sh", arguments)
            {
                StopTimeout = TimeSpan.FromMilliseconds(300),
                OnLine = line =>
                {
                    if (hasEnded)
                    {
                        cancellation.Cancel();
                        return;
                    }

                    TestProgram.WaitUntilEnded(line.Content);
                    hasEnded = true;
                },
            },
            cancellation.Token).InTime();

        var ids = TestProgram.Ids(result);
        Assert.Equal(2, ids.Count);
        using var left = Process.GetProcessById(ids[1]);
        left.Kill(entireProcessTree: true);
        Assert.True(result.IsStopIncomplete);
        result.EnsureSuccess();
        var incomplete = Assert.Throws<ProcessOutputIncompleteException>(result.EnsureCompleteOutput);
        Assert.Same(result, incomplete.Result);
        Assert.Equal(
            "The output of /bin/sh may be incomplete, because the run was stopped. The program, or something that it started, could not be stopped and may still be running.",
            incomplete.Message);
    }

    // The reading then waits for the caller, so it does not show that something else holds the output open.
    [Fact]
    public async Task A_caller_that_never_returns_does_not_hide_what_could_not_be_stopped()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux is sure to have setsid.");
        using var cancellation = new CancellationTokenSource();
        using var release = new ManualResetEventSlim();
        string[] arguments = ["-c", "setsid sh -c 'sleep 1; echo id $$; exec sleep 30' & exit 3"];

        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => s_runner.RunAsync(
            new ProcessCommand("/bin/sh", arguments)
            {
                StopTimeout = TimeSpan.FromMilliseconds(300),
                OnLine = _ =>
                {
                    cancellation.Cancel();
                    release.Wait(TimeSpan.FromMinutes(1));
                },
            },
            cancellation.Token).InTime());
        release.Set();

        using var left = Process.GetProcessById(Assert.Single(TestProgram.Ids(exception.Result)));
        left.Kill();
        Assert.True(exception.Result.IsStopIncomplete);
        Assert.True(exception.Result.IsOutputIncomplete);
        Assert.Equal(3, exception.Result.ExitCode);
    }

    [Fact]
    public async Task An_exception_from_the_caller_does_not_hide_what_could_not_be_stopped()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux is sure to have setsid.");
        string[] arguments = ["-c", "setsid sh -c 'sleep 1; echo id $$; echo more; sleep 30' & exit 3"];
        var expected = new InvalidDataException("From the caller.");

        var exception = await Assert.ThrowsAsync<ProcessStopException>(() => s_runner.RunAsync(
            new ProcessCommand("/bin/sh", arguments) { StopTimeout = TimeSpan.FromMilliseconds(300), OnLine = _ => throw expected },
            TestContext.Current.CancellationToken).InTime());

        using var left = Process.GetProcessById(Assert.Single(TestProgram.Ids(exception.Result)));
        left.Kill(entireProcessTree: true);
        Assert.Same(expected, exception.InnerException);
        Assert.True(exception.Result.IsStopIncomplete);
        Assert.True(exception.Result.IsOutputIncomplete);
        Assert.Equal(3, exception.Result.ExitCode);
        Assert.Single(Assert.IsType<ProcessTextResult>(exception.Result).Lines);
        Assert.Equal(
            "The run of /bin/sh had to be stopped, because an exception was thrown while its output was read. The program, or something that it started, could not be stopped and may still be running.",
            exception.Message);
    }

    [Fact]
    public async Task A_run_that_was_canceled_before_it_began_starts_nothing()
    {
        // It would otherwise say that there is no such program.
        var exception = await Assert.ThrowsAsync<OperationCanceledException>(() => s_runner.RunAsync(new ProcessCommand("axiotypic-no-such-tool"), new CancellationToken(canceled: true)));

        Assert.IsNotType<ProcessCanceledException>(exception);
    }

    [Fact]
    public async Task Runs_at_the_same_time_do_not_affect_each_other()
    {
        var canceled = RunUntilReadyAsync("out:ready", "wait");

        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(number => RunAsync(TestProgram.Command($"out:{number}", "sleep:200", $"error:{number}", $"exit:{number}"))));
        await Assert.ThrowsAsync<ProcessCanceledException>(() => canceled);

        Assert.All(results, (result, number) =>
        {
            Assert.Equal(number, result.ExitCode);
            Assert.Equal(number.ToString(CultureInfo.InvariantCulture), result.StandardOutput);
            Assert.Equal(number.ToString(CultureInfo.InvariantCulture), result.StandardError);
        });
    }

    // The terminal sends Ctrl+C to a process group.
    [Fact]
    public async Task Ctrl_C_reaches_a_program_only_when_it_writes_to_the_terminal()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux shows the group of a process in a file.");
        using var directory = new TestDirectory();
        var file = Path.Combine(directory.FullName, "group");
        // The fifth field. The name before it has no spaces here.
        var command = new ProcessCommand("sh", ["-c", "cut -d ' ' -f 5 /proc/$$/stat > \"$0\"", file]);
        var own = (await File.ReadAllTextAsync("/proc/self/stat", TestContext.Current.CancellationToken)).Split(") ")[1].Split(' ')[2];

        (await RunAsync(command)).EnsureSuccess();
        var captured = (await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken)).Trim();
        var result = await s_runner.RunInTerminalAsync(command, TestContext.Current.CancellationToken).InTime();
        result.EnsureSuccess();
        result.EnsureCompleteOutput();
        var inTerminal = (await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken)).Trim();

        Assert.NotEqual(own, captured);
        Assert.Equal(own, inTerminal);
    }

    /// <summary>Waits for the file that shows that a program is ready.</summary>
    private static async Task<string> WaitForFileAsync(TestDirectory directory)
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            if (Directory.GetFiles(directory.FullName) is [var file])
            {
                return file;
            }

            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), "The program did not start.");
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Starts a shell that writes the numbers of its two children.</summary>
    private static Process StartWithTwoChildren()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux shows processes as files.");
        return Process.Start(new ProcessStartInfo("/bin/sh", ["-c", "sleep 30 & echo $!; sleep 30 & echo $!; wait"]) { RedirectStandardOutput = true })!;
    }

    private static async Task<(int First, int Second)> ReadTwoNumbersAsync(Process program)
    {
        var first = int.Parse((await program.ReadLineInTimeAsync())!, CultureInfo.InvariantCulture);
        return (first, int.Parse((await program.ReadLineInTimeAsync())!, CultureInfo.InvariantCulture));
    }

    private static Task<ProcessTextResult> RunAsync(ProcessCommand command) => s_runner.RunAsync(command, TestContext.Current.CancellationToken).InTime();

    /// <summary>Runs a program, and cancels the run when a line says that the program is ready.</summary>
    private static async Task<ProcessTextResult> RunUntilReadyAsync(params string[] steps)
    {
        using var cancellation = new CancellationTokenSource();
        return await s_runner.RunAsync(
            new ProcessCommand(TestProgram.FullPath, steps)
            {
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

    /// <summary>
    /// Says that chosen processes take a while to come to rest, as on a busy machine, and that all others are at rest.
    /// </summary>
    private sealed class SlowProgress
    {
        private readonly Dictionary<int, (StopProgress Progress, TimeSpan Time)> _slow = [];
        private readonly Dictionary<int, Stopwatch> _asked = [];

        /// <summary>The processes that were at rest when the kill last looked at them.</summary>
        public HashSet<int> AtRest { get; } = [];

        /// <summary>What a process does until it comes to rest, and how long that takes from the first look.</summary>
        public (StopProgress Progress, TimeSpan Time) this[int id]
        {
            init => _slow[id] = value;
        }

        public StopProgress Get(int id)
        {
            _ = _asked.TryAdd(id, Stopwatch.StartNew());
            if (_slow.TryGetValue(id, out var slow) && (slow.Time == Timeout.InfiniteTimeSpan || _asked[id].Elapsed < slow.Time))
            {
                return slow.Progress;
            }

            _ = AtRest.Add(id);
            return StopProgress.AtRest;
        }
    }

    /// <summary>Notes what was so when the time that a stop can take started.</summary>
    private sealed class StopClock(Process program) : TimeProvider
    {
        public bool IsOnPoolThread { get; private set; }

        public bool HadEnded { get; private set; }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            IsOnPoolThread = Thread.CurrentThread.IsThreadPoolThread;
            // A killed program ends a moment later. One that has not been killed yet never does.
            HadEnded = program.WaitForExit(TimeSpan.FromSeconds(5));
            return base.CreateTimer(callback, state, dueTime, period);
        }
    }
}
