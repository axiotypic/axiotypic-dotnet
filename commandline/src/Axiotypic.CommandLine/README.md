# Axiotypic.CommandLine

Run a tool built with [System.CommandLine](https://learn.microsoft.com/dotnet/standard/commandline/) and end it with exit
codes that you choose. The package targets .NET 11, needs only `System.CommandLine`, and works with trimming and Native
AOT.

You write your commands with the types of System.CommandLine. This package runs them, and covers what lies between a
command and the shell:

- **Exit codes.** By default System.CommandLine returns 1 for a bad command line and for an exception. It returns 130 or
  143 if a command takes too long to stop. Here you choose each code.
- **Errors.** You list the exceptions that you expect, and a user sees only their message.
- **Cancellation.** Ctrl+C is told apart from other cancellations, such as an HTTP request that took too long.
- **Tests.** A test can run a whole command line in memory.

## Write a tool

This tool counts the lines of a file. It returns 1 if the file is empty.

```csharp
using System.CommandLine;
using Axiotypic.CommandLine;

var file = new Argument<string>("file") { Description = "The file to read." };
var count = new Command("count", "Count the lines of a file.") { file };
count.SetAction(async (parsed, cancellationToken) =>
{
    var lines = 0;
    await foreach (var _ in File.ReadLinesAsync(parsed.GetRequiredValue(file), cancellationToken))
    {
        lines++;
    }

    await parsed.InvocationConfiguration.Output.WriteLineAsync($"{lines}");
    return lines > 0 ? 0 : 1;
});

var trace = new Option<bool>("--trace") { Description = "Show the stack trace of an unexpected error.", Recursive = true };
return await new CommandLineRunner(new RootCommand("Counts what is in files.") { count, trace })
{
    ParseErrorExitCode = 2,
    FailureExitCode = 3,
    CancellationExitCode = 4,
    IsExpected = exception => exception is FileNotFoundException,
    ShowsStackTrace = parsed => parsed.GetValue(trace),
}.RunAsync(args);
```

The same tool in F#:

```fsharp
open System
open System.CommandLine
open System.IO
open System.Threading
open System.Threading.Tasks
open Axiotypic.CommandLine

let count =
    let file = Argument<string>("file", Description = "The file to read.")
    let command = Command("count", "Count the lines of a file.")
    command.Add file

    command.SetAction(
        Func<ParseResult, CancellationToken, Task<int>>(fun parsed cancellationToken ->
            task {
                let! lines = File.ReadAllLinesAsync(parsed.GetRequiredValue file, cancellationToken)
                do! parsed.InvocationConfiguration.Output.WriteLineAsync $"{lines.Length}"
                return if lines.Length > 0 then 0 else 1
            })
    )

    command

let tool =
    let root = RootCommand "Counts what is in files."
    root.Add count

    let trace =
        Option<bool>(
            "--trace",
            Description = "Show the stack trace of an unexpected error.",
            DefaultValueFactory = (fun _ -> false),
            Recursive = true
        )

    root.Add trace

    CommandLineRunner(
        root,
        ParseErrorExitCode = 2,
        FailureExitCode = 3,
        CancellationExitCode = 4,
        IsExpected = (fun problem -> problem :? FileNotFoundException),
        ShowsStackTrace = _.GetRequiredValue(trace)
    )

[<EntryPoint>]
let main args = tool.RunAsync(args).GetAwaiter().GetResult()
```

A command writes to `parsed.InvocationConfiguration.Output` and `Error`, and not to `Console`. In the finished tool they
are the console. In a test they are whatever the test supplies.

## How a run ends

| What happened | Standard error | Exit code |
| --- | --- | --- |
| The command returned | Only what the command wrote | The command's own |
| The user asked for help or the version | Nothing | 0, from System.CommandLine |
| The command line is wrong | Each error, on a line of its own | `ParseErrorExitCode` |
| The command threw an exception that you expect | Its message | `FailureExitCode` |
| The command threw any other exception | The tool's name, and the exception's type and message | `FailureExitCode` |
| The user canceled the command | `Canceled.`, or the message if you expect the exception | `CancellationExitCode` |
| The command took too long to stop | `Canceled before the command had ended.` | `CancellationExitCode` |

No command runs when the command line is wrong.

The tool's name is the `HelpName` of the root command. For a .NET tool that is its `ToolCommandName`. For any
other program it is the name of the program, unless you set it.

`ShowsStackTrace` adds the stack trace to an exception that you do not expect. It gets the parsed command line, so it can
read an option such as `--trace`.

If a program such as `head` stops reading the output early, the command runs on and its exit code stays the same. .NET
ignores what a command writes to the console after that.

## Cancel a command

Ctrl+C and a termination signal cancel the token that the command got. The command then has `CancellationTimeout` to stop.
The default is 15 seconds, and `Timeout.InfiniteTimeSpan` sets no limit. The command can still return a code of its own,
for example because its work was already done. Another Ctrl+C does not end it sooner.

Only an asynchronous action gets a token. A signal ends the tool at once while a synchronous action runs, and the shell
then sees the signal's exit code. Give a command that can take a while an asynchronous action.

The same happens while an option's action runs before the command, even an asynchronous one, because System.CommandLine
handles signals only while the command itself runs. Keep such an action short.

After a signal, let the tool end when the run does. The run goes on handling signals, so that another one cannot change
the exit code. A tool that reads and runs one command line after another cannot go on after Ctrl+C.

An `OperationCanceledException` counts as a cancellation only if the user canceled the command. Otherwise something else
gave up, such as an `HttpClient` whose request took too long. That is a failure.

`RunAsync` also takes a token. Canceling it does what Ctrl+C does, so a test can check how a command stops. It also cancels
an option's asynchronous action that runs before the command, and the command then does not start.

## Arguments that start with @

System.CommandLine normally replaces `@file` with the arguments in that file. This package turns that off, so an argument
such as `@latest` reaches the command as it is. Set `AllowsResponseFiles` to `true` to turn it on.

## Test a command line

A test passes its own writers and checks what the tool wrote. It needs no process and does not touch the console. Put the
code that builds the runner in a method, `Tool.Create` here, so that `Main` and the tests share it.

```csharp
using var output = new StringWriter();
using var error = new StringWriter();

var exitCode = await Tool.Create().RunAsync(["count", "missing.txt"], output, error);

Assert.Equal(3, exitCode);
Assert.Empty(output.ToString());
Assert.StartsWith("Could not find file", error.ToString());
```

## Divide a large tool into groups

This is advice. The package has no types for it.

- **One type for each command.** Give it a `Create` method that builds the command, its options and its action. Keep the
  work itself in a class that knows nothing of the command line.
- **A group is a command without an action.** Its own `Create` method adds the commands below it. A user who names only
  the group gets an error.
- **Options for a whole group go on the group.** Set `Recursive` to `true`, and every command below accepts them.
- **Keep the exit codes in one place.** Scripts depend on them, so list them in your README too.

```csharp
using System.CommandLine;

internal static class RepositoryCommands
{
    public static Command Create()
    {
        var directory = new Option<string>("--directory")
        {
            Description = "The repository's directory.",
            DefaultValueFactory = _ => ".",
            Recursive = true,
        };
        return new Command("repository", "Look after a repository.")
        {
            directory,
            CleanCommand.Create(directory),
            CheckCommand.Create(directory),
        };
    }
}

internal static class CleanCommand
{
    public static Command Create(Option<string> directory)
    {
        var dryRun = new Option<bool>("--dry-run") { Description = "Show what would be deleted, and delete nothing." };
        var command = new Command("clean", "Delete the build output.") { dryRun };
        command.SetAction((parsed, cancellationToken) => new Cleaner(parsed.InvocationConfiguration.Output)
            .CleanAsync(parsed.GetRequiredValue(directory), parsed.GetValue(dryRun), cancellationToken));
        return command;
    }
}
```

`Main` then needs only the groups:

```csharp
var root = new RootCommand("Looks after repositories.") { RepositoryCommands.Create(), PackageCommands.Create() };
```
