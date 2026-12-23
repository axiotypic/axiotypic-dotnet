// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;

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
            .Select(line => int.Parse(line.Content[3..], CultureInfo.InvariantCulture))];

    /// <summary>Fails if any of the processes is still running after a short time.</summary>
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
internal sealed class TestDirectory : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("axiotypic-processes-test-");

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

    /// <summary>Waits until some programs have taken the step id-in here, and returns their numbers.</summary>
    /// <remarks>
    /// On Windows, each has closed its file by then. Windows deletes no file that is open, and it can close the files of a
    /// program that was killed a little after .NET says that the program has ended.
    /// </remarks>
    public async Task<List<int>> WaitForIdsAsync(int count)
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            var files = Directory.GetFiles(FullName);
            if (files.Length == count && files.All(CanBeDeleted))
            {
                return [.. files.Select(file => int.Parse(Path.GetFileName(file), CultureInfo.InvariantCulture))];
            }

            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), "The programs did not start.");
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }

    private static bool CanBeDeleted(string file)
    {
        // Elsewhere an open file can be deleted. There, .NET creates a file and then locks it, and to open the file in between
        // would make the program fail.
        if (!OperatingSystem.IsWindows())
        {
            return true;
        }

        try
        {
            using var stream = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    public void Dispose() => _directory.Delete(recursive: true);
}
