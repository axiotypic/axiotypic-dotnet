# Axiotypic.CommandLine

Run a tool built with [System.CommandLine](https://learn.microsoft.com/dotnet/standard/commandline/) and end it with exit
codes that you choose. The package targets .NET 11 and depends on `System.CommandLine` and `Axiotypic.Content`.
It works with trimming and Native AOT.

You write your commands with the types of System.CommandLine. This package runs them, and covers what lies between a
command and the shell:

- **Exit codes.** By default System.CommandLine returns 1 for a bad command line and for an exception. It returns 130 or
  143 if a command takes too long to stop. Here you choose each code.
- **Errors.** You list the exceptions that you expect, and a user sees only their message.
- **Cancellation.** Ctrl+C is told apart from other cancellations, such as an HTTP request that took too long.
- **[Progress](#show-progress).** A command can show counts on standard error while it runs.
- **[Confirmation](#ask-before-an-action).** A command can ask before changing files or a database.
- **Results.** A user chooses text, Markdown, HTML or JSON with `--output`.
- **Tests.** A test can run a whole command line in memory.

## Write a tool

This tool counts the lines of a file. It returns 1 if the file is empty. The
[CountLines sample](https://github.com/axiotypic/axiotypic-dotnet/tree/main/commandline/samples/CountLines)
has a C# app and an F# script that run from a clean checkout.

```csharp
using System.CommandLine;
using Axiotypic.CommandLine;

var file = new Argument<string>("file") { Description = "The file to read." };
var counter = new ResultWriter<long> { Content = (lines, options) => options.GetContent(lines) };
var output = counter.CreateOption(OutputFormat.Text);
var count = new Command("count", "Count the lines of a file.") { file, output };
count.SetAction(async (parsed, cancellationToken) =>
{
    var input = File.ReadLinesAsync(parsed.GetRequiredValue(file), cancellationToken);
    var lines = await input.LongCountAsync(cancellationToken);
    await counter.WriteAsync(lines, parsed.GetRequiredValue(output), parsed.InvocationConfiguration.Output, cancellationToken);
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
open System.Linq
open System.Threading
open System.Threading.Tasks
open Axiotypic.CommandLine

let count =
    let file = Argument<string>("file", Description = "The file to read.")
    let counter = ResultWriter<int64>(Content = (fun lines options -> options.GetContent lines))
    let output = counter.CreateOption OutputFormat.Text
    let command = Command("count", "Count the lines of a file.")
    command.Add file
    command.Add output

    command.SetAction(
        Func<ParseResult, CancellationToken, Task<int>>(fun parsed cancellationToken ->
            task {
                let input = File.ReadLinesAsync(parsed.GetRequiredValue file, cancellationToken)
                let! lines = input.LongCountAsync(cancellationToken)

                do!
                    counter.WriteAsync(
                        lines,
                        parsed.GetRequiredValue output,
                        parsed.InvocationConfiguration.Output,
                        cancellationToken
                    )

                return if lines > 0L then 0 else 1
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

### Write text, Markdown and HTML from one function

In the example above, `Content` turns the count into a paragraph. `CreateOption` gives the user three choices.
By default, `counter count notes.txt` prints the number. Add `-o markdown` for Markdown or `-o html` for a complete
page that you can save with `> count.html`. The first heading supplies the page title. Without a heading the writer
uses the program name.

Pass the options to `GetContent` so that a value such as a data frame can use the command's culture and limits.
At a terminal, text fits the available width where possible. A frame shows up to 20 rows and rounds numbers to
six significant digits by default. If you pipe the result or save it to a file, the writer sets `MaxRows`, `MaxColumns`
and `MaxDigits` to `null` so the frame keeps all rows, columns and digits.

HTML embeds figures. Markdown and redirected text give their descriptions. At a terminal the text writer also
[saves each figure](#choose-whether-to-save-figures) as a temporary HTML page and prints its path.

### Choose whether to save figures

A saved page can contain private data. If your tool handles confidential data, or must leave no files behind, set `Files`
to `Never`. The text then has only the title and description of each figure, and the image is not made.

```csharp
var results = new ResultWriter<Report>
{
    Content = (report, options) => options.GetContent(report),
    Files = SavedFiles.Never,
};
```

```fsharp
let results =
    ResultWriter<Report>(Content = (fun report options -> options.GetContent report), Files = SavedFiles.Never)
```

| `Files` | When text output saves a figure |
| --- | --- |
| `AtTerminal`, the default | Only if the text goes to a terminal |
| `Always` | Also if the text is redirected or in memory. The path is then part of the redirected text |
| `Never` | Not at all |

This setting changes only text. Markdown, HTML and JSON save no files.

- **If a page cannot be saved, the write still succeeds.** The text then has `The figure could not be saved.` and the
  reason in place of the path. A script that reads the path must allow for this. An error while the image is made reaches
  your command.
- **The path can be an address.** This happens if the output has no links and cannot show the path exactly, for example
  because its encoding lacks a character. The text then has an address such as `file:///tmp/caf%C3%A9/counts.html`. In
  .NET, `new Uri(address).LocalPath` gives the path.
- **After a successful write, the pages are yours.** The writer never deletes them, even if your command fails later. Delete
  them, or tell your users to, when nobody needs them.
- **After an error or a cancellation, the writer tries to delete the pages that it saved.** A page can stay if the system
  refuses to delete it, or if the process ends first. You get the original error, and nothing reports the page that
  stayed. If no page may ever reach the disk, use `Never`.

## Write a result

This tool lists how many lines each file has. It shows a table by default. Use `--sentences` for one sentence per file.
The user chooses the format with `--output` or `-o`.

```csharp
using System.CommandLine;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.CommandLine;
using Axiotypic.Content;

var results = new ResultWriter<FileCount[]>
{
    Content = (counts, options) => RichContent.Create(new TableBlock(
        TableBlock.Create(options, counts, new("File", count => count.File), new("Lines", count => count.Lines)))
    {
        Notes = [options.Text($"{counts.Sum(count => count.Lines)} lines in all")],
        EmptyText = "There are no files.",
    }),
    Json = CounterJson.Default.FileCountArray,
};
var sentences = new ResultWriter<FileCount[]>
{
    Content = (counts, options) => ResultContent.Lines(
        counts.Select(count => options.Text($"{count.File} has {count.Lines} lines"))),
    Json = results.Json,
};

var files = new Argument<string[]>("files") { Description = "The files to read." };
var asLines = new Option<bool>("--sentences") { Description = "Write one sentence per file." };
var format = results.CreateOption(OutputFormat.Text);
var list = new Command("list", "List files and how many lines they have.") { files, asLines, format };
list.SetAction(async (parsed, cancellationToken) =>
{
    var paths = parsed.GetRequiredValue(files);
    var counts = new FileCount[paths.Length];
    for (var i = 0; i < paths.Length; i++)
    {
        var input = File.ReadLinesAsync(paths[i], cancellationToken);
        counts[i] = new FileCount(paths[i], await input.LongCountAsync(cancellationToken));
    }

    var writer = parsed.GetValue(asLines) ? sentences : results;
    await writer.WriteAsync(counts, parsed.GetRequiredValue(format), parsed.InvocationConfiguration.Output, cancellationToken);
});

return await new CommandLineRunner(new RootCommand("Counts what is in files.") { list })
{
    ParseErrorExitCode = 2,
    FailureExitCode = 3,
    CancellationExitCode = 4,
    IsExpected = exception => exception is FileNotFoundException,
}.RunAsync(args);

internal sealed record FileCount(string File, long Lines);

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(FileCount[]))]
internal sealed partial class CounterJson : JsonSerializerContext;
```

The same tool in F#:

```fsharp
open System
open System.Collections.Immutable
open System.CommandLine
open System.IO
open System.Linq
open System.Text.Json
open System.Threading
open System.Threading.Tasks
open Axiotypic.CommandLine
open Axiotypic.Content

type FileCount = { File: string; Lines: int64 }

let results =
    ResultWriter<FileCount[]>(
        Content =
            (fun counts options ->
                let table =
                    TableBlock.Create(
                        options,
                        counts,
                        ContentColumn<_>("File", fun count -> box count.File),
                        ContentColumn<_>("Lines", fun count -> box count.Lines)
                    )

                let total = options.Format $"{counts |> Array.sumBy _.Lines} lines in all"

                RichContent.Create(
                    TableBlock(
                        table,
                        Notes = ImmutableArray.Create total,
                        EmptyText = RichText.FromString "There are no files."
                    )
                )),
        Json = JsonSerializerOptions.Web.GetTypeInfo<FileCount[]>()
    )

let sentences =
    ResultWriter<FileCount[]>(
        Content =
            (fun counts options ->
                counts
                |> Seq.map (fun count -> options.Format $"{count.File} has {count.Lines} lines")
                |> ResultContent.Lines),
        Json = results.Json
    )

let list =
    let files = Argument<string[]>("files", Description = "The files to read.")
    let asLines =
        Option<bool>("--sentences", Description = "Write one sentence per file.", DefaultValueFactory = fun _ -> false)

    let format = results.CreateOption OutputFormat.Text
    let command = Command("list", "List files and how many lines they have.")
    command.Add files
    command.Add asLines
    command.Add format

    command.SetAction(
        Func<ParseResult, CancellationToken, Task<int>>(fun parsed cancellationToken ->
            task {
                let counts = ResizeArray<FileCount>()

                for file in parsed.GetRequiredValue files do
                    let input = File.ReadLinesAsync(file, cancellationToken)
                    let! lines = input.LongCountAsync(cancellationToken)
                    counts.Add { File = file; Lines = lines }

                let writer = if parsed.GetRequiredValue asLines then sentences else results

                do!
                    writer.WriteAsync(
                        counts.ToArray(),
                        parsed.GetRequiredValue format,
                        parsed.InvocationConfiguration.Output,
                        cancellationToken
                    )

                return 0
            })
    )

    command

[<EntryPoint>]
let main args =
    let root = RootCommand "Counts what is in files."
    root.Add list

    CommandLineRunner(
        root,
        ParseErrorExitCode = 2,
        FailureExitCode = 3,
        CancellationExitCode = 4,
        IsExpected = (fun problem -> problem :? FileNotFoundException)
    )
        .RunAsync(args)
        .GetAwaiter()
        .GetResult()
```

F# has no source generator for JSON, so `GetTypeInfo` here uses reflection. That does not work with trimming or Native
AOT. A tool in F# that you publish in one of these ways can take the type information from a C# project.

```console
$ counter list notes.txt report.txt
File        Lines
----------  -----
notes.txt       5
report.txt   1200

1205 lines in all

$ counter list notes.txt --sentences
notes.txt has 5 lines

$ counter list notes.txt --output json
[{"file":"notes.txt","lines":5}]
```

Write only the result to `parsed.InvocationConfiguration.Output`. Send messages, warnings and progress to `Error` so
another program can read the result.

The built-in writers prepare the whole result in memory. They check for cancellation before they start and again before
they write. A formatting error or cancellation at either check leaves the output untouched. Once the write starts, the
token cannot interrupt it. An I/O error can still leave partial output. Limit the number and size of values from untrusted
sources. One wide cell in a table can add padding to every row.

### Choose the formats

The option, help and completion use only the formats that you set. For any other value the error names it and lists the
choices, even if a validator of the command reads the option.

| Property | Values of `--output` |
| --- | --- |
| `Content` | `text`, `markdown`, `html` |
| `Json` | `json` |

`SupportedFormats` lists the same formats in this order, and `Supports` tells you whether one is there. A writer with
neither property has an empty list. `CreateOption` and `WriteAsync` then throw an `ArgumentException` for every format.

Choose the default format when you make the option. You can also change its name.

```csharp
var format = results.CreateOption(OutputFormat.Text, "--format", "-f");
```

A tool can have a switch in place of the option:

```csharp
var json = new Option<bool>("--json") { Description = "Write JSON." };
// In the action:
var chosen = parsed.GetValue(json) ? OutputFormat.Json : OutputFormat.Text;
```

### Take the format from a setting or a second flag

A tool can have `--output`, a shorter `--json` and a setting for the user's usual format. Use `OutputFormat.TryParse` to
find the format that a name stands for, and `Supports` to check that the writer can write it. Both are needed, because
`html` is a known name even if the writer has only `Json`. `TryParse` accepts the names that the option does, in
lowercase only.

Here `--json` comes first, then `--output`, then the environment variable `COUNTER_FORMAT`. If the user gives `--json` with
another format, the command reports the conflict. The tool reads the setting only when it needs it, so a mistake there
does not stop `--help`.

```csharp
var format = results.CreateOption(OutputFormat.Text);
var json = new Option<bool>("--json") { Description = "Write JSON. Same as --output json." };
var list = new Command("list", "List files and how many lines they have.") { format, json };
list.Validators.Add(result =>
{
    // This runs before the options report a missing, repeated or unknown value, so leave those to them.
    if (result.GetResult(format) is { Implicit: false, Tokens: [var value] }
        && OutputFormat.TryParse(value.Value, out var given) && results.Supports(given) && given != OutputFormat.Json
        && result.GetResult(json) is { Tokens.Count: <= 1 } flag && flag.GetValueOrDefault<bool>())
    {
        result.AddError($"--json conflicts with --output {given}.");
    }
});

// In the action, call Choose(parsed, Environment.GetEnvironmentVariable("COUNTER_FORMAT")).
OutputFormat Choose(ParseResult parsed, string? configured)
{
    if (parsed.GetValue(json))
    {
        return OutputFormat.Json;
    }

    if (configured is null || parsed.GetResult(format) is { Implicit: false })
    {
        return parsed.GetRequiredValue(format);
    }

    return OutputFormat.TryParse(configured, out var chosen) && results.Supports(chosen)
        ? chosen
        : throw new FormatException(
            $"COUNTER_FORMAT has an unsupported value. Choose one of: {string.Join(", ", results.SupportedFormats)}.");
}
```

```fsharp
let format = results.CreateOption OutputFormat.Text

let json =
    Option<bool>("--json", Description = "Write JSON. Same as --output json.", DefaultValueFactory = fun _ -> false)

let list = Command("list", "List files and how many lines they have.")
list.Add format
list.Add json

list.Validators.Add(fun result ->
    // This runs before the options report a missing, repeated or unknown value, so leave those to them.
    match result.GetResult format, result.GetResult json with
    | null, _
    | _, null -> ()
    | given, flag when not given.Implicit && given.Tokens.Count = 1 && flag.Tokens.Count <= 1 ->
        match OutputFormat.TryParse given.Tokens[0].Value with
        | true, NonNull other when
            results.Supports other && other <> OutputFormat.Json && flag.GetValueOrDefault<bool>()
            ->
            result.AddError $"--json conflicts with --output {other}."
        | _ -> ()
    | _ -> ())

// In the action, call choose parsed (Environment.GetEnvironmentVariable "COUNTER_FORMAT").
let choose (parsed: ParseResult) (configured: string | null) =
    let isGiven =
        match parsed.GetResult format with
        | null -> false
        | given -> not given.Implicit

    if parsed.GetRequiredValue json then
        OutputFormat.Json
    elif isNull configured || isGiven then
        parsed.GetRequiredValue format
    else
        match OutputFormat.TryParse configured with
        | true, NonNull chosen when results.Supports chosen -> chosen
        | _ ->
            let choices = String.Join(", ", results.SupportedFormats)
            raise (FormatException $"COUNTER_FORMAT has an unsupported value. Choose one of: {choices}.")
```

Add `FormatException` to `IsExpected`, so that the user sees only the message. The runner keeps the line breaks of a
message, so this one leaves out the value of the setting, which can have some.

### JSON

The package uses `JsonSerializer` with the type information you supply. It adds no wrapper, property or naming policy.
The writer's line ending follows the document.

The `TextWriter` controls the byte encoding and any byte order mark. For UTF-8 without a byte order mark, use
`new StreamWriter(stream, new UTF8Encoding(false))`. For a legacy console encoding, the package escapes characters
outside ASCII as `\u00C5` and similar sequences. They mean the same in JSON.

### Tables

- **Columns line up**, also with Chinese, Japanese and Korean text, separate accents and emoji. Terminals do not all agree
  on the width of an emoji, so a row that has one can still be out of line.
- **Long values wrap** within their columns. For `Console.Out` on a terminal, the default width is one less than the
  terminal width. Other writers have no limit by default. Set `TableWidth` to choose a width. The writer leaves two
  spaces between columns and never narrows a wide column below ten cells, so the table can exceed a small limit. It
  wraps titles, notes and the empty message too.
- **A line break in a value is shown as `\n`**, so one row never looks like two.
- **`Title`** comes before the rows and **`Notes`** after them. **`EmptyText`** takes the place of the columns when
  there are no rows.

`TableBlock.Create` reads the rows and formats the cells when you call it. Pass the options from `Content` to use
the command's culture and limits. Numbers line up on the right by default. Set a column's `Alignment` to
`CellAlignment.Start` or `CellAlignment.End` to choose a side.

Set `TableWriter = DrawTable` to draw each table in text output yourself. You get a `TableBlock` with control characters
escaped and a buffer for the result. End the last row with a line break. Leave the buffer open. If the command fails or
is canceled while you draw the table, the writer discards the buffer. Markdown and HTML still use the original table.

This example draws the column headings and rows with [Spectre.Console](https://spectreconsole.net). Add the package to
your tool and import `Spectre.Console`. Use `Text` to keep brackets in a value from changing the style. If you use a
title, notes or a message for an empty table, draw those too.

Spectre.Console takes its width from the terminal. Set a width for redirected output, as here. Without a terminal, the
width can be -1, and Spectre.Console then draws `…` in place of the table.

```csharp
static void DrawTable(TableBlock table, TextWriter output)
{
    var console = AnsiConsole.Create(new AnsiConsoleSettings
    {
        Out = new AnsiConsoleOutput(output),
        Ansi = AnsiSupport.No,
        ColorSystem = ColorSystemSupport.NoColors,
    });
    if (Console.IsOutputRedirected)
    {
        console.Profile.Width = 80;
    }

    var view = new Table();
    foreach (var column in table.Columns)
    {
        view.AddColumn(new TableColumn(new Spectre.Console.Text(column.Text.ToString())));
    }

    foreach (var row in table.Rows)
    {
        view.AddRow(row.Select(cell => new Spectre.Console.Text(cell.ToString())));
    }

    console.Write(view);
}
```

### Text

For a sentence, use `options.GetContent(options.Text($"File: {path}"))`. In F#, use
`options.GetContent(options.Format $"File: {path}")`. For consecutive lines, pass one `RichText` per line to
`ResultContent.Lines` as in the file list. Keep each value inside the interpolation. If you pass a string straight
to `GetContent`, it treats line breaks in that string as part of your layout.

### Values in text and tables

The writer escapes control characters, line and paragraph separators and text direction controls in values. For example,
it shows the escape character as `\u001B`. It replaces an unpaired surrogate with the Unicode replacement character.
The same escaping applies to the words around a value. Use a `CodeBlock` for preformatted text with literal tabs.

In some cultures, such as Hebrew, .NET puts an invisible direction mark in a number or a date. The mark stays in a number
or a date that you pass as a value. It is left out if the encoding of the output lacks it. In a string, which can hold
text from somebody else, it shows as an escape such as `\u200E`.

The console of Windows often has an encoding that lacks many characters. A value then has `?`, or a character that looks
alike, in their place, and columns still line up. Some of these encodings write an arrow or a bullet as a control
character. In a value, such a character is shown as an escape too, such as `\u2190`.

Numbers and dates use the invariant culture, so the output is the same on every computer. Set `Culture` to use another.
A column has a `Format`, such as `N0`, and a value in a line of text can have one too, as in `$"{size:N0}"`.

## Show progress

Start a `ProgressDisplay` inside an action of `CommandLineRunner`. Use `StartCounter` to show one `ProgressCounter`, or
`Start` with a function that reads several counts. The display stops when you dispose it.

### Show one count

In a loop, call `Increment` as each item finishes. `using` clears the display before you write the result.

```csharp
var counter = new ProgressCounter("Files", files.Length);
var bytes = 0L;
using (ProgressDisplay.StartCounter(parsed, counter))
{
    foreach (var file in files)
    {
        bytes += new FileInfo(file).Length;
        counter.Increment();
    }
}

parsed.InvocationConfiguration.Output.WriteLine(bytes);
```

```fsharp
let counter = ProgressCounter("Files", int64 files.Length)
let mutable bytes = 0L

do
    use _ = ProgressDisplay.StartCounter(parsed, counter)

    for file in files do
        bytes <- bytes + FileInfo(file).Length
        counter.Increment()

parsed.InvocationConfiguration.Output.WriteLine bytes
```

A `ProgressCounter` is also an `IProgress<long>`. Pass it to a method that reports how many it has finished so far. The
method needs no reference to this package. `CopyAsync` here is your own.

```csharp
var counter = new ProgressCounter("Bytes", source.Length);
using (ProgressDisplay.StartCounter(parsed, counter))
{
    await CopyAsync(source, target, counter, cancellationToken);
}
```

```fsharp
let counter = ProgressCounter("Bytes", source.Length)

do!
    task {
        use _ = ProgressDisplay.StartCounter(parsed, counter)
        do! copyAsync source target counter token
    }
```

| Call | What it does to the count |
| --- | --- |
| `Report(10)` | Sets it to 10. A second `Report(10)` leaves it at 10. |
| `Increment(2)` | Adds 2. `Increment()` adds 1. |

- Use one of the two for each counter. If a method reports the whole count, do not add to it as well, because its next
  report replaces what you added.
- Several threads can share a counter. Every `Increment` counts. Of several calls to `Report`, the last to arrive wins,
  even if its count is lower, so parallel workers should call `Increment`.
- Leave out the total if you do not know it. The display then shows the count without a bar. Set `Total` when you find
  out, for example from the header of a file.
- After the display stops, the counter still counts, but nothing shows it.
- For a method that takes another type, such as `IProgress<int>`, write a class whose `Report` calls the counter's.
  Avoid `Progress<T>` with whole counts. In a console program it passes each report to the thread pool, where an older
  one can arrive last.

The [CountProgress sample](https://github.com/axiotypic/axiotypic-dotnet/tree/main/commandline/samples/CountProgress)
has a loop, a method and two parallel tasks with a row each.

### Show several counts

Pass `Start` a function that returns one `ProgressStep` for each row. For counters of your own, that is
`() => [low.Read(), high.Read()]`. You can also read counts that a library keeps, if they are safe to read on another
thread. The [BootstrapProgress sample](https://github.com/axiotypic/axiotypic-dotnet/tree/main/commandline/samples/BootstrapProgress)
uses `ResamplingProgress` from `Axiotypic.Statistics`. Only the sample needs that package.

In C#, pass the same `progress` to the calculation and to the function that the display calls.

```csharp
var progress = new ResamplingProgress();
await using var display = ProgressDisplay.Start(parsed, () =>
{
    var counts = progress.Read();
    return [new ProgressStep("Replicates", counts.CompletedReplicates, counts.TotalReplicates)];
});
var result = Bootstrap.ConfidenceInterval(sample, Stats.Mean, progress, count, seed: 811,
    maxDegreeOfParallelism: -1, cancellationToken: cancellationToken);
await writer.WriteAsync(result, OutputFormat.Text, parsed.InvocationConfiguration.Output, cancellationToken);
```

In F#, use `use` in the action's `task` expression. The display takes 64-bit counts.

```fsharp
let progress = ResamplingProgress()

let read () : System.Collections.Generic.IReadOnlyList<ProgressStep> =
    let counts = progress.Read()
    let total = counts.TotalReplicates |> Option.ofNullable |> Option.map int64 |> Option.toNullable
    [| ProgressStep("Replicates", int64 counts.CompletedReplicates, total) |]

use display = ProgressDisplay.Start(parsed, read)

let result =
    Bootstrap.ConfidenceInterval(
        ReadOnlySpan sample,
        (fun x -> Stats.Mean<float> x),
        progress,
        count,
        seed = 811UL,
        maxDegreeOfParallelism = -1,
        cancellationToken = token
    )

do! writer.WriteAsync(result, OutputFormat.Text, parsed.InvocationConfiguration.Output, token)
```

### What the display shows

The display waits a quarter of a second before reading. At a terminal it draws at most ten times a second.
Each row shows the count and elapsed minutes and seconds. With a positive total and enough room, it adds a bar.
It never predicts the finish time. Even after the last replicate the calculation still has to find the interval.

```text
Replicates  [###############---------------]   50%  2,000 of 4,000  0:12
```

- Return one `ProgressStep` per row. The display fits rows to the current window and escapes control characters in
  names. An older Windows console that refuses escape sequences can redraw one row.
- Keep the function short and return a snapshot that will not change. A slow read can finish after disposal.
  If the function throws, the display clears, ignores the exception and stops reading. The command runs on.
- Write a warning or a message to `parsed.InvocationConfiguration.Error` as usual. The display clears its rows, lets the
  text through and draws again below it. If the text does not end its line, the display waits until a later write does.
  Text that goes straight to `Console.Error` gets mixed up with the rows.
- Call `display.WriteLine("Finished the first batch.")` for a message that matters only while the display runs. It
  escapes control characters. After the display stops, including on cancellation, this call does nothing.
- Use one display at a time. `ResultWriter` stops it before writing to the command's output. If you write the result
  yourself, dispose the display first. `using` and `await using` do the same. The runner also clears it before reporting
  errors or cancellation.

Redirected standard error and `TERM=dumb` get plain lines after the initial delay and then at most once every
30 seconds. Set `writeToLog: false` in C# or `writeToLog = false` in F# to omit these updates. The check for a
terminal uses the standard error handle, the writer and its encoding. `Console.SetError` can replace the writer
with one of the same encoding without changing the handle. Pass a file or buffer directly to `RunAsync` instead.

## Ask before an action

Add an option to the command and pass it to `Confirmation.AskAsync`. Ask before you change any files or contact a
server. Include the name of the resource in the question. The runner clears any progress display and escapes control
characters in the question. The prompt goes to standard error, leaving standard output free for the result.

```csharp
var yes = new Option<bool>("--yes");
var clean = new Command("clean") { yes };
clean.SetAction(async (parsed, token) =>
{
    if (!await Confirmation.AskAsync(parsed, "Delete the cache?", yes, cancellationToken: token))
    {
        return 2;
    }

    // Delete the cache here.
    return 0;
});
```

```fsharp
let yes = Option<bool>("--yes")
let clean = Command("clean")
clean.Add yes

clean.SetAction(
    Func<ParseResult, CancellationToken, Task<int>>(fun parsed token ->
        task {
            let! agreed = Confirmation.AskAsync(parsed, "Delete the cache?", yes, cancellationToken = token)
            if agreed then
                // Delete the cache here.
                return 0
            else
                return 2
        })
)
```

With `--yes`, the command proceeds without reading a line. With `--yes=false`, it declines without asking, even
when input or error is redirected. If you omit the option, its default value cannot give consent.

With no option and both standard input and standard error connected to a terminal, the command asks the question.
Only `y` and `yes`, ignoring case, mean yes. An empty line, any other text and the end of input mean no. Ctrl+C
stops the wait. End the command then, because the console can still be reading that line.

### When the command cannot ask

If you omit the option and either stream is redirected, nobody can see the question or answer it. An error writer of
your own counts as redirected. Redirecting just the result still leaves the question in place. Pass a
`NonInteractiveConfirmationHandling` to choose what happens:

| Value | Without the option or a terminal |
| --- | --- |
| `RequireExplicitYes`, the default | `AskAsync` throws a `ConfirmationRequiredException` |
| `Decline` | `AskAsync` returns `false` and writes nothing |
| `AssumeYes` | `AskAsync` returns `true` and writes nothing |

```csharp
var agreed = await Confirmation.AskAsync(parsed, "Delete the cache?", yes, NonInteractiveConfirmationHandling.Decline, token);
```

```fsharp
let! agreed = Confirmation.AskAsync(parsed, "Delete the cache?", yes, NonInteractiveConfirmationHandling.Decline, token)
```

For the exception, the runner shows only its message, such as
`Cannot ask for confirmation without a terminal. Pass --yes to proceed.`, and returns `FailureExitCode`. You need not
list the exception in `IsExpected`. With `Decline`, say what the command skipped, because the user sees no question. Choose
`AssumeYes` only for an action that is safe without consent, or to keep existing scripts working.

An explicit option always comes first, so `--yes=false` declines even with `AssumeYes`.

An overload takes a Boolean, `allowNonInteractive`, in place of the value. `false` means `RequireExplicitYes` and `true`
means `AssumeYes`. A call that leaves out both, or passes a bare `default` in C#, uses the Boolean.

### Answer the questions from your own code

Pass a reader to `RunAsync`, before the writers. It tells the runner that someone can answer, so the command asks whatever
the writers are and even if the console is redirected. This lets a [test](#test-a-command-line) or a program with its own
window answer.

- Each question takes one line. The end of the input means no.
- `NonInteractiveConfirmationHandling` does not apply, because the command can ask.
- `Console.In` is the exception. If you pass it, the command asks only when standard input and standard error are both a
  terminal, as without a reader. Text from a pipe then cannot give consent. If you set `Console.InputEncoding`, do so
  before you get `Console.In`, because .NET then replaces that reader.
- The runner does not dispose the reader. After a cancellation, a read can still be in progress when the run returns. Do
  not use the reader again then.
- A command that reads `Console.In` itself does not get the reader.

## How a run ends

| What happened | Standard error | Exit code |
| --- | --- | --- |
| The command returned | What the command wrote | The command's own |
| The user asked for help, the version or completion | Nothing | 0, from System.CommandLine |
| The command line is wrong | Each error on its own line, then any names that System.CommandLine suggests | `ParseErrorExitCode` |
| The command threw an exception that you expect | Its message | `FailureExitCode` |
| The command had to [ask](#ask-before-an-action) and could not | Which option to pass | `FailureExitCode` |
| The command threw any other exception | The tool's name, and the exception's type and message | `FailureExitCode` |
| An action is still running a second after cancellation | `Canceling. Waiting up to 15 seconds for the command to stop.` with the default limit | The run continues |
| The user canceled the command, or your token was canceled before it started | `Canceled.`, or the message if you expect the exception | `CancellationExitCode` |
| The command took too long to stop | `Canceled before the command had ended.` | `CancellationExitCode` |

No command runs when the command line is wrong. That includes a value that a validator could not read. Suppose that a
validator compares `--first` with `--last`, and the user types `--first abc`. System.CommandLine alone throws an
`InvalidOperationException` when the validator asks for the number. The runner shows the error in the value instead. A
validator that throws for any other reason is a failure. Help, the version and completion need no value, so they still work
when a validator throws. An option's action that would run before them is then skipped.

If the error writer is closed or reports an I/O error, the runner keeps the exit code. After a cancellation it also keeps
the code if the writer [blocks](#when-standard-error-blocks).

Control characters in an error are shown as escapes, as they are [in a value](#values-in-text-and-tables). Line breaks and
tabs stay, because a message can have several lines. The runner cannot tell your line breaks from those in data that the
message quotes.

The tool's name is the `HelpName` of the root command. For a .NET tool that is its `ToolCommandName`. For any
other program it is the name of the program, unless you set it.

`ShowsStackTrace` adds the stack trace to an unexpected exception. It gets the parsed command line, so it can read an
option such as `--trace`. Keep secrets out of exception messages and arguments that a parse error might quote. The
runner escapes control characters but does not redact messages. If `IsExpected` or `ShowsStackTrace` throws, the
exception reaches the caller of `RunAsync`.

If a program such as `head` stops reading the output early, the command runs on and its exit code stays the same. .NET
ignores what a command writes to the console after that.

## Cancel a command

Ctrl+C and a termination signal cancel the token that the command got. The command then has `CancellationTimeout` to stop.
The default is 15 seconds, and `Timeout.InfiniteTimeSpan` sets no limit. The command can still return a code of its own,
for example because its work was already done. Another Ctrl+C does not end it sooner.

If the action takes more than a second to stop, the runner writes the notice in the table once. It gives the full
limit from cancellation. With no limit it says `Canceling. Waiting for the command to stop.` The notice also applies
when the caller cancels the token, including while an option's asynchronous action runs before the command.

The runner uses `TextWriter.Synchronized` so that the notice and an action's writes to
`parsed.InvocationConfiguration.Error` take turns, even with a `StringWriter`. Write each line in one call.

Only an asynchronous action gets a token. A signal ends the tool at once while a synchronous action runs, and the shell
then sees the signal's exit code. Give a command that can take a while an asynchronous action.

The same happens while an option's action runs before the command, even an asynchronous one, because System.CommandLine
handles signals only while the command itself runs. Keep such an action short.

After a signal, let the tool end when the run does. The run goes on handling signals, so that another one cannot change
the exit code. A tool that reads and runs one command line after another cannot go on after Ctrl+C.

An `OperationCanceledException` counts as a cancellation only if the user canceled the command. Otherwise something else
gave up, such as an `HttpClient` whose request took too long. That is a failure.

### When standard error blocks

A write to standard error can block, for example when a user has paused the terminal or when the program that reads the
pipe has stopped reading. After a cancellation this cannot hold up the exit code for long:

- The command has `CancellationTimeout` to end, even if it is itself waiting to write.
- The runner then has one second to clear the display and write the last message. If the writer still blocks, the run
  returns the same exit code without that message. With the default limit, the run ends within about 16 seconds. The
  second starts when the runner's own thread gets a processor, so a busy computer does not lose the message.
- With `Timeout.InfiniteTimeSpan`, a command that waits to write can wait for good. Only the last second has a limit.

The runner writes its notice and its last message in order. It leaves out a notice that is out of date by the time the
writer is free.

A write that has begun cannot be stopped. It can end after `RunAsync` has returned, and part of a progress display can
then stay on the screen. The runner and the display start no other write after that, so you can dispose a writer of your
own. The write in progress may then fail, and the runner ignores that. A command that did not end in time can still write.

Disposing of a `ProgressDisplay` waits for a write in progress, and so does everything that the command writes to
`parsed.InvocationConfiguration.Error`. Without a cancellation the runner waits for the writer too. Canceling the
caller's token once the command has ended does not shorten a wait that has already begun.

### Cancel from your own code

`RunAsync` also takes a token, for a host that has its own reason to stop. Canceling the token does what Ctrl+C does. It
also cancels an option's asynchronous action that runs before the command.

The runner looks at the token before it reads the arguments, before it starts the first action and after each action that
runs before the command. If the token is canceled by then, it starts nothing else and returns `CancellationExitCode`.

This example requests cancellation after 10 minutes. An asynchronous action still has `CancellationTimeout` to finish.
The token cannot interrupt a synchronous action. `Tool.Create` is a method of yours that builds the runner.

```csharp
using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(10));
return await Tool.Create().RunAsync(args, cancellation.Token);
```

The same in F#, with the `tool` from [the first example](#write-a-tool):

```fsharp
[<EntryPoint>]
let main args =
    use cancellation = new CancellationTokenSource(TimeSpan.FromMinutes 10.)
    tool.RunAsync(args, cancellation.Token).GetAwaiter().GetResult()
```

| Call | Use it when |
| --- | --- |
| `RunAsync(args)` | You have no token. Ctrl+C still cancels the command. |
| `RunAsync(args, cancellationToken)` | You have a token, and the tool writes to the console. |
| `RunAsync(args, output, error, cancellationToken)` | A test, a file or something else gets what the tool writes. The token is optional. |

### When the command was running another program

`CancellationExitCode` says how your tool ended. It says nothing of a program that the command had started. The runner
does not see that program or its exit code.

If the command runs the program with
[Axiotypic.Processes](https://github.com/axiotypic/axiotypic-dotnet/blob/main/commandline/src/Axiotypic.Processes/README.md)
and passes its token on, cancellation asks the process runner to stop the program too. If the runner throws
`ProcessCanceledException`, it carries the token. Its `Result` has the output so far and whether everything was stopped.
The runner can return a result if the program already succeeded.

The process runner asks the program to end before it kills it, and by default gives it 3 seconds. This and the 10 seconds
that it then waits for a killed program fit in the default `CancellationTimeout`. If you set a longer `GracePeriod`, set
a longer `CancellationTimeout` too.

- **Catch it in the command** if you need that result, for example to report what was done.
- **Let it go** if you do not. It is an `OperationCanceledException`, so the run ends as in
  [the table above](#how-a-run-ends), with `CancellationExitCode`.

## Enable tab completion

Bash, Zsh and PowerShell can complete a command, an option or a value when you press Tab. The Windows Command Prompt
has no hook for this. Follow [Microsoft's shell setup](https://learn.microsoft.com/dotnet/standard/commandline/how-to-enable-tab-completion)
for each shell you use.

1. Install the helper with `dotnet tool install --global dotnet-suggest`.
2. Add Microsoft's script for your shell to your profile.
3. Run `dotnet-suggest list`. With dotnet-suggest 3.0.1, tools installed with `dotnet tool install --global` are
   already listed. For a missing command, register its executable once with
   `dotnet-suggest register --command-path <full-path-to-the-executable>`.
4. Restart the shell so that the script picks up the list of commands.

System.CommandLine supplies the names and fixed choices. For example, `--output` offers the formats your result
writer supports. To offer values that change, add a function to the option's `CompletionSources`. This example
offers the next seven dates starting today.

```csharp
using System.CommandLine;
using System.CommandLine.Completions;
using System.Globalization;

var date = new Option<string>("--date");
date.CompletionSources.Add(_ =>
{
    var today = DateTime.Today;
    return Enumerable.Range(0, 7).Select(day =>
        new CompletionItem(today.AddDays(day).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
});
```

```fsharp
open System
open System.CommandLine
open System.CommandLine.Completions
open System.Globalization

let date = Option<string>("--date")
date.CompletionSources.Add(fun _ ->
    let today = DateTime.Today
    seq {
        for day in 0..6 do
            yield CompletionItem(today.AddDays(float day).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
    })
```

Add `date` to the command with its other options. The shell can start the tool on every press of Tab. Keep the
function quick. It must neither write output nor change anything. The runner handles the completion request
without running the command.

## Arguments that start with @

System.CommandLine normally replaces `@file` with the arguments in that file. This package turns that off, so an argument
such as `@latest` reaches the command as it is. Set `AllowsResponseFiles` to `true` only if you trust the caller to choose
files that the tool can read.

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

To test a command that [asks](#ask-before-an-action), pass the answers in a reader before the writers. This runs the `clean`
command from that section:

```csharp
using var input = new StringReader("no\n");
using var output = new StringWriter();
using var error = new StringWriter();

var exitCode = await Tool.Create().RunAsync(["clean"], input, output, error);

Assert.Equal(2, exitCode);
Assert.Empty(output.ToString());
Assert.Equal("Delete the cache? [y/N] ", error.ToString());
```

```fsharp
use input = new StringReader "no\n"
use output = new StringWriter()
use error = new StringWriter()

let exitCode = Tool.create().RunAsync([| "clean" |], input, output, error).GetAwaiter().GetResult()

Assert.Equal(2, exitCode)
Assert.Empty(output.ToString())
Assert.Equal("Delete the cache? [y/N] ", error.ToString())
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
