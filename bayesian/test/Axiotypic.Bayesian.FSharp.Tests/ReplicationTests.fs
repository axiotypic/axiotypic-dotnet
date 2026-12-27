// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Bayesian.FSharp.Tests.ReplicationTests

open System
open System.Globalization
open System.IO
open Axiotypic.Numerics
open Axiotypic.Modeling
open Axiotypic.Numerics.Regression
open Axiotypic.Bayesian
open Axiotypic.Bayesian.Sampling
open Xunit

type private Cell = { Id: string; Group: string; Age: float; Successes: int; Trials: int }

let private observed replication =
    let groups = if replication then [| "C"; "B"; "A" |] else [| "A"; "B"; "C" |]
    let ages = if replication then [| 10.; 12.; 14. |] else [| 8.; 10.; 12. |]
    let first = [| 2; 3; 4; 3; 5; 7; 4; 6; 8 |]
    let second = [| 9; 13; 16; 11; 14; 17; 6; 9; 12 |]
    let counts = if replication then second else first
    let trials = if replication then 20 else 10
    let prefix = if replication then "r" else "o"
    let cell i =
        let id = prefix + string (i + 1)
        let group = groups[i / 3]
        let age = ages[i % 3]
        { Id = id; Group = group; Age = age; Successes = counts[i]; Trials = trials }

    Array.init 9 cell

let private expected replication =
    let ages = if replication then [ 10.; 12.; 14. ] else [ 8.; 10.; 12. ]
    let trials = if replication then 20 else 10
    ages, trials

let private check (ages: float list, trials: int) (rows: Cell array) =
    let ids = Collections.Generic.HashSet<string>(StringComparer.Ordinal)
    let seen = Collections.Generic.HashSet<string * float>()
    let pending = Collections.Generic.HashSet<string * float>()
    for group in [ "A"; "B"; "C" ] do
        for age in ages do
            pending.Add((group, age)) |> ignore

    for row in rows do
        let key = row.Group, row.Age
        if String.IsNullOrWhiteSpace(row.Id) || not (ids.Add(row.Id)) then invalidOp "Invalid cell ID"
        if not (seen.Add(key)) then invalidOp "Repeated cell"
        if not (pending.Remove(key)) then invalidOp "Unexpected cell"
        if row.Trials <> trials then invalidOp "Wrong denominator"
        if row.Successes < 0 || row.Successes > trials then invalidOp "Invalid count"

    if pending.Count <> 0 then invalidOp "Missing cell"

let private bind grid rows =
    check grid rows
    let data = DataFrame()
    data.Add(Series.Create(Array.map (fun c -> c.Id) rows, name = "cell"))
    data.Add(Series.Create(Array.map (fun c -> c.Group) rows, name = "group"))
    data.Add(Series.Create(Array.map (fun c -> c.Age) rows, name = "age"))
    data.Add(Series.Create(Array.map (fun c -> c.Trials) rows, name = "trials"))
    data.Add(Series.Create(Array.map (fun c -> c.Successes) rows, name = "successes"))
    let x = Formula.Continuous<float>("age", Center.At(10.))
    let g = Formula.Categorical<string>("group", Coding.Treatment("A"), [| "A"; "B"; "C" |])
    let formula = Formula.Binomial("successes", "trials").On(Formula.Intercept + x * g, Link.Logit)
    let spec = formula.Bind(data)
    let profiles = DataFrame()
    profiles.Add(Series.Create([| 12.; 12. |], name = "age"))
    profiles.Add(Series.Create([| "B"; "A" |], name = "group"))
    let design = spec.Design.Schema.Transform(profiles)
    spec, Contrast.Difference(design, 0, 1, "B-A-at-12")

let private reference key =
    let path = Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "replication.csv")
    let row = File.ReadAllLines(path) |> Array.map (fun s -> s.Split(',')) |> Array.find (fun r -> r[0] = key)
    row[1..] |> Array.map (fun s -> Double.Parse(s, CultureInfo.InvariantCulture))

let private wald (spec: RegressionSpec) (delta: Contrast) =
    let fit = GeneralizedLinearModel.FitBinomial(spec, 50, 1e-9).GetFitOrThrow()
    fit.Estimate(delta)[0]

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Each ordered design and the Wald interval survive reordering`` (replication: bool) =
    let target = reference (if replication then "wald-replication" else "wald-original")
    let cells = observed replication
    for rows in [ cells; Array.rev cells ] do
        let spec, delta = bind (expected replication) rows
        let design = spec.Design
        Assert.Equal(9, design.RowCount)
        Assert.Equal(6, design.ColumnCount)
        for i in 0..8 do
            let x = rows[i].Age - 10.
            let b = if rows[i].Group = "B" then 1. else 0.
            let c = if rows[i].Group = "C" then 1. else 0.
            Assert.Equal<float>([| 1.; x; b; c; x * b; x * c |], design.RowSpan(i).ToArray())

        Assert.Equal<float>([| 0.; 0.; 1.; 0.; 2.; 0. |], delta.RowSpan(0).ToArray())
        let beta = [| 0.; 0.25; 1.; -0.5; 0.5; -0.25 |]
        let logit group =
            let i = rows |> Array.findIndex (fun r -> r.Group = group && r.Age = 12.)
            Array.map2 (*) beta (design.RowSpan(i).ToArray()) |> Array.sum

        let probability (z: float) = 1. / (1. + exp (-z))
        Assert.Equal(2., logit "B" - logit "A")
        Assert.Equal(0.30168249, probability (logit "B") - probability (logit "A"), 1e-8)
        let result = wald spec delta
        let struct (lower, upper) = result.GetConfidenceInterval(0.95)
        Assert.Equal(target[0], result.Estimate, 1e-7)
        Assert.Equal(target[1], result.StandardError, 1e-7)
        Assert.Equal(target[2], lower, 1e-7)
        Assert.Equal(target[3], upper, 1e-7)

[<Fact>]
let ``Coverage and denominators are checked before binding`` () =
    let rows = observed false
    let reject reason input =
        let error = Assert.Throws<InvalidOperationException>(fun () -> check (expected false) input)
        Assert.Equal<string>(reason, error.Message)

    reject "Missing cell" (Array.removeAt 7 rows)
    let append cell = Array.append rows [| cell |]
    reject "Repeated cell" (append { rows[7] with Id = "new" })
    let extra = { rows[7] with Id = "new"; Age = 14. }
    reject "Unexpected cell" (append extra)
    let changed = Array.updateAt 0 { rows[0] with Trials = 11 } rows
    reject "Wrong denominator" changed
    reject "Wrong denominator" (Array.updateAt 1 { rows[1] with Trials = 9 } changed)

[<Fact>]
let ``Local names and row order do not distinguish reused observations`` () =
    let rows = observed false
    let ordered = "original", Array.copy rows
    let canonical cells = cells |> Array.map (fun c -> c.Group, c.Age, c.Successes, c.Trials) |> Array.sort

    let original = canonical rows
    let copy = rows |> Array.rev |> Array.mapi (fun i r -> { r with Id = "new" + string i })
    check (expected false) copy
    Assert.False((ordered = ("new-study", copy)))
    Assert.True((original = canonical copy))
    let changed = Array.updateAt 0 { copy[0] with Successes = 7 } copy
    check (expected false) changed
    Assert.False((original = canonical changed))

[<Fact>]
let ``Estimability and support are distinct`` () =
    let verify ages keep rank estimable supported =
        let cells = observed false |> Array.filter (fun row -> keep row.Age)
        let spec, delta = bind (ages, 10) cells
        let found = DesignRank.Find(spec.Design)
        Assert.Equal<int>(rank, found.Rank)
        Assert.Equal<bool>(estimable, found.IsEstimable(delta))
        for group in [ "A"; "B" ] do
            let values = cells |> Array.filter (fun c -> c.Group = group) |> Array.map (fun c -> c.Age)
            Assert.Equal<bool>(supported, Array.min values <= 12. && 12. <= Array.max values)

        let result = GeneralizedLinearModel.FitBinomial(spec, 50, 1e-9)
        if estimable then result.GetFitOrThrow() |> ignore
        if not estimable then Assert.IsType<RankDeficient>(result.Value) |> ignore

    verify [ 10. ] ((=) 10.) 3 false false
    verify [ 8.; 10. ] (fun age -> age <= 10.) 6 true false
    verify [ 8.; 10.; 12. ] (fun _ -> true) 6 true true

[<Fact>]
let ``A private record preserves the controls and the chain assignment`` () =
    let token = TestContext.Current.CancellationToken
    let spec, _ = bind (expected false) (observed false)
    let controls = CountFitOptions(MaxIterations = 80, Tolerance = 1e-10)
    let fit = GeneralizedLinearModel.FitBinomial(spec, controls)
    Assert.Same(fit.Record, fit.GetFitOrThrow().Record)
    Assert.Equal<CountFitOptions>(controls, fit.Record.Count)
    let model = Model()
    let beta = model.Coefficients("beta", spec.Design.Schema, Normal(0., 1.))
    model.Observe("successes", spec, beta)
    let options = NutsOptions(4101UL, Chains = 2, Warmup = 10, Draws = 4)
    let run = NutsSampler.SampleRecorded(model.Compile(), options, cancellationToken = token)
    let posterior = if run.Succeeded then (nonNull run.Sample).ToPosterior(token) else raise (nonNull run.Failure)
    Assert.Same(run.Record, posterior.Record)
    Assert.Equal(2L, run.Record.Streams.Count)

[<Fact>]
let ``The product uses adjacent order statistics and includes zero in the denominator`` () =
    let values = Array.allPairs [| 0.; 10. |] [| 0.; 2. |] |> Array.map (fun (r, o) -> r - o) |> Array.sort
    Assert.Equal<float>([| -2.; 0.; 8.; 10. |], values)
    let quantile p = SpanPrimitives.Quantile<float>(ReadOnlySpan<float>(values), p)
    Assert.Equal(-1.85, quantile 0.025, 1e-12)
    Assert.Equal(9.85, quantile 0.975, 1e-12)
    let positive = values |> Array.filter (fun x -> x > 0.) |> Array.length
    Assert.Equal(0.5, float positive / float values.Length)

let private analyze sample replication (seed: uint64) (parent: uint64 option) =
    let spec, delta = bind (expected replication) (observed replication)
    let rank = DesignRank.Find(spec.Design)
    if not (rank.IsEstimable(delta)) || rank.Rank <> spec.Design.ColumnCount then
        invalidOp "Unestimable contrast or rank deficiency"

    let result = wald spec delta

    let sampling =
        match replication, parent with
        | true, None -> Error "StreamIdentityUnknown"
        | true, Some first when first = seed -> Error "StreamOverlap"
        | _ ->
            let model = Model()
            let beta = model.Coefficients("beta", spec.Design.Schema, Normal(0., 1.))
            model.Observe("successes", spec, beta)
            model.Deterministic("theta", delta.Evaluate(beta)) |> ignore
            let options = NutsOptions(seed, Chains = 4, Warmup = 1000, Draws = 2000)
            Ok(sample model options)

    result, sampling

[<Fact>]
[<Trait("Tier", "Slow")>]
let ``Both cohorts sample and a blocked replication retains the same Wald result`` () =
    let token = TestContext.Current.CancellationToken
    let sample (model: Model) options = model.Sample(options, cancellationToken = token)

    let run replication seed parent key =
        let estimate, result = analyze sample replication seed parent
        match result with
        | Error reason -> failwith reason
        | Ok draws ->
            Assert.Equal<uint64>(seed, draws.Seed)
            let target = reference key
            let theta = draws["theta"]
            Assert.Equal(target[0], theta.Summary().Mean, 0.10)
            Assert.Equal(target[1], theta.Probability(fun t -> t > 0.), 0.03)
            Assert.Equal(target[2], theta.Quantile(0.025), 0.20)
            Assert.Equal(target[3], theta.Quantile(0.975), 0.20)
            estimate, draws.Seed

    let _, first = run false 4101UL None "main-original"
    let valid, _ = run true 9203UL (Some first) "main-replication"
    let blocked _ _ = invalidOp "Sampler called"

    let verify seed parent reason =
        let estimate, result = analyze blocked true seed parent
        Assert.Equal<MarginalEstimate>(valid, estimate)
        Assert.Equal(valid.GetConfidenceInterval(0.95), estimate.GetConfidenceInterval(0.95))
        match result with
        | Error actual -> Assert.Equal<string>(reason, actual)
        | Ok _ -> failwith "Unexpected draws"

    verify first (Some first) "StreamOverlap"
    verify 9203UL None "StreamIdentityUnknown"
