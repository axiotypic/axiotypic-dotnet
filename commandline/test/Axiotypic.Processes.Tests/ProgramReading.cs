// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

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
            // One that is paused would stay so for good, and could hold up whatever waits for the output of the tests.
            var left = OperatingSystem.IsLinux() ? FindWithStates(program.Id) : [];
            program.Kill(entireProcessTree: true);
            left.ForEach(process => _ = UnixSignal.Send(process.Id, UnixSignal.Kill));
            var states = left is [] ? "" : $" What was left of it: {string.Join(", ", left.Select(process => process.State))}.";
            throw new TimeoutException($"The output of process {program.Id} did not come within {limit}.{states}", exception);
        }
    }

    /// <summary>
    /// A program, what is below it and what is in a session that one of them started, as Linux shows them: number, name and
    /// state. T is paused, D is blocked and Z has ended.
    /// </summary>
    private static List<(int Id, string State)> FindWithStates(int program)
    {
        List<LinuxProcess> all = [.. LinuxProcess.Ids().Select(LinuxProcess.Find).OfType<LinuxProcess>()];
        HashSet<int> ids = [program];
        int count;
        do
        {
            count = ids.Count;
            ids.UnionWith(all.Where(process => ids.Contains(process.Parent) || ids.Contains(process.Session)).Select(process => process.Id).ToList());
        }
        while (ids.Count > count);

        List<(int, string)> found = [];
        foreach (var id in ids)
        {
            try
            {
                var text = File.ReadAllText($"/proc/{id}/stat");
                found.Add((id, text[..(text.LastIndexOf(')', StringComparison.Ordinal) + 3)]));
            }
            catch (IOException)
            {
                // It has ended since.
            }
        }

        return found;
    }
}
