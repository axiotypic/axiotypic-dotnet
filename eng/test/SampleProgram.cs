// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using Axiotypic.Processes;

namespace Axiotypic.Testing;

/// <summary>Runs the programs that the build puts beside the tests.</summary>
internal static class SampleProgram
{
    /// <summary>
    /// How long most samples may run. A script that takes 20 seconds alone has taken more than two minutes on a slow CI machine
    /// that ran other tests too. The limit is well above that, so that only a sample that hangs reaches it.
    /// </summary>
    public static TimeSpan DefaultLimit { get; } = TimeSpan.FromMinutes(5);

    private static readonly ConcurrentDictionary<string, Lazy<Task<string[]>>> s_outputs = new();

    /// <summary>The lines that a sample prints. It runs once, and every test gets the same output.</summary>
    public static Task<string[]> OutputAsync(string name, TimeSpan? limit = null) =>
        s_outputs.GetOrAdd(name, static (name, timeout) => new Lazy<Task<string[]>>(async () =>
        {
            var result = await RunSampleAsync(name, timeout);
            result.EnsureSuccess();
            return result.StandardOutput.Split('\n');
        }), limit ?? DefaultLimit).Value;

    /// <summary>The directory where the build puts a sample and its data files.</summary>
    public static string DirectoryFor(string sample) =>
        Path.Combine(AppContext.BaseDirectory, "programs", "samples", sample);

    /// <summary>Run a sample with arguments and let the test check the exit code.</summary>
    public static Task<ProcessTextResult> RunSampleAsync(string name, TimeSpan limit, params string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(name);
        var sample = Path.GetFileNameWithoutExtension(name);
        var directory = DirectoryFor(sample);
        var token = TestContext.Current.CancellationToken;
        if (name.EndsWith(".fsx", StringComparison.Ordinal))
        {
            return RunAsync("dotnet", limit, token, ["fsi", "--warnaserror+", "--exec", Path.Combine(directory, name), .. arguments]);
        }

        var program = Path.Combine(directory, OperatingSystem.IsWindows() ? sample + ".exe" : sample);
        return RunAsync(program, limit, token, arguments);
    }

    /// <summary>
    /// Runs a program and reads both its streams. At the limit or a cancellation, it throws after it has stopped the program
    /// and everything that the program started.
    /// </summary>
    public static Task<ProcessTextResult> RunAsync(
        string program, TimeSpan limit, CancellationToken cancellationToken, params string[] arguments) =>
        new ProcessRunner().RunAsync(new ProcessCommand(program, arguments) { Timeout = limit }, cancellationToken);
}
