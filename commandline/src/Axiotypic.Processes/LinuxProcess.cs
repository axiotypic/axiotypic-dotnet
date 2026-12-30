// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Axiotypic.Processes;

/// <summary>A process as Linux shows it in /proc.</summary>
/// <param name="Id">Its number.</param>
/// <param name="Parent">The number of the process that started it, or that took it over when that one ended.</param>
/// <param name="Session">The number of its session.</param>
/// <param name="State">What it does, as a letter. If it has threads, this is of the first.</param>
/// <param name="Threads">How many threads it has.</param>
internal readonly partial record struct LinuxProcess(int Id, int Parent, int Session, char State, int Threads)
{
    // Far more than the longest text, which has about 50 numbers.
    private const int MaxLength = 4096;

    // pidfd_open and pidfd_send_signal, which have the same numbers on every processor that .NET runs on.
    private const int OpenProcess = 434;
    private const int SignalProcess = 424;

    // ENOSYS, returned by kernels without pidfd_open.
    public const int NotImplemented = 38;

    /// <summary>
    /// Whether it has not ended yet. Linux also lists a process that has ended until its parent collects it, and in a
    /// container nothing may. One whose first thread has ended while others go on looks the same, but for their number.
    /// </summary>
    public bool IsRunning => !HasEnded(State) || Threads > 1;

    /// <summary>The numbers of all processes.</summary>
    public static IEnumerable<int> Ids() =>
        Directory.EnumerateDirectories("/proc")
            .Select(directory => int.TryParse(Path.GetFileName(directory), NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0)
            .Where(id => id > 0);

    /// <summary>Those of all processes that this program can see and that have not ended.</summary>
    public static IEnumerable<LinuxProcess> Running() => Ids().Select(Find).OfType<LinuxProcess>().Where(process => process.IsRunning);

    /// <summary>The process with a number, or <see langword="null"/> if there is none that this program can see.</summary>
    /// <exception cref="IOException">This program has too many files open.</exception>
    public static LinuxProcess? Find(int id)
    {
        try
        {
            return Read(id, $"/proc/{id}/stat");
        }
        catch (UnauthorizedAccessException)
        {
            // A system-wide scan can include processes that belong to other users.
            return null;
        }
    }

    /// <summary>
    /// How far a process has come since it got the signal to stop. One that gets it while it starts another process finishes
    /// that first.
    /// </summary>
    /// <exception cref="IOException">This program has too many files open.</exception>
    /// <exception cref="UnauthorizedAccessException">The system denied access to the threads of this process.</exception>
    public static StopProgress GetStopProgress(int id) => GetStopProgress(id, $"/proc/{id}/task");

    internal static StopProgress GetStopProgress(int id, string taskDirectory)
    {
        var progress = StopProgress.AtRest;
        try
        {
            foreach (var thread in Directory.EnumerateDirectories(taskDirectory))
            {
                if (Read(id, $"{thread}/stat") is not { State: var state } || state is 'T' or 't' || HasEnded(state))
                {
                    continue;
                }

                // The signal wakes a thread that sleeps in any other way.
                if (state is not 'D')
                {
                    return StopProgress.Running;
                }

                progress = StopProgress.Blocked;
            }
        }
        catch (Exception exception) when (HasDisappeared(exception))
        {
            return StopProgress.AtRest;
        }

        return progress;
    }

    private static bool HasEnded(char state) => state is 'Z' or 'X' or 'x';

    // .NET passes on the system's error number if the process ends between opening and reading the file.
    private static bool HasDisappeared(Exception exception) =>
        exception is FileNotFoundException or DirectoryNotFoundException || exception.HResult is UnixSignal.NoSuchProcess;

    private static LinuxProcess? Read(int id, string path)
    {
        try
        {
            using var file = File.OpenHandle(path);
            Span<byte> text = stackalloc byte[MaxLength];
            return Parse(id, text[..RandomAccess.Read(file, text, 0)]);
        }
        catch (Exception exception) when (HasDisappeared(exception))
        {
            return null;
        }
    }

    /// <summary>Reads the state, parent, session and thread count from /proc/[id]/stat.</summary>
    internal static LinuxProcess? Parse(int id, ReadOnlySpan<byte> status)
    {
        // A name may contain spaces and parentheses, and its bytes need not be UTF-8.
        var end = status.LastIndexOf((byte)')');
        if (end < 0)
        {
            return null;
        }

        // The state is the first field after the name and the thread count is the eighteenth.
        var rest = status[(end + 1)..];
        Span<Range> fields = stackalloc Range[18];
        var count = 0;
        foreach (var range in rest.Split((byte)' '))
        {
            if (!rest[range].IsEmpty)
            {
                fields[count++] = range;
                if (count == fields.Length)
                {
                    break;
                }
            }
        }

        if (count < fields.Length || rest[fields[0]].Length != 1 ||
            !int.TryParse(rest[fields[1]], CultureInfo.InvariantCulture, out var parent) ||
            !int.TryParse(rest[fields[3]], CultureInfo.InvariantCulture, out var session) ||
            !int.TryParse(rest[fields[17]], CultureInfo.InvariantCulture, out var threads))
        {
            return null;
        }

        return new LinuxProcess(id, parent, session, (char)rest[fields[0]][0], threads);
    }

    /// <summary>
    /// A handle that stays with the process that has the number now, even if that one ends and the number goes to another. It
    /// is invalid on failure, in which case <paramref name="error"/> gives the system's error number.
    /// </summary>
    public static SafeFileHandle Open(int id, out int error)
    {
        var descriptor = SystemCall(OpenProcess, id, 0, 0, 0);
        error = Marshal.GetLastPInvokeError();
        return new SafeFileHandle(descriptor, ownsHandle: true);
    }

    /// <summary>
    /// Sends a signal to the process that a handle is of, and says whether that worked. If not,
    /// <see cref="UnixSignal.IsRefused"/> says more.
    /// </summary>
    public static bool Signal(SafeFileHandle process, int signal) => SystemCall(SignalProcess, process.DangerousGetHandle(), signal, 0, 0) is 0;

    // Not every C library has functions for these two calls.
    [LibraryImport("libc", EntryPoint = "syscall", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static safe partial nint SystemCall(nint number, nint first, nint second, nint third, nint fourth);
}
