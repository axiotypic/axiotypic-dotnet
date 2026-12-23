// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using System.CommandLine.Invocation;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Axiotypic.CommandLine;

// Each command that takes a signal sends it to this process, as a terminal does for Ctrl+C.
var signal = new Argument<PosixSignal>("signal");

var stop = new Command("stop", "Ends as soon as it is canceled.") { signal };
stop.SetAction(async (parsed, cancellationToken) =>
{
    Signals.Raise(parsed.GetValue(signal));
    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
});

var finish = new Command("finish", "Ends in its own way after it is canceled.") { signal };
finish.SetAction(async (parsed, cancellationToken) =>
{
    Signals.Raise(parsed.GetValue(signal));
    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    await parsed.InvocationConfiguration.Output.WriteLineAsync("finished", CancellationToken.None).ConfigureAwait(false);
    return 3;
});

var hang = new Command("hang", "Never ends.") { signal };
hang.SetAction(async (parsed, _) =>
{
    Signals.Raise(parsed.GetValue(signal));
    await Task.Delay(Timeout.InfiniteTimeSpan, CancellationToken.None).ConfigureAwait(false);
});

var block = new Command("block", "Is canceled twice before its first await, and then takes a while to end.") { signal };
block.SetAction(async (parsed, cancellationToken) =>
{
    Signals.Raise(parsed.GetValue(signal));
    cancellationToken.WaitHandle.WaitOne();
    Signals.Raise(parsed.GetValue(signal));
    await Task.Delay(TimeSpan.FromMilliseconds(500), CancellationToken.None).ConfigureAwait(false);
    await parsed.InvocationConfiguration.Output.WriteLineAsync("finished", CancellationToken.None).ConfigureAwait(false);
    return 3;
});

var lines = new Command("lines", "Writes more than a pipe can hold.");
lines.SetAction(async (parsed, cancellationToken) =>
{
    for (var i = 0; i < 100_000; i++)
    {
        await parsed.InvocationConfiguration.Output.WriteLineAsync($"line {i}", cancellationToken).ConfigureAwait(false);
    }

    await parsed.InvocationConfiguration.Error.WriteLineAsync("wrote every line", cancellationToken).ConfigureAwait(false);
    return 3;
});

var root = new RootCommand("Ends in many ways.")
{
    stop, finish, hang, block, lines, new Option<bool>("--stop") { Action = new StoppingAction() },
};
root.Add(new Directive("stop") { Action = new StoppingAction() });

return await new CommandLineRunner(root)
{
    ParseErrorExitCode = 64,
    FailureExitCode = 70,
    CancellationExitCode = 75,
    CancellationTimeout = args is ["hang", ..] ? TimeSpan.FromMilliseconds(300) : TimeSpan.FromSeconds(20),
}.RunAsync(args).ConfigureAwait(false);

/// <summary>Ends as soon as it is canceled, as the command does.</summary>
internal sealed class StoppingAction : AsynchronousCommandLineAction
{
    public override async Task<int> InvokeAsync(ParseResult parseResult, CancellationToken cancellationToken = default)
    {
        Signals.Raise(PosixSignal.SIGINT);
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
        return 0;
    }
}

/// <summary>Sends signals to this process.</summary>
internal static partial class Signals
{
    public static void Raise(PosixSignal signal)
    {
        if (!OperatingSystem.IsWindows())
        {
            using var self = Process.GetCurrentProcess();
            self.SafeHandle.Signal(signal);
            return;
        }

        // Windows can only send Ctrl+C to every process on a console, so the tests start this one on its own. A process can
        // also inherit that Ctrl+C is off, and the first call turns it on again.
        if (signal != PosixSignal.SIGINT || !SetConsoleCtrlHandler(0, false) || !GenerateConsoleCtrlEvent(0, 0))
        {
            throw new InvalidOperationException($"Could not send {signal}.");
        }
    }

    [LibraryImport("kernel32", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static safe partial bool SetConsoleCtrlHandler(nint handler, [MarshalAs(UnmanagedType.Bool)] bool add);

    [LibraryImport("kernel32", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static safe partial bool GenerateConsoleCtrlEvent(uint controlEvent, uint processGroup);
}
