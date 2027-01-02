// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

namespace Axiotypic.Processes.Tests;

/// <summary>
/// Reads what a program writes, with a limit. This is apart from <see cref="TestProgram"/>, which other test projects also compile,
/// because it looks at processes as only the library can.
/// </summary>
internal static class ProgramOutput
{
    /// <summary>
    /// Reads the next line that a program writes, or <see langword="null"/> at the end. If there is none in time, this kills the
    /// program and what it started, and fails with what they were doing. A test never waits for a program that is paused.
    /// </summary>
    public static Task<string?> ReadLineAsync(this Process program, TimeSpan? limit = null) =>
        ReadAsync(program, program.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken).AsTask(), limit);

    /// <summary>Reads the next line as <see cref="ReadLineAsync"/> does, and returns the number in it.</summary>
    public static async Task<int> ReadIdAsync(this Process program) =>
        TestProgram.Id(await program.ReadLineAsync() ?? throw new EndOfStreamException("The program ended before it wrote a number."));

    /// <summary>Reads all that a program still writes, with the same limit as <see cref="ReadLineAsync"/>.</summary>
    public static Task<string> ReadRestAsync(this Process program) =>
        ReadAsync(program, program.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken), limit: null);

    private static async Task<T> ReadAsync<T>(Process program, Task<T> reading, TimeSpan? limit)
    {
        try
        {
            return await reading.WaitAsync(limit ?? TestProgram.Limit, TestContext.Current.CancellationToken);
        }
        catch (TimeoutException)
        {
            var state = Describe(program);
            program.Kill(entireProcessTree: true);
            if (!OperatingSystem.IsWindows() && program.StartInfo.StartDetached)
            {
                // If the program has ended, only its session shows what it left behind.
                _ = new UnixSession(program.Id).Kill(program.HasExited);
            }

            Assert.Fail($"The program did not write what the test waits for. {state}");
            throw;
        }
    }

    /// <summary>
    /// What a program, everything below it and everything in its session do. On Linux, this is the state of each thread, and where in
    /// the kernel it waits. T is paused, and D is blocked.
    /// </summary>
    private static string Describe(Process program)
    {
        var end = program.HasExited ? $"It ended with exit code {program.ExitCode}, and something else has its output open." : "It is still running.";
        if (!OperatingSystem.IsLinux())
        {
            return end;
        }

        var all = LinuxProcess.Ids().Select(LinuxProcess.Find).OfType<LinuxProcess>().ToDictionary(process => process.Id);
        return string.Join(" ", all.Values.Where(IsBelow).Select(process => $"Process {process.Id}: {DescribeThreads(process.Id)}.").Prepend(end));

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
