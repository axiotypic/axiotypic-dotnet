// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Axiotypic.Processes.Tests;

/// <summary>Temporary. Compares the stop from before the fix with the one after it.</summary>
[Trait("Tier", "Functional")]
[CollectionDefinition(nameof(StopDiagnosis), DisableParallelization = true)]
[Collection(nameof(StopDiagnosis))]
public sealed class StopDiagnosis
{
    private readonly ConcurrentDictionary<string, ConcurrentBag<double>> _numbers = new();

    [Fact]
    public async Task Measure()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows has jobs.");
        ThreadPool.SetMinThreads(64, 64);

        // Each worker goes through every arm in turn, so that the load on the machine is the same for all of them.
        var watch = Stopwatch.StartNew();
        await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(async () =>
        {
            while (watch.Elapsed < TimeSpan.FromSeconds(60))
            {
                foreach (var isFixed in (bool[])[false, true])
                {
                    await StopAsync("a child", isFixed, isKilledFirst: false);
                    await StopAsync("a child with 256 MB", isFixed, isKilledFirst: false, "fill:256");
                    await StopAsync("a child that had begun to end", isFixed, isKilledFirst: true);
                    await StopNestedAsync(isFixed);
                    await StormAsync(isFixed);
                }
            }
        })));

        var report = new StringBuilder("STOP DIAGNOSIS").AppendLine();
        foreach (var (name, values) in _numbers.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            var sorted = values.Order().ToList();
            report.AppendLine(CultureInfo.InvariantCulture, $"{name}: n {sorted.Count}, not 0 {sorted.Count(value => value is not 0)}, median {sorted[sorted.Count / 2]:F3}, max {sorted[^1]:F3}");
        }

        Assert.Skip(report.ToString());
    }

    private void Add(string name, double value) => _numbers.GetOrAdd(name, _ => []).Add(value);

    /// <summary>Stops a job in the old way or the new one.</summary>
    private static async Task<bool> StopAsync(RunningProgram program, bool isFixed)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        if (!isFixed)
        {
            return await program.StopAsBeforeAsync(limit.Token);
        }

        _ = program.Kill();
        return await program.HasStoppedAsync(limit.Token);
    }

    private async Task StopAsync(string scenario, bool isFixed, bool isKilledFirst, params string[] steps)
    {
        var name = $"{scenario}, {(isFixed ? "fixed" : "before")}";
        var directory = Directory.CreateTempSubdirectory("axiotypic-diagnosis-");
        using var program = RunningProgram.Start(TestProgram.FullPath, TestProgram.Command(["start-and-wait", .. steps, $"hold-in:{directory.FullName}", "wait"]), isCaptured: false);
        Assert.True(SpinWait.SpinUntil(() => directory.GetFiles().Length is 1, TimeSpan.FromSeconds(60)));
        using var child = SafeProcessHandle.Open(int.Parse(directory.GetFiles()[0].Name, CultureInfo.InvariantCulture));
        if (isKilledFirst)
        {
            child.Kill();
            var isListed = program.Lists(child.ProcessId);
            if (!child.TryWaitForExit(TimeSpan.Zero, out _))
            {
                Add($"{name}: child is not in the list, while it ends", isListed ? 0 : 1);
            }
        }

        var watch = Stopwatch.StartNew();
        var isStopped = await StopAsync(program, isFixed);
        var milliseconds = watch.Elapsed.TotalMilliseconds;
        var isSignaled = child.TryWaitForExit(TimeSpan.Zero, out _);
        var isDeleted = TryDelete(directory);
        Add($"{name}: ms to stop", milliseconds);
        Add($"{name}: reported as incomplete", isStopped ? 0 : 1);
        Add($"{name}: child had not ended", isSignaled ? 0 : 1);
        Add($"{name}: delete failed", isDeleted ? 0 : 1);
        Assert.True(child.TryWaitForExit(TimeSpan.FromSeconds(20), out _));
        Clean(directory);
    }

    /// <summary>What a job inside the job had killed just before.</summary>
    private async Task StopNestedAsync(bool isFixed)
    {
        var name = $"a job inside it was killed just before, {(isFixed ? "fixed" : "before")}";
        var directory = Directory.CreateTempSubdirectory("axiotypic-diagnosis-");
        var process = Process.Start(new ProcessStartInfo(TestProgram.FullPath, ["start-and-wait", "fill:256", $"hold-in:{directory.FullName}", "wait"]) { StartSuspended = true })!;
        using var outer = WindowsJob.TryCreate(process.SafeHandle)!;
        using var inner = WindowsJob.TryCreate(process.SafeHandle)!;
        using var program = new RunningProgram(process, outer, session: null);
        process.SafeHandle.Resume();
        Assert.True(SpinWait.SpinUntil(() => directory.GetFiles().Length is 1, TimeSpan.FromSeconds(60)));
        using var child = SafeProcessHandle.Open(int.Parse(directory.GetFiles()[0].Name, CultureInfo.InvariantCulture));
        Add($"{name}: child is not in the list, before", outer.Lists(child.ProcessId) ? 0 : 1);
        _ = inner.KillAsBefore();
        var isListed = outer.Lists(child.ProcessId);
        if (!child.TryWaitForExit(TimeSpan.Zero, out _))
        {
            Add($"{name}: child is not in the list, while it ends", isListed ? 0 : 1);
        }

        var isStopped = await StopAsync(program, isFixed);
        var isSignaled = child.TryWaitForExit(TimeSpan.Zero, out _);
        var isDeleted = TryDelete(directory);
        Add($"{name}: reported as incomplete", isStopped ? 0 : 1);
        Add($"{name}: child had not ended", isSignaled ? 0 : 1);
        Add($"{name}: delete failed", isDeleted ? 0 : 1);
        Assert.True(child.TryWaitForExit(TimeSpan.FromSeconds(20), out _));
        Clean(directory);
    }

    /// <summary>Programs that start and end all the time, and write files.</summary>
    private async Task StormAsync(bool isFixed)
    {
        var name = $"many short programs, {(isFixed ? "fixed" : "before")}";
        var directory = Directory.CreateTempSubdirectory("axiotypic-diagnosis-");
        using var program = RunningProgram.Start(TestProgram.FullPath, TestProgram.Command("start-and-wait", $"storm-in:{directory.FullName}", "wait"), isCaptured: false);
        Assert.True(SpinWait.SpinUntil(() => directory.GetFiles().Length > 20, TimeSpan.FromSeconds(60)));

        var watch = Stopwatch.StartNew();
        var isStopped = await StopAsync(program, isFixed);
        var milliseconds = watch.Elapsed.TotalMilliseconds;
        var isDeleted = TryDelete(directory);
        Add($"{name}: ms to stop", milliseconds);
        Add($"{name}: reported as incomplete", isStopped ? 0 : 1);
        Add($"{name}: delete failed", isDeleted ? 0 : 1);
        Clean(directory);
    }

    private static bool TryDelete(DirectoryInfo directory)
    {
        try
        {
            directory.Delete(recursive: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void Clean(DirectoryInfo directory)
    {
        for (var i = 0; i < 200 && Directory.Exists(directory.FullName) && !TryDelete(directory); i++)
        {
            Thread.Sleep(20);
        }
    }
}
