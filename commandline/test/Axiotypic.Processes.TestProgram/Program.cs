// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Text;
using Axiotypic.Processes;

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
        case "id":
            WriteLine(output, $"id {Environment.ProcessId}");
            break;
        // For a run whose output is not read. The name of the file is the number.
        case "id-in":
            await File.Create(Path.Combine(value, $"{Environment.ProcessId}")).DisposeAsync().ConfigureAwait(false);
            break;
        // The same, but the file stays open until the program has ended.
        case "hold-in":
            held.Add(File.Create(Path.Combine(value, $"{Environment.ProcessId}")));
            break;
        // Takes this many megabytes, which Windows needs time to take back once the program is killed.
        case "fill":
            var memory = new byte[int.Parse(value, System.Globalization.CultureInfo.InvariantCulture) * 1024 * 1024];
            Array.Fill(memory, (byte)1);
            held.Add(memory);
            break;
        // Temporary. This many open files.
        case "open":
            for (var file = 0; file < int.Parse(value, System.Globalization.CultureInfo.InvariantCulture); file++)
            {
                held.Add(File.OpenHandle(Environment.ProcessPath!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            }

            break;
        // Temporary. Starts programs without end on this many threads.
        case "storm":
            for (var thread = 0; thread < int.Parse(value, System.Globalization.CultureInfo.InvariantCulture); thread++)
            {
                new Thread(() =>
                {
                    while (true)
                    {
                        try
                        {
                            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c exit") { UseShellExecute = false })!.Dispose();
                        }
                        catch (System.ComponentModel.Win32Exception)
                        {
                        }
                    }
                }) { IsBackground = true }.Start();
            }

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
        case "sleep":
            await Task.Delay(int.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).ConfigureAwait(false);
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

// Console would write in the console's code page on Windows.
static void WriteLine(Stream stream, string text) => stream.Write(Encoding.UTF8.GetBytes(text + Environment.NewLine));
