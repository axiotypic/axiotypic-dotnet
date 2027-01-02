// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

open System
open System.IO
open System.Threading
open System.Threading.Tasks
open Axiotypic.Processes

let require expected condition = if not condition then failwith $"Expected %s{expected}."

let runner: IProcessRunner = ProcessRunner()

let run command (cancellation: CancellationToken) = runner.RunAsync(command, cancellation).GetAwaiter().GetResult()

let check () =
    let version = run (ProcessCommand("git", [ "--version" ])) CancellationToken.None
    version.EnsureSuccess()
    version.EnsureCompleteOutput()
    version.StandardOutput.StartsWith("git version ", StringComparison.Ordinal) |> require "the version that git wrote"

    try
        ProcessTextResult("git", 0, [], IsOutputIncomplete = true).EnsureCompleteOutput()
        failwith "Expected incomplete output."
    with :? ProcessOutputIncompleteException as incomplete ->
        (incomplete.Result.IsSuccess, incomplete.Result.IsOutputComplete) = (true, false)
        |> require "a success with part of the output"

    let passed = ResizeArray()

    let failing =
        ProcessCommand(
            "git",
            [ "no-such-command" ],
            Environment = readOnlyDict [ "LC_ALL", "C" ],
            Redact = (fun text -> text.Replace("no-such-command", "***")),
            OnLine = (fun line -> passed.Add(line.StandardError, line.Content))
        )

    let failed = run failing CancellationToken.None
    failed.ExitCode = 1 |> require "a nonzero exit code as a result"
    passed[0] = (true, "git: '***' is not a git command. See 'git --help'.")
    |> require "the reason, without what was removed"

    use written = new StringWriter()

    let streamed =
        runner
            .RunForEachLineAsync(
                ProcessCommand("git", [ "stripspace" ], Input = "one\ntwo\n"),
                (fun line token -> ValueTask(written.WriteLineAsync(line.Content.AsMemory(), token))),
                CancellationToken.None
            )
            .GetAwaiter()
            .GetResult()

    streamed.EnsureSuccess()
    written.ToString() = $"one{Environment.NewLine}two{Environment.NewLine}" |> require "each line as it arrived"

    use saved = new StringWriter()

    let awaited =
        run
            (ProcessCommand(
                "git",
                [ "stripspace" ],
                Input = "one\ntwo\n",
                OnLineAsync = (fun line token -> ValueTask(saved.WriteLineAsync(line.Content.AsMemory(), token)))
            ))
            CancellationToken.None

    awaited.EnsureSuccess()
    awaited.EnsureCompleteOutput()

    (awaited.StandardOutput, saved.ToString()) = ("one\ntwo", written.ToString())
    |> require "each line as it arrived, and a copy in the result"

    try
        run (ProcessCommand("axiotypic-no-such-program")) CancellationToken.None |> ignore
        failwith "Expected no such program."
    with :? ProgramNotFoundException as missing ->
        missing.Message = "'axiotypic-no-such-program' was not found in PATH."
        |> require "the name of the missing program"

    // This program again, as the one to stop.
    let self = nonNull Environment.ProcessPath

    try
        run (ProcessCommand(self, [ "wait" ], Timeout = TimeSpan.FromSeconds 3.)) CancellationToken.None |> ignore
        failwith "Expected a timeout."
    with :? ProcessTimeoutException as timeout ->
        match timeout.Result with
        | :? ProcessTextResult as result -> result.StandardOutput = "ready" |> require "the output so far"
        | result -> failwith $"Expected lines, found {result.GetType().Name}."

    use cancellation = new CancellationTokenSource()

    try
        run (ProcessCommand(self, [ "wait" ], OnLine = (fun _ -> cancellation.Cancel()))) cancellation.Token |> ignore
        failwith "Expected a cancellation."
    with :? ProcessCanceledException as canceled ->
        not canceled.Result.IsStopIncomplete |> require "a program that was stopped"

[<EntryPoint>]
let main arguments =
    match arguments with
    | [| "wait" |] ->
        printfn "ready"
        Thread.Sleep(TimeSpan.FromMinutes 1.)
    | _ -> check ()

    0
