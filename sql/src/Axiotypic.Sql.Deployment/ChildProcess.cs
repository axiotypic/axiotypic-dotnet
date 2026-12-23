// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Text;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// Runs child processes, and ends the whole process tree on cancellation. Nothing else ends one: each starts apart from
/// the terminal, whose Ctrl+C would otherwise reach it too, even while it confirms a publish that has landed.
/// </summary>
internal static class ChildProcess
{
    /// <summary>
    /// Runs a process with its output and error merged line by line. Each line passes through
    /// <paramref name="redact"/> before it is kept or handed to <paramref name="onLine"/>, which must not throw: .NET
    /// ends this process for an exception from there.
    /// </summary>
    public static async Task<(int ExitCode, string Output)> RunAsync(
        string fileName,
        IEnumerable<string> arguments,
        string? workingDirectory,
        Func<string, string> redact,
        Action<string>? onLine,
        CancellationToken cancellationToken)
    {
        using var process = Start(fileName, arguments, workingDirectory);
        var output = new StringBuilder();
        var gate = new Lock();
        void Append(object sender, DataReceivedEventArgs line)
        {
            if (line.Data is { } data)
            {
                lock (gate)
                {
                    var text = redact(data);
                    _ = output.AppendLine(text);
                    onLine?.Invoke(text);
                }
            }
        }

        process.OutputDataReceived += Append;
        process.ErrorDataReceived += Append;
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        await WaitOrKillAsync(process, cancellationToken).ConfigureAwait(false);
        lock (gate)
        {
            return (process.ExitCode, output.ToString());
        }
    }

    /// <summary>Runs a process, and returns its output and error separately.</summary>
    public static async Task<(int ExitCode, string Output, string Error)> RunSplitAsync(
        string fileName, IEnumerable<string> arguments, string? workingDirectory, CancellationToken cancellationToken)
    {
        using var process = Start(fileName, arguments, workingDirectory);
        // The process's end closes both, however it comes.
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var error = process.StandardError.ReadToEndAsync(CancellationToken.None);
        await WaitOrKillAsync(process, cancellationToken).ConfigureAwait(false);
        return (process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false));
    }

    private static Process Start(string fileName, IEnumerable<string> arguments, string? workingDirectory)
    {
        var startInfo = new ProcessStartInfo(ProgramPath.Resolve(fileName))
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = workingDirectory ?? "",
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        if (OperatingSystem.IsWindows())
        {
            // .NET reads what it writes in the console's code page, which is also what a program writes in.
            startInfo.CreateNewProcessGroup = true;
        }
        else
        {
            startInfo.StandardOutputEncoding = Encoding.UTF8;
            startInfo.StandardErrorEncoding = Encoding.UTF8;
            // A session of its own, which .NET offers in place of a process group on Unix.
            startInfo.StartDetached = true;
        }

        return Process.Start(startInfo) ?? throw new SqlDeploymentException($"{fileName} could not be started.");
    }

    private static async Task WaitOrKillAsync(Process process, CancellationToken cancellationToken)
    {
        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);

            // One that had already succeeded did all of its work, so its caller must hear of that. A killed one never
            // ends with 0.
            if (process.ExitCode is not 0)
            {
                throw;
            }
        }
    }
}
