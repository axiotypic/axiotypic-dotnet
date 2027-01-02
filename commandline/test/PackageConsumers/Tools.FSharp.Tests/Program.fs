// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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

// The two tools in the package's README as one, with a command that waits.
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
        Json = JsonSerializerOptions.Web.GetTypeInfo<FileCount[]>(),
        Files = SavedFiles.Never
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

let wait =
    let command = Command("wait", "Wait until it is canceled.")

    command.SetAction(
        Func<ParseResult, CancellationToken, Task>(fun _ cancellationToken ->
            Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken))
    )

    command

// The helper names no types. That works only while Start has no other overload.
let startQuietly parsed read = ProgressDisplay.Start(parsed, read, writeToLog = false)

let progress =
    let command = Command("progress")

    command.SetAction(
        Func<ParseResult, CancellationToken, Task<int>>(fun parsed _ ->
            task {
                let read () = [| ProgressStep("Files", 1L, Nullable 2L) |] :> Collections.Generic.IReadOnlyList<_>
                use display = startQuietly parsed read
                display.WriteLine("One file left.")
                return 0
            })
    )

    command

let copy =
    let command = Command("copy")
    let finish (progress: IProgress<int64>) = progress.Report 2L

    command.SetAction(
        Action<ParseResult>(fun parsed ->
            let counter = ProgressCounter("Files", 2L)

            using (ProgressDisplay.StartCounter(parsed, counter, writeToLog = false)) (fun display ->
                counter.Increment()
                finish counter
                display.WriteLine "Copied the files.")

            parsed.InvocationConfiguration.Output.WriteLine(counter.Read().Completed))
    )

    command

let clean =
    let yes = Option<bool>("--yes")
    let command = Command("clean")
    command.Add yes

    command.SetAction(
        Func<ParseResult, CancellationToken, Task<int>>(fun parsed token ->
            task {
                let! agreed = Confirmation.AskAsync(parsed, "Delete the cache?", yes, cancellationToken = token)
                return if agreed then 0 else 2
            })
    )

    command

// F# infers the type of the last argument from its name. Without the name it could be either overload.
let askIf (parsed: ParseResult) (yes: Option<bool>) allow =
    Confirmation.AskAsync(parsed, "Proceed?", yes, allowNonInteractive = allow)

// Each call form of the two overloads, from the package.
let asks =
    let ask name (question: ParseResult -> Option<bool> -> CancellationToken -> Task<bool>) =
        let yes = Option<bool>("--yes")
        let command = Command name
        command.Add yes

        command.SetAction(
            Func<ParseResult, CancellationToken, Task<int>>(fun parsed token ->
                task {
                    let! agreed = question parsed yes token
                    return if agreed then 0 else 2
                })
        )

        command

    [
        ask "ask" (fun parsed yes _ -> Confirmation.AskAsync(parsed, "Proceed?", yes))
        ask "ask-false" (fun parsed yes token -> Confirmation.AskAsync(parsed, "Proceed?", yes, false, token))
        ask "ask-if" (fun parsed yes _ -> askIf parsed yes true)
        ask "ask-true" (fun parsed yes token ->
            Confirmation.AskAsync(parsed, "Proceed?", yes, allowNonInteractive = true, cancellationToken = token))
        ask "ask-require" (fun parsed yes _ ->
            Confirmation.AskAsync(parsed, "Proceed?", yes, NonInteractiveConfirmationHandling.RequireExplicitYes))
        ask "ask-decline" (fun parsed yes token ->
            Confirmation.AskAsync(parsed, "Proceed?", yes, NonInteractiveConfirmationHandling.Decline, token))
        ask "ask-assume" (fun parsed yes token ->
            Confirmation.AskAsync(
                parsed,
                "Proceed?",
                yes,
                nonInteractive = NonInteractiveConfirmationHandling.AssumeYes,
                cancellationToken = token
            ))
    ]

let tool =
    let root = RootCommand("Counts what is in files.", HelpName = "counter")
    root.Add count
    root.Add list
    root.Add wait
    root.Add progress
    root.Add copy
    root.Add clean
    asks |> List.iter root.Add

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

let run arguments =
    use outputWriter = new StringWriter()
    use errorWriter = new StringWriter()
    let actual = tool.RunAsync(arguments, outputWriter, errorWriter).GetAwaiter().GetResult()
    actual, (string outputWriter).Trim(), (string errorWriter).Trim()

let require arguments exitCode output error =
    let result = run arguments

    if result <> (exitCode, output, error) then
        failwith $"%A{arguments} gave %A{result}. Expected %A{(exitCode, output, error)}."

require [| "progress" |] 0 "" "One file left."
require [| "copy" |] 0 "2" "Copied the files."
require [| "clean"; "--yes" |] 0 "" ""

let cannotAsk = "Cannot ask for confirmation without a terminal. Pass --yes to proceed."
require [| "ask" |] 3 "" cannotAsk
require [| "ask-false" |] 3 "" cannotAsk
require [| "ask-if" |] 0 "" ""
require [| "ask-true" |] 0 "" ""
require [| "ask-require" |] 3 "" cannotAsk
require [| "ask-decline" |] 2 "" ""
require [| "ask-assume" |] 0 "" ""

let requireAnswer (answer: string) exitCode =
    use input = new StringReader(answer)
    use output = new StringWriter()
    use error = new StringWriter()
    let actual = tool.RunAsync([| "clean" |], input, output, error).GetAwaiter().GetResult()
    let result = actual, string output, string error

    if result <> (exitCode, "", "Delete the cache? [y/N] ") then
        failwith $"The answer %A{answer} gave %A{result}. Expected %d{exitCode}."

requireAnswer "yes\n" 0
requireAnswer "no\n" 2
requireAnswer "" 2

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

    require [| "count"; path; "-o"; "markdown" |] 0 "2" ""
    match run [| "count"; path; "--output"; "html" |] with
    | 0, page, "" when page.Contains("<p>2</p>", StringComparison.Ordinal) -> ()
    | result -> failwith $"Expected the count in an HTML page. Got %A{result}."

    require [| "list"; path; "--sentences"; "-o"; "text" |] 0 $"{path} has 2 lines" ""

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
