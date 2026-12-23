// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Diagnostics;

namespace Axiotypic.Processes;

/// <summary>A program that has started, and the means to stop everything that it starts.</summary>
internal sealed class RunningProgram : IDisposable
{
    // EOPNOTSUPP on Linux.
    private const int NotSupported = 95;

    private static readonly TimeSpan s_pollInterval = TimeSpan.FromMilliseconds(10);

    private readonly WindowsJob? _job;
    private readonly UnixSession? _session;

    internal RunningProgram(Process process, WindowsJob? job, UnixSession? session)
    {
        Process = process;
        _job = job;
        _session = session;
    }

    public Process Process { get; }

    /// <summary>
    /// Starts a program. One whose output is captured starts apart from the terminal, whose Ctrl+C would otherwise reach it
    /// too.
    /// </summary>
    public static RunningProgram Start(string path, ProcessCommand command, bool isCaptured)
    {
        if (command.WorkingDirectory is { } directory && !Directory.Exists(directory))
        {
            throw new ProcessStartException(command.Program, $"'{command.Program}' could not be started, because the working directory '{directory}' does not exist.");
        }

        var start = new ProcessStartInfo(path, command.Arguments)
        {
            UseShellExecute = false,
            WorkingDirectory = command.WorkingDirectory ?? "",
            RedirectStandardInput = true,
            RedirectStandardOutput = isCaptured,
            RedirectStandardError = isCaptured,
            StandardOutputEncoding = isCaptured ? command.Encoding : null,
            StandardErrorEncoding = isCaptured ? command.Encoding : null,
            // It gets its input and output only, and not the other files that this program has open and could pass on. In the
            // terminal on Windows, the output and the error can be one handle. .NET would list that twice, which Windows may
            // refuse.
            InheritedHandles = isCaptured || !OperatingSystem.IsWindows() ? [] : null,
        };
        foreach (var (name, value) in command.Environment)
        {
            if (value is null)
            {
                _ = start.Environment.Remove(name);
            }
            else
            {
                start.Environment[name] = value;
            }
        }

        try
        {
            if (OperatingSystem.IsWindows())
            {
                start.CreateNewProcessGroup = isCaptured;
                // It joins the job before it runs, so nothing that it starts can be outside.
                start.StartSuspended = true;
                var suspended = Process.Start(start)!;
                return new RunningProgram(suspended, Resume(suspended), session: null);
            }

            // A session of its own, which .NET offers in place of a process group on Unix.
            start.StartDetached = isCaptured;
            var process = StartOnUnix(start);
            return new RunningProgram(process, job: null, isCaptured ? new UnixSession(process.Id) : null);
        }
        catch (Exception exception) when (exception is Win32Exception or IOException)
        {
            // The pipes for the input and the output give an IOException when this program has too many files open.
            throw new ProcessStartException(command.Program, $"'{command.Program}' could not be started: {exception.Message}", exception);
        }
    }

    /// <summary>Writes the program's input, and then ends it.</summary>
    public async Task WriteInputAsync(byte[] input, CancellationToken cancellationToken)
    {
        // The stream takes bytes as they are. The writer around it could start with a byte order mark.
        var stream = Process.StandardInput.BaseStream;
        try
        {
            await using (stream.ConfigureAwait(false))
            {
                await stream.WriteAsync(input, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // The program ended, or closed its input, without reading all of it. That is its choice.
        }
    }

    /// <summary>Kills the program and everything that it started.</summary>
    /// <returns>
    /// Whether nothing was out of reach, and whether a program that had ended by itself had left something running. Only
    /// <see cref="HasStoppedAsync"/> shows whether all of it has ended.
    /// </returns>
    public (bool IsInReach, bool HadLeftOther) Kill()
    {
        // Windows shows the exit code a little before the program has ended, and stopping it in that time would replace the
        // code. Once .NET has seen a code, it keeps it.
        _ = Process.HasExited;

        // A job has everything. A session has what outlived the program that started it, but not what moved to a session of
        // its own. The tree has that, for as long as each program between is still running.
        // Windows can refuse the job, and then nothing shows what outlived the program that started it. So the stop is never
        // known to be complete.
        var isInReach = _job is { } || (KillTree() && !OperatingSystem.IsWindows());
        // A program that has ended starts nothing more, so what is there now is all that it left.
        var hadLeftOther = HasOther();
        _ = KillRest();
        return (isInReach, hadLeftOther);
    }

    /// <summary>Waits for everything that <see cref="Kill"/> reaches to end, and kills what was started since.</summary>
    /// <returns>Whether all of it has ended.</returns>
    public Task<bool> HasStoppedAsync(CancellationToken limit) => IsSoonAsync(() => !KillRest() && HasEnded(), limit);

    /// <summary>
    /// Whether nothing has the captured output open any more. On Linux and macOS, only this shows a program that moved to a
    /// session of its own and whose starter has ended. On Windows, nothing leaves the job.
    /// </summary>
    public Task<bool> IsOutputReleasedAsync(CancellationToken limit) =>
        IsSoonAsync(() => _session is null || !(UnixPipe.HasWriter(Process.StandardOutput) || UnixPipe.HasWriter(Process.StandardError)), limit);

    // Temporary.
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public bool Lists(int id) => _job!.Lists(id);

    // Temporary.
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public Task<bool> StopAsBeforeAsync(CancellationToken limit)
    {
        _ = Process.HasExited;
        return IsSoonAsync(() => !_job!.KillAsBefore() && HasEnded(), limit);
    }

    public void Dispose()
    {
        if (OperatingSystem.IsWindows())
        {
            _job?.Dispose();
        }

        // .NET leaves these open once something has read from them.
        if (Process.StartInfo.RedirectStandardOutput)
        {
            Process.StandardOutput.Dispose();
            Process.StandardError.Dispose();
        }

        Process.Dispose();
    }

    /// <summary>Looks at a condition until it holds, or until the limit.</summary>
    private static async Task<bool> IsSoonAsync(Func<bool> condition, CancellationToken limit)
    {
        while (!condition())
        {
            if (limit.IsCancellationRequested)
            {
                return false;
            }

            await Task.Delay(s_pollInterval, CancellationToken.None).ConfigureAwait(false);
        }

        return true;
    }

    private static Process StartOnUnix(ProcessStartInfo start)
    {
        try
        {
            return Process.Start(start)!;
        }
        catch (Win32Exception exception) when (OperatingSystem.IsLinux() && exception.NativeErrorCode is NotSupported)
        {
            // Linux before 5.11 cannot keep files from a program in this way, and a container can forbid it.
            start.InheritedHandles = null;
            return Process.Start(start)!;
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static WindowsJob? Resume(Process suspended)
    {
        WindowsJob? job = null;
        try
        {
            job = WindowsJob.TryCreate(suspended.SafeHandle);
            suspended.SafeHandle.Resume();
            return job;
        }
        catch
        {
            suspended.Kill();
            suspended.Dispose();
            job?.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Whether the program has ended, and not only set its exit code. Until then, Windows keeps its files open.
    /// </summary>
    private bool HasEnded() => Process.WaitForExit(0);

    /// <summary>Whether something that the program started is running. It is also true if the system does not say.</summary>
    private bool HasOther() =>
        OperatingSystem.IsWindows() ? _job?.HasOther(Process.Id) is not false : _session?.HasOther(Process.HasExited, OperatingSystem.IsLinux()) is true;

    private bool KillRest() => OperatingSystem.IsWindows() ? _job?.Kill() is true : _session?.Kill(Process.HasExited) is true;

    private bool KillTree()
    {
        try
        {
            if (!Process.HasExited)
            {
                Process.Kill(entireProcessTree: true);
            }

            return true;
        }
        catch (Exception exception) when (exception is AggregateException or Win32Exception or InvalidOperationException)
        {
            // Something in the tree belongs to another user, for example.
            return false;
        }
        catch (IOException)
        {
            // To find the tree, .NET opens files, and this program can have too many open. To stop the program alone needs none.
            KillAlone();
            return false;
        }
    }

    private void KillAlone()
    {
        try
        {
            Process.Kill();
        }
        catch (Win32Exception)
        {
            // It belongs to another user.
        }
    }
}
