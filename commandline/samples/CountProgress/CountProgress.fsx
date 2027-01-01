#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.Collections.Generic
open System.CommandLine
open System.Threading
open System.Threading.Tasks
open Axiotypic.CommandLine

let isPrime number =
    let rec hasNoDivisorFrom divisor =
        divisor > number / divisor || (number % divisor <> 0 && hasNoDivisorFrom (divisor + 1))

    number > 1 && hasNoDivisorFrom 2

// This needs nothing from the package. Any caller can pass its own IProgress<int64>.
let countPrimes first last (progress: IProgress<int64>) (token: CancellationToken) =
    let mutable primes = 0

    for number in first..last do
        if isPrime number then primes <- primes + 1
        let checkedNumbers = number - first + 1

        if checkedNumbers % 1000 = 0 || number = last then
            token.ThrowIfCancellationRequested()
            progress.Report(int64 checkedNumbers)

    primes

let limit =
    Argument<int>(
        "limit",
        Description = "The last number to check, from 2 to 100000000.",
        DefaultValueFactory = fun _ -> 10_000
    )

limit.Validators.Add(fun result ->
    let last = result.GetValueOrDefault<int>()
    if last < 2 || last > 100_000_000 then result.AddError "Choose a limit from 2 to 100000000.")

// The loop finishes one number at a time, so it adds to the count.
let loop = Command("loop", "Count in an ordinary loop.")
loop.Add limit

loop.SetAction(
    Func<ParseResult, int>(fun parsed ->
        let last = parsed.GetRequiredValue limit
        let numbers = ProgressCounter("Numbers", int64 last)

        let primes =
            use _ = ProgressDisplay.Start(parsed, numbers)
            let mutable primes = 0

            for number in 1..last do
                if isPrime number then primes <- primes + 1
                numbers.Increment()

            primes

        parsed.InvocationConfiguration.Output.WriteLine $"{primes} primes"
        0)
)

// The method knows how many numbers it has checked, so it reports the whole count.
let method = Command("method", "Count in a method that takes IProgress<int64>.")
method.Add limit

method.SetAction(
    Func<ParseResult, CancellationToken, Task<int>>(fun parsed token ->
        task {
            let last = parsed.GetRequiredValue limit
            let numbers = ProgressCounter("Numbers", int64 last)

            let primes =
                use _ = ProgressDisplay.Start(parsed, numbers)
                countPrimes 1 last numbers token

            do! parsed.InvocationConfiguration.Output.WriteLineAsync $"{primes} primes"
            return 0
        })
)

// Each half has a counter and a row of its own. The display reads both at once.
let halves = Command("halves", "Count in two halves at the same time.")
halves.Add limit

halves.SetAction(
    Func<ParseResult, CancellationToken, Task<int>>(fun parsed token ->
        task {
            let last = parsed.GetRequiredValue limit
            let middle = last / 2
            let low = ProgressCounter("Lower half", int64 middle)
            let high = ProgressCounter("Upper half", int64 (last - middle))
            let read () : IReadOnlyList<ProgressStep> = [| low.Read(); high.Read() |]

            let! primes =
                task {
                    use _ = ProgressDisplay.Start(parsed, read)

                    return!
                        Task.WhenAll(
                            Task.Run((fun () -> countPrimes 1 middle low token), token),
                            Task.Run((fun () -> countPrimes (middle + 1) last high token), token)
                        )
                }

            do! parsed.InvocationConfiguration.Output.WriteLineAsync $"{Array.sum primes} primes"
            return 0
        })
)

let tool =
    let root = RootCommand "Counts prime numbers and shows how far it is."
    root.Add loop
    root.Add method
    root.Add halves
    CommandLineRunner(root, ParseErrorExitCode = 2, FailureExitCode = 3, CancellationExitCode = 4)

tool.RunAsync(fsi.CommandLineArgs[1..]).GetAwaiter().GetResult() |> exit
