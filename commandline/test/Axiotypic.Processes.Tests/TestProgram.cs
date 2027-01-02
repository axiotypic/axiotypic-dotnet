// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using Microsoft.Win32.SafeHandles;

namespace Axiotypic.Processes.Tests;

/// <summary>The program that the tests run. Its arguments are the steps that it takes.</summary>
internal static class TestProgram
{
    public const string Name = "Axiotypic.Processes.TestProgram";

    // Far longer than a run needs, so that only a run that hangs reaches it.
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(30);

    public static string FullPath { get; } = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? $"{Name}.exe" : Name);

    public static ProcessCommand Command(params string[] steps) => new(FullPath, steps);

    /// <summary>The numbers of the processes that wrote their own.</summary>
    public static List<int> Ids(ProcessResult result) =>
        [.. Assert.IsType<ProcessTextResult>(result).Lines
            .Where(line => line.Content.StartsWith("id ", StringComparison.Ordinal))
            .Select(line => Id(line.Content))];

    /// <summary>The number in a line that the step "id" wrote.</summary>
    public static int Id(string line) => int.Parse(line[3..], CultureInfo.InvariantCulture);

    /// <summary>Waits in a caller's function, which cannot await, for the process that wrote its number to end.</summary>
    public static void WaitUntilEnded(string line) => Assert.True(SpinWait.SpinUntil(() => !IsRunning(Id(line)), TimeSpan.FromSeconds(20)));

    /// <summary>Fails if any of the processes is still running after a short time. After this, their files are closed.</summary>
    public static async Task AssertEndedAsync(params IEnumerable<int> ids)
    {
        foreach (var id in ids)
        {
            var watch = Stopwatch.StartNew();
            while (IsRunning(id))
            {
                Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"Process {id} is still running.");
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }

            // Windows shows the exit code a little before a process has ended and its files are closed. The lines above go by
            // the code, and so does Process.WaitForExitAsync. This waits for the end.
            if (OperatingSystem.IsWindows() && SafeProcessHandle.TryOpen(id, out var handle))
            {
                using (handle)
                {
                    await handle.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
                }
            }
        }
    }

    public static bool IsRunning(int id)
    {
        if (!Process.TryGetProcessById(id, out var process))
        {
            return false;
        }

        using (process)
        {
            try
            {
                // Linux counts a process that has ended until its parent collects it.
                return !process.HasExited && !(OperatingSystem.IsLinux() && File.ReadAllText($"/proc/{id}/stat").Contains(") Z ", StringComparison.Ordinal));
            }
            catch (IOException)
            {
                // It has been collected since the line above looked.
                return false;
            }
        }
    }

    /// <summary>Fails if a run does not end, instead of waiting for it.</summary>
    public static Task<T> InTime<T>(this Task<T> run) => run.WaitAsync(s_limit, TestContext.Current.CancellationToken);
}

/// <summary>A directory that is deleted with everything in it.</summary>
internal sealed class TestDirectory(Action<DirectoryInfo>? delete = null) : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("axiotypic-processes-test-");
    private readonly Action<DirectoryInfo> _delete = delete ?? (directory => directory.Delete(recursive: true));

    public string FullName => _directory.FullName;

    /// <summary>Adds a file that can be found as a program. It is never started.</summary>
    public string AddProgram(string name, bool isExecutable = true)
    {
        var path = Path.Combine(FullName, name);
        File.WriteAllText(path, "Not a program.");
        if (!OperatingSystem.IsWindows() && isExecutable)
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }

        return path;
    }

    public void Dispose() => Delete(() => _delete(_directory), TimeSpan.FromSeconds(10));

    /// <summary>Tries again until the limit, because Windows can keep the files of a program open for a moment after it ends.</summary>
    internal static void Delete(Action delete, TimeSpan limit)
    {
        var start = Stopwatch.GetTimestamp();
        while (true)
        {
            try
            {
                delete();
                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (Stopwatch.GetElapsedTime(start) >= limit)
                {
                    throw;
                }
            }

            Thread.Sleep(20);
        }
    }
}
