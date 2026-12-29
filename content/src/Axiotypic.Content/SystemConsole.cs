// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Axiotypic.Content;

/// <summary>The console of this process.</summary>
[UnsupportedOSPlatform("browser")]
internal sealed partial class SystemConsole : IConsole, IProgressConsole
{
    // From https://learn.microsoft.com/windows/console/setconsolemode and getstdhandle.
    private const int StandardOutput = -11;
    private const int StandardError = -12;
    private const uint ProcessedOutput = 0x1;
    private const uint VirtualTerminalProcessing = 0x4;

    private SystemConsole()
    {
    }

    public static SystemConsole Instance { get; } = new();

    public TextWriter Out => Console.Out;

    public bool IsOutputRedirected => Console.IsOutputRedirected;

    public TextWriter Error => Console.Error;

    public bool IsErrorRedirected => Console.IsErrorRedirected;

    public Encoding OutputEncoding => Console.OutputEncoding;

    public int? WindowWidth
    {
        get
        {
            try
            {
                return Console.WindowWidth;
            }
            catch (IOException)
            {
                return null;
            }
        }
    }

    public (int? Width, int? Height) ErrorWindow
    {
        get
        {
            if (!OperatingSystem.IsWindows())
            {
                return UnixErrorWindow();
            }

            try
            {
                return (Console.WindowWidth, Console.WindowHeight);
            }
            catch (IOException)
            {
                return default;
            }
        }
    }

    public bool TryUseEscapes() =>
        OperatingSystem.IsWindows() ? TryTurnOnEscapes(StandardOutput) : Environment.GetEnvironmentVariable("TERM") is not (null or "" or "dumb");

    public bool TryUseErrorEscapes() => !OperatingSystem.IsWindows() || TryTurnOnEscapes(StandardError);

    private static (int? Width, int? Height) UnixErrorWindow()
    {
        // Console can use standard output or input for the size. Both can be pipes while standard error is a terminal.
        // Ask descriptor 2 directly each time, even when the runtime does not listen for window changes.
        const int Error = 2;
        const nuint Linux = 0x5413; // TIOCGWINSZ in asm-generic/ioctls.h
        const nuint Mac = 0x40087468; // _IOR('t', 104, struct winsize) in sys/ttycom.h
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
        {
            return default;
        }

        var result = OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.Arm64
            ? NativeMethods.MacWindow(Error, Mac, 0, 0, 0, 0, 0, 0, out var size)
            : NativeMethods.Window(Error, OperatingSystem.IsMacOS() ? Mac : Linux, out size);
        return result == 0 ? (size.Columns, size.Rows) : default;
    }

    [SupportedOSPlatform("windows")]
    private static bool TryTurnOnEscapes(int kind)
    {
        const uint Needed = ProcessedOutput | VirtualTerminalProcessing;
        var output = NativeMethods.GetStdHandle(kind);
        return NativeMethods.GetConsoleMode(output, out var mode) && ((mode & Needed) == Needed || NativeMethods.SetConsoleMode(output, mode | Needed));
    }

    // The first two fields of struct winsize. The other four bytes hold the size in pixels.
    [StructLayout(LayoutKind.Sequential, Size = 8)]
    private struct WindowSize
    {
        public ushort Rows;
        public ushort Columns;
    }

    private static partial class NativeMethods
    {
        [LibraryImport("libc", EntryPoint = "ioctl")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static safe partial int Window(int file, nuint request, out WindowSize size);

        // On Apple Silicon the variable arguments of ioctl start on the stack, after the eight argument registers.
        [LibraryImport("libc", EntryPoint = "ioctl")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static safe partial int MacWindow(
            int file, nuint request, nint x2, nint x3, nint x4, nint x5, nint x6, nint x7, out WindowSize size);

        [LibraryImport("kernel32")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static safe partial nint GetStdHandle(int kind);

        [LibraryImport("kernel32")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static safe partial bool GetConsoleMode(nint console, out uint mode);

        [LibraryImport("kernel32")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static safe partial bool SetConsoleMode(nint console, uint mode);
    }
}
