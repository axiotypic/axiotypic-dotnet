// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Runs a test in a new process of each language, with one folder in which they leave files for each other.
/// ExchangeFolder.cs in the C# test project is the other half.
module internal Axiotypic.Modeling.FSharp.Tests.Exchange

open System
open System.Diagnostics
open System.IO
open Xunit

[<Literal>]
let private FolderVariable = "AXIOTYPIC_MODELING_EXCHANGE"

/// Runs a test in the folder that both languages share, or alone in one of its own.
let inFolder (test: string -> bool -> unit) =
    match Option.ofObj (Environment.GetEnvironmentVariable FolderVariable) with
    | Some folder -> test folder true
    | None ->
        let folder = Directory.CreateTempSubdirectory "axiotypic-modeling-"

        try
            test folder.FullName false
        finally
            folder.Delete true

/// Runs one test of a class that both projects have, in a new process.
let private run (project: string) (test: string) (folder: string) =
    task {
        // Both projects have the same layout below their own folders.
        let assembly =
            Path.Combine(
                AppContext.BaseDirectory.Replace("Axiotypic.Modeling.FSharp.Tests", project, StringComparison.Ordinal),
                project + ".dll"
            )

        let start =
            ProcessStartInfo(
                "dotnet",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            )

        start.Environment[FolderVariable] <- folder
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

/// Saves in one language and then loads in the other.
let exchange (tests: string) (writer: string) (reader: string) =
    task {
        let folder = Directory.CreateTempSubdirectory "axiotypic-modeling-"

        try
            do! run writer $"{tests}.Save" folder.FullName
            do! run reader $"{tests}.Load" folder.FullName
        finally
            folder.Delete true
    }
