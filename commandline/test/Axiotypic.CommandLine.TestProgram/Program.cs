// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using System.CommandLine.Invocation;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.CommandLine;
using Axiotypic.Content;

Signals.TurnOn();
if (args is ["list", ..])
{
    CodePage.Set437();
}

if (args is ["progress", "--busy"])
{
    ThreadPool.GetMinThreads(out _, out var ports);
    ThreadPool.GetMaxThreads(out _, out var maxPorts);
    if (!ThreadPool.SetMinThreads(1, ports) || !ThreadPool.SetMaxThreads(1, maxPorts))
    {
        throw new InvalidOperationException("Could not limit the thread pool to one worker.");
    }
}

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

var block = new Command("block", "Is canceled twice before its first await, and waits for a line to end.") { signal };
block.SetAction(async (parsed, cancellationToken) =>
{
    Signals.Raise(parsed.GetValue(signal));
    cancellationToken.WaitHandle.WaitOne();
    Signals.Raise(parsed.GetValue(signal));
    await Console.In.ReadLineAsync(CancellationToken.None).ConfigureAwait(false);
    await parsed.InvocationConfiguration.Output.WriteLineAsync("finished", CancellationToken.None).ConfigureAwait(false);
    return 3;
});

var stall = new Command("stall", "Never reaches its first await.") { signal };
stall.SetAction((parsed, _) =>
{
    Signals.Raise(parsed.GetValue(signal));
    Block();
    return Task.CompletedTask;
});

var callback = new Command("callback", "Never ends, and neither does what it does when it is canceled.") { signal };
callback.SetAction(async (parsed, cancellationToken) =>
{
    await using var registration = cancellationToken.Register(Block).ConfigureAwait(false);
    Signals.Raise(parsed.GetValue(signal));
    await Task.Delay(Timeout.InfiniteTimeSpan, CancellationToken.None).ConfigureAwait(false);
});

var flood = new Command("flood", "Writes errors until the pipe is full and nobody reads it.") { signal };
flood.SetAction(async (parsed, _) =>
{
    Signals.Raise(parsed.GetValue(signal));
    while (true)
    {
        await parsed.InvocationConfiguration.Error.WriteLineAsync("An error that nobody reads.", CancellationToken.None).ConfigureAwait(false);
    }
});

var before = new Command("before", "Has an option that gets the signal before the command starts.")
{
    new Option<bool>("--log") { Action = new StoppingAction(isTerminating: false) },
};
before.SetAction((parsed, cancellationToken) => parsed.InvocationConfiguration.Output.WriteLineAsync("started".AsMemory(), cancellationToken));

using var caller = new CancellationTokenSource();
var wait = new Command("wait", "Is canceled by the program that runs it, and not by a signal.") { signal };
wait.SetAction(async (_, cancellationToken) =>
{
    await caller.CancelAsync().ConfigureAwait(false);
    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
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

// A value that is wider than a terminal, and has letters that the code page of a console can lack.
var results = new ResultWriter<string[]>
{
    Content = (names, options) => RichContent.Create(TableBlock.Create(options, names, new ContentColumn<string>("Name", name => name))),
    Json = new ToolJson(new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).StringArray,
};
var format = results.CreateOption(OutputFormat.Text);
var name = new Argument<string>("name") { DefaultValueFactory = _ => string.Join(' ', Enumerable.Repeat("Åbo 東京", 50)) };
var list = new Command("list", "Writes a result.") { name, format };
list.SetAction((parsed, cancellationToken) => results.WriteAsync(
    [parsed.GetRequiredValue(name)], parsed.GetRequiredValue(format), parsed.InvocationConfiguration.Output, cancellationToken));

// An output that lacks most letters. The test chooses the temporary directory of this process.
var figure = new Command("figure", "Saves a figure.");
figure.SetAction(async (_, cancellationToken) =>
{
    var output = new StreamWriter(Console.OpenStandardOutput(), Encoding.ASCII);
    await using (output.ConfigureAwait(false))
    {
        var content = RichContent.Create(new ImageBlock("Counts by year", ImageSource.Svg(_ => { })));
        await new ResultWriter<RichContent> { Content = (result, _) => result, Files = SavedFiles.Always }
            .WriteAsync(content, OutputFormat.Text, output, cancellationToken).ConfigureAwait(false);
    }

    return 3;
});

var busy = new Option<bool>("--busy");
var progress = new Command("progress", "Shows counts while the command blocks its worker.") { busy };
progress.SetAction(async (parsed, cancellationToken) =>
{
    var onlyWorker = parsed.GetValue(busy);
    using var drawn = new ManualResetEventSlim();
    var reads = 0;
    var display = ProgressDisplay.Start(parsed, () =>
    {
        ThreadPool.GetAvailableThreads(out var workers, out _);
        if (++reads == 2)
        {
            drawn.Set();
        }

        return [new ProgressStep(onlyWorker ? "Free workers" : "A very long name for the terminal", workers)];
    });
    await using (display.ConfigureAwait(false))
    {
        if (onlyWorker)
        {
            // Keep the only worker occupied until the parent has read a progress line.
            _ = Console.ReadLine();
        }
        else
        {
            drawn.Wait(cancellationToken);
        }
    }

    return 3;
});

var yes = new Option<bool>("--yes");
var policy = new Option<NonInteractiveConfirmationHandling>("--policy");
var changeEncoding = new Option<bool>("--change-encoding") { Description = "Make .NET replace Console.In, which the runner got, before asking." };
var ask = new Command("ask", "Asks before it goes on.") { yes, policy, changeEncoding };
ask.SetAction(async (parsed, cancellationToken) =>
{
    if (parsed.GetValue(changeEncoding))
    {
        Console.InputEncoding = Encoding.UTF8;
    }

    return await Confirmation.AskAsync(parsed, "Proceed?", yes, parsed.GetValue(policy), cancellationToken).ConfigureAwait(false) ? 3 : 1;
});

var root = new RootCommand("Ends in many ways.")
{
    stop, finish, hang, stall, callback, flood, block, before, wait, lines, list, figure, progress, ask,
    new Option<bool>("--stop") { Action = new StoppingAction(isTerminating: true) },
};
root.Add(new Directive("stop") { Action = new StoppingAction(isTerminating: true) });

if (args is ["cycle"])
{
    // Walking this graph recursively would overflow the stack. Keep it out of the test process.
    var first = new Command("first");
    var second = new Command("second") { first };
    first.Add(second);
    root.Add(first);
    var cycle = new Command("cycle");
    cycle.SetAction((_, _) => Task.FromResult(3));
    root.Add(cycle);
}

var runner = new CommandLineRunner(root)
{
    ParseErrorExitCode = 64,
    FailureExitCode = 70,
    CancellationExitCode = 75,
    CancellationTimeout = args is ["hang" or "stall" or "callback" or "flood", ..] ? TimeSpan.FromMilliseconds(300) : TimeSpan.FromSeconds(20),
};
var exitCode = await (args is ["ask", "--change-encoding", ..]
    ? runner.RunAsync(args, Console.In, Console.Out, Console.Error, caller.Token)
    : runner.RunAsync(args, Console.Out, Console.Error, caller.Token)).ConfigureAwait(false);

// One more signal, between the end of the run and the end of the process.
if (args is ["finish" or "hang" or "stall" or "callback" or "wait", var last])
{
    Signals.Raise(Enum.Parse<PosixSignal>(last));
    await Task.Delay(TimeSpan.FromMilliseconds(200)).ConfigureAwait(false);
}

return exitCode;

static void Block() => Thread.Sleep(Timeout.Infinite);

/// <summary>Ends as soon as it is canceled, as the command does.</summary>
internal sealed class StoppingAction(bool isTerminating) : AsynchronousCommandLineAction
{
    public override bool Terminating => isTerminating;

    public override async Task<int> InvokeAsync(ParseResult parseResult, CancellationToken cancellationToken = default)
    {
        Signals.Raise(PosixSignal.SIGINT);
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
        return 0;
    }
}

[JsonSerializable(typeof(string[]))]
internal sealed partial class ToolJson : JsonSerializerContext;

/// <summary>Sets the code page of the console, so that a test on Windows does not depend on the computer's.</summary>
internal static partial class CodePage
{
    /// <summary>437 is the one that Windows has in the United States. Without it a console there can also have UTF-8.</summary>
    public static void Set437()
    {
        if (OperatingSystem.IsWindows() && !SetConsoleOutputCP(437))
        {
            throw new InvalidOperationException("Could not set the code page.");
        }
    }

    [LibraryImport("kernel32", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static safe partial bool SetConsoleOutputCP(uint codePage);
}

/// <summary>Sends signals to this process.</summary>
internal static partial class Signals
{
    /// <summary>
    /// A process on Windows can inherit that Ctrl+C is off. Windows holds this call back while it handles a signal, so it
    /// has to come before the first one.
    /// </summary>
    public static void TurnOn()
    {
        if (OperatingSystem.IsWindows() && !SetConsoleCtrlHandler(0, false))
        {
            throw new InvalidOperationException("Could not turn Ctrl+C on.");
        }
    }

    public static void Raise(PosixSignal signal)
    {
        if (!OperatingSystem.IsWindows())
        {
            using var self = Process.GetCurrentProcess();
            self.SafeHandle.Signal(signal);
            return;
        }

        // Windows can only send Ctrl+C to every process on a console, so the tests start this one on its own.
        if (signal != PosixSignal.SIGINT || !GenerateConsoleCtrlEvent(0, 0))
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
