// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

/// <summary>Holds back signals on Linux.</summary>
internal static partial class Signals
{
    // SIG_BLOCK and SIG_SETMASK.
    private const int Block = 0;
    private const int Set = 2;

    // The size of a set of signals in the C library.
    private const int SetLength = 128;

    /// <summary>
    /// Runs a function while this thread holds back all signals, as the C library does while it starts a process. What the
    /// function starts holds them back too.
    /// </summary>
    public static T WhileHeld<T>(Func<T> function)
    {
        var all = new byte[SetLength];
        Array.Fill(all, byte.MaxValue);
        var before = new byte[SetLength];
        SetMask(Block, all, before);
        try
        {
            return function();
        }
        finally
        {
            SetMask(Set, before, all);
        }
    }

    /// <summary>
    /// Waits for a value without a moment of sleep, as a thread that starts a process does not sleep either. So this is compiled
    /// once and for all before it runs, because .NET can sleep when it compiles a loop again.
    /// </summary>
    /// <param name="value">What to wait for.</param>
    /// <param name="hasBegun">Is set at the start.</param>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static bool SpinUntil(ref bool value, ref bool hasBegun)
    {
        Volatile.Write(ref hasBegun, true);
        while (!Volatile.Read(ref value))
        {
            Thread.SpinWait(1);
        }

        return true;
    }

    private static void SetMask(int how, byte[] signals, byte[] before)
    {
        if (ChangeMask(how, signals, before) is not 0 and var error)
        {
            throw new InvalidOperationException($"Could not change which signals are held back: error {error}.");
        }
    }

    [LibraryImport("libc", EntryPoint = "pthread_sigmask")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static safe partial int ChangeMask(int how, [In] byte[] signals, [Out] byte[] before);
}
