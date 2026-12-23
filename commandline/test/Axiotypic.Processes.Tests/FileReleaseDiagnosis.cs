// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Axiotypic.Processes.Tests;

/// <summary>Temporary. Measures when Windows lets go of the file of a program that was killed.</summary>
[Trait("Tier", "Functional")]
// Alone, because the other tests depend on time.
[CollectionDefinition(nameof(FileReleaseDiagnosis), DisableParallelization = true)]
[Collection(nameof(FileReleaseDiagnosis))]
public sealed class FileReleaseDiagnosis
{
    private static readonly ProcessRunner s_runner = new();
    private static readonly TimeSpan s_duration = TimeSpan.FromSeconds(90);

    /// <param name="Arm">What was done.</param>
    /// <param name="WasSignaled">Whether the program had really ended before the first try, if that is known.</param>
    /// <param name="Error">The error of the first try.</param>
    /// <param name="ErrorAfterSignal">The error of a second try, right after the program had really ended.</param>
    /// <param name="Milliseconds">From the first try to one that worked.</param>
    private sealed record Sample(string Arm, bool? WasSignaled, string? Error, string? ErrorAfterSignal, double Milliseconds);

    [Fact]
    public async Task Measure()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to delete an open file.");
        ThreadPool.SetMinThreads(64, 64);
        var samples = new ConcurrentBag<Sample>();
        var watch = Stopwatch.StartNew();

        // Each worker goes through every arm in turn, so that the load on the machine is the same for all of them.
        await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(async () =>
        {
            while (watch.Elapsed < s_duration)
            {
                samples.Add(Look());
                samples.Add(await EndAsync(isInTerminal: false));
                samples.Add(await EndAsync(isInTerminal: true));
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
            var failed = arm.Where(sample => sample.Error is { }).ToList();
            var times = failed.Select(sample => sample.Milliseconds).Order().DefaultIfEmpty().ToList();
            report.AppendLine(CultureInfo.InvariantCulture, $"{arm.Key}: samples {arm.Count()}, not yet ended {arm.Count(sample => sample.WasSignaled is false)}, first try failed {failed.Count} (ended {failed.Count(sample => sample.WasSignaled is true)}, not ended {failed.Count(sample => sample.WasSignaled is false)}), failed again right after the end {failed.Count(sample => sample.ErrorAfterSignal is { })}, ms median {times[times.Count / 2]:F2} max {times[^1]:F2}");
            foreach (var error in failed.GroupBy(sample => sample.Error))
            {
                report.AppendLine(CultureInfo.InvariantCulture, $"    {error.Count()} x {error.Key}");
            }
        }

        Assert.Skip(report.ToString());
    }

    /// <summary>Whether the program still has the file open when the file can first be seen, and for how long.</summary>
    private static Sample Look()
    {
        var directory = Directory.CreateTempSubdirectory("axiotypic-diagnosis-");
        using var program = Start(directory, "id-in", out var file);
        var watch = Stopwatch.StartNew();
        var first = Try(() => new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete).Dispose());
        for (var last = first; last is { };)
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), last);
            last = Try(() => new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete).Dispose());
        }

        var milliseconds = watch.Elapsed.TotalMilliseconds;
        program.Kill();
        WaitForEnd(program);
        directory.Delete(recursive: true);
        return new Sample("1 id-in, opened when first seen", WasSignaled: null, first, null, milliseconds);
    }

    /// <summary>What the failing test does, with either way to wait for the end.</summary>
    private static async Task<Sample> KillAsync(string step, bool isAsync)
    {
        var directory = Directory.CreateTempSubdirectory("axiotypic-diagnosis-");
        using var program = Start(directory, step, out var file);
        using var left = Process.GetProcessById(program.Id);
        left.Kill();
        if (isAsync)
        {
            await left.WaitForExitAsync(TestContext.Current.CancellationToken);
        }
        else
        {
            WaitForEnd(left);
        }

        var sample = Delete($"2 {step}, kill, {(isAsync ? "WaitForExitAsync" : "WaitForExit")}", program, file);
        directory.Delete(recursive: true);
        return sample;
    }

    /// <summary>What A_run_in_the_terminal_stops_what_the_program_started does.</summary>
    private static async Task<List<Sample>> StopJobAsync(string step)
    {
        var directory = Directory.CreateTempSubdirectory("axiotypic-diagnosis-");
        using var cancellation = new CancellationTokenSource();
        var argument = $"{step}:{directory.FullName}";
        var run = s_runner.RunInTerminalAsync(TestProgram.Command(argument, "start-and-wait", argument, "wait"), cancellation.Token);
        Assert.True(SpinWait.SpinUntil(() => directory.GetFiles().Length is 2, TimeSpan.FromSeconds(30)));
        // The handles are opened now, so that they still show the end of these programs later.
        var programs = directory.GetFiles().Select(file => (File: file.FullName, Process: Process.GetProcessById(int.Parse(file.Name, CultureInfo.InvariantCulture)))).ToList();
        programs.ForEach(program => _ = program.Process.SafeHandle);
        // The first to start is the one that the run knows. The job has the other.
        var ordered = programs.OrderBy(program => program.Process.StartTime).ToList();
        await cancellation.CancelAsync();
        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => run.InTime());
        Assert.False(exception.Result.IsStopIncomplete);

        var samples = new List<Sample>
        {
            Delete($"3 {step}, stopped as a job, the program's child", ordered[1].Process, ordered[1].File),
            Delete($"3 {step}, stopped as a job, the program", ordered[0].Process, ordered[0].File),
        };
        programs.ForEach(program => program.Process.Dispose());
        directory.Delete(recursive: true);
        return samples;
    }

    /// <summary>What a caller sees that deletes the working directory of a program that has ended by itself.</summary>
    private static async Task<Sample> EndAsync(bool isInTerminal)
    {
        var directory = Directory.CreateTempSubdirectory("axiotypic-diagnosis-");
        var steps = TestProgram.Command("exit:0");
        var command = new ProcessCommand(steps.Program, steps.Arguments) { WorkingDirectory = directory.FullName };
        if (isInTerminal)
        {
            await s_runner.RunInTerminalAsync(command, TestContext.Current.CancellationToken).InTime();
        }
        else
        {
            await s_runner.RunAsync(command, TestContext.Current.CancellationToken).InTime();
        }

        var watch = Stopwatch.StartNew();
        var first = Try(() => directory.Delete(recursive: true));
        for (var last = first; last is { };)
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), last);
            last = Try(() => directory.Delete(recursive: true));
        }

        return new Sample($"4 working directory, ended by itself, {(isInTerminal ? "RunInTerminalAsync" : "RunAsync")}", WasSignaled: null, first, null, watch.Elapsed.TotalMilliseconds);
    }

    /// <summary>Starts a program, and returns as soon as its file can be seen.</summary>
    private static Process Start(DirectoryInfo directory, string step, out string file)
    {
        var program = Process.Start(TestProgram.FullPath, [$"{step}:{directory.FullName}", "wait"]);
        file = Path.Combine(directory.FullName, program.Id.ToString(CultureInfo.InvariantCulture));
        var watch = Stopwatch.StartNew();
        while (!File.Exists(file))
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30));
        }

        return program;
    }

    private static Sample Delete(string arm, Process program, string file)
    {
        var hadEnded = program.WaitForExit(0);
        var watch = Stopwatch.StartNew();
        var first = Try(() => File.Delete(file));
        WaitForEnd(program);
        var second = first is null ? null : Try(() => File.Delete(file));
        for (var last = second; last is { };)
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), last);
            last = Try(() => File.Delete(file));
        }

        return new Sample(arm, hadEnded, first, second, watch.Elapsed.TotalMilliseconds);
    }

    private static void WaitForEnd(Process process) => Assert.True(process.WaitForExit(TimeSpan.FromSeconds(20)));

    private static string? Try(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{exception.GetType().Name} 0x{exception.HResult:X8}");
        }
    }
}
