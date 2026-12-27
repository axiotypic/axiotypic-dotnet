// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

open System
open System.CommandLine
open System.IO
open System.Linq
open System.Text.Json
open System.Threading
open System.Threading.Tasks
open Axiotypic.CommandLine

// The two tools in the package's README as one, with a command that waits.
let count =
    let file = Argument<string>("file", Description = "The file to read.")
    let command = Command("count", "Count the lines of a file.")
    command.Add file

    command.SetAction(
        Func<ParseResult, CancellationToken, Task<int>>(fun parsed cancellationToken ->
            task {
                let input = File.ReadLinesAsync(parsed.GetRequiredValue file, cancellationToken)
                let! lines = input.LongCountAsync(cancellationToken)
                do! parsed.InvocationConfiguration.Output.WriteLineAsync((string lines).AsMemory(), cancellationToken)
                return if lines > 0L then 0 else 1
            })
    )

    command

type FileCount = { File: string; Lines: int64 }

let results =
    ResultWriter<FileCount[]>(
        Text =
            (fun counts text ->
                for count in counts do
                    text.WriteLine $"{count.File} has {count.Lines} lines"),
        Table =
            (fun counts ->
                Table<FileCount>(
                    counts,
                    TableColumn<_>("File", (fun count -> box count.File)),
                    TableColumn<_>("Lines", (fun count -> box count.Lines), Alignment = TableAlignment.Right),
                    Notes = [| $"{counts |> Array.sumBy _.Lines} lines in all" |],
                    EmptyMessage = "There are no files."
                )),
        Json = JsonSerializerOptions.Web.GetTypeInfo<FileCount[]>()
    )

let list =
    let files = Argument<string[]>("files", Description = "The files to read.")
    let format = results.CreateOption OutputFormat.Table
    let command = Command("list", "List files and how many lines they have.")
    command.Add files
    command.Add format

    command.SetAction(
        Func<ParseResult, CancellationToken, Task<int>>(fun parsed cancellationToken ->
            task {
                let counts = ResizeArray<FileCount>()

                for file in parsed.GetRequiredValue files do
                    let input = File.ReadLinesAsync(file, cancellationToken)
                    let! lines = input.LongCountAsync(cancellationToken)
                    counts.Add { File = file; Lines = lines }

                do!
                    results.WriteAsync(
                        counts.ToArray(),
                        parsed.GetRequiredValue format,
                        parsed.InvocationConfiguration.Output,
                        cancellationToken
                    )

                return 0
            })
    )

    command

let wait =
    let command = Command("wait", "Wait until it is canceled.")

    command.SetAction(
        Func<ParseResult, CancellationToken, Task>(fun _ cancellationToken ->
            Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken))
    )

    command

let tool =
    let root = RootCommand("Counts what is in files.", HelpName = "counter")
    root.Add count
    root.Add list
    root.Add wait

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

let require arguments exitCode output error =
    use outputWriter = new StringWriter()
    use errorWriter = new StringWriter()
    let actual = tool.RunAsync(arguments, outputWriter, errorWriter).GetAwaiter().GetResult()
    let result = actual, (string outputWriter).Trim(), (string errorWriter).Trim()

    if result <> (exitCode, output, error) then
        failwith $"%A{arguments} gave %A{result}. Expected %A{(exitCode, output, error)}."

let path = Path.GetTempFileName()

try
    require [| "count"; path |] 1 "0" ""
    File.WriteAllText(path, "one\ntwo\n")
    require [| "count"; path |] 0 "2" ""

    let lines = String.concat Environment.NewLine
    let heading = "File".PadRight path.Length
    let dashes = String('-', path.Length)

    require
        [| "list"; path |]
        0
        (lines [ $"{heading}  Lines"; $"{dashes}  -----"; $"{path}      2"; ""; "2 lines in all" ])
        ""

    require [| "list"; path; "-o"; "text" |] 0 $"{path} has 2 lines" ""

    require [| "list"; path; "-o"; "json" |] 0 $"""[{{"file":{JsonSerializer.Serialize path},"lines":2}}]""" ""
finally
    File.Delete path

require [| "count"; path |] 3 "" $"Could not find file '{path}'."
require [| "count" |] 2 "" "Required argument 'file' missing for command: 'count'."

require
    [| "count"; "" |]
    3
    ""
    "counter failed: ArgumentException: The value cannot be an empty string. (Parameter 'path')"

// The same tool on the console, without a token and with one.
let requireOnConsole exitCode (run: Task<int>) =
    let actual = run.GetAwaiter().GetResult()

    if actual <> exitCode then failwith $"A run on the console gave {actual}. Expected {exitCode}."

using (new CancellationTokenSource()) (fun cancellation ->
    requireOnConsole 0 (tool.RunAsync [| "--version" |])
    requireOnConsole 0 (tool.RunAsync([| "--version" |], cancellation.Token))
    requireOnConsole 0 (tool.RunAsync([| "--version" |], cancellationToken = cancellation.Token))

    cancellation.Cancel()
    requireOnConsole 4 (tool.RunAsync([| "wait" |], cancellation.Token))
    requireOnConsole 4 (tool.RunAsync([| "wait" |], Console.Out, Console.Error, cancellation.Token)))
