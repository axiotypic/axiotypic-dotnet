// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Build

open System
open System.Diagnostics
open System.IO

// Tests stage the scripts beside the published library. In a checkout, let the SDK build it before FSI reads #r.
let private project = "../src/Axiotypic.Causal"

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
