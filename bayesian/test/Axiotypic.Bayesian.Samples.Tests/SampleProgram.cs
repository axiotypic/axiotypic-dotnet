// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using Axiotypic.Processes;

namespace Axiotypic.Bayesian.Samples;

/// <summary>Runs the programs that the build puts beside the tests.</summary>
internal static class SampleProgram
{
    // Far longer than a sample needs, so that only one that hangs reaches it.
    private static readonly TimeSpan s_defaultLimit = TimeSpan.FromMinutes(2);

    private static readonly ConcurrentDictionary<string, Lazy<Task<string[]>>> s_outputs = new();

    /// <summary>The lines that a sample prints. It runs once, and every test gets the same output.</summary>
    public static Task<string[]> OutputAsync(string name, TimeSpan? limit = null) =>
        s_outputs.GetOrAdd(name, static (name, timeout) => new Lazy<Task<string[]>>(async () =>
        {
            var result = await RunAsync(name, timeout, TestContext.Current.CancellationToken);
            result.EnsureSuccess();
            return result.StandardOutput.Split('\n');
        }), limit ?? s_defaultLimit).Value;

    /// <summary>
    /// Runs a program and reads both its streams. At the limit or a cancellation, it throws after it has stopped the program
    /// and everything that the program started.
    /// </summary>
    public static Task<ProcessTextResult> RunAsync(
        string name, TimeSpan limit, CancellationToken cancellationToken, params string[] arguments)
    {
        var file = OperatingSystem.IsWindows() ? name + ".exe" : name;
        var path = Path.Combine(AppContext.BaseDirectory, "programs", name, file);
        return new ProcessRunner().RunAsync(new ProcessCommand(path, arguments) { Timeout = limit }, cancellationToken);
    }
}
