#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"

Sample.publish (System.IO.Path.Combine(__SOURCE_DIRECTORY__, "..")) "../../numerics/src/Axiotypic.Statistics"

#load "../References.fsx"
#r "../bin/System.Numerics.Tensors.dll"
#r "../bin/Axiotypic.Collections.dll"
#r "../bin/Axiotypic.Numerics.dll"
#r "../bin/Axiotypic.DataFrames.dll"
#r "../bin/Axiotypic.Statistics.dll"

open System
open System.Collections.Generic
open System.CommandLine
open System.Threading
open System.Threading.Tasks
open Axiotypic.CommandLine
open Axiotypic.Statistics

let iterations =
    Argument<int>(
        "iterations",
        Description = "Number of bootstrap replicates, from 2 to 1000000.",
        DefaultValueFactory = fun _ -> 99
    )

let writer =
    ResultWriter<BootstrapResult>(
        Content =
            (fun result options ->
                options.GetContent(
                    options.Format $"Mean {result.Estimate}. 95%% interval [{result.Lower}, {result.Upper}]."
                ))
    )

let root = RootCommand "Find a bootstrap interval for the mean of the numbers 1 to 1000."
root.Add iterations

root.SetAction(
    Func<ParseResult, CancellationToken, Task<int>>(fun parsed token ->
        task {
            let count = parsed.GetRequiredValue iterations
            if count < 2 || count > 1_000_000 then invalidArg "iterations" "Choose from 2 to 1000000 replicates."

            let sample = [| 1. .. 1000. |]
            let progress = ResamplingProgress()

            let read () : IReadOnlyList<ProgressStep> =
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
            return 0
        })
)

let tool =
    CommandLineRunner(
        root,
        ParseErrorExitCode = 2,
        FailureExitCode = 3,
        CancellationExitCode = 4,
        IsExpected = (fun problem -> problem :? ArgumentException)
    )

tool.RunAsync(fsi.CommandLineArgs[1..]).GetAwaiter().GetResult() |> exit
