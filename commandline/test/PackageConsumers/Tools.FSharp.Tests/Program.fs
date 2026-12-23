// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

open System
open System.CommandLine
open System.IO
open System.Threading
open System.Threading.Tasks
open Axiotypic.CommandLine

// The tool in the package's README.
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
    let root = RootCommand("Counts what is in files.", HelpName = "counter")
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
finally
    File.Delete path

require [| "count"; path |] 3 "" $"Could not find file '{path}'."
require [| "count" |] 2 "" "Required argument 'file' missing for command: 'count'."

require
    [| "count"; "" |]
    3
    ""
    "counter failed: ArgumentException: The value cannot be an empty string. (Parameter 'path')"
