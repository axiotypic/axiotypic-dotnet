// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Runs one half of an exchange test, in either language, in a new process.
module Axiotypic.Statistics.Modeling.FSharp.Tests.ExchangeProcess

open System
open System.Diagnostics
open System.IO
open Xunit

/// Gives the test a folder through an environment variable, and fails if the test fails or does not exist.
let run (project: string) (test: string) (variable: string) (folder: string) =
    task {
        // Both projects have the same layout below their own folders.
        let assembly =
            Path.Combine(
                AppContext.BaseDirectory.Replace(
                    "Axiotypic.Statistics.Modeling.FSharp.Tests",
                    project,
                    StringComparison.Ordinal
                ),
                project + ".dll"
            )

        let start =
            ProcessStartInfo(
                "dotnet",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            )

        start.Environment[variable] <- folder
        start.ArgumentList.Add assembly
        start.ArgumentList.Add "--filter-method"
        start.ArgumentList.Add $"*.{test}"
        use child = nonNull (Process.Start start)
        let errors = child.StandardError.ReadToEndAsync()
        let! output = child.StandardOutput.ReadToEndAsync()
        let! errors = errors
        do! child.WaitForExitAsync()
        // The code is not 0 if the filter finds no test.
        Assert.True((child.ExitCode = 0), $"{project} {test}:\n{output}\n{errors}")
    }
