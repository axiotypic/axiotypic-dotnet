// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Sample

open System
open System.Diagnostics
open System.IO

// The tests copy the libraries beside the samples without the source tree. In a checkout, let the
// SDK decide what needs rebuilding before F# Interactive reads the family's References.fsx.
let publish directory project =
    if Directory.Exists(Path.Combine(directory, "../src")) then
        let start =
            ProcessStartInfo(
                "dotnet",
                WorkingDirectory = directory,
                UseShellExecute = false,
                RedirectStandardOutput = true
            )

        for arg in [ "publish"; $"../src/{project}"; "-c"; "Release"; "-o"; "bin"; "-v:q" ] do
            start.ArgumentList.Add arg

        use child = Process.Start start |> nonNull
        Console.Error.Write(child.StandardOutput.ReadToEnd())
        child.WaitForExit()
        if child.ExitCode <> 0 then exit child.ExitCode
