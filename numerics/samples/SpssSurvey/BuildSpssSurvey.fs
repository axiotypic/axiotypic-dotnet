// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module BuildSpssSurvey

open System
open System.Diagnostics
open System.IO

// The C# app brings the SPSS library as well as ours. The sample tests already publish it beside the script.
if File.Exists(Path.Combine(__SOURCE_DIRECTORY__, "SpssSurvey.cs")) then
    let start =
        ProcessStartInfo(
            "dotnet",
            WorkingDirectory = __SOURCE_DIRECTORY__,
            UseShellExecute = false,
            RedirectStandardOutput = true
        )

    for arg in [ "publish"; "SpssSurvey.cs"; "-c"; "Release"; "-p:PublishAot=false"; "-o"; "../bin"; "-v:q" ] do
        start.ArgumentList.Add arg

    use child = Process.Start start |> nonNull
    Console.Error.Write(child.StandardOutput.ReadToEnd())
    child.WaitForExit()
    if child.ExitCode <> 0 then exit child.ExitCode
