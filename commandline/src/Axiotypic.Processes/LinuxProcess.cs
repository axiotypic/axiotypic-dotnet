// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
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

    /// <summary>The process with a number, or <see langword="null"/> if there is none that this program can see.</summary>
    /// <exception cref="IOException">This program has too many files open.</exception>
    public static LinuxProcess? Find(int id) => Read(id, $"/proc/{id}/stat");

    /// <summary>
    /// How far a process has come since it got the signal to stop. One that gets it while it starts another process finishes
    /// that first.
    /// </summary>
    /// <exception cref="IOException">This program has too many files open.</exception>
    public static StopProgress GetStopProgress(int id)
    {
        var progress = StopProgress.AtRest;
        try
        {
            foreach (var thread in Directory.EnumerateDirectories($"/proc/{id}/task"))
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
        catch (Exception exception) when (IsOutOfSight(exception))
        {
            return StopProgress.AtRest;
        }

        return progress;
    }

    private static bool HasEnded(char state) => state is 'Z' or 'X' or 'x';

    /// <summary>
    /// Whether a process has ended since, or is not for this program to see. The last case is the system's own number, which
    /// .NET passes on when the process ends between the opening and the reading.
    /// </summary>
    private static bool IsOutOfSight(Exception exception) =>
        exception is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException || exception.HResult is UnixSignal.NoSuchProcess;

    private static LinuxProcess? Read(int id, string path)
    {
        try
        {
            using var file = File.OpenHandle(path);
            Span<byte> text = stackalloc byte[MaxLength];
            return Parse(id, Encoding.UTF8.GetString(text[..RandomAccess.Read(file, text, 0)]));
        }
        catch (Exception exception) when (IsOutOfSight(exception))
        {
            return null;
        }
    }

    /// <summary>Reads the text of a /proc/[id]/stat.</summary>
    internal static LinuxProcess? Parse(int id, string status)
    {
        // The name, in parentheses, can hold any character. The state, the parent, the group and the session follow, and
        // the number of threads is the eighteenth.
        var fields = status[(status.LastIndexOf(')', StringComparison.Ordinal) + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length < 18)
        {
            return null;
        }

        return new LinuxProcess(id, Number(1), Number(3), fields[0][0], Number(17));

        int Number(int index) => int.Parse(fields[index], CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// A handle that stays with the process that has the number now, even if that one ends and the number goes to another. It
    /// is invalid if there is no such process, and always on Linux before 5.3.
    /// </summary>
    public static SafeFileHandle Open(int id) => new(SystemCall(OpenProcess, id, 0, 0, 0), ownsHandle: true);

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
