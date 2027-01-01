// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Runs the exchange test of a saved frame predictor in a new process, as either the writer or the reader.
module internal Axiotypic.MachineLearning.Modeling.FSharp.Tests.FrameExchange

open System
open System.Diagnostics
open System.IO
open Xunit

let run (tests: string) (project: string) (variable: string) (path: string) =
    task {
        let directory =
            AppContext.BaseDirectory.Replace(
                "Axiotypic.MachineLearning.Modeling.FSharp.Tests",
                project,
                StringComparison.Ordinal
            )

        let start =
            ProcessStartInfo(
                "dotnet",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            )

        start.Environment[variable] <- path
        start.ArgumentList.Add(Path.Combine(directory, project + ".dll"))
        start.ArgumentList.Add "--filter-method"
        start.ArgumentList.Add("*." + tests + ".Exchange*")
        use child = nonNull (Process.Start start)
        let errors = child.StandardError.ReadToEndAsync()
        let! output = child.StandardOutput.ReadToEndAsync()
        let! errors = errors
        do! child.WaitForExitAsync()
        Assert.True((child.ExitCode = 0), $"{project} {variable} exited with {child.ExitCode}\n{output}\n{errors}")
    }
