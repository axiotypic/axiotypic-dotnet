// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Axiotypic.Processes;

/// <summary>A process as Linux shows it in /proc.</summary>
/// <param name="Id">Its number.</param>
/// <param name="Parent">The number of the process that started it, or that took it over when that one ended.</param>
/// <param name="Group">The number of its process group.</param>
/// <param name="Session">The number of its session.</param>
/// <param name="State">What it does, as a letter. If it has threads, this is of the first.</param>
/// <param name="Flags">What else Linux notes about it, with a bit for each. If it has threads, this is of the first.</param>
/// <param name="Time">How much processor time it has used.</param>
/// <param name="Threads">How many threads it has.</param>
/// <param name="Held">The signals that it holds back, with a bit for each. If it has threads, this is of the first.</param>
/// <param name="Ignored">The signals that it ignores, with a bit for each.</param>
/// <param name="Handled">The signals that it has a function for, with a bit for each. Any other that it does not ignore has its usual effect.</param>
internal readonly partial record struct LinuxProcess(
    int Id, int Parent, int Group, int Session, char State, long Flags, TimeSpan Time, int Threads, long Held, long Ignored, long Handled)
{
    // The 31 signals that this shows, but for SIGKILL and SIGSTOP, which nothing can hold back.
    private const long AllSignals = 0x7FFF_FFFF & ~(1L << (9 - 1)) & ~(1L << (19 - 1));

    // PF_FORKNOEXEC, which is set until a new process runs a program.
    private const long HasNoProgram = 0x40;

    // Linux shows times in hundredths of a second on every processor that .NET runs on.
    private const long TicksPerUnit = TimeSpan.TicksPerSecond / 100;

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

    /// <summary>
    /// Whether it holds back all signals while it sleeps. It then never lets them through, because it leaves them to another
    /// thread or waits for one in another way. If it has threads, this is of the first.
    /// </summary>
    public bool IsAsleepHoldingSignals => State is 'S' && IsHoldingAll;

    /// <summary>
    /// Whether it is still a copy of the process that started it. Most then run a program, and Linux forgets the functions for
    /// signals.
    /// </summary>
    public bool IsCopy => (Flags & HasNoProgram) is not 0;

    /// <summary>Whether a signal has its usual effect on it, which for most is to end it.</summary>
    public bool IsOpenTo(int signal) => ((Ignored | Handled) & (1L << (signal - 1))) is 0;

    /// <summary>Whether it ignores a signal.</summary>
    public bool IsIgnoring(int signal) => (Ignored & (1L << (signal - 1))) is not 0;

    /// <summary>Whether it has a function for a signal.</summary>
    public bool IsHandling(int signal) => (Handled & (1L << (signal - 1))) is not 0;

    /// <summary>
    /// Whether it may be about to run a program. Until then, it has the function of its starter for the request to end, which can
    /// take the request without any effect on that program.
    /// </summary>
    /// <param name="limit">How much processor time it can have used. A copy with other work to do soon uses more.</param>
    public bool IsStarting(TimeSpan limit) =>
        // On its way to a program, a copy has nothing to sleep for.
        IsCopy && IsRunning && State is not 'S' && IsHandling(UnixSignal.Terminate) && Time <= limit;

    private bool IsHoldingAll => (Held & AllSignals) == AllSignals;

    /// <summary>The numbers of all processes.</summary>
    public static IEnumerable<int> Ids() =>
        Directory.EnumerateDirectories("/proc")
            .Select(directory => int.TryParse(Path.GetFileName(directory), NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0)
            .Where(id => id > 0);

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

    /// <summary>
    /// Whether a thread of a process holds back all signals for the moment. Newer C libraries do that while they start another
    /// process.
    /// </summary>
    /// <param name="id">The number of the process.</param>
    /// <param name="sleepers">
    /// The threads that do so while they sleep, as in <see cref="IsAsleepHoldingSignals"/>. They do not count. This adds those
    /// that it finds, because once they have stopped, nothing shows that they slept.
    /// </param>
    /// <exception cref="IOException">This program has too many files open.</exception>
    public static bool IsHoldingSignals(int id, HashSet<int> sleepers)
    {
        try
        {
            foreach (var directory in Directory.EnumerateDirectories($"/proc/{id}/task"))
            {
                var thread = int.Parse(Path.GetFileName(directory), CultureInfo.InvariantCulture);
                if (Read(thread, $"{directory}/stat") is not { IsHoldingAll: true } status || HasEnded(status.State))
                {
                    continue;
                }

                if (status.IsAsleepHoldingSignals)
                {
                    _ = sleepers.Add(thread);
                }
                else if (!sleepers.Contains(thread))
                {
                    return true;
                }
            }
        }
        catch (Exception exception) when (HasDisappeared(exception) || exception is UnauthorizedAccessException)
        {
            // It has ended, or belongs to another user.
        }

        return false;
    }

    /// <summary>Whether a signal was sent to a process as a whole, and has not had its effect yet.</summary>
    /// <exception cref="IOException">This program has too many files open.</exception>
    public static bool IsSignalWaiting(int id, int signal)
    {
        const string Name = "ShdPnd:";
        try
        {
            var line = File.ReadLines($"/proc/{id}/status").FirstOrDefault(line => line.StartsWith(Name, StringComparison.Ordinal));
            return ulong.TryParse(line.AsSpan(line is null ? 0 : Name.Length).Trim(), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var waiting) &&
                (waiting & (1UL << (signal - 1))) is not 0;
        }
        catch (Exception exception) when (HasDisappeared(exception) || exception is UnauthorizedAccessException)
        {
            // It has ended, or belongs to another user.
            return false;
        }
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

    /// <summary>Reads the state, parent, group, session, flags, times, thread count and signals from /proc/[id]/stat.</summary>
    internal static LinuxProcess? Parse(int id, ReadOnlySpan<byte> status)
    {
        // A name may contain spaces and parentheses, and its bytes need not be UTF-8.
        var end = status.LastIndexOf((byte)')');
        if (end < 0)
        {
            return null;
        }

        // The state is the first field after the name and the flags are the seventh. The twelfth and the thirteenth are the times
        // in the program and in the system, and the eighteenth is the thread count. The thirtieth to the last one here are the
        // signals that are held back, ignored and handled.
        var rest = status[(end + 1)..];
        Span<Range> fields = stackalloc Range[32];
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
            !int.TryParse(rest[fields[2]], CultureInfo.InvariantCulture, out var group) ||
            !int.TryParse(rest[fields[3]], CultureInfo.InvariantCulture, out var session) ||
            !long.TryParse(rest[fields[6]], CultureInfo.InvariantCulture, out var flags) ||
            !long.TryParse(rest[fields[11]], CultureInfo.InvariantCulture, out var programTime) ||
            !long.TryParse(rest[fields[12]], CultureInfo.InvariantCulture, out var systemTime) ||
            !int.TryParse(rest[fields[17]], CultureInfo.InvariantCulture, out var threads) ||
            !long.TryParse(rest[fields[29]], CultureInfo.InvariantCulture, out var held) ||
            !long.TryParse(rest[fields[30]], CultureInfo.InvariantCulture, out var ignored) ||
            !long.TryParse(rest[fields[31]], CultureInfo.InvariantCulture, out var caught))
        {
            return null;
        }

        var time = TimeSpan.FromTicks((programTime + systemTime) * TicksPerUnit);
        return new LinuxProcess(id, parent, group, session, (char)rest[fields[0]][0], flags, time, threads, held, ignored, caught);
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
