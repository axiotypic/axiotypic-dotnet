// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Axiotypic.Processes;
using Microsoft.Win32.SafeHandles;

// Each argument is a step, and the steps run in order.
using var output = Console.OpenStandardOutput();
using var error = Console.OpenStandardError();
// What the program keeps until it ends.
List<object> held = [];
for (var i = 0; i < args.Length; i++)
{
    var separator = args[i].IndexOf(':', StringComparison.Ordinal);
    var (step, value) = separator < 0 ? (args[i], "") : (args[i][..separator], args[i][(separator + 1)..]);
    string[] rest = args[(i + 1)..];
    switch (step)
    {
        case "out":
            WriteLine(output, value);
            break;
        case "error":
            WriteLine(error, value);
            break;
        case "bytes":
            output.Write(Convert.FromHexString(value));
            break;
        case "error-bytes":
            error.Write(Convert.FromHexString(value));
            break;
        // This many lines of 100 characters to each stream. Each starts with its number.
        case "lines":
            using (var bufferedOutput = new BufferedStream(output, 1 << 16))
            using (var bufferedError = new BufferedStream(error, 1 << 16))
            {
                for (var line = 0; line < int.Parse(value, System.Globalization.CultureInfo.InvariantCulture); line++)
                {
                    var text = $"{line} ".PadRight(100, 'x');
                    WriteLine(bufferedOutput, text);
                    WriteLine(bufferedError, text);
                }
            }

            return 3;
        // This many bytes without the end of a line.
        case "no-line-end":
            var block = new byte[1 << 16];
            Array.Fill(block, (byte)'x');
            for (var left = int.Parse(value, System.Globalization.CultureInfo.InvariantCulture); left > 0; left -= block.Length)
            {
                output.Write(block.AsSpan(0, Math.Min(left, block.Length)));
            }

            break;
        case "id":
            WriteLine(output, $"id {Environment.ProcessId}");
            break;
        case "join-group":
            ProcessGroup.Join(int.Parse(value, System.Globalization.CultureInfo.InvariantCulture));
            break;
        // For a run whose output is not read. The name of the file is the number.
        case "id-in":
            await File.Create(Path.Combine(value, $"{Environment.ProcessId}")).DisposeAsync().ConfigureAwait(false);
            break;
        // The same, but the file stays open until the program ends.
        case "hold-in":
            held.Add(File.Create(Path.Combine(value, $"{Environment.ProcessId}")));
            break;
        // Lets no other program open this one.
        case "deny" when OperatingSystem.IsWindows():
            WindowsRights.DenyOthers();
            break;
        // Takes this many megabytes, which Windows needs time to take back once the program is killed.
        case "fill":
            var memory = new byte[int.Parse(value, System.Globalization.CultureInfo.InvariantCulture) * 1024 * 1024];
            Array.Fill(memory, (byte)1);
            held.Add(memory);
            break;
        // The arguments as they arrived, whatever they hold.
        case "arguments":
            foreach (var argument in rest)
            {
                WriteLine(output, Convert.ToHexString(Encoding.UTF8.GetBytes(argument)));
            }

            return 0;
        case "directory":
            WriteLine(output, Environment.CurrentDirectory);
            break;
        case "variable":
            WriteLine(output, Environment.GetEnvironmentVariable(value) ?? "(none)");
            break;
        case "input":
            using (var input = Console.OpenStandardInput())
            {
                await input.CopyToAsync(output).ConfigureAwait(false);
            }

            break;
        // Not for ever, so that a test that fails leaves nothing behind for long.
        case "wait":
            await Task.Delay(TimeSpan.FromMinutes(1)).ConfigureAwait(false);
            break;
        // Waits to be asked to end. It then takes this many milliseconds to clean up, and ends with 0. The second sends Ctrl+C
        // to every program in the terminal once it is ready, as the user does.
        case "clean-up":
        case "press-and-clean-up":
            using (var asked = new SemaphoreSlim(0))
            {
                void Ask(PosixSignalContext context)
                {
                    context.Cancel = true;
                    WriteLine(output, $"asked by {context.Signal}");
                    asked.Release();
                }

                using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Ask);
                using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, Ask);
                WriteLine(output, "ready");
                if (step is "press-and-clean-up")
                {
                    Interrupt.Press();
                }

                await asked.WaitAsync(TimeSpan.FromMinutes(1)).ConfigureAwait(false);
                await Task.Delay(int.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).ConfigureAwait(false);
                WriteLine(output, "clean");
            }

            return 0;
        case "sleep":
            await Task.Delay(int.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).ConfigureAwait(false);
            break;
        // Until the test has made the file. This gives up before the test does, so that it does not go on without the test.
        case "wait-for":
            var watch = Stopwatch.StartNew();
            while (!File.Exists(value))
            {
                if (watch.Elapsed > TimeSpan.FromSeconds(25))
                {
                    return 1;
                }

                await Task.Delay(10).ConfigureAwait(false);
            }

            break;
        // Starts this program again with the steps that are left, and writes to the same output.
        case "start-and-wait":
            Process.Start(Environment.ProcessPath!, rest).Dispose();
            await Task.Delay(TimeSpan.FromMinutes(1)).ConfigureAwait(false);
            return 0;
        case "start-and-exit":
            Process.Start(Environment.ProcessPath!, rest).Dispose();
            return int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
        // The same, but only the input is shared. Without the empty list, Windows would also pass on this program's output.
        case "start-apart-and-exit":
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, rest)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                InheritedHandles = [],
            })!.Dispose();
            return int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
        // Runs the program in the next arguments, which holds back all signals from the start, and writes its number.
        case "start-holding-signals":
            using (var holding = Signals.WhileHeld(() => Process.Start(rest[0], rest[1..])))
            {
                WriteLine(output, $"id {holding.Id}");
                await holding.WaitForExitAsync().ConfigureAwait(false);
            }

            return 0;
        // Waits until it has been stopped and goes on. It then starts a program in a session of its own, and one of its threads
        // holds back all signals until that is there. After that, it ends once it is asked to.
        case "start-once-resumed":
            using (var resumed = new SemaphoreSlim(0))
            using (var asked = new SemaphoreSlim(0))
            using (PosixSignalRegistration.Create(PosixSignal.SIGCONT, _ => resumed.Release()))
            using (PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
            {
                context.Cancel = true;
                asked.Release();
            }))
            {
                var (isStarted, isHeld) = (false, false);
                var holder = Task.Factory.StartNew(
                    () => Signals.WhileHeld(() => Signals.SpinUntil(ref isStarted, ref isHeld)),
                    CancellationToken.None,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default);
                SpinWait.SpinUntil(() => Volatile.Read(ref isHeld));
                WriteLine(output, "ready");
                await resumed.WaitAsync(TimeSpan.FromMinutes(1)).ConfigureAwait(false);
                using var started = Process.Start("setsid", ["sleep", "30"]);
                WriteLine(output, $"id {started.Id}");
                Volatile.Write(ref isStarted, true);
                await holder.ConfigureAwait(false);
                await asked.WaitAsync(TimeSpan.FromMinutes(1)).ConfigureAwait(false);
            }

            return 0;
        // Is held up while it starts a program, until it is asked to end. It then runs the script that is the value, and ends after
        // that.
        case "start-held-up":
            using (var asked = new SemaphoreSlim(0))
            using (PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
            {
                context.Cancel = true;
                asked.Release();
            }))
            {
                using (new HeldUpStart())
                {
                    WriteLine(output, "ready");
                    await asked.WaitAsync(TimeSpan.FromMinutes(1)).ConfigureAwait(false);
                }

                using var script = Process.Start("bash", ["-c", value]);
                await script.WaitForExitAsync().ConfigureAwait(false);
                WriteLine(output, "clean");
            }

            return 0;
        case "find":
            WriteLine(output, new ProcessRunner().Find(value) ?? "(none)");
            break;
        // How many more files this program has open after some runs than after the first. Only Linux shows them.
        case "leak":
            var runner = new ProcessRunner();
            var command = new ProcessCommand("true");
            var before = 0;
            for (var run = 0; run <= int.Parse(value, System.Globalization.CultureInfo.InvariantCulture); run++)
            {
                await runner.RunAsync(command).ConfigureAwait(false);
                await runner.RunForBytesAsync(command).ConfigureAwait(false);
                before = run is 0 ? Directory.GetFileSystemEntries("/proc/self/fd").Length : before;
            }

            WriteLine(output, $"{Directory.GetFileSystemEntries("/proc/self/fd").Length - before}");
            break;
        // What a run throws when this program can open only three more files. The value is its limit, and Linux shows how
        // many it has. The first run loads what the second needs.
        case "run-with-few-files":
            var start = new ProcessCommand("true");
            await new ProcessRunner().RunAsync(start).ConfigureAwait(false);
            var count = int.Parse(value, System.Globalization.CultureInfo.InvariantCulture) - Directory.GetFileSystemEntries("/proc/self/fd").Length - 3;
            List<FileStream> files = [.. Enumerable.Range(0, count).Select(_ => File.OpenRead("/dev/null"))];
            var thrown = "(none)";
            try
            {
                await new ProcessRunner().RunAsync(start).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is ProcessStartException or IOException)
            {
                thrown = exception.GetType().Name;
            }

            files.ForEach(file => file.Dispose());
            WriteLine(output, thrown);
            break;
        // Whether a file with this number is open in this program, in one whose output it reads and in one in the terminal.
        // Only Linux shows it.
        case "has-file":
            var look = new ProcessCommand("sh", ["-c", "test -e \"/proc/$$/fd/$0\"", value]);
            var captured = await new ProcessRunner().RunAsync(look).ConfigureAwait(false);
            var inTerminal = await new ProcessRunner().RunInTerminalAsync(look).ConfigureAwait(false);
            WriteLine(output, $"{Path.Exists($"/proc/self/fd/{value}")} {captured.ExitCode is 0} {inTerminal.ExitCode is 0}");
            break;
        // Stops a run of two programs that this one may not open. The second has a file open in this directory.
        case "stop-denied" when OperatingSystem.IsWindows():
            WindowsRights.GiveUpPrivileges();
            using (var cancellation = new CancellationTokenSource())
            {
                string[] steps = ["deny", "start-and-wait", "deny", "fill:1024", $"hold-in:{value}", "wait"];
                var run = new ProcessRunner().RunInTerminalAsync(new ProcessCommand(Environment.ProcessPath!, steps), cancellation.Token);
                while (!run.IsCompleted && Directory.GetFiles(value).Length is 0)
                {
                    await Task.Delay(20).ConfigureAwait(false);
                }

                var file = Directory.GetFiles(value)[0];
                var id = int.Parse(Path.GetFileName(file), System.Globalization.CultureInfo.InvariantCulture);
                try
                {
                    SafeProcessHandle.Open(id).Dispose();
                    WriteLine(output, "opened");
                }
                catch (UnauthorizedAccessException)
                {
                    WriteLine(output, "denied");
                }

                await cancellation.CancelAsync().ConfigureAwait(false);
                try
                {
                    await run.ConfigureAwait(false);
                }
                catch (ProcessCanceledException exception)
                {
                    var isListed = Array.Exists(Process.GetProcesses(), process => process.Id == id);
                    WriteLine(output, $"{(exception.Result.IsStopIncomplete ? "incomplete" : "complete")}, {(isListed ? "still ending" : "ended")}");
                }

                File.Delete(file);
            }

            break;
        // Stops a run while this program can open no more files, and gives them back once the stop has killed the program.
        // The value is a script for bash, which is stopped when it writes a line. Without one, a program in the terminal is
        // stopped at once.
        case "stop-with-no-files":
            // .NET needs files to load its parts and to start threads, and ends this program if there are none. So stop a run
            // and start all threads of the pool while there still are.
            try
            {
                await new ProcessRunner().RunAsync(new ProcessCommand("sleep", ["30"]) { Timeout = TimeSpan.FromMilliseconds(50) }).ConfigureAwait(false);
            }
            catch (ProcessTimeoutException)
            {
            }

            await StartAllPoolThreadsAsync().ConfigureAwait(false);
            using (var cancellation = new CancellationTokenSource())
            {
                List<FileStream> taken = [];
                void Stop()
                {
                    var programs = FindStarted();
                    TakeFiles(taken);
                    _ = GiveBackAsync(programs);
                    cancellation.Cancel();
                }

                // On a busy machine, the stop can take any time to start. It kills the program only after it has looked for
                // what the program started, so the files must be gone until then. A script that has ended by itself is not
                // killed, and then the delay gives the stop time to look.
                async Task GiveBackAsync(List<Process> programs)
                {
                    await Task.Delay(300).ConfigureAwait(false);
                    while (!programs.TrueForAll(program => program.HasExited))
                    {
                        await Task.Delay(10).ConfigureAwait(false);
                    }

                    taken.ForEach(file => file.Dispose());
                }

                try
                {
                    if (value.Length is 0)
                    {
                        var run = new ProcessRunner().RunInTerminalAsync(new ProcessCommand("sleep", ["30"]), cancellation.Token);
                        Stop();
                        await run.ConfigureAwait(false);
                    }

                    await new ProcessRunner().RunAsync(
                        new ProcessCommand("bash", ["-c", value])
                        {
                            OnLine = line =>
                            {
                                WriteLine(output, line.Content);
                                Stop();
                            },
                        },
                        cancellation.Token).ConfigureAwait(false);
                }
                catch (IOException exception)
                {
                    WriteLine(output, exception.Message);
                }
                catch (ProcessCanceledException exception)
                {
                    WriteLine(output, $"exit code {exception.Result.ExitCode}, {(exception.Result.IsStopIncomplete ? "incomplete" : "complete")}");
                }
            }

            break;
        // Runs this program again in the terminal with the steps that are left, and cancels the run when it gets a signal, as
        // a tool does. The value is the time that the program has to clean up. The second leaves Ctrl+C to the program, and
        // has a time limit.
        case "stop-in-terminal":
        case "time-out-in-terminal":
            using (var cancellation = new CancellationTokenSource())
            {
                Interrupt.TurnOn();
                void Cancel(PosixSignalContext context)
                {
                    context.Cancel = true;
                    if (step is "stop-in-terminal")
                    {
                        cancellation.Cancel();
                    }
                }

                using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Cancel);
                using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, Cancel);
                var child = new ProcessCommand(Environment.ProcessPath!, rest)
                {
                    GracePeriod = TimeSpan.FromMilliseconds(int.Parse(value, System.Globalization.CultureInfo.InvariantCulture)),
                    Timeout = step is "stop-in-terminal" ? Timeout.InfiniteTimeSpan : TimeSpan.FromSeconds(3),
                };
                try
                {
                    await new ProcessRunner().RunInTerminalAsync(child, cancellation.Token).ConfigureAwait(false);
                }
                catch (ProcessCanceledException exception)
                {
                    WriteLine(output, $"canceled, exit code {exception.Result.ExitCode}, {(exception.Result.IsStopIncomplete ? "incomplete" : "complete")}");
                }
                catch (ProcessTimeoutException exception)
                {
                    WriteLine(output, $"timed out, exit code {exception.Result.ExitCode}");
                }
            }

            return 0;
        // Runs a script, and leaves Ctrl+C to that. Only for Linux and macOS.
        case "shell":
            using (PosixSignalRegistration.Create(PosixSignal.SIGINT, context => context.Cancel = true))
            using (var shell = Process.Start("/bin/sh", ["-c", value]))
            {
                await shell.WaitForExitAsync().ConfigureAwait(false);
            }

            break;
        case "run-in-terminal":
            return (await new ProcessRunner().RunInTerminalAsync(new ProcessCommand(Environment.ProcessPath!, rest)).ConfigureAwait(false)).ExitCode;
        case "exit":
            return int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
        default:
            WriteLine(error, $"There is no step '{step}'.");
            return 99;
    }
}

GC.KeepAlive(held);
return 0;

// The pool starts another thread when it expects that to help, at any time. So set how many it can have, and have them all
// run at once. None ends before it has had nothing to do for 20 seconds.
static async Task StartAllPoolThreadsAsync()
{
    var count = Math.Max(Environment.ProcessorCount, 4);
    ThreadPool.GetMinThreads(out _, out var minPorts);
    ThreadPool.GetMaxThreads(out _, out var maxPorts);
    if (!ThreadPool.SetMinThreads(count, minPorts) || !ThreadPool.SetMaxThreads(count, maxPorts))
    {
        throw new InvalidOperationException("The number of threads could not be set.");
    }

    using var all = new Barrier(count);
    await Task.WhenAll(Enumerable.Range(0, count).Select(_ => Task.Run(() => all.SignalAndWait()))).ConfigureAwait(false);
}

// The programs that this one started and that are still running. Only Linux shows them as files.
static List<Process> FindStarted() =>
    [.. LinuxProcess.Ids().Select(LinuxProcess.Find).OfType<LinuxProcess>()
        .Where(process => process.IsRunning && process.Parent == Environment.ProcessId)
        .Select(process => Process.TryGetProcessById(process.Id, out var program) ? program : null).OfType<Process>()];

static void TakeFiles(List<FileStream> files)
{
    try
    {
        while (true)
        {
            files.Add(File.OpenRead("/dev/null"));
        }
    }
    catch (IOException)
    {
        // That was the last one.
    }
}

// Console would write in the console's code page on Windows.
static void WriteLine(Stream stream, string text) => stream.Write(Encoding.UTF8.GetBytes(text + Environment.NewLine));
