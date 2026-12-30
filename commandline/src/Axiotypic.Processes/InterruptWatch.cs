// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Axiotypic.Processes;

/// <summary>
/// Sees whether the user presses Ctrl+C while a program runs in the terminal. The terminal sends it to that program too, so
/// the program has then been asked to end.
/// </summary>
internal sealed class InterruptWatch : IDisposable
{
    private readonly PosixSignalRegistration _registration;

    // When the last one came, or 0.
    private long _last;

    public InterruptWatch()
    {
        // This only looks. Whether the signal ends this program is for others to say. The last to register is called first, so
        // this knows of the signal before a handler that was there before the run can cancel it.
        _registration = PosixSignalRegistration.Create(PosixSignal.SIGINT, _ => Volatile.Write(ref _last, Stopwatch.GetTimestamp()));
    }

    /// <summary>
    /// Whether the user pressed Ctrl+C in the time before now. One from longer ago does not count, because the program can
    /// deal with it in its own way and go on, as a shell does.
    /// </summary>
    public bool HasSeenWithin(TimeSpan time) => Volatile.Read(ref _last) is not 0 and var last && Stopwatch.GetElapsedTime(last) <= time;

    public void Dispose() => _registration.Dispose();
}
