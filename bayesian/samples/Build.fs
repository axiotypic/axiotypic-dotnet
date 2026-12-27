// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Build

open System
open System.Diagnostics
open System.IO

// The tests copy the samples and their libraries together, without the source tree.
// In a checkout, let the SDK decide what needs rebuilding before F# Interactive reads References.fsx.
let private project = "../src/Axiotypic.Bayesian.FSharp"

if Directory.Exists(Path.Combine(__SOURCE_DIRECTORY__, project)) then
    let start =
        ProcessStartInfo(
            "dotnet",
            $"publish {project} -c Release -o bin -v:q",
            WorkingDirectory = __SOURCE_DIRECTORY__,
            UseShellExecute = false,
            RedirectStandardOutput = true
        )

    use child = Process.Start start |> nonNull
    Console.Error.Write(child.StandardOutput.ReadToEnd())
    child.WaitForExit()
    if child.ExitCode <> 0 then exit child.ExitCode
