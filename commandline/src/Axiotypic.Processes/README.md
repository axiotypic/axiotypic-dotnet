# Axiotypic.Processes

Find, run and stop other programs. The package targets .NET 11, needs nothing else, and works with trimming and Native
AOT.

It covers three gaps in `System.Diagnostics.Process`:

- **Finding.** .NET looks for a bare name such as `git` in this program's own directory and in the current directory
  before it looks in `PATH`. A file in a checkout could run in its place. This package looks only in `PATH`.
- **Stopping.** .NET kills a program without giving it time to clean up. The runner [asks it to end
  first](#how-a-program-is-stopped) where the system allows that. Killing a process tree can also miss a program whose
  parent has already ended. The runner looks for processes in the same Windows job or Unix session too. See [the limits
  on each system](#how-a-program-is-stopped).
- **Timeouts.** The .NET methods that return all of a program's output return none of it after a timeout. Here the
  exception has the output so far.

## Run a program

This program prints the names of files staged for commit. Ctrl+C cancels the run.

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
    result.EnsureCompleteOutput();
    Console.WriteLine(result.StandardOutput);
    return 0;
}
catch (ProgramNotFoundException exception)
{
    Console.Error.WriteLine($"{exception.Message} Install Git first.");
}
catch (Exception exception) when (exception is ProcessStartException or ProcessFailedException
    or ProcessOutputIncompleteException or ProcessTimeoutException or OperationCanceledException)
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
            result.EnsureCompleteOutput()
            printfn $"{result.StandardOutput}"
            return 0
        with
        | :? ProgramNotFoundException as missing ->
            eprintfn $"{missing.Message} Install Git first."
            return 1
        | :? ProcessStartException
        | :? ProcessFailedException
        | :? ProcessOutputIncompleteException
        | :? ProcessTimeoutException
        | :? OperationCanceledException as problem ->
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

A nonzero exit code is a result. Call `EnsureSuccess` to turn it into an exception with the program's name, exit code
and any captured error output. The runner omits the argument list, but the program can repeat arguments in its output.
Only `RunAsync` and `RunForEachLineAsync` can use `Redact` to remove secrets. With `RunForBytesAsync`, the exception can
include the full decoded error stream. The example trusts Git's output. Escape control characters before printing output
or exception messages from an untrusted source.

An exit code of 0 does not mean that you have all of the output. A program can succeed and leave another one running that
can still write to the same output. If the timeout or Ctrl+C then ends the run, the run returns the exit code 0 and the
output so far. `EnsureCompleteOutput` throws in that case, so the example does not print part of the list as if it were
all of it. [Check a result](#check-a-result) has the details.

## Process each line without keeping it

`RunAsync` keeps every line, so a long run can use a lot of memory. `RunForEachLineAsync` passes each line to your
function, waits for it to finish, and then drops the line. This program counts the commits of each author, however many
commits there are:

```csharp
using Axiotypic.Processes;

var counts = new Dictionary<string, int>();
var problems = new Queue<string>();
var command = new ProcessCommand("git", ["log", "--format=%an"]);

ProcessResult result = await new ProcessRunner().RunForEachLineAsync(command, (line, token) =>
{
    if (!line.StandardError)
    {
        counts[line.Content] = counts.GetValueOrDefault(line.Content) + 1;
        return ValueTask.CompletedTask;
    }

    // The result has no output, so keep the last lines of any explanation.
    problems.Enqueue(line.Content);
    if (problems.Count > 20)
    {
        problems.Dequeue();
    }

    return ValueTask.CompletedTask;
});

if (result.ExitCode is not 0)
{
    Console.Error.WriteLine(string.Join(Environment.NewLine, problems));
    return 1;
}

foreach (var (author, count) in counts)
{
    Console.WriteLine($"{count} {author}");
}

return 0;
```

The function can also be asynchronous. This one in F# writes each line to a file:

```fsharp
open System
open System.IO
open System.Threading.Tasks
open Axiotypic.Processes

let save (runner: IProcessRunner) (path: string) cancellationToken =
    task {
        use file = new StreamWriter(path)
        let command = ProcessCommand("git", [ "log"; "--format=%an" ])

        let! result =
            runner.RunForEachLineAsync(
                command,
                (fun line token -> ValueTask(file.WriteLineAsync(line.Content.AsMemory(), token))),
                cancellationToken
            )

        result.EnsureSuccess()
    }
```

In C#, the same function is `async (line, token) => await file.WriteLineAsync(line.Content.AsMemory(), token)`.

- **Order.** The run makes one call at a time, whichever stream the line is from. Lines from one stream keep their
  order. Two lines from different streams can swap places. If you combine several functions into one delegate with `+`,
  the run calls each in order and waits for it before it calls the next.
- **A slow function.** The run stops reading until the function has finished. Once the operating system holds no more of
  its output, the program has to wait. That time counts toward `Timeout`.
- **Memory.** The run holds at most one line from each stream, and less than 150 KB of buffers for each. A line can
  have up to 16,777,216 characters. If one is longer, the run stops the program and throws an `InvalidDataException`,
  without waiting for the end of the line. For such output, use `RunForBytesAsync`, which keeps all of it.
- **The result.** It is a `ProcessResult` with the exit code and no output. The message of `EnsureSuccess` therefore has
  no standard error. The run returns only if your function has dealt with every line. If a timeout or a cancellation
  made it miss some, the run throws, even if the program had ended with code 0. `IsOutputIncomplete` in the exception's
  `Result` says whether lines may be missing.
- **A timeout or a cancellation.** Your function still gets lines until `GracePeriod` is over, such as those that the
  program writes while it cleans up. If the program ends before that, the function gets lines for at most `StopTimeout`
  more. Its token is then canceled, and it gets no more lines. It has `StopTimeout` to end, and can outlive the run if it
  takes longer. A run that ends by itself does not cancel the token.
- **Which token to use.** Pass the token that your function gets on to what it awaits, alone or combined with a time
  limit of your own. If you use the token of the run there instead, the function stops as soon as the run is canceled
  and misses the last lines. Do not combine the two. The run cannot tell why a combined token was canceled, so after a
  cancellation it would throw the exception of your function and not a `ProcessCanceledException`.
- **Giving up on a line.** A function that returns has dealt with its line. If it gives up on one because its token was
  canceled, let the `OperationCanceledException` reach the run. If you catch it and return, the run cannot tell that the
  last line was missed.
- **Ending early.** To stop once you have what you need, cancel the token that you passed to the run and catch the
  `ProcessCanceledException`. Your function can still get a few more lines. To report a failure, throw your own
  exception. The run then stops the program and what it started, and throws your exception.

The command cannot also have an `OnLine` or an `OnLineAsync`. They are for runs that
[keep every line](#deal-with-each-line-and-keep-it).

## Deal with each line and keep it

`RunAsync` can pass on each line as it arrives and still return all of them. Set `OnLine` to a synchronous function, or
`OnLineAsync` to one that the run waits for. This program writes the output of a build to a log as it arrives. If the
build fails, it shows the output too. `dotnet build` writes its errors to standard output:

```csharp
using Axiotypic.Processes;

await using var log = new StreamWriter("build.log") { AutoFlush = true };
var command = new ProcessCommand("dotnet", ["build"])
{
    OnLineAsync = async (line, token) => await log.WriteLineAsync(line.Content.AsMemory(), token),
};

ProcessTextResult result = await new ProcessRunner().RunAsync(command);
if (!result.IsSuccess)
{
    Console.Error.WriteLine(result.StandardOutput);
}

return result.ExitCode;
```

The same run in F#:

```fsharp
open System
open System.IO
open System.Threading.Tasks
open Axiotypic.Processes

let build (runner: IProcessRunner) (path: string) cancellationToken =
    task {
        use log = new StreamWriter(path, AutoFlush = true)

        let command =
            ProcessCommand(
                "dotnet",
                [ "build" ],
                OnLineAsync = (fun line token -> ValueTask(log.WriteLineAsync(line.Content.AsMemory(), token)))
            )

        let! result = runner.RunAsync(command, cancellationToken)

        if not result.IsSuccess then
            eprintfn $"{result.StandardOutput}"

        return result.ExitCode
    }
```

**Do not set `OnLine` to an `async` lambda.** It compiles, but it returns as soon as it has to wait. The run does not wait
for the rest, so calls can overlap and go on after the run. The run cannot catch an exception from the rest either, and
such an exception can end your own program. Use `OnLineAsync` instead:

| Old | New |
| --- | --- |
| `OnLine = async line => await SaveAsync(line)` | `OnLineAsync = async (line, token) => await SaveAsync(line, token)` |

A command cannot have both. `RunAsync` then throws an `ArgumentException` before it starts the program.

`OnLineAsync` gets its lines in the same way as [the function of
`RunForEachLineAsync`](#process-each-line-without-keeping-it). The same rules apply to the order of calls, to a slow
function, to which token to use and to a function that gives up or throws. These points differ, because the run also
keeps the lines:

- **Memory.** The result holds every line, and a line has no limit of its own. Use `RunForEachLineAsync` if the output may
  not fit in memory.
- **What is kept.** The run keeps each line before it passes the line on. So if your function throws, the line that it got
  is in the `Result` of a `ProcessStopException`.
- **After a timeout or a cancellation.** The token is canceled at the same time as for `RunForEachLineAsync`. Your function
  then gets no more lines, but the run still keeps what is left of the output.
- **Missed lines.** If your function missed a line or gave up on one, `IsOutputIncomplete` is `true`, even if the result
  has every line. If the program had already ended with code 0, the run returns that result and does not throw. Call
  `EnsureCompleteOutput` to check.

## How a program is found

`Find` returns a candidate path or `null`. It does not start the program or verify that it will run.

| Program | What happens |
| --- | --- |
| `git` | Search the absolute directories in the runner's `PATH` in order. Skip relative entries such as `.`. On Unix, skip files without execute permission. |
| `/usr/bin/git` or `C:\tools\git.exe` | Used as it is |
| `./git` or `tools/git` | An `ArgumentException` |

On Windows, double quotes around a directory keep a semicolon inside its name. The runner tries `.exe` then `.com` in each
directory. It refuses batch files because `cmd.exe` would parse the arguments again and could run part of an argument
as a command. If you trust every argument, name `cmd.exe` yourself by its full path.

A program that is missing gives a `ProgramNotFoundException`. One that is there but cannot start gives a
`ProcessStartException`, which is its base class.

## What a run can set

| Property | Default |
| --- | --- |
| `WorkingDirectory` | This program's current directory |
| `Environment` | This program's variables. A value adds or replaces one, and `null` removes one. Windows ignores case, so the last entry for a name wins. |
| `Input` | None. Standard input closes at once, even for `RunInTerminalAsync`. |
| `Encoding` | UTF-8, for the input and the output |
| `Redact` | None. It gets each line before the line is kept or passed on, and returns what to keep. |
| `OnLine` | None. A synchronous function that gets each line as it arrives, marked with its stream. Only for `RunAsync`. |
| `OnLineAsync` | None. The same, but the run [waits for it](#deal-with-each-line-and-keep-it). Only for `RunAsync`, and not together with `OnLine`. |
| `Timeout` | No limit. A timeout starts after the program starts. |
| `GracePeriod` | 3 seconds for the program to end by itself when the run has to stop it. `TimeSpan.Zero` kills it at once. |
| `StopTimeout` | 10 seconds for a killed program to end |

If `Redact`, `OnLine` or `OnLineAsync` throws during the run, the runner stops the program and rethrows the exception.
If something could not be stopped, the runner throws a `ProcessStopException` with your exception as its
`InnerException`. A callback still busy after `StopTimeout` can outlive the run. The runner cannot report an exception
thrown after it returns.

`Redact` gets one line at a time, so a secret that spans lines reaches it in pieces. Remove each line of such a secret.
Within one run the callbacks take turns. If two runs share a command, they can call the same function at the same time.

The command keeps the `Encoding` instance you supply. Leave it unchanged while the command or its results are in use.
Some Windows programs write in the console's code page. For those, set `Encoding` to `Console.OutputEncoding`. When
reading lines, .NET can switch encodings if a stream starts with a byte order mark. Use `RunForBytesAsync` if you need
to control decoding yourself.

The runner normally passes only standard input, output and error to the child. A shell can pass your program a path
such as `/dev/fd/63` for `<(command)`. Passing that path on to the child will not give it the open file.

On Windows, `RunInTerminalAsync` also passes files that your program marks as inheritable. On Linux, any run can pass
such files if the kernel predates 5.11 or a container blocks the system call that limits inheritance.

## What a run returns

| Method | Output |
| --- | --- |
| `RunAsync` | Lines, each marked with its stream, and the text of each stream |
| `RunForEachLineAsync` | None. [Your function](#process-each-line-without-keeping-it) gets each line. |
| `RunForBytesAsync` | The bytes of each stream, unchanged |
| `RunInTerminalAsync` | None. The program writes straight to the terminal. |

`Redact`, `OnLine` and `OnLineAsync` work on lines, so the last two methods refuse a command that has any of them.
`RunAsync` and `RunForBytesAsync` keep all of the output in memory, even when `OnLine` or `OnLineAsync` has dealt with it.
Use them only when the output fits in memory. A program can produce a large amount of output before a timeout expires.

A run in the terminal ends when the program does. Any other run ends when the program has ended and nothing holds its
output open. If the program leaves another one running that can still write to the same output, the run waits for that
one too. On Windows this can happen even when the other program writes elsewhere, because a program can pass its own
output on to everything that it starts. .NET programs do so by default. A timeout or a cancellation ends the wait.

Windows shows a program's exit code a little before it closes the files that the program itself had open. The run waits
for that too, unless `IsStopIncomplete` is `true`. If the program left another one running, that one can still keep you
from deleting the program or its working directory, even if `IsStopIncomplete` is `false`.

### Check a result

A result answers three separate questions. No check includes another.

| Question | Property | Method that throws |
| --- | --- | --- |
| Did the program end with the exit code 0? | `IsSuccess` | `EnsureSuccess` throws a `ProcessFailedException` |
| Does the result have all of the captured output? | `IsOutputComplete`, the opposite of `IsOutputIncomplete` | `EnsureCompleteOutput` throws a `ProcessOutputIncompleteException` |
| Could something still be running after the run had to stop it? | `IsStopIncomplete` | None |

- **To use the output as a complete answer,** call `EnsureSuccess` and then `EnsureCompleteOutput`. A program that failed
  may have stopped before it wrote everything, even if the result has all that it wrote.
- **To use partial output,** leave out `EnsureCompleteOutput`. You can also catch its exception and read `Result`, which
  is the result that you checked.
- **To reuse what the program used,** such as a file, a port or a database, check `IsStopIncomplete` too. If it is `true`,
  the run could not confirm that it stopped everything. That can happen when the program succeeded and its output is
  complete, so the other two checks pass.

If `IsStopIncomplete` is `false`, a file or a port can still be in use. A run that ends by itself stops nothing and does
not look for what is still running. A program can leave another one behind that writes its output elsewhere, and that one
can still use the file. If you need the file or the port to yourself, wait until the other program has released it.

`RunForEachLineAsync` returns only if your function has dealt with every line, so `EnsureCompleteOutput` never throws for
what it returns. You still need `EnsureSuccess`.

`RunInTerminalAsync` captures nothing, so its result lacks nothing. `IsOutputComplete` is always `true` and
`EnsureCompleteOutput` never throws. Neither says what reached the terminal.

Do not use these checks on the `Result` of a `ProcessTimeoutException` or a `ProcessCanceledException` to decide whether
the program finished its work. That run was stopped early. Both checks can still pass, because the program can end with
code 0 after the run asks it to end, and the result can have all that it wrote until then.

## How a program is stopped

If the runner observes cancellation before startup, it throws `OperationCanceledException` without starting a program.
After startup a cancellation gives a `ProcessCanceledException`, a subclass of `OperationCanceledException`. A timeout
gives a `ProcessTimeoutException`. Both exceptions have a `Result` with the output so far. If the program already exited
with code 0, the run can return that result instead. `RunForEachLineAsync` does so only if no line is missing.

If the runner sees both a timeout and cancellation when it starts to stop the program, cancellation takes precedence.
Canceling during cleanup does not change a timeout. A failure while reading output or running a callback takes
precedence over either if the runner observes it before it finishes cleanup.

`IsOutputIncomplete` is `true` if the result may lack some of the output. This happens when `Redact`, `OnLine` or
`OnLineAsync` is still busy after `StopTimeout`, or when something that is still running holds the output open. It also
happens when the program succeeded and the run then stopped something that the program had left behind, which could have
written more. It is `true` as well if `OnLineAsync` missed a line or gave up on one. [Check it](#check-a-result) before
you rely on the output of a run that has a timeout or that you canceled, even if the run succeeded.

The runner first asks the program and its descendants to end. They have `GracePeriod` to clean up, for example to remove
a lock file. The run still reads their output in that time. It goes on as soon as they have all ended. If the program
ends with code 0 after the request, the run still throws, because it was canceled or timed out.

How the runner asks depends on the system and on the method:

| System | A run that reads the output | `RunInTerminalAsync` |
| --- | --- | --- |
| Linux | SIGTERM | Ctrl+C from the user, or else SIGTERM |
| macOS | SIGTERM | Ctrl+C from the user. Without it, the program is killed at once. |
| Windows | Killed at once | Ctrl+C from the user. Without it, the program is killed at once. |

The terminal sends Ctrl+C to every program in it. The runner then sends no second signal, because many programs take
that as a request to end without cleaning up. Ctrl+C counts only if the user pressed it within `GracePeriod` before the
stop. On Linux the runner pauses the program and its descendants for a moment before it asks, to find all of them. If it
cannot find them or may not signal one, it kills them at once. It also kills a program that the request would only end,
such as most shells, if that program is about to start another one. Otherwise it could still start it after the request.

On Linux a program can also be starting another one just as the runner asks. The runner first lets that start finish, and
then asks both programs. If the start takes longer than about 200 ms, the runner kills the new program before it runs, unless
that program ignores SIGTERM. Otherwise the run could wait for it until `GracePeriod` is over.

The runner then tries to kill what is left. It waits up to `StopTimeout` for that to end.
`IsStopIncomplete` is `true` if the runner could not stop a process or could not confirm that it ended. Some
descendants can escape detection, as described below.

Nothing limits the time that the kill itself takes, so a run can last longer than `Timeout`, `GracePeriod` and
`StopTimeout` together. On macOS it can take seconds if there are many programs, because .NET looks through every
process on the system for each one that it kills. On Linux it can take seconds on a busy machine, because the run waits
until none of the programs can start another one.

What the run can reach depends on the system:

- **Windows.** The program joins a job before it runs, and so does everything that it starts. Windows closes a program's
  files a little after it kills the program. A stopped run waits for that too, so none of these programs has a file open
  once the run returns, unless `IsStopIncomplete` is `true`. Windows can refuse the job if your own program is in a job
  with limits on the user interface. The run then stops only the process tree. It always reports that something may still
  be running, because it cannot tell.
- **Linux and macOS.** A program whose output is captured gets a session of its own. The run stops that session and the
  program's process tree. It cannot reach a program that has moved to another session and whose parent has ended, as a
  daemon does. On Linux it still can if another program in the same process group is in the tree. Such a program has
  `GracePeriod` to clean up too. On macOS the parent can also end because the run asked it to. On Linux the run remembers
  what it asked, so it can still kill that. The run reports a program out of its reach only if that program still holds
  the output open. In the terminal there is no separate session, so the run stops only the process tree. It does not
  report what it could not reach.
- **Linux process groups.** If a child outlives its parent in a different process group, the runner needs a Linux process
  handle to stop it individually. On kernels before 5.3 or when the system refuses the handle, the child can keep running.
  If the runner can still see it in the session, it reports an incomplete stop.

A run stops a program only while your own program is running. If yours ends first, as in a crash, the other one goes on.

A program whose output is captured does not get Ctrl+C from the terminal. Only your program does, and it decides whether
to cancel the run. A program that `RunInTerminalAsync` starts does get it.

## Test code that runs programs

Take an `IProcessRunner`, and give a test one of its own. The results and exceptions have public constructors. To test what
your code does with partial output, set `IsOutputIncomplete = true` on a result. `RunForEachLineAsync` has a default
implementation that throws a `NotSupportedException`, so a runner that you wrote for an earlier version needs no change
until your code calls it. Your runner has to call `Redact`, `OnLine` and `OnLineAsync` itself if the code under test relies
on them.

```csharp
internal sealed class FakeRunner : IProcessRunner
{
    public string? Find(string program) => $"/usr/bin/{program}";

    public Task<ProcessTextResult> RunAsync(ProcessCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ProcessTextResult(command.Program, 0, [new ProcessOutputLine("README.md", standardError: false)]));

    public async Task<ProcessResult> RunForEachLineAsync(
        ProcessCommand command, Func<ProcessOutputLine, CancellationToken, ValueTask> onLine, CancellationToken cancellationToken = default)
    {
        await onLine(new ProcessOutputLine("README.md", standardError: false), cancellationToken);
        return new ProcessResult(command.Program, 0);
    }

    public Task<ProcessBytesResult> RunForBytesAsync(ProcessCommand command, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ProcessResult> RunInTerminalAsync(ProcessCommand command, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
```
