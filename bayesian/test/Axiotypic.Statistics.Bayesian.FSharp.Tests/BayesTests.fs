// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.BayesTests

open System
open System.Collections.Generic
open System.IO
open System.Numerics.Tensors
open Xunit
open Axiotypic.Content
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Numerics.Serialization
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Bayesian.FSharp.Tests.Testing
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let private prior = Normal(0., 1.)

let private total =
    DataStatistic(fun values ->
        let mutable result = 0.
        for x in values do
            result <- result + x
        result)

let private sameStatistic (full: PredictiveStatistic) (reduced: PredictiveStatistic) =
    Assert.Equal<string>(full.Groups, reduced.Groups)
    Assert.Equal(full.Observed, reduced.Observed)
    Assert.Equal<float>(full.Replicated.Draws(), reduced.Replicated.Draws())
    Assert.Equal(full.AtLeastObserved, reduced.AtLeastObserved)
    Assert.Equal(full.AtMostObserved, reduced.AtMostObserved)
    Assert.Equal(full.AboveObserved, reduced.AboveObserved)
    Assert.Equal(full.BelowObserved, reduced.BelowObserved)

[<Fact>]
let ``Predictive intervals and randomized percentiles use each row's trials and weights`` () =
    let observed = [| 1; 2; 0 |]
    let counts = Response.Binomial(ReadOnlySpan<int> observed, ReadOnlySpan<int> [| 2; 7; 0 |])
    let model =
        bayes {
            let! p = parameter "p" (Beta(2., 2.))
            do! observeSuccesses "y" (Axiotypic.Statistics.Bayesian.Binomial p) counts
        }
        |> build
    let prior = model.SamplePrior(10, 21UL)
    let logWeight (row: JointDraw) =
        match row.Draw with
        | 0 -> Double.NegativeInfinity
        | 1 -> -2000.
        | d -> log (float (d - 1))
    let weighted = prior.Reweight(logWeight, smooth = false)
    for source in [ prior :> ParameterDraws; weighted :> ParameterDraws ] do
        let check = model.CheckPredictions(source, "y", 22UL)
        let intervals = check.Intervals(0.75)
        let pit = check.Pit(23UL)
        let uniforms = Philox(23)
        let reference = model.Simulate(source, 22UL)
        Assert.Equal<float>(pit, check.Pit(23UL))
        for i = 0 to observed.Length - 1 do
            let probability f = reference.Probability(fun d -> f d["y", i])
            let below = probability (fun x -> x < float observed[i])
            let ties = probability (fun x -> x = float observed[i])
            Assert.Equal(below + uniforms.NextDouble() * ties, pit[i], 14)
            let interval = intervals[i]
            let covered = probability (fun x -> x >= interval.Lower && x <= interval.Upper)
            Assert.Equal(covered, interval.CoveredMass)
            for bound, p in [ interval.Lower, 0.125; interval.Upper, 0.875 ] do
                Assert.True(probability (fun x -> x < bound) < p)
                Assert.True(probability (fun x -> x <= bound) >= p)
        let atZero =
            CredibleInterval(
                0.,
                0.,
                1.,
                Level = 0.75,
                Kind = SummaryInterval.Central,
                QuantileMethod = Axiotypic.Statistics.QuantileMethod.InvertedCdf
            )
        Assert.Equal(atZero, intervals[2])

[<Fact>]
let ``A grouped predictive gap keeps ties weights and both joint draw indices`` () =
    let counts = Response.Binomial(ReadOnlySpan<int>([| 1; 1; 0 |]), 2)
    let model =
        bayes {
            let! p = parameter "p" (Beta(2., 2.))
            do! observeSuccesses "hits" (Axiotypic.Statistics.Bayesian.Binomial p) counts
        }
        |> build
    let keys = [| "a"; "b"; "c" |]
    let labels = [| "B"; "A"; "B" |]
    model.IdentifyObservations(ObservationTarget("hits", ReadOnlySpan keys, "successes", "fixed trials"))
    let groups = PredictionGroups(ReadOnlySpan keys, ReadOnlySpan labels)
    labels[0] <- "changed"
    keys[0] <- "changed"
    let fit = model.Sample(NutsOptions(153UL, Chains = 2, Warmup = 60, Draws = 60))
    let weighted =
        fit.Reweight((fun row -> if row.Draw = 0 then Double.NegativeInfinity else -row["p"]), smooth = false)
    let difference (row: JointDraw) = row["hits", 0] + row["hits", 2] - row["hits", 1]
    for source in [ fit :> ParameterDraws; weighted :> ParameterDraws ] do
        let draws = model.Simulate(source, 51UL)
        let check = model.CheckPredictions(source, "hits", 51UL, groups)
        let direct = check.Statistic(fun x -> x[0] + x[2] - x[1])
        let sums =
            check.ByGroup(fun values ->
                let mutable total = 0.
                for value in values do
                    total <- total + value
                total)
        Assert.Equal<string>([| "B"; "A" |], sums.Names)
        let gap = sums.Contrast("B", "A", fun b a -> b - a)
        Assert.Equal(0., gap.Observed)
        Assert.Same(source, gap.Check.Simulations.Source)
        Assert.Equal<float>(source.Weights(), gap.Check.Simulations.Weights())
        Assert.Equal<float>(direct.Replicated.Draws(), gap.Replicated.Draws())
        Assert.Equal(draws.Probability(fun d -> difference d >= 0.), gap.AtLeastObserved)
        Assert.Equal(draws.Probability(fun d -> difference d <= 0.), gap.AtMostObserved)
        Assert.Equal(draws.Probability(fun d -> difference d > 0.), gap.AboveObserved)
        Assert.Equal(draws.Probability(fun d -> difference d < 0.), gap.BelowObserved)
        Assert.True(gap.AtLeastObserved + gap.AtMostObserved > 1.)
        let reduced = model.CheckStatistics(source, "hits", 51UL, total, groups, total)
        Assert.Same(source, reduced.Check.Source)
        Assert.Equal(51UL, reduced.Check.Seed)
        sameStatistic (check.Statistic total) reduced.Pooled
        for name in sums.Names do
            sameStatistic sums[name] reduced.Grouped[name]
        sameStatistic gap (reduced.Grouped.Contrast("B", "A", fun b a -> b - a))
        Assert.Throws<InvalidOperationException>(fun () -> reduced.Check.Pit(52UL) |> ignore) |> ignore
        Assert.Throws<InvalidOperationException>(fun () -> reduced.Check.Intervals() |> ignore) |> ignore
    let swapped = PredictionGroups(ReadOnlySpan [| "b"; "a"; "c" |], ReadOnlySpan [| "A"; "B"; "B" |])
    Assert.Throws<ArgumentException>(fun () -> model.CheckPredictions(fit, "hits", 51UL, swapped) |> ignore) |> ignore

[<Fact>]
let ``Paired scores keep the unit keys on each side and the original comparison error`` () =
    let model =
        bayes {
            let! mu = parameter "mu" prior
            do! observeValues "y" (Normal(mu, 1.)) [| 2.; 2.; 3. |]
        }
        |> build
    let keys = [| "a"; "b"; "c" |]
    let target = ObservationTarget("y", ReadOnlySpan keys, "cm", "new subject")
    model.IdentifyObservations target
    keys[0] <- "edited"
    let fit = model.Sample(NutsOptions(73UL, Chains = 1, Warmup = 50, Draws = 40))
    let rows = model.LogLikelihood(fit, "y")
    let y = [| 2.; 2.; 3. |]
    let supplied (identity: ObservationTarget) =
        PointwiseLogLikelihood.FromValues(fit, rows.Kind, identity, rows.AsTensorSpan(), ReadOnlySpan y)
    let grouped (data: PointwiseLogLikelihood) a b = data.ByGroup(ReadOnlySpan [| a; b; a |]).Loo()
    let first = grouped rows 7 9
    let second = (grouped (supplied target) 3 2).WithExactRefits(readOnlyDict [ 3, -1. ])
    let comparison = ModelComparison.Compare(first, second)
    Assert.Contains("Exact refits", string second)
    Assert.Contains("Paired SE", string comparison)
    Assert.Equal(string second, TextContentWriter.Render second)
    Assert.Equal(string comparison, TextContentWriter.Render comparison)
    let reverse = ModelComparison.Compare(second, first)
    let legacy = PointwiseLogLikelihood.FromValues(fit, "y", rows.Kind, rows.AsTensorSpan(), ReadOnlySpan y)
    let original = grouped legacy 7 9
    let expected = ModelComparison.Compare(original, original.WithExactRefits(readOnlyDict [ 7, -1. ]))
    Assert.Equal(expected.ElpdDifference, comparison.ElpdDifference)
    Assert.Equal(expected.StandardError, comparison.StandardError)
    Assert.Equal(-comparison.ElpdDifference, reverse.ElpdDifference)
    Assert.Equal(comparison.StandardError, reverse.StandardError)
    let pair = comparison.ByUnit()[0]
    Assert.Equal<string>([| "a"; "c" |], pair.RowKeys)
    Assert.Equal(7, pair.Reference.Unit)
    Assert.Equal(3, pair.Candidate.Unit)
    Assert.Equal(pair.Candidate, (reverse.ByUnit()[0]).Reference)
    Assert.True(pair.Candidate.IsExactRefit)
    let predictor = readOnlyDict [ "b", 2; "c", 5; "a", 1 ]
    let struct (_, value) = comparison.ByUnit(predictor, fun xs -> Seq.sum xs)[0]
    Assert.Equal(6, value)
    let single = rows.ByGroup(ReadOnlySpan [| 1; 1; 1 |]).Waic()
    Assert.True(Double.IsNaN(ModelComparison.Compare(single, single).StandardError))
    let swapped = ObservationTarget("y", ReadOnlySpan [| "b"; "a"; "c" |], "cm", "new subject")
    let tied = grouped (supplied swapped) 7 9
    Assert.Throws<ArgumentException>(fun () -> ModelComparison.Compare(first, tied) |> ignore) |> ignore
    Assert.Throws<ArgumentException>(fun () -> ModelComparison.Compare(tied, first) |> ignore) |> ignore

[<Fact>]
let ``An uninitialized joint draw has no scalar or vector values`` () =
    let draw = Unchecked.defaultof<JointDraw>
    Assert.Throws<InvalidOperationException>(fun () -> draw["sigma"] |> ignore) |> ignore
    Assert.Throws<InvalidOperationException>(fun () -> draw["z", 0] |> ignore) |> ignore

[<Fact>]
let ``An index outside a joint draw or a summary table names its argument`` () =
    let model = Model()
    model.Parameter("m", Normal(0., 1.)) |> ignore
    model.Parameter("pair", Normal(0., 1.), Dimension("item", 2)) |> ignore
    let prior = model.SamplePrior(3, 1UL, TestContext.Current.CancellationToken)
    let draw = prior.GetDraw(0, 1)
    let table = prior.Summary()

    for name, element in [ "m", -1; "m", 1; "pair", -1; "pair", 2 ] do
        Assert.Throws<ArgumentOutOfRangeException>("element", fun () -> draw[name, element] |> ignore) |> ignore

    for index in [ -1; 3 ] do
        Assert.Throws<ArgumentOutOfRangeException>("index", fun () -> table[index] |> ignore) |> ignore

    Assert.Throws<KeyNotFoundException>(fun () -> draw["missing", 2] |> ignore) |> ignore
    Assert.Equal(draw["m"], draw["m", 0])
    Assert.Equal("pair[1]", table[2].Name)

[<Fact>]
let ``A chain outside a fit names its argument`` () =
    let model = Model()
    model.Parameter("m", Normal(0., 1.)) |> ignore
    let options = NutsOptions(5UL, Chains = 2, Warmup = 20, Draws = 10)
    let fit = model.Sample(options, cancellationToken = TestContext.Current.CancellationToken)
    Assert.Equal(10, fit.Statistics(1).Length)

    for chain in [ -1; 2 ] do
        Assert.Throws<ArgumentOutOfRangeException>("chain", fun () -> fit.Statistics(chain).Length |> ignore) |> ignore

        Assert.Throws<ArgumentOutOfRangeException>("chain", fun () -> fit.Warmup chain |> ignore) |> ignore
        Assert.Throws<ArgumentOutOfRangeException>("chain", fun () -> fit.Ebfmi chain |> ignore) |> ignore

[<Fact>]
let ``Normal rows keep missing measurements and scoped predictions in column order`` () =
    let data = array2D [ [ 1.; nan ]; [ 0.; -1. ] ]
    let loadings = [| [| Expr.FromDouble 1. |]; [| Expr.FromDouble 2. |] |]
    let normal = MultivariateNormal.FromFactors(Expr.FromDouble 0., ReadOnlySpan loadings, Expr.FromDouble 1.)
    let observed = observeMultivariateNormal "y" normal data
    data[1, 0] <- infinity
    let model =
        bayes {
            do! scope "test" observed
            let! r = correlationMatrix "r" 2 (CorrelationPrior.Lkj 1.)
            let! sd = parameterOn "sd" (Dimension("measurement", 2)) (HalfNormal 1.)
            let joint = MultivariateNormal(Expr.FromDouble 1., r, sd)
            do! observeMultivariateNormal "other" joint (array2D [ [ 1.; 2. ] ])
            do! outcomeMultivariateNormal "next" joint 2
        }
        |> build
    let value, gradient = evaluate model [| 0.; 0.; 0. |]
    Assert.True(Double.IsFinite value)
    Assert.True(Array.forall Double.IsFinite gradient)
    let draws = model.SamplePrior(4, 73UL)
    let simulated = model.Simulate(draws, 74UL)
    let expected = model.PredictExpectedResponse(draws)
    Assert.Equal(4, simulated["test.y"].Length)
    Assert.Equal<float>(Array.create 4 1., expected["next"].Draws(3))

[<Fact>]
let ``A caller can score rows and groups, use refits and check calibration`` () =
    let model =
        bayes {
            let! mu = parameter "mu" prior
            do! observeValues "y" (Normal(mu, 1.)) [| 0.; 1. |]
        }
        |> build
    let fit = model.Sample(NutsOptions(73UL, Chains = 1, Warmup = 50, Draws = 40))
    let rows = model.LogLikelihood(fit, "y")
    let y = ReadOnlySpan [| 0.; 1. |]
    let copy = PointwiseLogLikelihood.FromValues(fit, "y", rows.Kind, rows.AsTensorSpan(), y)
    Assert.Equal(rows.Loo().Elpd, copy.Loo().Elpd)
    Assert.Equal(rows.Waic().Elpd, copy.Waic().Elpd)
    let keys = ReadOnlySpan [| 7; 7 |]
    let joint = rows.ByGroup(keys)
    let grouped = PointwiseLogLikelihood.FromValues(fit, "y", rows.Kind, joint.AsTensorSpan(), y, groups = keys)
    let score = grouped.Loo()
    let replaced = score.WithExactRefits(readOnlyDict [ 7, -3. ])
    Assert.Equal(1, replaced.ExactRefitCount)
    Assert.True(replaced.Pointwise[0].IsExactRefit)
    Assert.True(ModelComparison.Compare(joint.Loo(), replaced).HasExactRefits)
    let shape = ReadOnlySpan [| 1n; 40n; 2n |]
    let predictions = ReadOnlyTensorSpan<float>(Array.zeroCreate 80, shape)
    let pit = copy.LooPit(predictions)
    Assert.Equal(1., pit[0].Value)
    Assert.Equal(rows.Loo().Pointwise[1].ParetoK.Value, pit[1].ParetoK)
    let counts = PointwiseLogLikelihood.FromValues(fit, "hits", LikelihoodKind.Probability, predictions, y)
    let randomized = counts.LooPit(predictions, ReadOnlySpan [| 0.25; 0.75 |])
    Assert.Equal(0.25, randomized[0].Value)
    Assert.True(pit.CheckCalibration(fit.Draws, 47UL).IsLeaveOneOut)
    Assert.True(randomized.CheckCalibration(fit.Draws, ReadOnlySpan [| 0.25; 0.75 |]).IsLeaveOneOut)
    let check = model.CheckPredictions(fit, "y", 49UL)
    Assert.False(check.CheckCalibration(50UL).IsLeaveOneOut)

[<Fact>]
let ``The calibration report prints the same sentences as in C sharp`` () =
    let rows: Collections.Generic.IReadOnlyList<LooPitValue> = [| LooPitValue(9, 0., 0.9, true) |]
    let report = rows.CheckCalibration(3, ReadOnlySpan [| 0.5 |])

    let text = sprintf "%O" report
    Assert.Equal(TextContentWriter.Render report, text)
    Assert.StartsWith(
        "The leave-one-out PIT test does not reject an even spread (p = 0.25, level = 0.05).\n\n"
        + "Warning: 1 observation has a Pareto k warning. The leave-one-out percentiles may be unreliable.\n",
        text,
        StringComparison.Ordinal
    )

[<Fact>]
let ``A caller can rank models and mix their predictions`` () =
    let fit (scale: float) =
        let model =
            bayes {
                let! mu = parameter "mu" (Normal(0., scale))
                do! observeValues "y" (Normal(mu, 1.)) [| 0.; 1.; 3. |]
            }
            |> build
        let draws = model.Sample(NutsOptions(73UL, Chains = 2, Warmup = 100, Draws = 200))
        model.LogLikelihood(draws, "y").Loo(), model.Simulate(draws, 74UL)
    let narrow, narrowDraws = fit 0.1
    let wide, wideDraws = fit 2.
    let ranking = ModelRanking.Create(dict [ "narrow", narrow; "wide", wide ])
    Assert.Equal<string list>([ "wide"; "narrow" ], [ for model in ranking.Models -> model.Name ])
    let expected = ModelComparison.Compare(wide, narrow)
    Assert.Equal(expected.ElpdDifference, ranking.Models[1].Comparison.ElpdDifference)
    Assert.Equal(expected.StandardError, ranking.Models[1].Comparison.StandardError)
    Assert.Equal(1., ranking.Models |> Seq.sumBy _.Weight, 12)
    Assert.StartsWith("Models ranked by PSIS-LOO on 3 units", string ranking)
    let mix = ranking.MixPredictions(dict [ "narrow", narrowDraws; "wide", wideDraws ], 75UL)
    Assert.Equal(400, mix.Draws)
    Assert.Equal(3, mix["y"].Length)

[<Fact>]
let ``A normal intercept and log-normal slope match separate parameters`` () =
    let x = [| -2.; 0.; 1. |]
    let heights = [| 152.; 155.; 157. |]
    let design = DesignMatrixBuilder().Intercept().Continuous<float>("weight", x).Build()
    let spec = RegressionSpec(design, Response.Gaussian(heights), Link.Identity)
    let schema = design.Schema
    let assignments: (DesignColumn * RealDistribution) array =
        [| schema.Columns[1], LogNormal(0., 0.5); schema.Columns[0], Normal(155., 10.) |]
    let block =
        build (
            bayes {
                let! beta = coefficientsByColumn "beta" schema assignments None
                do! observeGaussian "height" spec beta (Expr.FromDouble 3.)
            }
        )
    let separate =
        build (
            bayes {
                let! a = parameter "a" (Normal(155., 10.))
                let! b = parameter "b" (LogNormal(0., 0.5))
                let mean = a + b * Expr.Constant(x)
                do! observeValues "height" (Normal(mean, 3.)) heights
            }
        )
    let point = [| 154.; -0.4 |]
    let expected, gradient = evaluate separate point
    let actual, derivatives = evaluate block point
    Assert.Equal(expected, actual, 11)
    Array.iter2 (fun (a: float) b -> Assert.Equal(a, b, 11)) gradient derivatives
    Assert.Equal(ParameterTransform.Log, block.Compile().Parameters[0].TransformAt(1))

[<Fact>]
let ``Declarations are delayed and a bound expression is shared once per build`` () =
    let mutable executions = 0
    let part =
        bayes {
            executions <- executions + 1
            return! parameter "a" prior
        }
    let program enabled =
        bayes {
            let! a = scope "left" part
            let! b = scope "right" part
            if enabled then
                let! _ = deterministic "sum" (a + a + b)
                return ()
            let mean = a + b
            do! observeValues "y" (Normal(mean, 1.)) [| 1.; 2. |]
        }
    let delayed = program true
    Assert.Equal(0, executions)
    let first = build delayed
    let second = build delayed
    Assert.NotSame(first, second)
    Assert.Equal(4, executions)
    let target = first.Compile()
    Assert.Equal(2, target.CoordinateCount)
    Assert.Equal("left.a", target.Parameters[0].Name)
    Assert.Equal("right.a", target.Parameters[1].Name)
    let draws = second.SamplePrior(8, 42UL)
    let expected = Array.map2 (fun a b -> 2. * a + b) (draws["left.a"].Draws()) (draws["right.a"].Draws())
    Assert.Equal<float>(expected, draws["sum"].Draws())
    Assert.Equal(2, (build (program false)).Compile().CoordinateCount)

[<Fact>]
let ``A gather that omits a free element allows evaluation but prevents sampling`` () =
    let model = Model()
    let z = model.FreeParameter("z", Dimension("site", 2))
    let first = Functions.Gather(z, ReadOnlySpan [| 0 |])
    model.Observe("y", Normal(first, Expr.FromDouble 1.), [| 1. |])
    let _, gradient = evaluate model [| 0.; 20. |]
    Assert.Equal<float>([| 1.; 0. |], gradient)
    let options = NutsOptions(17UL, Chains = 1, Warmup = 10, Draws = 4)
    let error = Assert.Throws<InvalidOperationException>(fun () -> model.Sample(options) |> ignore)
    Assert.Contains("z[1]", error.Message, StringComparison.Ordinal)

    let second = Functions.Gather(z, ReadOnlySpan [| 1 |])
    model.AddLogDensity(-0.5 * second * second)
    Assert.Equal(options.Draws, model.Sample(options).Draws)

[<Fact>]
let ``Summaries show group keys and element names`` () =
    let schools = GroupIndex.Create(Series.Create([| "B"; "A"; "B" |], name = "school"), [| "B"; "A" |])
    let model =
        build (
            bayes {
                let! _ = parameterBy "effect" schools prior
                let! _ = parameterOn "spread" (Dimension("site", [| "Leeds"; "York" |])) (HalfNormal 1.)
                let! _ = parameterOn "plain" (Dimension("site", 2)) prior
                return ()
            }
        )
    let draws = model.SamplePrior(4, 1UL)
    use stream = new MemoryStream()
    draws.Save stream
    stream.Position <- 0L
    for saved in [ draws; ParameterDraws.Load<PriorDraws> stream ] do
        Assert.Equal<string list>(
            [ "effect[B]"; "effect[A]"; "spread[Leeds]"; "spread[York]"; "plain[0]"; "plain[1]" ],
            [ for summary in saved.Summary() -> summary.Name ]
        )

[<Fact>]
let ``A callback and its log ratios give the same weights`` () =
    let model = Model()
    model.Parameter("x", prior) |> ignore
    let draws = model.SamplePrior(16, 42UL)
    let updated = draws.Reweight(fun draw -> draw["x"])
    let replayed = draws.ReweightLogRatios(updated.RawLogWeights())
    Assert.Equal<float>(updated.Weights(), replayed.Weights())

[<Fact>]
let ``Moves tune themselves unless the caller fixes the step size`` () =
    let model = Model()
    model.Parameter("center", prior) |> ignore
    let batch = model.SamplePrior(200, 61UL).BeginUpdate()
    let effect = batch.Parameter("effect", Normal(batch.Retain "center", Expr.FromDouble 1.))
    batch.Observe("y", Normal(effect, Expr.FromDouble 0.1), ReadOnlySpan<float>([| 1.5 |]))
    let updated = batch.Update()

    let moved = batch.ResampleAndMove(updated, moves = 2)
    let tuning = nonNull (nonNull moved.MoveDiagnostics).Tuning
    Assert.True tuning.Succeeded
    Assert.Null tuning.Warning
    let scale = Assert.Single tuning.Scales
    Assert.Equal(("effect", 0), (scale.Parameter, scale.Element))
    Assert.InRange(scale.Value, 0.05, 0.2)

    let fixedStep = batch.ResampleAndMove(updated, moves = 2, stepSize = 0.05)
    let diagnostics = nonNull fixedStep.MoveDiagnostics
    Assert.Equal(0.05, diagnostics.StepSize)
    Assert.Null diagnostics.Tuning
    Assert.Contains("only one chain", nonNull fixedStep.RHatUnavailableReason)

[<Fact>]
let ``A failed graph does not poison a reusable component`` () =
    let declare = parameter "a" prior
    let repeated =
        bayes {
            let! _ = declare
            let! _ = declare
            return ()
        }
    Assert.Throws<ArgumentException>(fun () -> build repeated |> ignore) |> ignore
    let valid =
        bayes {
            let! _ = declare
            return ()
        }
    Assert.Equal(1, (build valid).Compile().CoordinateCount)

[<Fact>]
let ``A component crosses the delegate boundary in either direction`` () =
    let functions = Func<ModelScope, Expr>(fun s -> s.Parameter("x", prior))
    let part =
        bayes {
            let! x = Step.ofFunc functions
            return! deterministic "twice" (x + x)
        }
    let model = Model()
    let twice = (Step.toFunc part).Invoke(model.Scope("nested"))
    model.Observe("y", Normal(twice, Expr.FromDouble 1.), ReadOnlySpan<float>([| 3. |]))
    Assert.Equal("nested.x", model.Compile().Parameters[0].Name)
    let _, gradient = evaluate model [| 1. |]
    Assert.Equal(1., gradient[0], 12)

[<Fact>]
let ``Array observations are captured when the step is made and seeded sampling matches C sharp`` () =
    let data = [| 1.; 2. |]
    let likelihood = observeValues "y" (Normal(0., 1.)) data
    data[0] <- 100.
    let program =
        bayes {
            let! mu = parameter "mu" prior
            do! likelihood
            do! observeValues "other" (Normal(mu, Expr.FromDouble 1.)) [| 3. |]
        }
    let direct = Model()
    let mu = direct.Parameter("mu", prior)
    direct.Observe("y", prior, ReadOnlySpan<float>([| 1.; 2. |]))
    direct.Observe("other", Normal(mu, Expr.FromDouble 1.), ReadOnlySpan<float>([| 3. |]))
    let model = build program
    Assert.Equal<float * float array>(evaluate direct [| 0.2 |], evaluate model [| 0.2 |])
    let options = NutsOptions(42UL, Chains = 2, Warmup = 60, Draws = 20)
    let reference = direct.Sample(options)
    let actual = model.Sample(options)
    Assert.Equal<float>(reference["mu"].Draws(), actual["mu"].Draws())
    // The sampler diagnostics are the same members in both languages.
    let energies = [| for draw in actual.Statistics(1).ToArray() -> draw.Energy |]
    Assert.Equal<float>([| for draw in reference.Statistics(1).ToArray() -> draw.Energy |], energies)
    let mean = Array.average energies
    let changes = energies |> Array.pairwise |> Array.sumBy (fun (a, b) -> (b - a) ** 2.)
    Assert.Equal(changes / Array.sumBy (fun energy -> (energy - mean) ** 2.) energies, actual.Ebfmi 1, 12)

[<Fact>]
let ``A fitted snapshot still predicts after another observation changes the model`` () =
    let program =
        bayes {
            let! mu = parameter "mu" prior
            let response = Normal(mu, Expr.FromDouble 1.)
            do! observeValues "first" response [| 0. |]
            return response
        }
    let model = Model()
    let response = (Step.toFunc program).Invoke(model.Root)
    let original = model.Compile()
    let fit = original.Sample(NutsOptions(12UL, Chains = 2, Warmup = 100, Draws = 50))
    let weighted = fit.Reweight(fun _ -> 0.)
    let selected = weighted.Resample()
    model.Outcome("future", response, 1)
    Assert.Equal<float>(fit["mu"].Draws(), model.PredictExpectedResponse(fit).["future"].Draws())

    model.Observe("second", response, ReadOnlySpan<float>([| 9. |]))
    Assert.Throws<ArgumentException>("source", (fun () -> model.PredictExpectedResponse(fit) |> ignore)) |> ignore
    Assert.Throws<ArgumentException>("source", (fun () -> model.Simulate(weighted, 42UL) |> ignore)) |> ignore
    Assert.Throws<ArgumentException>("source", (fun () -> model.PredictExpectedResponse(selected) |> ignore)) |> ignore
    Assert.Equal<float>(fit["mu"].Draws(), original.PredictExpectedResponse(fit).["first"].Draws())
    Assert.Equal<float>(selected["mu"].Draws(), original.PredictExpectedResponse(selected).["first"].Draws())

[<Fact>]
let ``Gaussian process queries check the original fit after reweighting and resampling`` () =
    let model = Model()
    let mu = model.Parameter("mu", prior)
    let one = Expr.FromDouble 1.
    model.ObserveGaussianProcess("y", [| 0. |], [| 0. |], one, one, one, mu)
    let fit = model.Sample(NutsOptions(12UL, Chains = 2, Warmup = 100, Draws = 50))
    let weighted = fit.Reweight(fun row -> -abs row["mu"])
    let selected = weighted.Resample(42UL).Keep("mu")
    let predict (source: ParameterDraws) =
        model.PredictGaussianProcess("y", source, ReadOnlySpan [| 0; 1 |], seed = Nullable 42UL)
    model.Outcome("future", Normal(mu, one), 1)
    Assert.Equal<float>(weighted.Weights(), (predict weighted).Weights())
    Assert.Same(selected, (predict selected).Source)

    model.AddLogDensity(Expr.FromDouble 0.)
    for source in [ fit :> ParameterDraws; weighted; selected ] do
        Assert.Throws<ArgumentException>("source", (fun () -> predict source |> ignore)) |> ignore

[<Fact>]
let ``A reduction replays preceding outcomes and updated draws and stops between callbacks`` () =
    let model = Model()
    model.Parameter("mu", prior) |> ignore
    let parent = model.SamplePrior(64, 465UL)
    let batch = parent.BeginUpdate()
    batch.Outcome("earlier", prior, 2)
    batch.Observe("y", Normal(batch.Retain "mu", Expr.FromDouble 1.), [| 1.; 0.; 1. |])
    let keys = [| "a"; "b"; "c" |]
    let groups = PredictionGroups(ReadOnlySpan keys, ReadOnlySpan [| "A"; "B"; "A" |])
    batch.IdentifyObservations(ObservationTarget("y", ReadOnlySpan keys, "cm", "next batch"))
    let updated = batch.Update(smooth = false)
    let reference = batch.Simulate(updated, 42UL)
    let reduced = batch.CheckStatistics(updated, "y", 42UL, total, groups, total)
    let gap = reduced.Grouped.Contrast("A", "B", fun a b -> a - b)
    let pooled = reduced.Pooled.Replicated.Draws()
    let first = reduced.Grouped["A"].Replicated.Draws()
    let second = reduced.Grouped["B"].Replicated.Draws()
    let differences = gap.Replicated.Draws()
    for d = 0 to updated.Draws - 1 do
        let row = reference.GetDraw(0, d)
        let a = row["y", 0] + row["y", 2]
        Assert.Equal(row["y", 0] + row["y", 1] + row["y", 2], pooled[d])
        Assert.Equal(a, first[d])
        Assert.Equal(row["y", 1], second[d])
        Assert.Equal(a - row["y", 1], differences[d])
    use stop = new Threading.CancellationTokenSource()
    let mutable calls = 0
    let cancel =
        DataStatistic(fun x ->
            calls <- calls + 1
            if calls = 3 then stop.Cancel()
            x[0])
    Assert.Throws<OperationCanceledException>(fun () ->
        batch.CheckStatistics(updated, "y", 42UL, cancel, cancellationToken = stop.Token) |> ignore)
    |> ignore
    Assert.Equal(3, calls)

[<Fact>]
let ``Update predictions follow applied evidence through reweighting and later batches`` () =
    let model = Model()
    model.Parameter("mu", prior) |> ignore
    let draws = model.SamplePrior(128, 465UL)
    let observe (source: ParameterDraws) =
        let batch = source.BeginUpdate()
        batch.Observe("y", Normal(batch.Retain "mu", Expr.FromDouble 1.), [| 1. |])
        batch
    let first = observe draws
    let reject (source: ParameterDraws) =
        Assert.Throws<ArgumentException>("source", (fun () -> first.PredictExpectedResponse(source) |> ignore))
        |> ignore
        Assert.Throws<ArgumentException>("source", (fun () -> first.Simulate(source, 42UL) |> ignore)) |> ignore
    reject draws
    reject ((observe draws).Update())
    let weighted = first.Update().Reweight(fun row -> -row["mu"])
    let second = observe weighted
    let later = second.Update().Resample(43UL).Keep("mu")
    first.Outcome("future", Normal(first.Fitted "mu", Expr.FromDouble 1.), 1)
    Assert.Equal<float>(weighted.Weights(), first.Simulate(weighted, 42UL).Weights())
    Assert.Equal<float>(later["mu"].Draws(), first.PredictExpectedResponse(later).["future"].Draws())
    first.AddLogLikelihood(Expr.FromDouble 0.)
    reject weighted
    reject later
    Assert.Same(later, second.Simulate(later, 42UL).Source)
    Assert.Same(later, second.PredictExpectedResponse(later).Source)

[<Fact>]
let ``A new projection can use reloaded draws before applying more evidence`` () =
    let model = Model()
    model.Parameter("mu", prior) |> ignore
    let batch = model.SamplePrior(64, 465UL).BeginUpdate()
    batch.Observe("y", Normal(batch.Retain "mu", Expr.FromDouble 1.), [| 1. |])
    use stream = new MemoryStream()
    batch.Update().Save stream
    stream.Position <- 0L
    let loaded = ParameterDraws.Load<UpdatedPosterior> stream
    Assert.Throws<ArgumentException>("source", (fun () -> batch.PredictExpectedResponse(loaded) |> ignore)) |> ignore
    let next = loaded.BeginUpdate()
    let law = Normal(next.Retain "mu", Expr.FromDouble 1.)
    next.Outcome("future", law, 1)
    Assert.Equal<float>(loaded["mu"].Draws(), next.PredictExpectedResponse(loaded).["future"].Draws())
    next.Observe("reading", law, [| -2. |])
    Assert.Throws<ArgumentException>("source", (fun () -> next.Simulate(loaded, 42UL) |> ignore)) |> ignore
    let updated = next.Update()
    Assert.Same(updated, next.Simulate(updated, 42UL).Source)

let private age = Series.Create([| -1.; -1.; 0.; 1.; 1.; 0. |], name = "age")
let private school =
    Series.Create(
        [| "B"; "A"; "C"; "B"; "C"; "A" |],
        name = "school",
        categories = CategorySet<string>([| "C"; "A"; "B" |])
    )
let private hits = Series.Create([| 3; 4; 5; 7; 8; 5 |], name = "successes")
let private trials = Series.Create(Array.create 6 10, name = "trials")
let private line = Intercept + Effect age
let private counts = Binomial(hits, trials)
let private scales: RealDistribution array = [| HalfNormal(1.); HalfNormal(0.5) |]

let private schools (spec: RegressionSpec) groupPrior =
    bayes {
        let! beta = coefficients "beta" spec.Design.Schema prior
        let! effects = groupEffects "school" spec.Varying[0] groupPrior
        do! observeMixed "y" spec beta [| effects |]
    }

[<Fact>]
let ``Reusable deviations and the diagonal formula have identical gradients`` () =
    let groups = GroupIndex.Create(school)
    let deviation (scale: float) =
        bayes {
            let! sd = parameter "scale" (HalfNormal scale)
            let! z = parameterBy "z" groups prior
            let! effect = deterministic "effect" (sd * z)
            return byRow groups effect
        }
    let spec = counts.On(line)
    let manual =
        bayes {
            let! beta = coefficients "beta" spec.Design.Schema prior
            let! a = scope "intercept" (deviation 1.)
            let! b = scope "slope" (deviation 0.5)
            let x = designColumn spec.Design spec.Design.Schema.Columns[1]
            do! observeWithEffects "y" spec beta (a + b * x)
        }
    let mixed = counts.On(line + Varying(line, school, Covariance.Diagonal))
    let automatic = schools mixed (GaussianGroupPrior.Diagonal(scales))
    let q = [| 0.25; 0.5; log 0.5; 1.; -1.; 0.; log 0.25; -1.; 0.; 1. |]
    let expected, derivatives = evaluate (build manual) q
    let actual, gradient = evaluate (build automatic) q
    Assert.Equal(-21.937618887830, actual, 10)
    Assert.Equal(expected, actual, 12)
    Array.iter2 (fun (x: float) y -> Assert.Equal(x, y, 12)) derivatives gradient

[<Fact>]
let ``Correlated slopes retain the joint prior and partial correlation derivative`` () =
    let spec = counts.On(line + Varying(line, school))
    let program = schools spec (GaussianGroupPrior.Correlated(scales, CorrelationPrior.Lkj(2.)))
    let q = [| 0.25; 0.5; log 0.5; log 0.25; log 4.; 1.; -1.; 0.; -1.; 0.; 1. |]
    let density, gradient = evaluate (build program) q
    Assert.Equal(-23.741493987967, density, 10)
    Assert.Equal(-1.18660297468617, gradient[4], 12)

[<Fact>]
let ``Group means use the population coefficients and the same coordinates as the core`` () =
    let spec = counts.On(line + Varying(line, school))
    let groupPrior = GaussianGroupPrior.Correlated(scales, CorrelationPrior.Lkj(2.))
    let program coordinates =
        bayes {
            let! beta = coefficients "beta" spec.Design.Schema prior
            let! u = groupEffectsWith "school" spec.Varying[0] groupPrior beta coordinates
            do! observeMixed "y" spec beta [| u |]
        }
        |> build
    let direct = Model()
    let beta = direct.Coefficients("beta", spec.Design.Schema, prior)
    let effects = direct.GroupEffects("school", spec.Varying[0], groupPrior, beta, GroupCoordinates.GroupMeans)
    direct.Observe("y", spec, beta, varying = [| effects |])
    let q = [| 0.25; 0.5; log 0.5; log 0.25; log 4.; 1.; -1.; 0.; -1.; 0.; 1. |]
    let model = program GroupCoordinates.GroupMeans
    Assert.Equal<float * float array>(evaluate direct q, evaluate model q)
    let names = model.Compile().Parameters |> Seq.map _.Name |> List.ofSeq
    Assert.Equal<string list>([ "school.intercept.mean"; "school.slope.mean" ], List.skip 4 names)

    // The other choice is the form of groupEffects, with the density of the test above.
    let density, _ = evaluate (program GroupCoordinates.StandardNormal) q
    Assert.Equal(-23.741493987967, density, 10)

[<Fact>]
let ``A shared scale and Gaussian mixed likelihood use the same coordinates as the core`` () =
    let y = Series.Create([| 2.; 3.; 4.; 1.; 5.; 4. |], name = "outcome")
    let offset = Offset.Fixed<double>(ReadOnlySpan<float>(Array.create 6 0.25))
    let spec = Gaussian(y).On(line + Varying(line, school, Covariance.Diagonal), offset = offset)
    let varying = GaussianGroupPrior.Diagonal(scales)
    let program =
        bayes {
            let! sd = parameter "sd" (HalfNormal 1.)
            let! beta = coefficients "beta" spec.Design.Schema (Normal(Expr.FromDouble 0., sd))
            let! u = groupEffects "school" spec.Varying[0] varying
            do! observeGaussianMixed "y" spec beta sd [| u |]
        }
    let direct = Model()
    let sd = direct.Parameter("sd", HalfNormal(1.))
    let beta = direct.Coefficients("beta", spec.Design.Schema, Normal(Expr.FromDouble 0., sd))
    let effects = direct.GroupEffects("school", spec.Varying[0], varying)
    direct.Observe("y", spec, beta, standardDeviation = sd, varying = [| effects |])
    let q = [| log 0.6; 0.25; 0.5; log 0.5; 1.; -1.; 0.; log 0.25; -1.; 0.; 1. |]
    Assert.Equal<float * float array>(evaluate direct q, evaluate (build program) q)

[<Fact>]
let ``Trial counts scale expected successes while the probability stays fixed`` () =
    let baseline = log (3. / 7.)
    let design = DesignMatrixBuilder().Continuous<float>("dose", ReadOnlySpan<float>([| 0.; 0.; 1. |])).Build()
    let response = Response.Binomial(ReadOnlySpan<int>([| 6; 1; 4 |]), ReadOnlySpan<int>([| 20; 5; 10 |]))
    let offset = Offset.Fixed<float>(ReadOnlySpan<float>(Array.create 3 baseline))
    let spec = RegressionSpec(design, response, Link.Logit, offset)
    let program =
        bayes {
            let! beta = coefficients "beta" design.Schema (Normal(0., 1.))
            let! eta = deterministic "eta" (spec.LinearPredictor(beta))
            let! p = deterministic "p" (spec.InverseLink(eta))
            let! _ = deterministic "direct" (spec.PredictMean(beta))
            let at row = Functions.Gather(p, ReadOnlySpan<int>([| row |]))
            let! _ = deterministic "change" (at 2 - at 0)
            do! observe "y" spec beta
        }
    let model = build program
    let draws = model.SamplePrior(16, 42UL)
    let expected = model.PredictExpectedResponse(draws)["y"]
    let simulated = model.Simulate(draws, 43UL)["y"]

    for row in 0..1 do
        let trials = if row = 0 then 20. else 5.
        Assert.All(draws["eta"].Draws(row), (fun x -> Assert.Equal(-0.8472978603872037, x, 1e-12)))
        Assert.All(draws["p"].Draws(row), (fun p -> Assert.Equal(0.3, p, 1e-12)))
        Assert.All(expected.Draws(row), (fun x -> Assert.Equal(0.3 * trials, x, 1e-12)))
        Assert.True((simulated.Draws(row) |> Array.distinct).Length > 1)
        Assert.All(simulated.Draws(row), (fun k -> Assert.True(k >= 0. && k <= trials && k = floor k)))

    for d in 0 .. draws.Draws - 1 do
        let draw = draws.GetDraw(0, d)
        let beta = draw["beta"]
        let coefficients = design.Schema.BindCoefficients(ReadOnlySpan<float>([| beta |]))
        let numeric = spec.PredictMean(coefficients)
        let logOdds = spec.LinearPredictor(coefficients)
        for i in 0..2 do
            Assert.Equal(logOdds[i], draw["eta", i], 1e-12)
            Assert.Equal(spec.InverseLink(logOdds[i]), draw["p", i], 1e-12)
            Assert.Equal(numeric[i], draw["p", i], 1e-12)
            Assert.Equal(numeric[i], draw["direct", i], 1e-12)
        let odds = 3. / 7. * exp beta
        Assert.Equal(baseline + beta, draw["eta", 2], 1e-12)
        Assert.Equal(odds / (1. + odds) - 0.3, draw["change"], 1e-12)

[<Fact>]
let ``A finite predictor survives rounding to zero or one`` () =
    let design = DesignMatrixBuilder().Continuous<float>("dose", [| 0.; 0. |]).Build()
    let spec = RegressionSpec(design, Response.Bernoulli([| 0; 1 |]), Link.Logit)
    let model = Model()
    let beta = model.Coefficients("beta", design.Schema, Normal(0., 1.))
    let eta = spec.LinearPredictor(beta, additionalPredictor = Expr.Constant([| -1000.; 1000. |]))
    model.Deterministic("eta", eta) |> ignore
    model.Deterministic("p", spec.InverseLink(eta)) |> ignore
    let draw = model.SamplePrior(1, 42UL).GetDraw(0, 0)
    Assert.Equal(-1000., draw["eta", 0])
    Assert.Equal(1000., draw["eta", 1])
    Assert.Equal(0., draw["p", 0])
    Assert.Equal(1., draw["p", 1])

[<Fact>]
let ``The identity and log links use the offsets of the requested rows`` () =
    let design = DesignMatrixBuilder(2).Intercept().Build()
    let rows = design.Schema.Transform(2)
    let gaussian = RegressionSpec(design, Response.Gaussian([| 1.; 2. |]), Link.Identity, Offset.Fixed([| 1.; -2. |]))
    let poisson = RegressionSpec(design, Response.Poisson([| 2; 4 |]), Link.Log, Offset.LogExposure([| 2.; 4. |]))
    let exposure = Offset.LogExposure([| 3.; 5. |])
    let model = Model()
    let beta = model.Coefficients("beta", design.Schema, Normal(0., 0.25))
    let mu = gaussian.LinearPredictor(beta)
    Assert.Same(mu, gaussian.InverseLink(mu))
    model.Deterministic("mu", mu) |> ignore
    model.Deterministic("direct", gaussian.PredictMean(beta)) |> ignore
    let eta = poisson.LinearPredictor(rows, beta, offset = exposure)
    model.Deterministic("eta", eta) |> ignore
    model.Deterministic("lambda", poisson.InverseLink(eta)) |> ignore
    model.Deterministic("events", poisson.PredictMean(rows, beta, exposure)) |> ignore
    let draws = model.SamplePrior(16, 42UL)

    for d in 0 .. draws.Draws - 1 do
        let draw = draws.GetDraw(0, d)
        let b = draw["beta"]
        let values = design.Schema.BindCoefficients(ReadOnlySpan<float>([| b |]))
        let heights = gaussian.PredictMean(values)
        let events = poisson.PredictMean(rows, values, exposure)
        for i in 0..1 do
            let time = if i = 0 then 3. else 5.
            Assert.Equal(b + (if i = 0 then 1. else -2.), draw["mu", i], 1e-12)
            Assert.Equal(heights[i], draw["mu", i], 1e-12)
            Assert.Equal(heights[i], draw["direct", i], 1e-12)
            Assert.Equal(b + log time, draw["eta", i], 1e-12)
            Assert.Equal(time * exp b, draw["lambda", i], 1e-12)
            Assert.Equal(events[i], draw["lambda", i], 1e-12)
            Assert.Equal(events[i], draw["events", i], 1e-12)

[<Fact>]
let ``Group deviations follow the new row order before applying the inverse link`` () =
    let groups = GroupIndex.Create(Series.Create([| "A"; "B" |], name = "site"), [| "A"; "B" |])
    let design = DesignMatrixBuilder(2).Intercept().Build()
    let offset = Offset.Fixed([| 0.2; -0.4 |])
    let response = Response.Binomial([| 1; 3 |], [| 20; 5 |])
    let spec = RegressionSpec(design, response, Link.Logit, offset).WithVarying(groups, design)
    let model = Model()
    let beta = model.Coefficients("beta", design.Schema, Normal(0., 1.))
    let u = model.GroupEffects("site", spec.Varying[0], GaussianGroupPrior.Diagonal(HalfNormal(0.5)))
    let delta = Expr.Constant([| 0.1; -0.25 |])
    model.Deterministic("baseEta", spec.LinearPredictor(beta, [| u |])) |> ignore
    model.Deterministic("eta", spec.LinearPredictor(beta, delta, [| u |])) |> ignore

    let rows = design.Schema.Transform(2)
    let mapped = u.ForRows(rows, groups.Map(ReadOnlySpan<string>([| "B"; "A" |])))
    let fresh = Offset.Fixed([| 0.4; -0.8 |])
    let next = spec.LinearPredictor(rows, beta, fresh, delta, [| mapped |])
    model.Deterministic("next", spec.InverseLink(next)) |> ignore
    model.Deterministic("direct", spec.PredictMean(rows, beta, fresh, delta, [| mapped |])) |> ignore
    let draws = model.SamplePrior(16, 42UL)

    for d in 0 .. draws.Draws - 1 do
        let draw = draws.GetDraw(0, d)
        let level i = draw["beta"] + draw["site.intercept.scale"] * draw["site.intercept.z", i]
        let logistic x = 1. / (1. + exp -x)
        Assert.Equal(level 0 + 0.2, draw["baseEta", 0], 1e-12)
        Assert.Equal(level 0 + 0.2 + 0.1, draw["eta", 0], 1e-12)
        Assert.Equal(level 1 - 0.4 - 0.25, draw["eta", 1], 1e-12)
        Assert.Equal(logistic (level 1 + 0.4 + 0.1), draw["next", 0], 1e-12)
        Assert.Equal(logistic (level 0 - 0.8 - 0.25), draw["next", 1], 1e-12)
        for i in 0..1 do
            Assert.Equal(draw["direct", i], draw["next", i], 1e-12)

    Assert.Throws<ArgumentException>(
        "varying",
        (fun () -> spec.LinearPredictor(rows, beta, fresh, delta, [| u |]) |> ignore)
    )
    |> ignore

[<Fact>]
let ``A recorded probability takes group effects and your own deviations`` () =
    let spec = counts.On(line + Varying(line, school, Covariance.Diagonal))
    let model = Model()
    let beta = model.Coefficients("beta", spec.Design.Schema, Normal(0., 1.))
    let shift = model.Parameter("shift", Normal(0., 1.))
    let u = model.GroupEffects("school", spec.Varying[0], GaussianGroupPrior.Diagonal(scales))
    model.Observe("y", spec, beta, additionalPredictor = shift, varying = [| u |])
    model.Deterministic("short", spec.PredictMean(beta, shift, [| u |])) |> ignore

    let rows =
        spec.PredictMean(
            spec.Design,
            beta,
            ?offset = Option.ofObj spec.Offset,
            additionalPredictor = shift,
            varying = [ u ]
        )
    model.Deterministic("rows", rows) |> ignore

    let draws = model.SamplePrior(10, 3UL)
    let expected = model.PredictExpectedResponse(draws)["y"]
    let trials = (spec.Response :?> BinomialResponse).Trials

    for row in 0 .. spec.Design.RowCount - 1 do
        Assert.Equal<float>(draws["short"].Draws(row), draws["rows"].Draws(row))

        for expected, probability in Seq.zip (expected.Draws(row)) (draws["short"].Draws(row)) do
            Assert.Equal(expected, probability * float trials[row], 12)

[<Fact>]
let ``A prior refuses an input with the same names in another order`` () =
    let site = Dimension("site", [| "Leeds"; "York"; "Hull" |])
    let reversed = Dimension("site", [| "Hull"; "York"; "Leeds" |])

    let keys =
        GroupIndex.Create(Series.Create([| "Hull"; "York"; "Leeds" |], name = "site"), [| "Hull"; "York"; "Leeds" |])

    let program change next =
        bayes {
            let! mu = parameterOn "mu" site (Normal(0., 1.))
            let! _ = next (HalfNormal(Functions.Exp(change mu)))
            return ()
        }

    let gather (values: Expr) = Functions.Gather(values, ReadOnlySpan [| 2; 1; 0 |])

    for next in [ parameterOn "spread" reversed; parameterBy "spread" keys ] do
        let error = Assert.Throws<ArgumentException>("prior", (fun () -> build (program id next) |> ignore))

        Assert.Contains("'scale'", error.Message, StringComparison.Ordinal)
        Assert.Equal(2, (build (program gather next)).Compile().Parameters.Count)

    Assert.Equal(2, (build (program id (parameterOn "spread" site))).Compile().Parameters.Count)

[<Fact>]
let ``Half-normal scales can be estimated and can use a named dimension`` () =
    let site = Dimension("site", 3)
    let program =
        bayes {
            let! outer = parameter "outer" (HalfNormal 1.)
            let innerScale = 2. * outer
            let! inner = parameter "inner" (HalfNormal innerScale)
            let! _ = parameterOn "spread" site (HalfNormal inner)
            return ()
        }
    let direct = Model()
    let outer = direct.Parameter("outer", HalfNormal(1.))
    let innerScale = 2. * outer
    let inner = direct.Parameter("inner", HalfNormal(innerScale))
    let _ = direct.Parameter("spread", HalfNormal(inner), site)
    let q = [| 0.2; -0.3; 0.5; -0.1; 0.7 |]
    let model = build program
    Assert.Equal<float * float array>(evaluate direct q, evaluate model q)

    let priorDraws = model.SamplePrior(50, 8UL)
    Assert.Same(site, priorDraws["spread"].Dimension)
    let expectedPrior = direct.SamplePrior(50, 8UL)
    Assert.Equal<float>(expectedPrior["spread"].Draws(2), priorDraws["spread"].Draws(2))
    let options = NutsOptions(8UL, Chains = 1, Warmup = 50, Draws = 20)
    let posterior = model.Sample(options)
    Assert.Same(site, posterior["spread"].Dimension)
    let expected = direct.Sample(options)
    Assert.Equal<float>(expected["spread"].Draws(2), posterior["spread"].Draws(2))

    let batch = priorDraws.BeginUpdate()
    let scale = batch.Retain("inner")
    let next = batch.Parameter("next", HalfNormal(scale), site)
    batch.Observe("y", Normal(next, Expr.FromDouble 1.), ReadOnlySpan<float>([| 1.; 2.; 3. |]))
    let updated = batch.Update()
    Assert.Same(site, updated["next"].Dimension)
    Assert.True(updated["next"].Draws(2) |> Array.forall (fun value -> value > 0.))

[<Fact>]
let ``Named dimensions and a standalone correlation matrix register in the current scope`` () =
    let part =
        bayes {
            let! z = parameterOn "z" (Dimension("feature", 2)) prior
            let! omega = correlationMatrix "omega" 2 (CorrelationPrior.Lkj(2.))
            do! observeValues "y" (Normal(z, Expr.FromDouble 1.)) [| 1.; 0. |]
            return omega
        }
    let program =
        bayes {
            let! omega = scope "joint" part
            let! _ = deterministic "rho" omega.Correlations
            return ()
        }
    let model = build program
    Assert.Equal("joint.z", model.Compile().Parameters[0].Name)
    let density, gradient = evaluate model [| 0.; 1.; 0. |]

    // Two standard normal priors, two likelihood terms one deviation away, and an LKJ(2) prior at a correlation of 0.
    // The last has the density 3/4 there, and the coordinate changes the correlation at the rate 1/2.
    Assert.Equal(-1.5 - 2. * log (2. * Math.PI) + log 0.375, density, 12)
    Assert.Equal<float>([| 1.; -2.; 0. |], gradient)

[<Fact>]
let ``The graph rejects foreign symbols and duplicate or malformed paths`` () =
    let foreign = Model().Parameter("x", prior)
    let invalid =
        bayes {
            let! _ = deterministic "other" foreign
            return ()
        }
    Assert.Throws<ArgumentException>(fun () -> build invalid |> ignore) |> ignore
    Assert.Throws<ArgumentException>(fun () -> build (scope "bad.path" (bayes { return () })) |> ignore) |> ignore

[<Fact>]
let ``Fixed likelihoods honor the response family and coefficient schema`` () =
    let countSpec = counts.On(line)
    let gaussian = Gaussian(age).On(Intercept)
    let valid =
        bayes {
            let! b = coefficients "beta" countSpec.Design.Schema prior
            do! observe "y" countSpec b
            let! a = coefficients "a" gaussian.Design.Schema prior
            do! observeGaussian "x" gaussian a (Expr.FromDouble 1.)
            let intercept = designColumn gaussian.Design gaussian.Design.Schema.Columns[0]
            do! observeGaussianWithEffects "x2" gaussian a (Expr.FromDouble 2.) intercept
        }
    let density, _ = evaluate (build valid) [| 0.1; -0.1; 0.3 |]
    let normal mean sd (x: float) = -0.5 * ((x - mean) / sd) ** 2. - log sd - 0.5 * log (2. * Math.PI)
    let binomial k t =
        let choose = log (float (Seq.fold (fun c i -> c * (10 - i) / (i + 1)) 1 [ 0 .. k - 1 ]))
        choose + float k * t - 10. * log (1. + exp t)
    let ages = [| -1.; -1.; 0.; 1.; 1.; 0. |]
    let expected =
        Array.sumBy (normal 0. 1.) [| 0.1; -0.1; 0.3 |]
        + Array.sum (Array.map2 (fun k x -> binomial k (0.1 - 0.1 * x)) [| 3; 4; 5; 7; 8; 5 |] ages)
        + Array.sumBy (normal 0.3 1.) ages
        + Array.sumBy (normal 1.3 2.) ages
    Assert.Equal(expected, density, 11)
    let invalid =
        bayes {
            let! b = coefficients "beta" (counts.On(line)).Design.Schema prior
            do! observe "y" countSpec b
        }
    Assert.Throws<ArgumentException>(fun () -> build invalid |> ignore) |> ignore

[<Fact>]
let ``A scoped prediction draws one deviation per new school in the same graph`` () =
    let spec = counts.On(line + Varying(line, school, Covariance.Diagonal))
    let future = spec.SelectRows(ReadOnlySpan<int>([| 0; 0; 1 |]))
    let program =
        bayes {
            let! beta = coefficients "beta" spec.Design.Schema prior
            let! schoolLine = groupEffects "school" spec.Varying[0] (GaussianGroupPrior.Diagonal(scales))
            do! observeMixed "y" spec beta [| schoolLine |]
            let keys = [| "D"; "D"; "A" |]
            let mapped = schoolLine.ForPrediction(future.Varying[0].Design, ReadOnlySpan<string>(keys))
            let outcome =
                Func<ModelScope, unit>(fun context ->
                    context.OutcomeWithNewGroups(
                        "counts",
                        spec,
                        future.Design,
                        beta,
                        ReadOnlySpan<PredictiveGroup>([| mapped |]),
                        trials = ReadOnlySpan<int>([| 10; 10; 10 |])
                    ))
            do! scope "future" (Step.ofFunc outcome)
        }
    let model = build program
    let draws = model.SamplePrior(20, 12UL)
    let means = model.PredictExpectedResponseWithNewGroups(draws, 42UL)
    Assert.Equal<float>(means["future.counts"].Draws(0), means["future.counts"].Draws(1))
    Assert.Equal<float>(means["y"].Draws(1), means["future.counts"].Draws(2))
    let keys = [| "d1"; "d2"; "a" |]
    let groups = PredictionGroups(ReadOnlySpan keys, ReadOnlySpan [| "D"; "D"; "A" |])
    let target = ObservationTarget("future.counts", ReadOnlySpan keys, "successes", "one new school")
    let data = [| 4.; 5.; 8. |]
    let full =
        PredictiveCheck.FromSimulations(
            target,
            ReadOnlySpan data,
            model.Simulate(draws, 42UL),
            ReadOnlySpan keys,
            groups
        )
    let reduced =
        model.CheckSuppliedStatistics(draws, target, ReadOnlySpan data, ReadOnlySpan keys, 42UL, total, groups, total)
    Assert.True(reduced.Check.UsesNewGroups)
    sameStatistic (full.Statistic total) reduced.Pooled
    let sums = full.ByGroup total
    for name in sums.Names do
        sameStatistic sums[name] reduced.Grouped[name]
    sameStatistic
        (sums.Contrast("D", "A", fun d a -> d / 2. - a))
        (reduced.Grouped.Contrast("D", "A", fun d a -> d / 2. - a))

[<Fact>]
let ``Mean and concentration give the same beta prior and counts as two shapes`` () =
    let counts = Response.Binomial(ReadOnlySpan<int>([| 1; 9 |]), 10)
    let actual =
        bayes {
            let! rate = parameter "rate" (Beta.FromMeanAndConcentration(0.25, 8.))
            do! observeSuccesses "hits" (BetaBinomial.FromMeanAndConcentration(rate, 8.)) counts
        }
        |> build
    let expected = Model()
    let rate = expected.Parameter("rate", Beta(2., 6.))
    let alpha, beta = rate * 8., (1. - rate) * 8.
    expected.Observe("hits", BetaBinomial(alpha, beta), counts)
    let density, gradient = evaluate actual [| 0. |]
    let reference, slopes = evaluate expected [| 0. |]
    Assert.Equal(reference, density)
    Assert.Equal<float>(slopes, gradient)
    let prior = actual.SamplePrior(20, 7UL)
    let corePrior = expected.SamplePrior(20, 7UL)
    Assert.Equal<float>(corePrior["rate"].Draws(), prior["rate"].Draws())

[<Fact>]
let ``Log-normal, beta and beta-binomial steps match the core for a fit and an update`` () =
    let groups = Dimension("clinic", 2)
    let hits = Response.Binomial(ReadOnlySpan<int>([| 3; 8 |]), 10)
    let program =
        bayes {
            let! size = parameter "size" (LogNormal(1., 0.5))
            let! spread = parameter "spread" (LogNormal(Expr.FromDouble 0., size))
            let! widths = parameterOn "widths" groups (LogNormal(Expr.FromDouble 0., spread))
            let! rate = parameter "rate" (Beta(2., 3.))
            let! share = parameter "share" (Beta(size, spread))
            let! shares = parameterOn "shares" groups (Beta(widths, Expr.FromDouble 2.))
            let alpha, beta = rate * size, share * shares
            do! observeSuccesses "hits" (BetaBinomial(alpha, beta)) hits
        }
    let actual = build program
    let expected = Model()
    let size = expected.Parameter("size", LogNormal(1., 0.5))
    let spread = expected.Parameter("spread", LogNormal(0., size))
    let widths = expected.Parameter("widths", LogNormal(0., spread), groups)
    let rate = expected.Parameter("rate", Beta(2., 3.))
    let share = expected.Parameter("share", Beta(size, spread))
    let shares = expected.Parameter("shares", Beta(widths, 2.), groups)
    let alpha, beta = rate * size, share * shares
    expected.Observe("hits", BetaBinomial(alpha, beta), hits)
    let point = [| 0.4; -0.2; 0.3; 0.9; -1.1; 0.6; 0.2; -0.7 |]
    let density, gradient = evaluate actual point
    let coreDensity, coreGradient = evaluate expected point
    Assert.Equal(coreDensity, density)
    Assert.Equal<float>(coreGradient, gradient)
    let corePrior = expected.SamplePrior(20, 7UL)
    let prior = actual.SamplePrior(20, 7UL)
    Assert.Equal<float>(corePrior["shares"].Draws(1), prior["shares"].Draws(1))

    let fit = actual.Sample(NutsOptions(11UL, Chains = 2, Warmup = 200, Draws = 100))
    let likelihood = actual.LogLikelihood(fit, "hits")
    Assert.Equal("BetaBinomial", likelihood.Distribution)
    Assert.Equal(LikelihoodKind.Probability, likelihood.Kind)
    Assert.True(Double.IsFinite(likelihood.Loo().Elpd))

    let batch = fit.BeginUpdate()
    let scale = batch.Parameter("scale", LogNormal(0., batch.Retain "spread"))
    let chance = batch.Parameter("chance", Beta(batch.Retain "size", scale))
    let alpha = chance * scale
    batch.Observe("more", BetaBinomial(alpha, scale), Response.Binomial(ReadOnlySpan<int>([| 4 |]), 10))
    let updated = batch.Update()
    Assert.All(updated["chance"].Draws(), (fun p -> Assert.InRange(p, 0., 1.)))
    Assert.True(Double.IsFinite(updated["scale"].Summary().Mean))

[<Fact>]
let ``The word counts share one vector of proportions`` () =
    let mode = Dimension("mode", [| "sign"; "speech"; "both" |])
    let counts = Response.Multinomial(ReadOnlySpan<int array>([| [| 10; 20; 30 |] |]))
    let model =
        bayes {
            let prior = dirichlet (Array.map Expr.FromDouble [| 2.; 3.; 4. |])
            let! p = proportions "p" mode prior
            do! observeMultinomial "words" (Multinomial p) counts
            do! outcomeMultinomial "next" (Multinomial p) [| 20 |]
        }
        |> build
    let fit = model.Sample(NutsOptions(1690UL, Chains = 1, Warmup = 100, Draws = 100))
    let expected = model.PredictExpectedResponse(fit)["next"]
    Assert.Equal(2, model.Compile().CoordinateCount)
    Assert.Equal("p[sign]", fit.Summary().[0].Name)
    Assert.Equal<float>(fit["p"].Draws(0) |> Array.map ((*) 20.), expected.Draws(0))

[<Fact>]
let ``Rows for the same child share proportions`` () =
    let groups = GroupIndex.Create(Series.Create([| "B"; "A"; "B" |], name = "child"), [| "A"; "B"; "C" |])
    let mode = Dimension("mode", [| "sign"; "speech"; "both" |])
    let rows = [| [| 1; 0; 2 |]; [| 2; 2; 1 |]; [| 3; 1; 0 |] |]
    let counts = Response.Multinomial(ReadOnlySpan<int array>(rows))
    let model =
        bayes {
            let prior = dirichlet (Array.map Expr.FromDouble [| 2.; 3.; 4. |])
            let! p = proportionsBy "p" groups mode prior
            do! observeMultinomial "words" (Multinomial(p, groups)) counts
            let future = groups.Map(ReadOnlySpan<string>([| "C"; "B" |]))
            do! outcomeMultinomial "next" (Multinomial(p, future)) [| 0; 5 |]
        }
        |> build
    let draws = model.SamplePrior(10, 42UL)
    let expected = model.PredictExpectedResponse(draws)["next"]
    Assert.Equal(6, model.Compile().CoordinateCount)
    Assert.Equal<float>(draws["p"].Draws(3) |> Array.map ((*) 5.), expected.Draws(3))

[<Fact>]
let ``Saved proportions refuse categories with other keys`` () =
    let children = GroupIndex.Create(Series.Create([| "A"; "B" |], name = "child"), [| "A"; "B" |])
    let counts = Response.Multinomial(ReadOnlySpan<int array>([| [| 1; 2 |]; [| 3; 1 |] |]))
    let program categories =
        bayes {
            let prior = dirichlet (Array.map Expr.FromDouble [| 2.; 3. |])
            let! p = proportionsBy "p" children (Dimension.ForGroups categories) prior
            do! observeMultinomial "counts" (Multinomial(p, children)) counts
        }
        |> build
    let numbers = program (GroupIndex.Create(Series.Create([| 1; 2 |], name = "mode"), [| 1; 2 |]))
    let texts = program (GroupIndex.Create(Series.Create([| "1"; "2" |], name = "mode"), [| "1"; "2" |]))
    use stream = new MemoryStream()
    numbers.SamplePrior(10, 42UL).Save stream
    stream.Position <- 0L
    let loaded = ParameterDraws.Load<PriorDraws> stream
    let same = numbers.PredictExpectedResponse(loaded)
    Assert.Equal(10, same.Draws)
    Assert.Throws<ArgumentException>(fun () -> texts.PredictExpectedResponse(loaded) |> ignore) |> ignore

[<Fact>]
let ``A table refuses cells that group keys name but accepts their names`` () =
    let children = GroupIndex.Create(Series.Create([| 7; 8 |], name = "child"), [| 7; 8 |])
    let side = Dimension.ForGroups children
    let inner = bayes { let! _ = zeroSumTable "p" side side 1. in return () } |> build
    let cells = nonNull (inner.SamplePrior(5, 1UL).["p"].Dimension)
    let names = Dimension(cells.Name, nonNull cells.ElementNames)
    let prior = dirichlet (Array.replicate 4 (Expr.FromDouble 1.))

    let check name (declare: Dimension -> Model) =
        let error = Assert.Throws<ArgumentException>(fun () -> declare cells |> ignore)
        Assert.Equal(name, error.ParamName)
        declare names |> ignore

    check "dimension" (fun cells -> bayes { let! _ = proportionsBy "q" children cells prior in return () } |> build)
    check "rows" (fun cells -> bayes { let! _ = zeroSumTable "q" cells side 1. in return () } |> build)

    check "columns" (fun cells ->
        bayes { let! _ = zeroSumTableWith "q" side cells 1. ZeroSumCoordinates.EffectScale in return () } |> build)

[<Fact>]
let ``Category counts keep rows together for fitting and prediction`` () =
    let rows = [| [| 3; 4; 3 |]; [| 0; 0; 0 |] |]
    let counts = Response.Multinomial(ReadOnlySpan<int array>(rows))
    let program =
        bayes {
            let! size = parameter "size" (LogNormal(1., 0.5))
            let law = dirichletMultinomial [| 0.3 * size; 0.4 * size; 0.3 * size |]
            do! observeCategories "words" law counts
            do! outcomeCategories "next" law [| 0; 20 |]
        }
    let model = build program
    let expected = Model()
    let size = expected.Parameter("size", LogNormal(1., 0.5))
    let shapes = [| 0.3 * size; 0.4 * size; 0.3 * size |] |> Array.map DistributionInput.FromExpr
    expected.Observe("words", DirichletMultinomial(shapes), counts)
    let density, gradient = evaluate model [| 0.4 |]
    let coreDensity, coreGradient = evaluate expected [| 0.4 |]
    Assert.Equal(coreDensity, density)
    Assert.Equal<float>(coreGradient, gradient)
    let draws = model.SamplePrior(10, 42UL)
    let future = model.PredictExpectedResponse(draws)["next"]
    Assert.All(future.Draws(1), fun x -> Assert.Equal(0., x))
    Assert.All(future.Draws(4), fun x -> Assert.Equal(8., x, 1e-13))

[<Fact>]
let ``A row without trials adds nothing to a density or a gradient`` () =
    let density (hits: int[]) (trials: int[]) =
        let counts = Response.Binomial(ReadOnlySpan<int> hits, ReadOnlySpan<int> trials)
        let program =
            bayes {
                let! rate = parameter "rate" (Beta(2., 3.))
                let! size = parameter "size" (LogNormal(1., 0.5))
                do! observeSuccesses "same" (new Binomial(rate)) counts
                let alpha = rate * size
                do! observeSuccesses "varied" (BetaBinomial(alpha, size)) counts
            }
        evaluate (build program) [| 0.4; -0.2 |]
    let all, gradient = density [| 0; 3; 0 |] [| 0; 7; 0 |]
    let some, expected = density [| 3 |] [| 7 |]
    Assert.Equal(some, all, 1e-13)
    Assert.Equal(expected[0], gradient[0], 1e-13)
    Assert.Equal(expected[1], gradient[1], 1e-13)

[<Fact>]
let ``Binomial counts take a logit or a probability in a fit and an update`` () =
    let hits = Response.Binomial(ReadOnlySpan<int>([| 3; 8 |]), 10)
    let program =
        bayes {
            let! prevalence = parameter "prevalence" (Beta(2., 3.))
            let! sensitivity = parameter "sensitivity" (Beta(8., 2.))
            let! shift = parameter "shift" prior
            let logit = Functions.Log prevalence - Functions.Log(Expr.FromDouble 1. - prevalence)
            let positive = prevalence * sensitivity
            do! observeSuccesses "tests" (new Binomial(positive)) hits
            do! observeSuccesses "cases" (new Binomial(Functions.Logistic(logit + shift))) hits
        }
    let actual = build program
    let expected = Model()
    let prevalence = expected.Parameter("prevalence", Beta(2., 3.))
    let sensitivity = expected.Parameter("sensitivity", Beta(8., 2.))
    let shift = expected.Parameter("shift", prior)
    let logit = Functions.Log prevalence - Functions.Log(Expr.FromDouble 1. - prevalence)
    let positive = prevalence * sensitivity
    expected.Observe("tests", new Binomial(positive), hits)
    expected.Observe("cases", new Binomial(Functions.Logistic(logit + shift)), hits)
    let point = [| 0.4; -0.2; 0.3 |]
    let density, gradient = evaluate actual point
    let coreDensity, coreGradient = evaluate expected point
    Assert.Equal(coreDensity, density)
    Assert.Equal<float>(coreGradient, gradient)

    let fit = actual.Sample(NutsOptions(11UL, Chains = 2, Warmup = 200, Draws = 100))
    let likelihood = actual.LogLikelihood(fit, "tests")
    Assert.Equal("Binomial", likelihood.Distribution)
    Assert.True(Double.IsFinite(likelihood.Loo().Elpd))
    Assert.All(actual.Simulate(fit, 12UL).["tests"].Draws(1), (fun k -> Assert.InRange(k, 0., 10.)))

    let batch = fit.BeginUpdate()
    let chance = batch.Retain "prevalence"
    let more = Response.Binomial(ReadOnlySpan<int>([| 4 |]), 10)
    let positive = chance * batch.Retain "sensitivity"
    batch.Observe("more", new Binomial(positive), more)
    batch.Outcome("next", new Binomial(chance), ReadOnlySpan<int>([| 20 |]))
    let updated = batch.Update()
    Assert.True(Double.IsFinite(updated["prevalence"].Summary().Mean))
    let means = batch.PredictExpectedResponse(updated).["next"].Draws()
    Assert.Equal(20. * updated["prevalence"].Draws()[3], means[3], 12)

[<Fact>]
let ``A program can choose between two distributions of successes`` () =
    let hits = Response.Binomial(ReadOnlySpan<int>([| 3; 8 |]), 10)
    let choose varies (rate: Expr) : SuccessDistribution =
        if varies then
            let alpha, beta = rate * 4., (1. - rate) * 4.
            BetaBinomial(alpha, beta)
        else
            new Binomial(rate)
    let densities =
        [
            for varies in [ true; false ] do
                let actual =
                    bayes {
                        let! rate = parameter "rate" (Beta(2., 3.))
                        do! observeSuccesses "hits" (choose varies rate) hits
                    }
                    |> build
                let expected = Model()
                let rate = expected.Parameter("rate", Beta(2., 3.))
                expected.Observe("hits", choose varies rate, hits)
                let point = [| 0.4 |]
                Assert.Equal<float * float array>(evaluate expected point, evaluate actual point)
                fst (evaluate actual point)
        ]
    Assert.NotEqual(densities[0], densities[1])

[<Fact>]
let ``An exponential rate can be a number or an expression`` () =
    for law in [ Exponential(rate = 2.); Exponential(Expr.Constant 2.) ] do
        let model = Model()
        model.Parameter("x", law) |> ignore
        let u = 0.3
        let density, gradient = evaluate model [| u |]
        Assert.Equal(log 2. - 2. * exp u + u, density, 12)
        Assert.Equal(1. - 2. * exp u, gradient[0], 12)

[<Fact>]
let ``Gamma and Student priors and overdispersed counts work in a fit and an update`` () =
    let events = Response.Poisson(ReadOnlySpan<int>([| 3; 0; 4 |]))
    let model =
        build (
            bayes {
                let! rate = parameter "rate" (Exponential 2.)
                let! mean = parameter "mean" (Gamma(2., rate))
                let! scale = parameter "scale" (HalfStudentT(4., 1.))
                let! center = parameter "center" (StudentT(5., 0., scale))
                do! observeValues "wait" (Exponential rate) [| 1.2 |]
                do! observeValues "time" (Gamma(3., rate)) [| 2. |]
                do! observeValues "size" (HalfStudentT(3., scale)) [| 0.; 0.5 |]
                do! observeValues "y" (StudentT(5., center, scale)) [| -1.; 2. |]
                do! observeCounts "events" (NegativeBinomial(mean, 2.)) events
            }
        )
    let fit = model.Sample(NutsOptions(11UL, Chains = 1, Warmup = 100, Draws = 50))
    let batch = fit.BeginUpdate()
    let rate = batch.Retain "rate"
    let scale = batch.Retain "scale"
    batch.Observe("wait", Exponential rate, [| 0.4 |])
    batch.Observe("time", Gamma(2., rate), [| 1. |])
    batch.Observe("size", HalfStudentT(4., scale), [| 0.6 |])
    batch.Observe("y", StudentT(5., batch.Retain "center", scale), [| 0.3 |])
    batch.Observe("events", NegativeBinomial(batch.Retain "mean", 2.), events)
    let updated = batch.Update()
    let means = batch.PredictExpectedResponse updated
    Assert.Equal(1. / updated["rate"].Draws()[0], means["wait"].Draws()[0], 12)
    Assert.Equal<float>(fit["mean"].Draws(), means["events"].Draws 0)

[<Fact>]
let ``Poisson counts take a rate or its logarithm in a fit and an update`` () =
    let events = Response.Poisson(ReadOnlySpan<int>([| 3; 0 |]))
    let hours = ReadOnlyMemory<float>([| 1.; 2.5 |])
    let program =
        bayes {
            let! background = parameter "background" (HalfNormal 2.)
            let! slope = parameter "slope" prior
            let x = Expr.Constant hours.Span
            let rate = background + Functions.Exp slope * x
            do! observeCounts "sources" (new Poisson(rate)) events
            do! observeCounts "visits" (new Poisson(Functions.Exp(slope * x))) events
        }
    let actual = build program
    let expected = Model()
    let background = expected.Parameter("background", HalfNormal 2.)
    let slope = expected.Parameter("slope", prior)
    let x = Expr.Constant hours.Span
    let rate = background + Functions.Exp slope * x
    expected.Observe("sources", new Poisson(rate), events)
    expected.Observe("visits", new Poisson(Functions.Exp(slope * x)), events)
    let point = [| 0.4; -0.2 |]
    let density, gradient = evaluate actual point
    let coreDensity, coreGradient = evaluate expected point
    Assert.Equal(coreDensity, density)
    Assert.Equal<float>(coreGradient, gradient)

    let fit = actual.Sample(NutsOptions(11UL, Chains = 2, Warmup = 200, Draws = 100))
    let likelihood = actual.LogLikelihood(fit, "sources")
    Assert.Equal("Poisson", likelihood.Distribution)
    Assert.True(Double.IsFinite(likelihood.Loo().Elpd))
    Assert.All(actual.Simulate(fit, 12UL).["sources"].Draws(1), (fun k -> Assert.True(k >= 0. && k = floor k)))

    let batch = fit.BeginUpdate()
    let rate = batch.Retain "background"
    batch.Observe("more", new Poisson(rate), Response.Poisson(ReadOnlySpan<int>([| 4 |])))
    let nextRate = rate * 2.
    batch.Outcome("next", new Poisson(nextRate), 1)
    let updated = batch.Update()
    Assert.True(Double.IsFinite(updated["background"].Summary().Mean))
    let means = batch.PredictExpectedResponse(updated).["next"].Draws()
    Assert.Equal(2. * updated["background"].Draws()[3], means[3], 12)

[<Fact>]
let ``Recovery and enrollment use different observation rules`` () =
    let recovery = [| ValueRange.Exactly 1.3; ValueRange.Above 2.; ValueRange(0.5, 1.) |]
    let study =
        bayes {
            let! rate = parameter "rate" (Gamma(2., 1.))
            do! observeValueRanges "recovery" (Exponential rate) recovery
            do! observeValues "enrolled" (Truncated(Exponential rate, lower = 1.)) [| 1.2; 1.7; 3.1 |]
        }
        |> build

    let priorDraws = study.SamplePrior(100, 41UL)
    let simulated = study.Simulate(priorDraws, 42UL)
    let fit = study.Sample(NutsOptions(43UL, Chains = 2, Warmup = 100, Draws = 200))
    let scores = study.LogLikelihood(fit, "recovery").Loo()
    Assert.Equal(3, scores.Pointwise.Count)
    Assert.True(simulated["recovery"].Draws(1) |> Seq.exists (recovery[1].Contains >> not))
    Assert.True(simulated["enrolled"].Draws(0) |> Seq.forall (fun time -> time >= 1.))
    let batch = priorDraws.BeginUpdate()
    let scale = Functions.Exp(batch.Retain "rate")
    let life = weibull 2. scale
    batch.Observe("life", life, ReadOnlySpan<ValueRange>(recovery))
    Assert.True(Double.IsFinite(batch.Update().["rate"].Summary().Mean))

[<Fact>]
let ``Exact and hidden counts can share a response in a fit and an update`` () =
    let hidden = CountRange(1, 2)
    let counts = [| CountRange 0; hidden |]
    let observe = observeCountRanges "events" (new Poisson(2.)) counts
    counts[1] <- CountRange 0
    let model =
        bayes {
            let! _ = parameter "x" prior
            do! observe
        }
        |> build
    let density, _ = evaluate model [| 0. |]
    // At rate two, one and two events each have probability 2 exp(-2).
    Assert.Equal(log 4. - 4. - 0.5 * log (2. * Math.PI), density, 1e-13)
    let draws = model.SamplePrior(128, 12UL)
    let values = model.Simulate(draws, 13UL).["events"].Draws(1)
    Assert.True(values |> Seq.exists hidden.Contains)
    Assert.True(values |> Seq.exists (hidden.Contains >> not))
    let batch = draws.BeginUpdate()
    let rate = Functions.Exp(batch.Retain "x")
    batch.Observe("more", new Poisson(rate), ReadOnlySpan<CountRange>([| hidden |]))
    Assert.True(Double.IsFinite(batch.Update().["x"].Summary().Mean))

[<Fact>]
let ``A negative binomial likelihood sums the masses of the hidden counts`` () =
    let model =
        bayes {
            let! x = parameter "x" prior
            let counts = [| CountRange 0; CountRange(1, 2) |]
            do! observeCountRanges "events" (NegativeBinomial(Functions.Exp x, 1.)) counts
        }
        |> build
    let density, gradient = evaluate model [| 0. |]
    // With unit mean and precision, P(0) = 1/2 and P(1 or 2) = 3/8.
    Assert.Equal(log (3. / 16.) - 0.5 * log (2. * Math.PI), density, 1e-13)
    Assert.Equal(-1. / 3., gradient[0], 1e-13)

[<Fact>]
let ``A prior can be an argument, a piped value or a choice between two kinds`` () =
    let site = Dimension("site", 2)
    let declare wide =
        let spread: RealDistribution = if wide then HalfNormal 5. else LogNormal(0., 1.)
        bayes {
            let! _ = parameter "spread" spread
            let! _ = Beta(2., 8.) |> parameterOn "share" site
            return ()
        }
    for wide in [ true; false ] do
        let expected = Model()
        let spread: RealDistribution = if wide then HalfNormal 5. else LogNormal(0., 1.)
        expected.Parameter("spread", spread) |> ignore
        expected.Parameter("share", Beta(2., 8.), site) |> ignore
        let q = [| 0.4; -0.7; 1.1 |]
        Assert.Equal<float * float array>(evaluate expected q, evaluate (build (declare wide)) q)

[<Fact>]
let ``A reloaded fit keeps the step size and the scales that warm-up learned`` () =
    let compiled =
        bayes {
            let! _ = parameter "narrow" (Normal(0., 1.))
            let! _ = parameter "wide" (Normal(0., 100.))
            return ()
        }
        |> build
        |> _.Compile()

    let fit = compiled.Sample(NutsOptions(42UL, Chains = 2, Draws = 20))
    use stream = new MemoryStream()
    fit.Save stream
    stream.Position <- 0L
    let loaded = ParameterDraws.Load<Posterior> stream

    for chain in 0..1 do
        let first, second = nonNull (fit.Warmup chain), nonNull (loaded.Warmup chain)
        Assert.Equal(struct (first.StepSize, first.Divergences), struct (second.StepSize, second.Divergences))
        Assert.Equal<float>(first.InverseMass, second.InverseMass)

        for parameter in compiled.Parameters do
            let expected = if parameter.Name = "wide" then 100. else 1.
            Assert.InRange(sqrt second.InverseMass[parameter.Offset] / expected, 0.7, 1.4)

[<Fact>]
let ``Saved draws of any kind load without a type argument`` () =
    let model = Model()
    model.Parameter("mu", prior) |> ignore
    use stream = new MemoryStream()
    model.SamplePrior(4, 1UL).Save stream

    let start () =
        stream.Position <- 0L
        stream

    // No annotation here gives the compiler a type to infer, so these are the types that the overloads declare.
    let declared (_: 'T) = typeof<'T>
    let loaded = ParameterDraws.Load(start ())
    let piped = start () |> ParameterDraws.Load
    let limited = ParameterDraws.Load(start (), limits = SavedFileLimits.Default)
    let derived = Posterior.Load(start ())

    for draws in [ loaded; piped; limited; derived ] do
        Assert.IsType<PriorDraws> draws |> ignore

    Assert.All(
        [ declared loaded; declared piped; declared limited; declared derived ],
        fun t -> Assert.Equal(typeof<ParameterDraws>, t)
    )

    // A type argument still chooses the other overload, also through a derived type and as a function value.
    let load = ParameterDraws.Load<PriorDraws>
    Assert.Equal(typeof<PriorDraws>, declared (load (start ())))
    Assert.Equal(typeof<PriorDraws>, declared (Posterior.Load<PriorDraws>(start ())))
    Assert.Throws<FormatException>(fun () -> ParameterDraws.Load<Posterior>(start ()) |> ignore) |> ignore

[<Fact>]
let ``A uniform scale keeps its bounds through fitting, prediction, reload and update`` () =
    let model =
        bayes {
            let! sigma = parameter "sigma" (Uniform(0., 50.))
            do! observeValues "height" (Normal(160., sigma)) [| 151.; 165. |]
            do! observeValues "offset" (Uniform(-2., 4.)) [| -2.; 4. |]
        }
        |> build
    let prior = model.SamplePrior(100, 23UL)
    Assert.All(prior["sigma"].Draws(), (fun x -> Assert.InRange(x, 0., 50.)))
    let fit = model.Sample(NutsOptions(24UL, Chains = 1, Warmup = 100, Draws = 50))
    use stream = new MemoryStream()
    fit.Save stream
    stream.Position <- 0L
    let loaded = ParameterDraws.Load<Posterior> stream
    Assert.Equal<float>(fit["sigma"].Draws(), loaded["sigma"].Draws())
    Assert.All(model.PredictExpectedResponse(loaded).["offset"].Draws 0, (fun x -> Assert.Equal(1., x)))
    Assert.Equal<float>(model.Simulate(fit, 25UL).["height"].Draws 0, model.Simulate(loaded, 25UL).["height"].Draws 0)

    let batch = loaded.BeginUpdate()
    let sigma = batch.Retain "sigma"
    batch.Observe("more", Normal(160., sigma), ReadOnlySpan<float>([| 155. |]))
    batch.Outcome("next", Uniform(10., 50.), 1)
    let updated = batch.Update()
    Assert.Equal<float>(loaded["sigma"].Draws(), updated["sigma"].Draws())
    Assert.All(batch.PredictExpectedResponse(updated).["next"].Draws(), (fun x -> Assert.Equal(30., x)))
    Assert.All(batch.Simulate(updated, 26UL).["next"].Draws(), (fun x -> Assert.InRange(x, 10., 50.)))

[<Fact>]
let ``Any continuous distribution describes data, outcomes and scores in a fit and an update`` () =
    let shares = [| 0.2; 0.35; 0.1; 0.6 |]
    let program =
        bayes {
            let! size = parameter "size" (LogNormal(1., 0.5))
            do! observeValues "shares" (Beta(size, Expr.FromDouble 4.)) shares
            do! observeNumeric "costs" (LogNormal(size, Expr.FromDouble 1.)) [| 3; 12; 40 |]
            do! observeValues "errors" (HalfNormal size) [| 0.; 1.5 |]
        }
    let actual = build program
    let expected = Model()
    let size = expected.Parameter("size", LogNormal(1., 0.5))
    expected.Observe("shares", Beta(size, Expr.FromDouble 4.), ReadOnlySpan<float>(shares))
    expected.Observe("costs", LogNormal(size, Expr.FromDouble 1.), ReadOnlySpan<int>([| 3; 12; 40 |]))
    expected.Observe("errors", HalfNormal(size), ReadOnlySpan<float>([| 0.; 1.5 |]))
    Assert.Equal<float * float array>(evaluate expected [| 0.4 |], evaluate actual [| 0.4 |])

    let fit = actual.Sample(NutsOptions(11UL, Chains = 2, Warmup = 200, Draws = 100))
    for name, distribution in [ "shares", "Beta"; "costs", "LogNormal"; "errors", "HalfNormal" ] do
        let likelihood = actual.LogLikelihood(fit, name)
        Assert.Equal(distribution, likelihood.Distribution)
        Assert.Equal(LikelihoodKind.Density, likelihood.Kind)
        Assert.True(Double.IsFinite(likelihood.Loo().Elpd))
    Assert.All(actual.Simulate(fit, 12UL).["shares"].Draws(1), (fun x -> Assert.InRange(x, 0., 1.)))

    let batch = fit.BeginUpdate()
    let known = batch.Retain "size"
    batch.Observe("more", Beta(known, Expr.FromDouble 4.), ReadOnlySpan<float>([| 0.3 |]))
    batch.Outcome("next", HalfNormal(known), 2)
    let updated = batch.Update()
    Assert.All(batch.Simulate(updated, 13UL).["next"].Draws 0, (fun x -> Assert.True(x >= 0.)))
    let means = batch.PredictExpectedResponse(updated).["next"].Draws 0
    Assert.Equal(sqrt (2. / Math.PI) * updated["size"].Draws()[3], means[3], 12)

    let outside = observeValues "shares" (Beta(2., 2.)) [| 0.5; 1. |]
    Assert.Throws<ArgumentException>("observed", (fun () -> build outside |> ignore)) |> ignore

[<Fact>]
let ``sums of logarithms take terms whose exponentials round to zero`` () =
    let model = Model()
    let x = model.FreeParameter "x"
    let terms = x - Expr.Constant [| 800.; 801. |]
    model.AddLogDensity(Functions.LogSumExp terms + Functions.Sum(Functions.LogAddExp(terms, x - Expr.FromDouble 800.)))
    let gradient = Array.zeroCreate<float> 1
    let value = model.Compile().Evaluate(ReadOnlySpan [| 0. |], Span gradient)
    // The first total is that of 1 and 1/e. The pairs have the totals 1 + 1 and 1/e + 1.
    let expected = -2400. + 2. * log (1. + exp -1.) + log 2.
    Assert.Equal(expected, value, 11)
    Assert.Equal(3., gradient[0], 12)

[<Fact>]
let ``Running totals combine bounded values and log probabilities`` () =
    let model = Model()
    let x = model.FreeParameter "x"
    let tied = Functions.Max(x, 0.) + Functions.Min(x, 0.)
    let root = Functions.Sqrt(1. + Functions.Clip(x, -1., 1.))
    let terms = Functions.Concat(tied, root, Functions.Expm1 x, Functions.Softplus x, Functions.Log1mExp(x - log 2.))
    model.AddLogDensity(Functions.Sum(Functions.CumulativeSum terms))
    let value, gradient = evaluate model [| 0. |]
    // Each term appears in every total from its own position to the end.
    Assert.Equal(4. + log 2., value, 12)
    Assert.Equal(5. + 4. * 0.5 + 3. + 2. * 0.5 - 1., gradient[0], 12)

[<Fact>]
let ``Numbers and expressions mix without a conversion`` () =
    let model = Model()
    let x = model.Parameter("x", Normal(0., 1.))
    let number = Expr.FromDouble

    let pairs =
        [
            "sum", x + 2.5, x + number 2.5
            "sum of a number", 2.5 + x, number 2.5 + x
            "difference", x - 2.5, x - number 2.5
            "difference from a number", 2.5 - x, number 2.5 - x
            "product", x * 2.5, x * number 2.5
            "product of a number", 2.5 * x, number 2.5 * x
            "quotient", x / 2.5, x / number 2.5
            "quotient of a number", 2.5 / x, number 2.5 / x
        ]

    for name, short, long in pairs do
        model.Deterministic(name, short) |> ignore
        model.Deterministic(name + " converted", long) |> ignore

    let draws = model.SamplePrior(10, 3UL)

    for name, _, _ in pairs do
        Assert.Equal<float>(draws[name + " converted"].Draws(), draws[name].Draws())

[<Fact>]
let ``Coefficients take any continuous prior`` () =
    let spec = counts.On line
    let positive = LogNormal(0., 0.5)

    let program =
        bayes {
            let! beta = coefficients "beta" spec.Design.Schema positive
            do! observe "y" spec beta
        }

    let direct = Model()
    direct.Observe("y", spec, direct.Coefficients("beta", spec.Design.Schema, positive))
    let q = [| 0.25; -0.5 |]
    Assert.Equal<float * float array>(evaluate direct q, evaluate (build program) q)
    Assert.Equal(ParameterTransform.Log, direct.Compile().Parameters[0].Transform)
