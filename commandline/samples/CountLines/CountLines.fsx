#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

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

tool.RunAsync(fsi.CommandLineArgs[1..]).GetAwaiter().GetResult() |> exit
