// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.QuantityTests

open System
open Axiotypic.DataFrames
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Content
open Xunit

/// QuantityTests.cs makes the same choices with LINQ, and expects the same names and positions.
[<Fact>]
let ``Seq chooses quantities`` () =
    let school = Dimension("school", [| "A"; "B"; "C" |])

    let model =
        bayes {
            let! mu = parameter "mu" (Normal(0., 1.))
            let! theta = parameterOn "theta" school (Normal(mu, 1.))
            let! shift = parameterOn "shift" (Dimension("item", 2)) (HalfNormal 1.)
            let! _ = deterministic "double" (2. * theta)
            let mean = theta + Functions.Sum shift
            do! observeValues "y" (Normal(mean, 1.)) [| 0.4; -0.7; 0.2 |]
        }
        |> build

    let draws = model.SamplePrior(5, 1UL, TestContext.Current.CancellationToken)
    let named names (quantity: ElementDraws) = List.contains quantity.Variable.Name names
    let chosen = draws.Quantities |> Seq.filter (named [ "mu"; "theta" ]) |> Seq.toList

    Assert.Equal<(string * int) list>(
        [ "mu", 0; "theta[A]", 0; "theta[B]", 1; "theta[C]", 2 ],
        chosen |> List.map (fun quantity -> quantity.Name, quantity.Element)
    )

    let one = draws.Quantities |> Seq.find (fun quantity -> quantity.Name = "theta[B]")
    Assert.Same(draws, one.Source)
    Assert.Equal<double>(draws["theta"].Draws 1, one.Draws())
    Assert.Equal((5, 5L, 3), (draws.DrawsPerChain, draws.TotalDraws, draws["theta"].ElementCount))
    Assert.Equal<double>(draws["mu"].Draws(), draws["mu"].ToArray())
    Assert.Equal<double>(draws["theta"].ToArray(element = 1), one.ToArray())
    Assert.Equal<double>(draws["theta"].ToChainArrays(element = 1)[0], one.ToChainArrays()[0])
    Assert.Throws<InvalidOperationException>(fun () -> draws["theta"].ToArray() |> ignore) |> ignore
    let row = draws["theta"].Summary(element = 1)
    Assert.Equal(row, draws["theta"].Summaries()[1])
    Assert.Equal(row.ClassicSplitRHat, ChainDiagnostics.ClassicSplitRHat(one.ToChainArrays()))
    Assert.Equal(row.MeanEffectiveSampleSize, ChainDiagnostics.MeanEffectiveSampleSize(one.ToChainArrays()))
    let frame = draws["theta"].Summaries().ToDataFrame()
    Assert.Equal(row.ClassicSplitRHat, (nonNull frame["rHat"] :?> Series<double>)[1])
    Assert.Equal(row.RankNormalizedRHat, (nonNull frame["rankNormalizedRHat"] :?> Series<double>)[1])
    Assert.Equal(row.MeanEffectiveSampleSize, (nonNull frame["effectiveSampleSize"] :?> Series<double>)[1])
    let borrowed = Array.zeroCreate 5
    one.ChainValues(0).FlattenTo(Span borrowed)
    Assert.Equal<double>(one.Draws(), borrowed)

    let rest =
        draws.Quantities
        |> Seq.except chosen
        |> Seq.filter (fun quantity -> not quantity.Variable.IsDeterministic)
        |> Seq.map _.Name

    Assert.Equal<string>([ "shift[0]"; "shift[1]" ], rest)

[<Fact>]
let ``A vector needs an element and a scalar does not`` () =
    let model = Model()
    model.Parameter("mu", Normal(0., 1.)) |> ignore
    model.Parameter("rate", Normal(0., 1.), Dimension("site", [| "A"; "B" |])) |> ignore
    let fit = model.Sample(NutsOptions(7UL, Chains = 2, Warmup = 30, Draws = 20))

    let sets: DrawSet list =
        [ fit; fit.Keep("rate", "mu"); fit.Reweight((fun draw -> 0.3 * draw["mu"]), smooth = false) ]

    for draws in sets do
        let mu, rate = draws["mu"], draws["rate"]
        Assert.Equal(mu.Summary(element = 0), mu.Summary())
        Assert.Equal(mu.Summary(0, 0.8), mu.Summary(level = 0.8))
        Assert.Equal<double>(mu.Draws 0, mu.Draws())
        Assert.Equal(mu.Quantile(0.5, 0), mu.Quantile 0.5)
        Assert.Equal(mu.Probability((fun x -> x > 0.), 0), mu.Probability(fun x -> x > 0.))
        Assert.Equal(mu.ShortestInterval(element = 0), mu.ShortestInterval())
        Assert.Equal(rate.ShortestInterval(0.9, 1), rate.ShortestInterval(element = 1))

        Assert.Throws<ArgumentOutOfRangeException>("level", (fun () -> mu.ShortestInterval 0 |> ignore)) |> ignore

        let refuses (call: unit -> obj) = Assert.Throws<InvalidOperationException>(call >> ignore) |> ignore
        refuses (fun () -> rate.Summary())
        refuses (fun () -> rate.Summary(level = 0.8))
        refuses (fun () -> rate.Draws())
        refuses (fun () -> rate.ByChain())
        refuses (fun () -> rate.Quantile 0.5)
        refuses (fun () -> rate.Probability(fun x -> x > 0.))
        refuses (fun () -> rate.ShortestInterval())
        refuses (fun () -> rate.ShortestInterval 0.8)
        refuses (fun () -> rate.ShortestInterval 0)
        refuses (fun () -> rate.ProbabilityPrecision(fun x -> x > 0.))
        refuses (fun () -> rate.QuantilePrecision 0.5)
        refuses (fun () -> rate.StandardDeviationPrecision())

        let second = draws.GetQuantity("rate", "B")
        Assert.Same(second, draws.GetQuantity("rate", 1))
        Assert.Same(draws.GetQuantity "mu", draws.Quantities |> Seq.find (fun q -> q.Name = "mu"))
        Assert.Equal(rate.Summary 1, second.Summary())
        Assert.Equal(rate.Summaries()[1], second.Summary 0.9)
        Assert.Equal(rate.Quantile(0.5, 1), second.Quantile 0.5)
        Assert.Equal(rate.Probability((fun x -> x > 0.), 1), second.Probability(fun x -> x > 0.))
        Assert.Throws<Collections.Generic.KeyNotFoundException>(fun () -> draws.GetQuantity("rate", "C") |> ignore)
        |> ignore
        Assert.Throws<ArgumentException>(fun () -> draws.GetQuantity "rate" |> ignore) |> ignore

[<Fact>]
let ``Optional lookup matches on true and false`` () =
    let token = TestContext.Current.CancellationToken
    let model = Model()
    let mu = model.Parameter("mu", Normal(0., 1.))
    model.Parameter("rate", Normal(0., 1.), Dimension("site", [| "A"; "B" |])) |> ignore
    model.Observe("y", Normal(mu, 1.), [| 0.4; -0.7 |])

    let fit = model.Sample(NutsOptions(7UL, Chains = 2, Warmup = 30, Draws = 20), cancellationToken = token)
    let scored = fit.Keep("rate").WithLogLikelihoods(model.LogLikelihood(fit, "y", token))

    let reload (draws: Posterior) =
        use file = new IO.MemoryStream()
        draws.Save file
        file.Position <- 0L
        ParameterDraws.Load<Posterior> file

    // A function over several fits, where some lack the variable or the score.
    let meanOf name (draws: DrawSet) =
        match draws.TryGetVariable name with
        | true, NonNull variable -> Some(variable.Mean 0)
        | _ -> None

    let scoreOf name (draws: Posterior) =
        match draws.TryGetLogLikelihood name with
        | true, NonNull score -> Some score
        | _ -> None

    Assert.Equal(Some(fit["mu"].Mean()), meanOf "mu" fit)

    for draws in [ scored; reload scored ] do
        Assert.Equal(None, meanOf "mu" draws)
        Assert.Equal(None, meanOf "Rate" draws)
        Assert.Equal(Some(fit["rate"].Mean 0), meanOf "rate" draws)
        Assert.Same(draws.LogLikelihood "y", (scoreOf "y" draws).Value)
        Assert.True((scoreOf "Y" draws).IsNone)

    for draws in [ fit; reload fit; scored.Keep "rate" ] do
        Assert.True((scoreOf "y" draws).IsNone)

    let found (result: bool * (ElementDraws | null)) =
        match result with
        | true, NonNull quantity -> Some quantity.Name
        | _ -> None

    Assert.Equal(Some "mu", found (fit.TryGetQuantity "mu"))
    Assert.Equal(Some "rate[B]", found (fit.TryGetQuantity("rate", 1)))
    Assert.Equal(Some "rate[B]", found (fit.TryGetQuantity("rate", "B")))
    Assert.Equal(Some "rate[B]", found (fit.TryGetQuantity(name = "rate", label = "B")))
    Assert.Equal(None, found (scored.TryGetQuantity "mu"))
    Assert.Equal(None, found (fit.TryGetQuantity("rate", element = 2)))
    Assert.Equal(None, found (fit.TryGetQuantity("rate", "C")))

[<Fact>]
let ``A sequence and a variable print the same summary table`` () =
    let model = Model()
    model.Parameter("rate", Beta(1., 1.), Dimension("site", [| "A"; "B" |])) |> ignore
    let draws = model.SamplePrior(50, 13UL, TestContext.Current.CancellationToken)
    let selected = draws.Quantities |> Seq.filter (fun q -> q.Variable.Name = "rate")
    let table: SummaryTable = draws.Summary()
    let printed = sprintf "%O" table
    Assert.StartsWith("90% central interval", printed, StringComparison.Ordinal)
    Assert.Equal(printed, selected.Summary().ToString())
    Assert.Equal(printed, draws["rate"].Summaries(level = 0.9).ToString())
    Assert.Equal("rate[A]", table[0].Name)
    Assert.Equal(2, table.ToDataFrame().Rows.Count)
    Assert.Equal(Nullable 0.9, table[0].IntervalLevel)
    Assert.Equal(Nullable SummaryInterval.Central, table[0].IntervalKind)
    Assert.Equal(Nullable Axiotypic.Statistics.QuantileMethod.Linear, table[0].QuantileMethod)

    let options = SummaryOptions(0.8, SummaryInterval.Shortest)
    let shortest = selected.Summary(options)
    Assert.Equal(Nullable SummaryInterval.Shortest, shortest[0].IntervalKind)
    Assert.False(shortest[0].QuantileMethod.HasValue)
    Assert.Equal(draws.Summary(options).ToString(), shortest.ToString())
    Assert.Equal(draws["rate"].Summaries(options).ToString(), shortest.ToString())
    let token = TestContext.Current.CancellationToken
    let variable = draws["rate"]
    Assert.Equal<ElementSummary>(table, draws.Summary(token))
    Assert.Equal<ElementSummary>(table, variable.Summaries(cancellationToken = token))
    Assert.Equal<ElementSummary>(table, draws.Summary(level = 0.9, cancellationToken = token))
    Assert.Equal<ElementSummary>(table, variable.Summaries(0.9, token))
    Assert.Equal<ElementSummary>(shortest, draws.Summary(options = options, cancellationToken = token))
    Assert.Equal<ElementSummary>(shortest, variable.Summaries(options = options, cancellationToken = token))
    Assert.Equal<ElementSummary>(table, selected.Summary(token))
    Assert.Equal<ElementSummary>(table, selected.Summary(level = 0.9, cancellationToken = token))
    Assert.Equal<ElementSummary>(shortest, selected.Summary(options = options, cancellationToken = token))
    Assert.Equal(variable.Summary 0, variable.Summary(0, 0.9, token))
    Assert.Equal(variable.Summary(element = 0, level = 0.8), variable.Summary(0, 0.8, token))
    Assert.Equal(variable.Summary(1), variable.Summary(element = 1, level = 0.9, cancellationToken = token))
    Assert.Equal(variable.Summary(Unchecked.defaultof<int>), table[0])
    let interval = draws["rate"].ShortestInterval(0.8, 1)
    Assert.Equal(interval.Lower, shortest[1].Lower)
    Assert.Equal(interval.Upper, shortest[1].Upper)

[<Fact>]
let ``A sampling check names a parameter that Keep dropped`` () =
    let model = Model()
    model.Parameter("mu", Normal(0., 1.)) |> ignore
    model.Parameter("sigma", HalfNormal 1.) |> ignore
    let fit = model.Sample(NutsOptions(682UL, Chains = 2, Warmup = 50, Draws = 20))
    Assert.Empty(fit.CheckSampling().Unavailable)
    let check = fit.Keep("mu").CheckSampling()
    Assert.False(check.Passed)

    Assert.Equal<SamplingDiagnostic>(
        [
            SamplingDiagnostic.RankNormalizedRHat
            SamplingDiagnostic.BulkEffectiveSampleSize
            SamplingDiagnostic.TailEffectiveSampleSize
        ],
        check.Unavailable |> Seq.map _.Diagnostic
    )

    Assert.All(check.Unavailable, fun missing -> Assert.Contains("'sigma'", missing.Reason))

[<Theory>]
[<InlineData(1)>]
[<InlineData(2)>]
let ``One chain never passes and the guide shows how to explore with it`` (chains: int) =
    let model = Model()
    model.Parameter("mu", Normal(0., 1.)) |> ignore
    let draft = model.Sample(NutsOptions(42UL, Chains = chains)).CheckSampling()

    let cleanSoFar =
        draft.Findings.Count = 0
        && draft.Unavailable |> Seq.forall (fun missing -> missing.Diagnostic = SamplingDiagnostic.RankNormalizedRHat)

    Assert.True cleanSoFar
    Assert.Equal(chains > 1, draft.Passed)
    Assert.Equal((if chains = 1 then 1 else 0), draft.Unavailable.Count)

[<Theory>]
[<InlineData(19, true)>]
[<InlineData(20, true)>]
[<InlineData(19, false)>]
let ``A warm-up too short to learn the scales has a finding for the whole fit`` (warmup: int, adaptMass: bool) =
    let model = Model()
    model.Parameter("narrow", Normal(0., 1.)) |> ignore
    model.Parameter("wide", Normal(0., 100.)) |> ignore
    let options = NutsOptions(1008UL, Warmup = warmup, AdaptMass = adaptMass, Draws = 50)

    let found =
        model.Sample(options).CheckSampling().Findings
        |> Seq.filter (fun finding -> finding.Diagnostic = SamplingDiagnostic.WarmupSteps)
        |> Seq.map (fun finding -> finding.Value, finding.Chain.HasValue)
        |> List.ofSeq

    Assert.Equal<(float * bool) list>((if adaptMass && warmup < 20 then [ 19., false ] else []), found)

[<Fact>]
let ``Sampler findings point to the quantity and use the pooled ESS limit`` () =
    let model = Model()
    model.Parameter("mu", Normal(0., 1.)) |> ignore
    let fit = model.Sample(NutsOptions(682UL, Chains = 2, Warmup = 50, Draws = 20))
    let check = fit.CheckSampling()
    Assert.False(check.Passed)
    Assert.Empty(check.Unavailable)

    let bulk (result: SamplingCheck) =
        result.Findings |> Seq.find (fun f -> f.Diagnostic = SamplingDiagnostic.BulkEffectiveSampleSize)

    let warning = bulk check
    Assert.Same(fit.Quantities[0], warning.Quantity)
    let summary = fit.Summary()
    Assert.Equal(summary[0].BulkEffectiveSampleSize, warning.Value)
    Assert.Equal(200., warning.Limit)
    Assert.Contains("bulk ESS", sprintf "%O" warning)
    let custom = fit.CheckSampling(SamplingCheckOptions(minEssPerChain = 150))
    Assert.Equal(300., (bulk custom).Limit)

    let callouts =
        (check.ToContent ContentOptions.Default).Blocks
        |> Seq.choose (function
            | :? CalloutBlock as callout -> Some(string callout.Text)
            | _ -> None)
        |> Seq.toList

    Assert.Equal(check.Findings.Count, callouts.Length)
    Assert.Contains(callouts, fun text -> text.StartsWith("mu: bulk ESS ", StringComparison.Ordinal))
    Assert.Equal(TextContentWriter.Render check, sprintf "%O" check)
    let error = Assert.Throws<SamplingCheckException>(fun () -> check.ThrowIfFailed())
    Assert.Contains("mu: bulk ESS ", error.Message)

[<Fact>]
let ``A sampling check takes a token, stops while ranking and can then run again`` () =
    let token = TestContext.Current.CancellationToken
    let model = Model()
    model.Parameter("mu", Normal(0., 1.)) |> ignore
    model.Parameter("nu", Normal(0., 1.)) |> ignore
    let fit = model.Sample(NutsOptions(1937UL, Chains = 2, Warmup = 50, Draws = 20), cancellationToken = token)
    let limits = SamplingCheckOptions(minEssPerChain = 150)

    let describe (check: SamplingCheck) =
        check.Findings
        |> Seq.map (fun item -> struct (item.Diagnostic, item.Quantity, item.Chain, item.Value, item.Limit))
        |> Seq.toArray

    let usual = describe (fit.CheckSampling(null, token))
    Assert.NotEmpty usual

    for check in
        [
            fit.CheckSampling()
            fit.CheckSampling null
            fit.CheckSampling(options = null)
            fit.CheckSampling(options = null, cancellationToken = token)
            fit.CheckSampling(Unchecked.defaultof<_>, Threading.CancellationToken.None)
        ] do
        Assert.Equal<struct (_ * _ * _ * _ * _)>(usual, describe check)

    Assert.Equal<struct (_ * _ * _ * _ * _)>(
        describe (fit.CheckSampling limits),
        describe (fit.CheckSampling(options = limits, cancellationToken = token))
    )

    let canceled = Threading.CancellationToken(canceled = true)

    let early = Assert.Throws<OperationCanceledException>(fun () -> fit.CheckSampling(null, canceled) |> ignore)

    Assert.Equal(canceled, early.CancellationToken)

    use stop = Threading.CancellationTokenSource.CreateLinkedTokenSource token
    let started = ResizeArray<SummaryPhase>()
    // A fit that has been checked keeps its ranks. These are the same draws, not checked yet.
    let again = fit.Keep("mu", "nu")

    let cancellation =
        SummaryCancellation(
            stop.Token,
            fun phase ->
                started.Add phase

                if phase = SummaryPhase.SortRanks then stop.Cancel()
        )

    let during =
        Assert.Throws<OperationCanceledException>(fun () -> again.CheckSamplingCore(null, cancellation) |> ignore)

    Assert.Equal(stop.Token, during.CancellationToken)

    Assert.Equal<SummaryPhase>(
        [
            SummaryPhase.Setup
            SummaryPhase.Chains
            SummaryPhase.Chains
            SummaryPhase.Quantity
            SummaryPhase.PrepareRanks
            SummaryPhase.SortRanks
        ],
        started
    )

    // The two sets have different objects for the same quantity.
    let byName =
        Array.map (fun struct (diagnostic, quantity: ElementDraws | null, chain, value, limit) ->
            let name =
                match quantity with
                | null -> ""
                | quantity -> quantity.Name

            struct (diagnostic, name, chain, value, limit))

    Assert.Equal<struct (_ * _ * _ * _ * _)>(byName usual, byName (describe (again.CheckSampling(null, token))))

[<Fact>]
let ``Trace locates the shifted prediction even without energy or termination reasons`` () =
    let readFit () =
        let path = IO.Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "netmc", "shifted.json")
        use file = IO.File.OpenRead path
        ImportedPosterior.FromNetMC(file, Axiotypic.Numerics.RandomNumbers.PhiloxStreams.Scheme)

    let fit = readFit ()
    let batch = fit.BeginUpdate()
    let mean = 2. * batch.Fitted "level" + 1.
    batch.Outcome("next", Normal(mean, 1.), 1)
    let next = (batch.PredictExpectedResponse fit).Quantities |> Seq.exactlyOne
    let trace = fit.Trace next
    let row = trace.Rows |> Seq.filter _.Diverged |> Seq.exactlyOne
    Assert.Equal(16, Seq.length trace.Rows)
    Assert.Equal(1, row.Chain)
    Assert.Equal(3, row.Draw)
    Assert.Equal(row, trace[1, 3])
    Assert.Equal(29., row.Value)
    Assert.Equal(-14., row.LogDensity)
    Assert.Equal(3, row.Depth)
    Assert.Equal(9, row.LeapfrogSteps)
    Assert.False(row.Energy.HasValue)
    Assert.False(row.Termination.HasValue)
    Assert.False(trace.Check.Passed)
    let shifted =
        trace.Check.Findings
        |> Seq.find (fun f -> f.Diagnostic = SamplingDiagnostic.RankNormalizedRHat && f.Quantity = next)
    Assert.True(shifted.Value > shifted.Limit)
    let divergence = trace.Check.Findings |> Seq.find (fun f -> f.Diagnostic = SamplingDiagnostic.Divergences)
    Assert.Equal(1, divergence.Chain.Value)
    Assert.Equal<SamplingDiagnostic>(
        [ SamplingDiagnostic.MaximumDepthHits; SamplingDiagnostic.Ebfmi ],
        trace.Check.Unavailable |> Seq.map _.Diagnostic
    )

    Assert.Throws<ArgumentException>(fun () -> (readFit ()).Trace next |> ignore) |> ignore
    let selected = fit.Reweight((fun _ -> 0.), smooth = false).Resample()
    Assert.Throws<InvalidOperationException>(fun () -> selected.Trace selected.Quantities[0] |> ignore) |> ignore

[<Fact>]
let ``Trace pairs native expected responses and reported effects with retained draws`` () =
    let model = Model()
    let mu = model.Parameter("mu", Normal(0., 1.))
    model.Deterministic("effect", 2. * mu) |> ignore
    let mean = 2. * mu + 1.
    model.Outcome("y", Normal(mean, 1.), 1)
    let fit = model.Sample(NutsOptions(713UL, Chains = 2, Warmup = 50, Draws = 20))
    let effect = fit.Trace(fit.Quantities |> Seq.find (fun q -> q.Name = "effect"))
    let expected = model.PredictExpectedResponse fit
    let trace = fit.Trace(expected.Quantities |> Seq.find (fun q -> q.Variable.Name = "y"))
    Assert.Equal(40, Seq.length trace.Rows)
    for row in trace.Rows do
        let stats = fit.Statistics(row.Chain)[row.Draw]
        Assert.Equal(effect[row.Chain, row.Draw].Value + 1., row.Value)
        Assert.Equal(stats.Energy, row.Energy.Value)
        Assert.Equal(stats.Termination, row.Termination.Value)
        Assert.Equal(stats.LogDensity, row.LogDensity)
    let missing = ElementSummary("effect", 1., 1., 0., 2., Double.NaN, Double.NaN)
    Assert.False(missing.MeetsMeanTolerance 1.)

/// QuantityTests.cs works out the same numbers by hand.
[<Fact>]
let ``Single estimates use the weights`` () =
    let token = TestContext.Current.CancellationToken
    let model = Model()
    model.Parameter("x", Normal(0., 1.)) |> ignore
    let prior = model.SamplePrior(2, 1UL, token)
    let x = prior["x"].Draws()

    let weighted =
        prior.Reweight((fun draw -> if draw.Draw = 0 then log 3. else 0.), smooth = false, cancellationToken = token)

    let batch = weighted.BeginUpdate()
    batch.Deterministic("value", 2. + 4. * (batch.Fitted "x" - x[0]) / (x[1] - x[0])) |> ignore
    let updated = batch.Update(cancellationToken = token)
    let value = updated["value"]
    Assert.True updated.HasImportanceWeights
    Assert.Equal(3., value.Mean(), 1e-12)
    Assert.Equal(3., value.Mean 0, 1e-12)
    Assert.Equal(sqrt 3., value.StandardDeviation(), 1e-12)
    Assert.Equal(2., value.Median())
    Assert.Equal(4., Array.average (value.Draws()), 1e-12)
    Assert.Equal<double>([ value.Mean() ], updated.Quantities |> Seq.map _.Mean())
