# CommandLine release notes

## Next release

### Progress on standard error

Use [`ProgressDisplay`](src/Axiotypic.CommandLine/README.md#show-progress) to show counts and elapsed time while
a command runs. The display reads counts on a separate thread. Redirected standard error gets occasional plain
lines unless you turn them off. The command's result still goes to standard output.

### One count without a function that reads it

Pass a `ProgressCounter` to `ProgressDisplay.StartCounter` to show one count. `Increment` adds to it and `Report` sets
it. It is an `IProgress<long>`, so a method that reports its progress can take it. The
[guide](src/Axiotypic.CommandLine/README.md#show-one-count) shows a loop and such a method.

A `ProgressDisplay` now also works with a plain `using`, so a synchronous action can stop it. `await using` works as
before.

### Results that save no figure files

Set `Files = SavedFiles.Never` on a `ResultWriter<T>` to show figures at a terminal without saving them as HTML pages.
`SavedFiles.Always` saves them for redirected text too. The default has not changed. The
[guide](src/Axiotypic.CommandLine/README.md#choose-whether-to-save-figures) says who deletes the pages and when one can
stay after an error.

The path of a saved figure is now a `file:` address if the output has no links and cannot show the path exactly. It used
to have `?` or an escape in place of a character, so it led nowhere. Output in UTF-8 changes only for a path with a
character that could act on a terminal.

### The formats that a result supports

`ResultWriter<T>.SupportedFormats` lists the formats that a writer can write, and `Supports` checks one.
`OutputFormat.TryParse` finds a format by its name. Use them in place of your own list of names when the format comes from
a setting or has to agree with a second flag:

```csharp
// Old
if (name is "text" or "markdown" or "html" or "json")

// New
if (OutputFormat.TryParse(name, out var format) && results.Supports(format))
```

```fsharp
match OutputFormat.TryParse name with
| true, NonNull format when results.Supports format -> Some format
| _ -> None
```

Names are in lowercase only, as in the option. The [guide](src/Axiotypic.CommandLine/README.md#take-the-format-from-a-setting-or-a-second-flag)
has a whole command. The option, its errors, help and completion have not changed.

### Confirmation before an action

`Confirmation.AskAsync` asks a yes or no question on standard error. Add an option such as `--yes` for scripts.
The [guide](src/Axiotypic.CommandLine/README.md#ask-before-an-action) explains when the command can proceed without it.

If the command cannot ask, it throws a `ConfirmationRequiredException`. The runner shows only the message, which names
the option to pass.

### Large output from another program

`RunForEachLineAsync` passes each line that a program writes to a function and waits for it, without keeping any line. Use
it in place of `RunAsync` when the output may not fit in memory. The
[guide](src/Axiotypic.Processes/README.md#process-each-line-without-keeping-it) explains the limits, and what happens after
a timeout or a cancellation.

Your own implementations of `IProcessRunner` still compile and run. They throw a `NotSupportedException` from the new
method until you add it. `RunAsync` and `RunForBytesAsync` still keep all of the output.

### A named choice for a command that cannot ask

`Confirmation.AskAsync` has an overload that takes a `NonInteractiveConfirmationHandling`: `RequireExplicitYes`,
`Decline` or `AssumeYes`. It says what happens if the user did not pass the option and the command cannot ask. `Decline`
is new. The overload with `allowNonInteractive` stays and keeps its meaning. To name the choice in an existing call:

| Old call | New call |
| --- | --- |
| `AskAsync(parsed, question, yes)` | No change, or add `NonInteractiveConfirmationHandling.RequireExplicitYes` |
| `AskAsync(parsed, question, yes, allowNonInteractive: true)` | `AskAsync(parsed, question, yes, NonInteractiveConfirmationHandling.AssumeYes)` |

**Breaking change.** In 0.28.0 this enum was called `NonInteractiveConfirmation`. The new name says that it chooses how
to handle the case. Its members and their numbers have not changed. Use the new name in C# and F#:

```csharp
// Old
await Confirmation.AskAsync(parsed, question, yes, NonInteractiveConfirmation.Decline, token)

// New
await Confirmation.AskAsync(parsed, question, yes, NonInteractiveConfirmationHandling.Decline, token)
```

Also rebuild programs and libraries that were compiled against the old overload. Without that, the call fails when it
runs, because the old overload and its enum are gone.

**Breaking change.** Because there are now two overloads, some code has to say which one it means:

- **F#.** A helper that passes on a value whose type F# infers from `AskAsync` no longer compiles. The error is FS0041.
  Give the type or name the argument:

  ```fsharp
  // Old
  let ask (parsed: ParseResult) (yes: Option<bool>) allow =
      Confirmation.AskAsync(parsed, "Proceed?", yes, allow)

  // New, with the type
  let ask (parsed: ParseResult) (yes: Option<bool>) (allow: bool) =
      Confirmation.AskAsync(parsed, "Proceed?", yes, allow)

  // New, with the name
  let ask (parsed: ParseResult) (yes: Option<bool>) allow =
      Confirmation.AskAsync(parsed, "Proceed?", yes, allowNonInteractive = allow)
  ```

- **C#.** Code that stores the method without a type has to give it. Change `var ask = Confirmation.AskAsync;` to
  `Func<ParseResult, string, Option<bool>, bool, CancellationToken, Task<bool>> ask = Confirmation.AskAsync;`.
- **Reflection.** A search for `AskAsync` or `RunAsync` by name alone has to give the parameter types too.

Other calls compile and behave as before.

### Answers from your own code

`CommandLineRunner.RunAsync` has an overload that takes a `TextReader` before the writers. A command then asks its
questions and reads the answers there, so a test needs no console. See
[the guide](src/Axiotypic.CommandLine/README.md#answer-the-questions-from-your-own-code).

### Time for a program to clean up

A run that is canceled or times out now asks the program to end before it kills it. Set `ProcessCommand.GracePeriod` to
change the 3 seconds that the program has. The [guide](src/Axiotypic.Processes/README.md#how-a-program-is-stopped) lists
how each system asks. This changes what a caller can see on Linux and macOS:

- A program that ignores the request ends up to 3 seconds later than before. Set `GracePeriod` to `TimeSpan.Zero` to kill
  it at once, as before.
- The exit code in a `ProcessCanceledException` or a `ProcessTimeoutException` can be 143 or the program's own, and not
  only 137. It can even be 0.
- The result can have lines that the program wrote while it cleaned up.

After Ctrl+C, a program that `RunInTerminalAsync` started gets the same time, on Windows too. The run used to kill it
while it was still dealing with Ctrl+C.

### Part of a program's output

`ProcessResult.EnsureSuccess` checks only the exit code. A run that is canceled or times out can still return the exit code
0 with part of the output. Call `EnsureCompleteOutput` too before you use the output as a complete answer:

```csharp
result.EnsureSuccess();
result.EnsureCompleteOutput();
```

F# makes the same calls. The second throws a `ProcessOutputIncompleteException`, and its `Result` has the output so far.
`IsSuccess` and `IsOutputComplete` are the same checks without an exception. Existing code works as before. The
[guide](src/Axiotypic.Processes/README.md#check-a-result) explains when to check `IsStopIncomplete` too.

### Files of a program that has ended

On Windows, a run whose output is captured could return a moment before Windows had closed the program's
files. Deleting the program or its directory then failed with "Access to the path is denied". The run now waits until
the program has ended.

### Messages while progress shows

A command can write to `parsed.InvocationConfiguration.Error` while a `ProgressDisplay` runs. The text used to end up in
the same line as the bar. The command now always gets a writer of the runner's own there. A tool that compares it with
`Console.Error` to look for a terminal must use `Console.IsErrorRedirected` instead.

### A mistyped value in a command with a validator

A validator that reads a value with the wrong type, or one that is missing, no longer makes the run fail with
`InvalidOperationException`. The runner shows the error in the value and returns `ParseErrorExitCode`. A script that
expects `FailureExitCode` here sees the other code.

### Help, version and completion with a validator that throws

A validator that throws, for example because a required option is missing, no longer stops help, the version or completion.
They used to return `FailureExitCode` and now return 0. In any other run, a validator that throws is still a failure.
The runner then skips any action of an option or a directive that would have run first.

Once a validator has thrown, the runner wraps each validator in the `Validators` lists of the tool. `Remove` with your
own delegate then returns `false`, and the validator stays in force. Use `RemoveAt` or `Clear` if you change a list
after a run.

### A token that is already canceled

`RunAsync` no longer starts a command if its token is canceled before the run or while it reads the arguments. The command
also does not start if the token is canceled during a synchronous action of an option before it. The runner returns
`CancellationExitCode`. The command used to run and return its own code. This also applies to help and to a command line
that is wrong, if the token is canceled before the run.

### An output format that the command does not support

`ResultWriter<T>.CreateOption` used to give a validator the default format when the user typed one that the command does
not support. The validator could then report the wrong problem. The runner now names the bad value and lists the choices.
If you parse without the runner, a validator that reads such a value gets an `InvalidOperationException`, as it does for
any other option with a bad value.

### Suggestions after a typing error

When a command or option is misspelled, the runner now writes any suggestions from System.CommandLine to standard
error after the errors. A script that compares diagnostics can see these extra lines. The exit code stays the same.

### Cancellation notice

Scripts that compare standard error can see an extra line when an asynchronous action takes more than a second to
stop. With the default limit it says `Canceling. Waiting up to 15 seconds for the command to stop.` The limit, the
last message and the exit code stay the same. See [how a run ends](src/Axiotypic.CommandLine/README.md#how-a-run-ends).

### Names that were null

A default `ProgressStep` now has an empty `Name`, not null. It equals a step with an empty name and the same counts. A step
made with a null name has an empty one too.

`ProcessStartException` and `ProgramNotFoundException` now refuse a null or empty program with an `ArgumentException` for
`program`. This matters only if you create them yourself, for example in a test.

### Deeply nested alternatives

Text output no longer overflows the stack when a `RawBlock` holds another in its alternative many thousands of times.

### Cancellation while standard error blocks

A paused terminal or a full pipe on standard error could keep a canceled run from ending. The run now ends at most about
a second after `CancellationTimeout`, with the same exit code. If the writer still blocks then, the last message is
missing. See [when standard error blocks](src/Axiotypic.CommandLine/README.md#when-standard-error-blocks).

After a cancellation the runner writes its own messages on another thread. A writer that you pass to `RunAsync` can
notice that.

### Breaking change to command results

Rebuild tools that used `ResultWriter<T>.Text` or `.Table`. Set `Content` to a function that takes the result and
its formatting options and returns `RichContent`. It supplies `text`, `markdown` and `html`. Keep `Json` if your
tool writes JSON. Its settings and output stay the same.

Change `--output table` to `--output text` and `OutputFormat.Table` to `OutputFormat.Text`. A table is now part of a
result. If your tool offers both a table and sentences, choose the content in the command. For example, the
[file list](src/Axiotypic.CommandLine/README.md#write-a-result) uses a table by default and offers `--sentences`.

### Write lines and tables

Import `Axiotypic.Content` alongside `Axiotypic.CommandLine`. These examples use the guide's `FileCount` type.
Replace each `LineWriter.WriteLine` call with a line from `options.Text` in C# or `options.Format` in F#.
Use `TableBlock.Create` and `ContentColumn<TRow>` in place of `Table<TRow>` and `TableColumn<TRow>`.

```csharp
var sentences = new ResultWriter<FileCount[]>
{
    Content = (counts, options) => ResultContent.Lines(
        counts.Select(count => options.Text($"{count.File} has {count.Lines} lines"))),
};
var table = new ResultWriter<FileCount[]>
{
    Content = (counts, options) => RichContent.Create(
        TableBlock.Create(options, counts, new("File", count => count.File), new("Lines", count => count.Lines))),
};
```

```fsharp
let sentences =
    ResultWriter<FileCount[]>(
        Content =
            (fun counts options ->
                counts
                |> Seq.map (fun count -> options.Format $"{count.File} has {count.Lines} lines")
                |> ResultContent.Lines)
    )

let table =
    ResultWriter<FileCount[]>(
        Content =
            (fun counts options ->
                TableBlock.Create(
                    options,
                    counts,
                    ContentColumn<_>("File", fun count -> box count.File),
                    ContentColumn<_>("Lines", fun count -> box count.Lines)
                )
                |> fun block -> RichContent.Create(block))
    )
```

Keep file names and other values inside the interpolation. A line break in a name then prints as `\n` in text.
Paragraphs escape literal tabs too. Use a `CodeBlock` for preformatted text or columns to line up values.

### Update a custom table writer

`TableWriter` takes a `TableBlock` and a `TextWriter` for each table in text output. Write complete lines to that
buffer and leave it open. CommandLine discards the whole result on cancellation or a formatting error. Markdown
and HTML use the original blocks. See the [Spectre.Console example](src/Axiotypic.CommandLine/README.md#tables).

- Read `column.Text` in place of `column.Heading`. Cells, headings, titles and notes are `RichText`. Call
  `ToString()` for the display text. The callback receives escaped values in the output encoding.
- Use `EmptyText` in place of `EmptyMessage`. Set `CellAlignment.Start` or `CellAlignment.End` in place of
  `TableAlignment.Left` or `TableAlignment.Right`. Numeric columns align to the end by default.
- Build the table inside `Content`. It formats the rows at creation. The built-in layout wraps titles, empty
  messages and notes at the table width. `TableWidth` still sets that width for text output.

### SQL status

`axiotypic-sql status` still shows the five latest releases and steps and counts any earlier entries.
The text preview can wrap at the terminal width. Redirected text keeps the same lines and indentation.
Markdown, HTML and JSON still include both full journals.
