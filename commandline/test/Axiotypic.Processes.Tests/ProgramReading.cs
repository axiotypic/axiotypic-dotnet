// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.IO.Pipes;

namespace Axiotypic.Processes.Tests;

/// <summary>Waits for a program that a test started itself, without a runner, but not for ever.</summary>
internal static class ProgramReading
{
    // As for a run: far longer than a program needs, so that only one that hangs reaches it.
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(30);

    /// <summary>Fails if a program does not end, instead of waiting for it.</summary>
    public static void WaitForExitInTime(this Process program) => Assert.True(program.WaitForExit(s_limit), $"Process {program.Id} is still running.");

    /// <summary>Reads the next line of a program. If that takes too long, this kills the program and fails.</summary>
    public static Task<string?> ReadLineInTimeAsync(this Process program) => program.ReadLineInTimeAsync(s_limit);

    /// <summary>The same, with a limit of its own.</summary>
    public static Task<string?> ReadLineInTimeAsync(this Process program, TimeSpan limit) =>
        ReadInTimeAsync(program, program.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken).AsTask(), limit);

    /// <summary>Reads all that a program still writes. If that takes too long, this kills the program and fails.</summary>
    public static Task<string> ReadToEndInTimeAsync(this Process program) =>
        ReadInTimeAsync(program, program.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken), s_limit);

    private static async Task<T> ReadInTimeAsync<T>(Process program, Task<T> read, TimeSpan limit)
    {
        try
        {
            return await read.WaitAsync(limit, TestContext.Current.CancellationToken);
        }
        catch (TimeoutException exception)
        {
            var writers = OperatingSystem.IsLinux() ? FindWriters(program) : [];

            // One that is paused would stay so for good, and could hold up whatever waits for the output of the tests.
            program.Kill(entireProcessTree: true);
            foreach (var id in writers.Keys)
            {
                // The handle stays with this process, even if that ends and another gets its number. So look again once it is open.
                using var handle = LinuxProcess.Open(id, out _);
                if (!handle.IsInvalid && FindWriters(program, id).Count > 0)
                {
                    _ = LinuxProcess.Signal(handle, UnixSignal.Kill);
                }
            }

            var states = writers.Count is 0 ? "" : $" What could still write to it: {string.Join(", ", writers.Values)}.";
            throw new TimeoutException($"The output of process {program.Id} did not come within {limit}.{states}", exception);
        }
    }

    /// <summary>
    /// What has the output of a program open, and so can hold up a read. That is often the program itself, but what it started
    /// can outlive it, and then nothing else may link the two. Each number comes with what Linux shows first for it: the number,
    /// the name and the state. T is paused, and D is blocked.
    /// </summary>
    /// <param name="program">The program, whose output this process reads.</param>
    /// <param name="candidates">The processes to look at, or none to look at all.</param>
    private static Dictionary<int, string> FindWriters(Process program, params IReadOnlyList<int> candidates)
    {
        var output = ((PipeStream)program.StandardOutput.BaseStream).SafePipeHandle.DangerousGetHandle();
        var pipe = new FileInfo($"/proc/self/fd/{output}").LinkTarget;
        Dictionary<int, string> writers = [];
        foreach (var id in candidates is [] ? LinuxProcess.Ids() : candidates)
        {
            // This process reads the pipe. Until it runs its program, what another test starts is a copy of this process, and has
            // the pipe open too.
            if (id == Environment.ProcessId || (id != program.Id && LinuxProcess.Find(id)?.Parent == Environment.ProcessId))
            {
                continue;
            }

            try
            {
                if (Array.Exists(Directory.GetFiles($"/proc/{id}/fd"), file => new FileInfo(file).LinkTarget == pipe))
                {
                    var text = File.ReadAllText($"/proc/{id}/stat");
                    writers[id] = text[..(text.LastIndexOf(')', StringComparison.Ordinal) + 3)];
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // It has ended, or belongs to another user.
            }
        }

        return writers;
    }
}
