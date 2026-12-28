// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module BuildSimulations

open System
open System.Diagnostics
open System.IO

// The sample tests already publish the paired app beside the script.
if File.Exists(Path.Combine(__SOURCE_DIRECTORY__, "Simulations.cs")) then
    let start =
        ProcessStartInfo(
            "dotnet",
            WorkingDirectory = __SOURCE_DIRECTORY__,
            UseShellExecute = false,
            RedirectStandardOutput = true
        )

    for arg in [ "publish"; "Simulations.cs"; "-c"; "Release"; "-p:PublishAot=false"; "-o"; "../bin"; "-v:q" ] do
        start.ArgumentList.Add arg

    use child = Process.Start start |> nonNull
    Console.Error.Write(child.StandardOutput.ReadToEnd())
    child.WaitForExit()
    if child.ExitCode <> 0 then exit child.ExitCode
