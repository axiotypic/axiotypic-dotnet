// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Axiotypic.Processes.Tests;

/// <summary>Temporary. Whether each test fails when the part that it is for is left out.</summary>
[Trait("Tier", "Functional")]
[CollectionDefinition(nameof(LastDiagnosis), DisableParallelization = true)]
[Collection(nameof(LastDiagnosis))]
public sealed class LastDiagnosis
{
    [Fact]
    [SupportedOSPlatform("windows")]
    public async Task Measure()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows has jobs.");
        var report = new List<string>();
        WindowsJob.Times.Clear();
        for (var i = 0; i < 8; i++)
        {
            foreach (var fill in (string[])["512", "1024"])
            {
                foreach (var skip in (string[])["none", "denied"])
                {
                    report.Add($"denied, {fill} MB, without {skip}: {await DeniedAsync(fill, skip)}");
                }

                foreach (var skip in (string[])["none", "others"])
                {
                    report.Add($"nested, {fill} MB, without {skip}: {await NestedAsync(fill, skip)}");
                }
            }

            if (i < 2)
            {
                report.Add($"denied, 512 MB, without list: {await DeniedAsync("512", "list")}");
            }
        }

        var times = WindowsJob.Times.Select(time => time.Milliseconds).Order().ToArray();
        var counts = WindowsJob.Times.Select(time => time.Count).Order().ToArray();
        report.Add($"ms to open and check all processes: n {times.Length}, median {times[times.Length / 2]:F2}, max {times[^1]:F2}, median count {counts[counts.Length / 2]}");
        Assert.Skip("LAST DIAGNOSIS\n" + string.Join('\n', report.GroupBy(line => line).OrderBy(group => group.Key, StringComparer.Ordinal).Select(group => $"{group.Count()} x {group.Key}")));
    }

    private static async Task<string> DeniedAsync(string fill, string skip)
    {
        using var directory = new TestDirectory();
        var steps = TestProgram.Command($"stop-denied:{directory.FullName}");
        var command = new ProcessCommand(steps.Program, steps.Arguments) { Environment = new Dictionary<string, string?> { ["AXIOTYPIC_SKIP"] = skip, ["AXIOTYPIC_FILL"] = fill } };
        var result = await new ProcessRunner().RunAsync(command, TestContext.Current.CancellationToken).InTime();
        return $"{result.StandardOutput.Replace('\n', ' ')}, exit code {(result.ExitCode is 0 ? "0" : "not 0")}";
    }

    [SupportedOSPlatform("windows")]
    private static async Task<string> NestedAsync(string fill, string skip)
    {
        using var directory = new TestDirectory();
        var process = Process.Start(new ProcessStartInfo(TestProgram.FullPath, ["start-and-wait", $"fill:{fill}", $"hold-in:{directory.FullName}", "wait"]) { StartSuspended = true })!;
        using var program = new RunningProgram(process, WindowsJob.TryCreate(process.SafeHandle), session: null);
        using var inner = WindowsJob.TryCreate(process.SafeHandle);
        process.SafeHandle.Resume();
        string[] files;
        while ((files = Directory.GetFiles(directory.FullName)).Length is 0)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        using var child = SafeProcessHandle.Open(int.Parse(Path.GetFileName(files[0]), CultureInfo.InvariantCulture));
        WindowsJob.Skip = skip;
        try
        {
            _ = inner!.Kill();
            _ = program.Kill();
            var isStopped = await program.HasStoppedAsync(TestContext.Current.CancellationToken).InTime();
            return $"{(isStopped ? "complete" : "incomplete")}, {(child.TryWaitForExit(TimeSpan.Zero, out _) ? "ended" : "still ending")}";
        }
        finally
        {
            WindowsJob.Skip = null;
            _ = child.TryWaitForExit(TimeSpan.FromSeconds(20), out _);
        }
    }
}
