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

    /// <summary>Starts it. Once this returns, the new process is there and the thread that starts it is blocked.</summary>
    public HeldUpStart()
    {
        // Before it runs, the new process opens a named pipe that nothing writes to, and waits there. The thread that starts it
        // waits for that in the kernel, and no signal but one that ends it gets through.
        Check(MakePipe(_pipe, UserOnly) is 0 ? 0 : Marshal.GetLastPInvokeError());
        var actions = new byte[ActionsLength];
        Check(InitializeActions(actions));
        Check(AddOpen(actions, 0, _pipe, 0, 0));
        string? starter = null;
        _starter = new Thread(() =>
        {
            Volatile.Write(ref starter, File.ResolveLinkTarget("/proc/thread-self", returnFinalTarget: false)!.FullName);
            _ = Start(out _, "true", actions, 0, ["true", null], 0);
        })
        { IsBackground = true };
        _starter.Start();

        // A thread that is blocked is not enough. On a machine with little free memory, this one can wait for a disk before it gets
        // to the start. A request to stop would then come before the start, and not hold it up. So look for the new process first.
        var watch = Stopwatch.StartNew();
        while (!HasChild() || !IsBlocked(Volatile.Read(ref starter)!))
        {
            if (watch.Elapsed > s_limit)
            {
                throw new TimeoutException("The start of the program is not held up.");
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

    /// <summary>Whether this program has started a process that is still there. It starts no other before this one.</summary>
    private static bool HasChild() => LinuxProcess.Ids().Any(id => LinuxProcess.Find(id)?.Parent == Environment.ProcessId);

    /// <summary>Whether a thread waits in the kernel, where no signal but one that ends it gets through.</summary>
    /// <param name="thread">Its directory in /proc.</param>
    private static bool IsBlocked(string thread) => File.ReadAllText($"{thread}/stat").Contains(") D ", StringComparison.Ordinal);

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
