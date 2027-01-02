// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;
using Axiotypic.Processes;

/// <summary>Holds up the start of a program on Linux, so that the thread that starts it is blocked.</summary>
internal sealed partial class HeldUpStart : IDisposable
{
    // More than the C library needs for a list of what to do with files.
    private const int ActionsLength = 512;

    // Read and write for the user only.
    private const int UserOnly = 0x180;

    // Far longer than either wait takes, and shorter than the tests wait.
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(20);

    private readonly string _pipe = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly Thread _starter;

    /// <summary>Starts it. The thread is blocked once this returns.</summary>
    public HeldUpStart()
    {
        // Before it runs, the new process opens a named pipe that nothing writes to, and waits there. The thread that starts it
        // waits for that in the kernel, and no signal but one that ends it gets through.
        Check(MakePipe(_pipe, UserOnly) is 0 ? 0 : Marshal.GetLastPInvokeError());
        var actions = new byte[ActionsLength];
        Check(InitializeActions(actions));
        Check(AddOpen(actions, 0, _pipe, 0, 0));
        _starter = new Thread(() => Start(out _, "true", actions, 0, ["true", null], 0)) { IsBackground = true };
        _starter.Start();
        var watch = Stopwatch.StartNew();
        // Another thread can be blocked for a moment too, by a disk for example. So look for the new process first.
        while (!(IsNewProcessWaiting() && IsAnyThreadBlocked()))
        {
            if (watch.Elapsed > s_limit)
            {
                throw new TimeoutException("The thread that starts the program is not blocked.");
            }

            Thread.Sleep(1);
        }
    }

    /// <summary>Lets the start go on, and waits until it is over.</summary>
    public void Dispose()
    {
        // A stop can have killed the new process. To open the pipe only for writing would then wait forever, because nothing opens
        // it for reading any more. Linux never waits if a program opens a pipe for both. The new process may have to open it again
        // after a pause, so it stays open until that is done.
        using (File.OpenHandle(_pipe, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            if (!_starter.Join(s_limit))
            {
                throw new TimeoutException("The start of the program did not go on.");
            }
        }

        File.Delete(_pipe);
    }

    private static bool IsAnyThreadBlocked() =>
        Directory.GetDirectories("/proc/self/task").Any(thread => File.ReadAllText($"{thread}/stat").Contains(") D ", StringComparison.Ordinal));

    // Until it runs its program, it sleeps only to wait for the pipe.
    private static bool IsNewProcessWaiting() =>
        LinuxProcess.Ids().Select(LinuxProcess.Find).Any(process => process is { IsCopy: true, State: 'S' } && process.Value.Parent == Environment.ProcessId);

    private static void Check(int error)
    {
        if (error is not 0)
        {
            throw new InvalidOperationException($"Could not start a program that is held up: error {error}.");
        }
    }

    [LibraryImport("libc", EntryPoint = "mkfifo", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static safe partial int MakePipe(string path, int mode);

    [LibraryImport("libc", EntryPoint = "posix_spawn_file_actions_init")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static safe partial int InitializeActions([In, Out] byte[] actions);

    [LibraryImport("libc", EntryPoint = "posix_spawn_file_actions_addopen", StringMarshalling = StringMarshalling.Utf8)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static safe partial int AddOpen([In, Out] byte[] actions, int file, string path, int flags, int mode);

    [LibraryImport("libc", EntryPoint = "posix_spawnp", StringMarshalling = StringMarshalling.Utf8)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static safe partial int Start(out int id, string program, [In] byte[] actions, nint attributes, string?[] arguments, nint environment);
}
