# Axiotypic.Processes

Find, run and stop other programs. The package targets .NET 11, needs nothing else, and works with trimming and Native
AOT.

It covers three gaps in `System.Diagnostics.Process`:

- **Finding.** .NET looks for a bare name such as `git` in this program's own directory and in the current directory
  before it looks in `PATH`. A file in a checkout could run in its place. This package looks only in `PATH`.
- **Stopping.** Killing a process tree misses a program whose parent has already ended. This package stops that one too,
  unless you run the program in the terminal on Linux or macOS.
- **Timeouts.** The .NET methods that return all of a program's output return none of it after a timeout. Here the
  exception has the output so far.

## Run a program

This program prints the files that Git would commit. Ctrl+C stops Git and everything that Git started.

```csharp
using Axiotypic.Processes;

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, pressed) =>
{
    pressed.Cancel = true;
    cancellation.Cancel();
};

IProcessRunner runner = new ProcessRunner();
var command = new ProcessCommand("git", ["diff", "--cached", "--name-only"])
{
    Timeout = TimeSpan.FromSeconds(30),
};

try
{
    ProcessTextResult result = await runner.RunAsync(command, cancellation.Token);
    result.EnsureSuccess();
    Console.WriteLine(result.StandardOutput);
    return 0;
}
catch (ProgramNotFoundException exception)
{
    Console.Error.WriteLine($"{exception.Message} Install Git first.");
}
catch (Exception exception) when (exception is ProcessFailedException or ProcessTimeoutException or ProcessCanceledException)
{
    Console.Error.WriteLine(exception.Message);
}

return 1;
```

The same program in F#:

```fsharp
open System
open System.Threading
open Axiotypic.Processes

let run (runner: IProcessRunner) cancellationToken =
    task {
        let command =
            ProcessCommand("git", [ "diff"; "--cached"; "--name-only" ], Timeout = TimeSpan.FromSeconds 30.)

        try
            let! result = runner.RunAsync(command, cancellationToken)
            result.EnsureSuccess()
            printfn $"{result.StandardOutput}"
            return 0
        with
        | :? ProgramNotFoundException as missing ->
            eprintfn $"{missing.Message} Install Git first."
            return 1
        | :? ProcessFailedException
        | :? ProcessTimeoutException
        | :? ProcessCanceledException as problem ->
            eprintfn $"{problem.Message}"
            return 1
    }

[<EntryPoint>]
let main _ =
    use cancellation = new CancellationTokenSource()

    Console.CancelKeyPress.Add(fun pressed ->
        pressed.Cancel <- true
        cancellation.Cancel())

    (run (ProcessRunner()) cancellation.Token).GetAwaiter().GetResult()
```

A nonzero exit code is a result, because only the caller knows what it means. `EnsureSuccess` turns it into an exception
with the program's name, the exit code and the error output. This package leaves the arguments out of every message,
because they can hold a secret. The error output can still repeat them, so set `Redact` if it could repeat a secret.

## How a program is found

`Find` returns the file that a run would start, or `null`. It starts nothing.

| Program | What happens |
| --- | --- |
| `git` | Found in the full directories in `PATH`. A relative directory there, such as `.`, is skipped. So is a file that you cannot run. |
| `/usr/bin/git` or `C:\tools\git.exe` | Used as it is |
| `./git` or `tools/git` | An `ArgumentException` |

On Windows only `.exe` and `.com` files run, and a name can leave the extension out. A `.bat` or `.cmd` file is refused,
because `cmd.exe` would run it and parse the arguments again, so part of an argument could run as a command. If you trust
every argument, name `cmd.exe` yourself by its full path.

A program that is missing gives a `ProgramNotFoundException`. One that is there but cannot start gives a
`ProcessStartException`, which is its base class.

## What a run can set

| Property | Default |
| --- | --- |
| `WorkingDirectory` | This program's current directory |
| `Environment` | This program's variables. A value adds or replaces one, and `null` removes one. |
| `Input` | None. The input ends at once, so a program that asks a question does not wait for an answer. |
| `Encoding` | UTF-8, for the input and the output |
| `Redact` | None. It gets each line before the line is kept or passed on, and returns what to keep. |
| `OnLine` | None. It gets each line as it arrives, marked with its stream. |
| `Timeout` | No limit |
| `StopTimeout` | 10 seconds |

If `Redact` or `OnLine` throws, the program is stopped and the run throws the same exception. If something could not be
stopped, the run throws a `ProcessStopException` instead, which has yours as its `InnerException`.

`Redact` gets one line at a time, so a secret that has a line break, such as a private key, reaches it in pieces. Remove
each line of such a secret.

Some Windows programs write in the console's code page. For those, set `Encoding` to `Console.OutputEncoding`.

The program gets its standard input, output and error, and no other file that your program has open. So it cannot read a
path such as `/dev/fd/63`, which a shell makes for `<(command)` and passes to your program. In two cases it still gets
each file that your program lets others inherit: in the terminal on Windows, and on a Linux that cannot prevent it,
which is one before version 5.11 or a container that forbids the system call.

## What a run returns

| Method | Output |
| --- | --- |
| `RunAsync` | Lines, each marked with its stream, and the text of each stream |
| `RunForBytesAsync` | The bytes of each stream, unchanged |
| `RunInTerminalAsync` | None. The program writes straight to the terminal. |

`Redact` and `OnLine` work on lines, so the last two methods refuse a command that has either. The first two keep all of
the output in memory, even when `OnLine` has dealt with it.

A run in the terminal ends when the program does. Any other run ends when the program has ended and nothing holds its
output open. If the program leaves another one running that can still write to the same output, the run waits for that
one too. On Windows this can happen even when the other program writes elsewhere, because a program can pass its own
output on to everything that it starts. .NET programs do so by default. A timeout or a cancellation ends the wait.

## How a program is stopped

A timeout gives a `ProcessTimeoutException`. A cancellation gives a `ProcessCanceledException`, which is an
`OperationCanceledException`. The `Result` of each has the output so far. If the program had already ended with exit
code 0, the run succeeds instead, because the program did its own work. The first reason to stop counts. So if you
cancel while the run is stopping a program that took too long, it is still a timeout. But if `Redact` or `OnLine` throws
in that time, the run throws that exception.

`IsOutputIncomplete` is `true` if the result may lack some of the output. This happens when `OnLine` or `Redact` is
still busy after `StopTimeout`, or when something that is still running holds the output open. It also happens when the
program succeeded and the run then stopped something that the program had left behind, which could have written more.
Check it before you rely on the output of a run that has a timeout or that you canceled, even if the run succeeded.

The run kills the program and everything that it started. It then waits up to `StopTimeout` for them to end. If something
is still running after that, `IsStopIncomplete` is `true` and the message says so.

Nothing limits the time that the kill itself takes, so a run can last longer than `Timeout` and `StopTimeout`
together. On macOS it can take seconds if there are many programs, because .NET looks through every process on the
system for each one that it kills. On Linux it can take seconds on a busy machine, because the run waits until none of
the programs can start another one.

What the run can reach depends on the system:

- **Windows.** The program joins a job before it runs, and so does everything that it starts. Windows closes a program's
  files a little after it kills the program. A stopped run waits for that too, so none of these programs has a file open
  once the run returns, unless `IsStopIncomplete` is `true`. Windows can refuse the job if your own program is in a job
  with limits on the user interface. The run then stops only the process tree. It always reports that something may still
  be running, because it cannot tell.
- **Linux and macOS.** A program whose output is captured gets a session of its own. The run stops that session and the
  program's process tree. It cannot reach a program that has moved to another session and whose parent has ended, as a
  daemon does. It reports such a program only if the program still holds the output open. In the terminal there is no
  separate session, so the run stops only the process tree. It does not report what it could not reach.

A run stops a program only while your own program is running. If yours ends first, as in a crash, the other one goes on.

A program whose output is captured does not get Ctrl+C from the terminal. Only your program does, and it decides whether
to cancel the run. A program that `RunInTerminalAsync` starts does get it.

## Test code that runs programs

Take an `IProcessRunner`, and give a test one of its own. The results and exceptions have public constructors.

```csharp
internal sealed class FakeRunner : IProcessRunner
{
    public string? Find(string program) => $"/usr/bin/{program}";

    public Task<ProcessTextResult> RunAsync(ProcessCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ProcessTextResult(command.Program, 0, [new ProcessOutputLine("README.md", standardError: false)]));

    public Task<ProcessBytesResult> RunForBytesAsync(ProcessCommand command, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ProcessResult> RunInTerminalAsync(ProcessCommand command, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
```
