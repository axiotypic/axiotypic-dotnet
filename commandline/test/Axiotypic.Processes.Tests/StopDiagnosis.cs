// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Axiotypic.Processes.Tests;

/// <summary>Temporary. Measures what Windows shows of a job that is killed.</summary>
[Trait("Tier", "Functional")]
[CollectionDefinition(nameof(StopDiagnosis), DisableParallelization = true)]
[Collection(nameof(StopDiagnosis))]
[SupportedOSPlatform("windows")]
public sealed class StopDiagnosis
{
    private static readonly ProcessRunner s_runner = new();

    private readonly ConcurrentDictionary<string, ConcurrentBag<double>> _numbers = new();

    [Fact]
    public async Task Measure()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows has jobs.");
        ThreadPool.SetMinThreads(64, 64);
        Privilege();
        foreach (var (arm, steps, seconds) in ((string, string[], int)[])[("plain", [], 15), ("fill:256", ["fill:256"], 10), ("fill:1024", ["fill:1024"], 10), ("open:5000", ["open:5000"], 10)])
        {
            await RepeatAsync(3, seconds, () => KillJob(arm, steps));
            await RepeatAsync(3, seconds, () => StopRunAsync(arm, steps).GetAwaiter().GetResult());
        }

        await RepeatAsync(2, 10, EndByItself);
        await RepeatAsync(1, 15, () => Storm(isLimited: false));
        await RepeatAsync(1, 15, () => Storm(isLimited: true));

        var report = new StringBuilder("STOP DIAGNOSIS").AppendLine();
        foreach (var (name, values) in _numbers.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            var sorted = values.Order().ToList();
            report.AppendLine(CultureInfo.InvariantCulture, $"{name}: n {sorted.Count}, median {sorted[sorted.Count / 2]:F3}, max {sorted[^1]:F3}");
        }

        Assert.Skip(report.ToString());
    }

    private static async Task RepeatAsync(int workers, int seconds, Action action)
    {
        var watch = Stopwatch.StartNew();
        await Task.WhenAll(Enumerable.Range(0, workers).Select(_ => Task.Run(() =>
        {
            do
            {
                action();
            }
            while (watch.Elapsed < TimeSpan.FromSeconds(seconds));
        })));
    }

    private void Add(string name, double value = 0) => _numbers.GetOrAdd(name, _ => []).Add(value);

    /// <summary>Whether this program can open every process, whatever its permissions say.</summary>
    private void Privilege()
    {
        foreach (var id in WindowsJob.All().Where(id => id > 0))
        {
            Add($"0 every process: open {Open(id, out var process)}");
            process?.Dispose();
        }

        var watch = Stopwatch.StartNew();
        for (var i = 0; i < 100; i++)
        {
            _ = WindowsJob.All();
        }

        Add("0 ms to list every process", watch.Elapsed.TotalMilliseconds / 100);
    }

    private static string Open(int id, out SafeProcessHandle? process)
    {
        process = null;
        try
        {
            return SafeProcessHandle.TryOpen(id, out process) ? "ok" : "missing";
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return exception.GetType().Name;
        }
    }

    private static bool IsSignaled(SafeProcessHandle process) => process.TryWaitForExit(TimeSpan.Zero, out _);

    private static (Process Program, WindowsJob Job) Start(params string[] steps)
    {
        var program = Process.Start(new ProcessStartInfo(TestProgram.FullPath, steps) { StartSuspended = true })!;
        var job = WindowsJob.TryCreate(program.SafeHandle)!;
        program.SafeHandle.Resume();
        return (program, job);
    }

    private static int WaitForFile(DirectoryInfo directory)
    {
        Assert.True(SpinWait.SpinUntil(() => directory.GetFiles().Length is 1, TimeSpan.FromSeconds(60)));
        return int.Parse(directory.GetFiles()[0].Name, CultureInfo.InvariantCulture);
    }

    /// <summary>What Windows shows of the program's child once the job is killed.</summary>
    private void KillJob(string arm, string[] steps)
    {
        var directory = Directory.CreateTempSubdirectory("axiotypic-diagnosis-");
        var (program, job) = Start(["start-and-wait", .. steps, $"hold-in:{directory.FullName}", "wait"]);
        var id = WaitForFile(directory);
        var file = directory.GetFiles()[0].FullName;
        using var child = SafeProcessHandle.Open(id);

        var watch = Stopwatch.StartNew();
        var ids = job.List();
        var opened = ids.ConvertAll(member => Open(member, out var handle) is "ok" ? handle! : null);
        Add($"1 {arm}: before, ms to list and open", watch.Elapsed.TotalMilliseconds);
        opened.ForEach(handle => handle?.Dispose());
        Add($"1 {arm}: before, {ids.Count} listed, has child {ids.Contains(id)}, in job {job.Has(child)}");

        watch.Restart();
        job.Terminate();
        Add($"1 {arm}: ms to terminate", watch.Elapsed.TotalMilliseconds);
        var active = job.Account().Active;
        var isListed = job.List().Contains(id);
        var isInJob = job.Has(child);
        var isInAll = WindowsJob.All().Contains(id);
        var again = Open(id, out var other);
        other?.Dispose();
        // Last, so that false means that all of the above was seen before the end.
        Add($"2 {arm}: right after, child signaled {IsSignaled(child)}: active {active}, listed {isListed}, in job {isInJob}, in list of every process {isInAll}, open again {again}");

        while (job.Account().Active > 0)
        {
        }

        Add($"3 {arm}: none active, child signaled {IsSignaled(child)}, main program signaled {program.WaitForExit(0)}, ms", watch.Elapsed.TotalMilliseconds);
        Assert.True(program.WaitForExit(TimeSpan.FromSeconds(20)));
        Add($"3 {arm}: main program signaled, child signaled {IsSignaled(child)}, ms", watch.Elapsed.TotalMilliseconds);
        var deleted = -1.0;
        while (!IsSignaled(child))
        {
            if (deleted < 0 && Try(() => File.Delete(file)) is null)
            {
                deleted = watch.Elapsed.TotalMilliseconds;
            }
        }

        var end = watch.Elapsed.TotalMilliseconds;
        Add($"4 {arm}: child signaled, ms", end);
        Add($"4 {arm}: in job after the end {job.Has(child)}, in list of every process {WindowsJob.All().Contains(id)}");
        if (deleted >= 0)
        {
            Add($"4 {arm}: file deleted before the end, by this many ms", end - deleted);
        }
        else
        {
            Add($"4 {arm}: file deleted after the end, error {Try(() => File.Delete(file))}");
        }

        job.Dispose();
        program.Dispose();
        directory.Delete(recursive: true);
    }

    /// <summary>What a caller sees after a canceled run.</summary>
    private async Task StopRunAsync(string arm, string[] steps)
    {
        var directory = Directory.CreateTempSubdirectory("axiotypic-diagnosis-");
        using var cancellation = new CancellationTokenSource();
        var run = s_runner.RunInTerminalAsync(TestProgram.Command(["start-and-wait", .. steps, $"hold-in:{directory.FullName}", "wait"]), cancellation.Token);
        var id = WaitForFile(directory);
        var file = directory.GetFiles()[0].FullName;
        using var child = SafeProcessHandle.Open(id);
        var watch = Stopwatch.StartNew();
        await cancellation.CancelAsync();
        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => run.InTime());
        var isSignaled = IsSignaled(child);
        var error = Try(() => File.Delete(file));
        Add($"5 {arm}: run returned, incomplete {exception.Result.IsStopIncomplete}, child signaled {isSignaled}, delete error {error}, ms", watch.Elapsed.TotalMilliseconds);
        Assert.True(child.TryWaitForExit(TimeSpan.FromSeconds(20), out _));
        directory.Delete(recursive: true);
    }

    /// <summary>What Windows shows of a child that ends by itself.</summary>
    private void EndByItself()
    {
        var directory = Directory.CreateTempSubdirectory("axiotypic-diagnosis-");
        var (program, job) = Start("start-and-wait", $"id-in:{directory.FullName}", "sleep:300", "exit:0");
        using var child = SafeProcessHandle.Open(WaitForFile(directory));
        while (job.List().Contains(child.ProcessId))
        {
        }

        var watch = Stopwatch.StartNew();
        var isInJob = job.Has(child);
        var isInAll = WindowsJob.All().Contains(child.ProcessId);
        var again = Open(child.ProcessId, out var other);
        other?.Dispose();
        Add($"6 ended by itself, left the list, signaled {IsSignaled(child)}: active {job.Account().Active}, in job {isInJob}, in list of every process {isInAll}, open again {again}");
        while (!IsSignaled(child))
        {
        }

        Add("6 ended by itself, ms from the list to the end", watch.Elapsed.TotalMilliseconds);
        job.Terminate();
        Assert.True(program.WaitForExit(TimeSpan.FromSeconds(20)));
        job.Dispose();
        program.Dispose();
        directory.Delete(recursive: true);
    }

    /// <summary>What starts while the list is read.</summary>
    private void Storm(bool isLimited)
    {
        var name = isLimited ? "7 storm with a limit" : "7 storm";
        var directory = Directory.CreateTempSubdirectory("axiotypic-diagnosis-");
        var (program, job) = Start("start-and-wait", "storm:4", $"id-in:{directory.FullName}", "wait");
        _ = WaitForFile(directory);
        Thread.Sleep(200);
        if (isLimited)
        {
            Add($"{name}: set to 1 {job.Limit(1)}");
        }

        var total = job.Account().Total;
        var watch = Stopwatch.StartNew();
        var first = job.List();
        List<int> missing = [];
        List<SafeProcessHandle> handles = [];
        foreach (var id in first)
        {
            if (Open(id, out var handle) is "ok")
            {
                handles.Add(handle!);
                if (job.Has(handle!) is not "True")
                {
                    Add($"{name}: opened, but in job {job.Has(handle!)}, signaled {IsSignaled(handle!)}");
                }
            }
            else
            {
                missing.Add(id);
            }
        }

        Add($"{name}: ms to list and open", watch.Elapsed.TotalMilliseconds);
        var second = job.List();
        Add($"{name}: listed", first.Count);
        Add($"{name}: could not be opened", missing.Count);
        Add($"{name}: could not be opened, but still listed", missing.Count(second.Contains));
        Add($"{name}: new in a second list", second.Except(first).Count());
        Add($"{name}: started since before the first list", job.Account().Total - total);
        if (isLimited)
        {
            Thread.Sleep(50);
            Add($"{name}: started in 50 ms more", job.Account().Total - total);
        }

        job.Terminate();
        var active = job.Account().Active;
        Add($"{name}: active right after the kill", active);
        while (!handles.TrueForAll(IsSignaled))
        {
        }

        // Anything in the job that no handle waited for.
        var left = 0;
        foreach (var id in WindowsJob.All().Where(id => id > 0))
        {
            if (Open(id, out var handle) is "ok" && job.Has(handle!) is "True" && !IsSignaled(handle!))
            {
                left++;
            }

            handle?.Dispose();
        }

        Add($"{name}: still ending when all that was opened had ended", left);
        handles.ForEach(handle => handle.Dispose());
        Thread.Sleep(100);
        Add($"{name}: active 100 ms later", job.Account().Active);
        job.Dispose();
        program.Dispose();
        for (var i = 0; i < 100 && Try(() => directory.Delete(recursive: true)) is { }; i++)
        {
            Thread.Sleep(20);
        }
    }

    private static string? Try(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return string.Create(CultureInfo.InvariantCulture, $"0x{exception.HResult:X8}");
        }
    }
}
