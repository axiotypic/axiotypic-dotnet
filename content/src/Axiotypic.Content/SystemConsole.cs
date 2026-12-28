// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Axiotypic.Content;

/// <summary>The console of this process.</summary>
[UnsupportedOSPlatform("browser")]
internal sealed partial class SystemConsole : IConsole
{
    // From https://learn.microsoft.com/windows/console/setconsolemode and getstdhandle.
    private const int StandardOutput = -11;
    private const uint ProcessedOutput = 0x1;
    private const uint VirtualTerminalProcessing = 0x4;

    private SystemConsole()
    {
    }

    public static SystemConsole Instance { get; } = new();

    public TextWriter Out => Console.Out;

    public bool IsOutputRedirected => Console.IsOutputRedirected;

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

    public bool TryUseEscapes() =>
        OperatingSystem.IsWindows() ? TryTurnOnEscapes() : Environment.GetEnvironmentVariable("TERM") is not (null or "" or "dumb");

    [SupportedOSPlatform("windows")]
    private static bool TryTurnOnEscapes()
    {
        const uint Needed = ProcessedOutput | VirtualTerminalProcessing;
        var output = NativeMethods.GetStdHandle(StandardOutput);
        return NativeMethods.GetConsoleMode(output, out var mode) && ((mode & Needed) == Needed || NativeMethods.SetConsoleMode(output, mode | Needed));
    }

    // Each call fails without harm if the process has no console, because the handle is then 0 or -1.
    private static partial class NativeMethods
    {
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
