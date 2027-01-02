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

    /// <summary>
    /// Reads the next line that a program writes, or <see langword="null"/> at the end. If there is none in time, this kills the
    /// program and what is below it, and fails with what they were doing. A test never waits for a program that is paused.
    /// </summary>
    public static Task<string?> ReadLineAsync(this Process program, TimeSpan? limit = null) =>
        ReadAsync(program, program.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken).AsTask(), limit);

    /// <summary>Reads the next line as <see cref="ReadLineAsync"/> does, and returns the number in it.</summary>
    public static async Task<int> ReadIdAsync(this Process program) =>
        Id(await program.ReadLineAsync() ?? throw new EndOfStreamException("The program ended before it wrote a number."));

    /// <summary>Reads all that a program still writes, with the same limit as <see cref="ReadLineAsync"/>.</summary>
    public static Task<string> ReadRestAsync(this Process program) =>
        ReadAsync(program, program.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken), limit: null);

    private static async Task<T> ReadAsync<T>(Process program, Task<T> reading, TimeSpan? limit)
    {
        try
        {
            return await reading.WaitAsync(limit ?? s_limit, TestContext.Current.CancellationToken);
        }
        catch (TimeoutException)
        {
            var state = Describe(program);
            program.Kill(entireProcessTree: true);
            Assert.Fail($"The program did not write what the test waits for. {state}");
            throw;
        }
    }

    /// <summary>
    /// What a program and everything below it do. On Linux, this is the state of each thread, and where in the kernel it waits. T is
    /// paused, and D is blocked.
    /// </summary>
    private static string Describe(Process program)
    {
        if (program.HasExited)
        {
            return $"It ended with exit code {program.ExitCode}, and something else has its output open.";
        }

        if (!OperatingSystem.IsLinux())
        {
            return "It is still running.";
        }

        var all = LinuxProcess.Ids().Select(LinuxProcess.Find).OfType<LinuxProcess>().ToDictionary(process => process.Id);
        return string.Join(" ", all.Values.Where(IsBelow).Select(process => $"Process {process.Id}: {DescribeThreads(process.Id)}."));

        bool IsBelow(LinuxProcess process) =>
            process.Id == program.Id || process.Session == program.Id || (all.TryGetValue(process.Parent, out var parent) && IsBelow(parent));
    }

    private static string DescribeThreads(int id)
    {
        try
        {
            return string.Join(", ", Directory.GetDirectories($"/proc/{id}/task")
                .Select(thread => $"{File.ReadAllText($"{thread}/stat").Split(") ")[^1][0]} in {File.ReadAllText($"{thread}/wchan")}").Distinct());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return exception.Message;
        }
    }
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
