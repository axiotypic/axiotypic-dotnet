// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Axiotypic.Processes.Tests;

/// <summary>Temporary. Measures when Windows lets go of the file of a program that was killed.</summary>
[Trait("Tier", "Functional")]
public sealed class FileReleaseDiagnosis
{
    private static readonly ProcessRunner s_runner = new();
    private static readonly TimeSpan s_duration = TimeSpan.FromSeconds(60);

    private sealed record Sample(string Arm, bool WasSignaled, string? FirstError, string? ErrorAfterSignal, double MillisecondsToDelete);

    [Fact]
    public async Task Measure()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to delete an open file.");
        var samples = new ConcurrentBag<Sample>();
        var watch = Stopwatch.StartNew();

        // Each worker goes through every arm in turn, so that the load on the machine is the same for all of them.
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(async () =>
        {
            while (watch.Elapsed < s_duration)
            {
                samples.Add(await VisibleAsync());
                samples.Add(await EndAsync(isInTerminal: false, holdsFile: false));
                samples.Add(await EndAsync(isInTerminal: false, holdsFile: true));
                samples.Add(await EndAsync(isInTerminal: true, holdsFile: false));
                samples.Add(await EndAsync(isInTerminal: true, holdsFile: true));
                foreach (var step in (string[])["id-in", "hold-in"])
                {
                    samples.Add(await KillAsync(step, isAsync: true));
                    samples.Add(await KillAsync(step, isAsync: false));
                    foreach (var sample in await StopJobAsync(step))
                    {
                        samples.Add(sample);
                    }
                }
            }
        })));

        var report = new StringBuilder("FILE RELEASE").AppendLine();
        foreach (var arm in samples.GroupBy(sample => sample.Arm).OrderBy(arm => arm.Key, StringComparer.Ordinal))
        {
            var failed = arm.Where(sample => sample.FirstError is { }).ToList();
            report.AppendLine(CultureInfo.InvariantCulture, $"{arm.Key}: samples {arm.Count()}, not signaled {arm.Count(sample => !sample.WasSignaled)}, first try failed {failed.Count}, of these signaled before the try {failed.Count(sample => sample.WasSignaled)}, still failed right after the signal {failed.Count(sample => sample.ErrorAfterSignal is { })}, longest wait {failed.Select(sample => sample.MillisecondsToDelete).DefaultIfEmpty().Max():F1} ms");
            foreach (var error in failed.GroupBy(sample => sample.FirstError))
            {
                report.AppendLine(CultureInfo.InvariantCulture, $"    {error.Count()} x {error.Key}");
            }
        }

        Assert.Skip(report.ToString());
    }

    /// <summary>Whether the program still has the file open when the file can first be seen. Nothing is killed before the look.</summary>
    private static async Task<Sample> VisibleAsync()
    {
        var directory = Directory.CreateTempSubdirectory("axiotypic-diagnosis-");
        var (file, left) = await LeaveBehindAsync(directory, "id-in");
        using (left)
        {
            string? error = null;
            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                error = Describe(exception);
            }

            left.Kill();
            WaitForSignal(left);
            var (_, milliseconds) = DeleteInTheEnd(file);
            directory.Delete(recursive: true);
            return new Sample("1 id-in, opened when first seen", WasSignaled: false, error, null, milliseconds);
        }
    }

    /// <summary>What the failing test does, with either way to wait for the end.</summary>
    private static async Task<Sample> KillAsync(string step, bool isAsync)
    {
        var directory = Directory.CreateTempSubdirectory("axiotypic-diagnosis-");
        var (file, left) = await LeaveBehindAsync(directory, step);
        using (left)
        {
            left.Kill();
            if (isAsync)
            {
                await left.WaitForExitAsync(TestContext.Current.CancellationToken);
            }
            else
            {
                WaitForSignal(left);
            }

            var wasSignaled = HasSignal(left);
            var first = TryDelete(file);
            WaitForSignal(left);
            var (second, milliseconds) = first is null ? (null, 0) : DeleteInTheEnd(file);
            directory.Delete(recursive: true);
            return new Sample($"2 {step}, kill, {(isAsync ? "WaitForExitAsync" : "WaitForExit")}", wasSignaled, first, second, milliseconds);
        }
    }

    /// <summary>What A_run_in_the_terminal_stops_what_the_program_started does.</summary>
    private static async Task<List<Sample>> StopJobAsync(string step)
    {
        var directory = Directory.CreateTempSubdirectory("axiotypic-diagnosis-");
        using var cancellation = new CancellationTokenSource();
        var argument = $"{step}:{directory.FullName}";
        var run = s_runner.RunInTerminalAsync(TestProgram.Command(argument, "start-and-wait", argument, "wait"), cancellation.Token);
        Assert.True(SpinWait.SpinUntil(() => directory.GetFiles().Length is 2, TimeSpan.FromSeconds(30)));
        await cancellation.CancelAsync();
        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => run.InTime());
        var samples = new List<Sample>();
        foreach (var file in directory.GetFiles())
        {
            var first = TryDelete(file.FullName);
            var (second, milliseconds) = first is null ? (null, 0) : DeleteInTheEnd(file.FullName);
            samples.Add(new Sample($"3 {step}, stopped as a job", !exception.Result.IsStopIncomplete, first, second, milliseconds));
        }

        directory.Delete(recursive: true);
        return samples;
    }

    /// <summary>What a caller sees that deletes the working directory, or a file, of a program that has ended by itself.</summary>
    private static async Task<Sample> EndAsync(bool isInTerminal, bool holdsFile)
    {
        var directory = Directory.CreateTempSubdirectory("axiotypic-diagnosis-");
        var steps = holdsFile ? TestProgram.Command($"hold-in:{directory.FullName}", "exit:0") : TestProgram.Command("exit:0");
        var command = new ProcessCommand(steps.Program, steps.Arguments) { WorkingDirectory = holdsFile ? null : directory.FullName };
        if (isInTerminal)
        {
            await s_runner.RunInTerminalAsync(command, TestContext.Current.CancellationToken).InTime();
        }
        else
        {
            await s_runner.RunAsync(command, TestContext.Current.CancellationToken).InTime();
        }

        // The error of a directory that is a program's working directory comes from the directory, not from a file in it.
        var first = TryDelete(directory);
        var watch = Stopwatch.StartNew();
        while (directory.Exists)
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), first);
            _ = TryDelete(directory);
            directory.Refresh();
        }

        return new Sample($"4 {(holdsFile ? "hold-in" : "working directory")}, ended by itself, {(isInTerminal ? "RunInTerminalAsync" : "RunAsync")}", WasSignaled: false, first, null, watch.Elapsed.TotalMilliseconds);
    }

    private static string? TryDelete(DirectoryInfo directory)
    {
        try
        {
            directory.Delete(recursive: true);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Describe(exception);
        }
    }

    private static async Task<(string File, Process Left)> LeaveBehindAsync(DirectoryInfo directory, string step)
    {
        var steps = TestProgram.Command("start-apart-and-exit:0", $"{step}:{directory.FullName}", "wait");
        await s_runner.RunAsync(new ProcessCommand(steps.Program, steps.Arguments) { Input = new string('x', 4_000_000) }, TestContext.Current.CancellationToken).InTime();
        Assert.True(SpinWait.SpinUntil(() => Directory.GetFiles(directory.FullName).Length is 1, TimeSpan.FromSeconds(30)));
        var file = Assert.Single(Directory.GetFiles(directory.FullName));
        return (file, Process.GetProcessById(int.Parse(Path.GetFileName(file), CultureInfo.InvariantCulture)));
    }

    private static void WaitForSignal(Process process) => Assert.True(process.WaitForExit(TimeSpan.FromSeconds(20)));

    private static bool HasSignal(Process process) => process.WaitForExit(0);

    private static string? TryDelete(string file)
    {
        try
        {
            File.Delete(file);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Describe(exception);
        }
    }

    /// <summary>The error of the first try, if it failed, and how long it took until one worked.</summary>
    private static (string? FirstError, double Milliseconds) DeleteInTheEnd(string file)
    {
        var watch = Stopwatch.StartNew();
        var first = TryDelete(file);
        var last = first;
        while (last is { })
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), last);
            Thread.Sleep(1);
            last = TryDelete(file);
        }

        return (first, watch.Elapsed.TotalMilliseconds);
    }

    private static string Describe(Exception exception) => string.Create(CultureInfo.InvariantCulture, $"{exception.GetType().Name} 0x{exception.HResult:X8}");
}
