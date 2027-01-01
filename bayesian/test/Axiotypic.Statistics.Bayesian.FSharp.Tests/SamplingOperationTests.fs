// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.SamplingOperationTests

open System
open System.IO
open System.Threading
open System.Threading.Tasks
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.Sampling
open Axiotypic.Statistics.Modeling
open Xunit

let private model () =
    let model = Model()
    model.Parameter("x", Normal(0., 1.)) |> ignore
    model.Compile()

let private start operation (target: ILogDensity) (options: NutsOptions) (starts: double[][]) token =
    if operation then
        let run = SamplingOperation.Start(target, options, initialPositions = starts, cancellationToken = token)
        run.Completion, run.ReadProgress
    else
        let monitor = SamplingProgress(options.Chains)
        let owned = Array.map Array.copy starts
        let sample () = NutsSampler.SampleRecorded(target, options, owned, monitor, token)
        let completion = task { return! Task.Run(sample, CancellationToken.None) }
        completion, monitor.Read

let private save (run: SamplingRun) =
    use stream = new MemoryStream()
    run.Record.Save(stream)
    stream.ToArray()

[<Theory>]
[<InlineData(false, 1)>]
[<InlineData(false, 2)>]
[<InlineData(true, 1)>]
[<InlineData(true, 2)>]
let ``A caller can reuse the starting arrays and await the same recorded sample`` operation workers =
    task {
        let token = TestContext.Current.CancellationToken
        let options = NutsOptions(846UL, Chains = 2, Warmup = 40, Draws = 13, MaxDegreeOfParallelism = workers)
        let starts = [| [| 0.2 |]; [| 0.4 |] |]
        let target = model ()
        let expected = NutsSampler.SampleRecorded(target, options, starts, token)
        let completion, read = start operation target options starts token
        starts[0][0] <- 99.
        starts[1] <- [| 100. |]
        let early = read ()
        let! result = completion
        Assert.True(result.Succeeded)
        Assert.Equal<byte>(save expected, save result)
        let last = read ()
        Assert.Equal(SamplingStatus.Completed, last.Status)
        for i in 0 .. options.Chains - 1 do
            Assert.True(last.Chains[i].Retained >= early.Chains[i].Retained)
            Assert.Equal(ChainPhase.Completed, last.Chains[i].Phase)
            Assert.Equal(options.Warmup, last.Chains[i].Warmup)
            Assert.Equal(options.Draws, last.Chains[i].Retained)
    }

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``A stop before launch leaves a canceled monitor and the caller's token`` operation =
    task {
        let token = CancellationToken(true)
        let options = NutsOptions(846UL, Chains = 1)
        let completion, read = start operation (model ()) options [| [| 0. |] |] token
        try
            let! _ = completion
            failwith "Canceled sampling returned a result."
        with :? OperationCanceledException as error ->
            Assert.Equal(token, error.CancellationToken)
        Assert.True(completion.IsCanceled)
        let last = read ()
        Assert.Equal(SamplingStatus.Canceled, last.Status)
        Assert.Equal(ChainPhase.Waiting, last.Chains[0].Phase)
    }

[<Fact>]
let ``Default starts still work with and without a monitor`` () =
    let token = TestContext.Current.CancellationToken
    let options = NutsOptions(996UL, Chains = 1, Warmup = 40, Draws = 13)
    let target = model ()
    let original = NutsSampler.SampleRecorded(target, options, null, token)
    let named = NutsSampler.SampleRecorded(target, options, cancellationToken = token)
    let progress = SamplingProgress(options.Chains)
    let result =
        NutsSampler.SampleRecorded(
            target,
            options,
            initialPositions = null,
            progress = progress,
            cancellationToken = token
        )
    Assert.True(result.Succeeded)
    Assert.Equal<byte>(save original, save named)
    Assert.Equal<byte>(save original, save result)
    Assert.Equal(SamplingStatus.Completed, progress.Read().Status)

// The numbers of people, of 60, who recalled a list after 0 to 14 days.
let private recall () =
    let days = [| 0.; 1.; 3.; 7.; 14. |]
    let model = Model()
    let start = model.Parameter("start", Uniform(0., 1.))
    let rate = model.Parameter("rate", Exponential 1.)
    let expected = start * Functions.Exp(-rate * days)
    model.Observe("recalled", Binomial expected, Response.Binomial([| 51; 44; 35; 22; 12 |], 60))
    model

[<Fact>]
let ``Chains start at values on the scales of the model`` () =
    let token = TestContext.Current.CancellationToken
    let options = NutsOptions(2143UL, Chains = 2, Warmup = 20, Draws = 5)
    let first = readOnlyDict [ "start", [| 0.85 |]; "rate", [| 0.1 |] ]
    let run = NutsSampler.SampleRecorded(recall().Compile(), options, [| first |], cancellationToken = token)
    for chain in run.Record.Chains do
        let position = (Assert.Single chain.Attempts).Position
        Assert.Equal(log (0.85 / 0.15), position[0], 1e-14)
        Assert.Equal(log 0.1, position[1], 1e-14)

    // One set for each chain, and a rate that the sampler draws.
    let own = [| for p in [ 0.8; 0.9 ] -> readOnlyDict [ "start", [| p |] ] |]
    let fit = recall().Sample(options, own, token)
    let again = recall().Compile().Sample(options, own, token)
    Assert.Equal<float>(fit["rate"].Draws(), again["rate"].Draws())

    let wrong = readOnlyDict [ "start", [| 1.5 |] ]
    let error = Assert.Throws<ArgumentException>(fun () -> recall().Sample(options, [| wrong |], token) |> ignore)
    Assert.StartsWith("'start' cannot start at 1.5.", error.Message)

[<Fact>]
let ``A call that passes null for the positions still starts at random`` () =
    let token = TestContext.Current.CancellationToken
    let options = NutsOptions(2143UL, Chains = 2, Warmup = 20, Draws = 5)
    let expected = recall().Sample(options, cancellationToken = token)
    for fit in [ recall().Sample(options, null, token); recall().Compile().Sample(options, null, token) ] do
        Assert.Equal<float>(expected["rate"].Draws(), fit["rate"].Draws())
