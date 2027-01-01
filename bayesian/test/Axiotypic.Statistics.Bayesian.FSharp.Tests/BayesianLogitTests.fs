// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.BayesianLogitTests

open System.IO
open Axiotypic.Content
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.Sampling
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Plans
open Axiotypic.DataFrames
open Axiotypic.Statistics.Regression
open Xunit

let private effect = "B-A-at-12"

/// The plan of the two studies in docs/statistical-replication.md, with both methods.
let private plan =
    let age = Formula.Continuous<float>("age", Center.At 10.0)
    let group = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
    let at12 = Profile.Empty.With("age", 12.0)

    AnalysisPlan
        .Create("task-success-v1", Formula.Binomial("successes", "trials").On(Formula.Intercept + age * group))
        .WithUnit("age", "year")
        .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
        .WithEstimand(Estimand.LogOddsRatio(effect, at12.With("group", "B"), at12.With("group", "A")))
        .WithMethod(WaldLogit.Plan("wald", CountFitOptions(), 0.95, effect))
        .WithMethod(
            BayesianLogit.Plan(
                "nuts",
                CoefficientPrior.IndependentNormal(0.0, 1.0),
                NutsRecipe(Chains = 4, Warmup = 1000, Draws = 2000),
                0.95,
                effect
            )
        )

let private bindTo
    (plan: AnalysisPlan)
    (name: string)
    (request: RunRequest)
    (groups: string)
    (ages: float array)
    (successes: int array)
    trials
    =
    let rows =
        [|
            for group in groups do
                for age in ages -> string group, age
        |]

    let frame = DataFrame()
    frame.Add(Series.Create(Array.init rows.Length (fun row -> $"r{row}"), name = "cell"))
    frame.Add(Series.Create(Array.map snd rows, name = "age"))
    frame.Add(Series.Create(Array.map fst rows, name = "group"))
    frame.Add(Series.Create(successes, name = "successes"))
    frame.Add(Series.Create(Array.create rows.Length trials, name = "trials"))

    let grid = BinomialGrid.Create([| for group in groups -> string group |], ages, trials)

    // A replay has the grid of its record.
    let request =
        match request.ExpectedGrid with
        | null -> request.WithExpectedGrid grid
        | _ -> request

    plan.Bind(StudyData.FromFrame(name, "v1", frame).WithUnit("age", "year"), request)

let private bind = bindTo plan

let private bindOriginal (plan: AnalysisPlan) name =
    bindTo plan name (RunRequest.Original 4101UL) "ABC" [| 8.0; 10.0; 12.0 |] [| 2; 3; 4; 3; 5; 7; 4; 6; 8 |] 10

let private original () = bindOriginal plan "original"

/// Runs each method of the plan, saves the record and loads it again.
let private analyze (bound: BoundAnalysis) =
    let run = bound.StartRun()

    for m in bound.Plan.Methods do
        match m.Kind with
        | WaldLogit.Kind -> run.Record(WaldLogit.Run(bound, m.Id).Outcome)
        | BayesianLogit.Kind -> run.Record(BayesianLogit.Run(bound, m.Id).Outcome)
        | kind -> run.Record(MethodOutcome.Blocked(bound, m.Id, $"This program cannot run {kind}."))

    use stream = new MemoryStream()
    run.Finish().Save stream
    stream.Position <- 0L
    RunRecord.Load stream

[<Fact>]
let ``Each study gives a posterior mean from the settings of the plan`` () =
    let first = analyze (original ())

    let second =
        bind
            "replication"
            (RunRequest.Replicate(first, 9203UL, "Other schools"))
            "CBA"
            [| 10.0; 12.0; 14.0 |]
            [| 9; 13; 16; 11; 14; 17; 6; 9; 12 |]
            20
        |> analyze

    // An R program integrates over a grid to give these means. See ReferenceValues/replication.csv in the C# test project.
    for record, expected in [ first, 0.91689716280725619; second, 1.0189595322550054 ] do
        Assert.Equal(RunStatus.Succeeded, record.Status)
        let answer = record.Effect("nuts", effect)
        Assert.Equal(EstimateKind.PosteriorMean, answer.Kind)

        match answer.Details.TryGetNumber "estimateSimulationError" with
        | true, error ->
            Assert.InRange(error, 1e-5, 0.03)
            Assert.InRange(answer.Estimate, expected - 5.0 * error, expected + 5.0 * error)
        | _ -> failwith "the simulation error is missing"

[<Fact>]
let ``A study without a group runs one method and not the other`` () =
    let bound = bind "partial" (RunRequest.Original 1UL) "AB" [| 8.0; 10.0; 12.0 |] [| 2; 3; 4; 3; 5; 7 |] 10
    let record = analyze bound
    Assert.Equal(RunStatus.Partial, record.Status)
    Assert.False(record.MethodSucceeded "wald")
    Assert.True(record.MethodSucceeded "nuts")

[<Fact>]
let ``A reused seed blocks the sampler and leaves the other method`` () =
    let first = analyze (original ())

    let bound =
        bind
            "replication"
            (RunRequest.Replicate(first, 4101UL, "Other schools"))
            "CBA"
            [| 10.0; 12.0; 14.0 |]
            [| 9; 13; 16; 11; 14; 17; 6; 9; 12 |]
            20

    let result = BayesianLogit.Run(bound, "nuts")
    Assert.Null result.Sampling
    Assert.Null result.Posterior
    let record = analyze bound
    Assert.Equal(RunStatus.Partial, record.Status)
    Assert.True(record.MethodSucceeded "wald")
    Assert.StartsWith("StreamOverlap: ", result.Outcome.Reason)

[<Fact>]
[<Trait("Tier", "Slow")>]
let ``A replay takes only the sampling record of its own run`` () =
    let bound = original ()
    let result = BayesianLogit.Run(bound, "nuts")
    let run = bound.StartRun()
    run.Record result.Outcome
    let first = run.Finish()
    use file = new MemoryStream()
    (nonNull result.Sampling).Save file
    file.Position <- 0L
    let sampling = SamplingRecord.Load file

    let bindAgain () =
        bind "original" (RunRequest.Replay first) "ABC" [| 8.0; 10.0; 12.0 |] [| 2; 3; 4; 3; 5; 7; 4; 6; 8 |] 10

    let again = BayesianLogit.Replay(bindAgain (), first, "nuts", sampling)
    Assert.Equal(MethodStatus.Succeeded, again.Outcome.Status)
    let draws (result: BayesianLogitResult) = (nonNull result.Posterior).["estimands"].Draws()
    Assert.Equal<float>(draws result, draws again)

    // One more success in the first row gives another target with the same seed, settings and number of coefficients.
    let other =
        bind "original" (RunRequest.Original 4101UL) "ABC" [| 8.0; 10.0; 12.0 |] [| 3; 3; 4; 3; 5; 7; 4; 6; 8 |] 10

    let wrong = nonNull (BayesianLogit.Run(other, "nuts").Sampling)
    let refused = BayesianLogit.Replay(bindAgain (), first, "nuts", wrong)
    Assert.Equal(MethodStatus.Blocked, refused.Outcome.Status)
    Assert.StartsWith("The sampling record is that of another target.", refused.Outcome.Reason)
    Assert.Null refused.Posterior

[<Fact>]
let ``The change of a replication comes from its saved record and draws`` () =
    let fit (bound: BoundAnalysis) =
        let run = bound.StartRun()
        run.Record(WaldLogit.Run(bound, "wald").Outcome)
        let result = BayesianLogit.Run(bound, "nuts")
        run.Record result.Outcome
        use record = new MemoryStream()
        run.Finish().Save record
        record.Position <- 0L
        use draws = new MemoryStream()
        (nonNull result.Posterior).Save draws
        draws.Position <- 0L
        RunRecord.Load record, ParameterDraws.Load<Posterior> draws

    let first, a = fit (original ())

    let second, b =
        bind
            "replication"
            (RunRequest.Replicate(first, 9203UL, "Other schools"))
            "CBA"
            [| 10.0; 12.0; 14.0 |]
            [| 9; 13; 16; 11; 14; 17; 6; 9; 12 |]
            20
        |> fit

    let compare (draws: Posterior | null) = BayesianComparison.Independent(first, draws, second, b, "nuts", effect)

    let comparison = compare a

    // The R program gives this change too.
    match Option.ofObj comparison.Change with
    | None -> failwith $"{comparison}"
    | Some change ->
        match change.Details.TryGetNumber "estimateSimulationError" with
        | true, error ->
            Assert.InRange(error, 1e-5, 0.04)
            let expected = 0.10206236944775002
            Assert.InRange(change.Estimate, expected - 5.0 * error, expected + 5.0 * error)
        | _ -> failwith "the simulation error is missing"

    Assert.StartsWith($"Estimand '{effect}', method 'nuts'\n", string comparison)
    Assert.Contains("The probability that the change is above zero is 0.", $"%O{comparison}")
    Assert.Contains("Why the studies are independent: Other schools", MarkdownContentWriter.Render comparison)

    // A replay uses the streams of the record again, so its draws are those of the record.
    let replay, again =
        bind "original" (RunRequest.Replay first) "ABC" [| 8.0; 10.0; 12.0 |] [| 2; 3; 4; 3; 5; 7; 4; 6; 8 |] 10 |> fit

    Assert.Equal(ReplayResult.Match, ReplayComparison.Compare(first, replay).Result)
    Assert.Equal(comparison.ToString(), (compare again).ToString())

    // Null stands for a file that is not there.
    let missing = compare null
    Assert.Null missing.Change
    Assert.Equal(RunIssueCode.DrawsUnavailable, (Assert.Single missing.Issues).Code)
    Assert.NotNull missing.OriginalEffect
    Assert.DoesNotContain("probability", string missing)
    Assert.Contains("DrawsUnavailable", HtmlContentWriter.Render missing)

[<Fact>]
let ``Two models of one study are compared and those of two studies are not`` () =
    let age = Formula.Continuous<float>("age", Center.At 10.0)
    let group = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
    let recipe = NutsRecipe(Warmup = 100, Draws = 100, Checks = SamplingCheckOptions(2.0, 0, 0.0, 100, 100))

    let method = BayesianLogit.Plan("nuts", CoefficientPrior.IndependentNormal(0.0, 1.0), recipe, 0.95, effect)

    let score name terms =
        let plan =
            AnalysisPlan
                .Create("models", Formula.Binomial("successes", "trials").On terms)
                .WithUnit("age", "year")
                .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
                .WithEstimand(plan.Estimands[0])
                .WithMethod(method)

        BayesianLogit.Run(bindOriginal plan name, "nuts").LogLikelihood().Loo()

    let additive = Formula.Intercept + age + group
    let reference = score "original" additive
    let candidate = score "original" (Formula.Intercept + age * group)
    let comparison = ModelComparison.Compare(reference, candidate)
    Assert.Equal(candidate.Elpd - reference.Elpd, comparison.ElpdDifference, 1e-12)
    Assert.Equal<string>(
        [| for row in 0..8 -> $"r{row}" |],
        [| for pair in comparison.ByUnit() -> Assert.Single pair.RowKeys |]
    )

    // The other study has the same keys and the same counts.
    let error =
        Assert.Throws<System.ArgumentException>(fun () ->
            ModelComparison.Compare(reference, score "other" additive) |> ignore)

    Assert.Contains("different studies, 'original' and 'other'", error.Message)

[<Fact>]
let ``A plan says what its score leaves out and another attempt can change it`` () =
    let recipe = NutsRecipe(Warmup = 100, Draws = 100, Checks = SamplingCheckOptions(2.0, 0, 0.0, 100, 100))
    let prior = CoefficientPrior.IndependentNormal(0.0, 1.0)

    let planFor (heldOut: HeldOutUnit) =
        AnalysisPlan
            .Create("scores", plan.Formula)
            .WithUnit("age", "year")
            .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
            .WithEstimand(plan.Estimands[0])
            .WithMethod(BayesianLogit.PlanWithScore("nuts", prior, recipe, 0.95, heldOut, effect))

    let fit (bound: BoundAnalysis) =
        let result = BayesianLogit.Run(bound, "nuts")
        let run = bound.StartRun()
        run.Record result.Outcome
        run.Finish(), nonNull result.Score

    let first, byRow = bindOriginal (planFor HeldOutUnit.Row) "original" |> fit

    let request =
        RunRequest
            .Reanalyze(first, 4102UL, AnalysisKind.Exploratory, "Asks about a new group")
            .WithExpectedGrid(nonNull first.Request.ExpectedGrid)

    let bound = (planFor (HeldOutUnit.Group "group")).Bind(original().Data, request)
    let second, byGroup = fit bound
    Assert.Equal((9, 3), (byRow.Pointwise.Count, byGroup.Pointwise.Count))

    let history = StudyHistory.Create(first, second)

    Assert.Equal<string>(
        [| "settings.heldOut: \"row\" -> \"group\""; "settings.heldOutColumn:  -> \"group\"" |],
        [| for change in history.Attempts[1].PlanDifferences -> $"{change.Field}: {change.Earlier} -> {change.Later}" |]
    )

    Assert.Throws<System.ArgumentException>(fun () -> ModelComparison.Compare(byRow, byGroup) |> ignore) |> ignore

    // A whole group changed the fit a lot, so each one is fitted again. Analysis-plans.md shows this code.
    let spec = bound.Specification

    let rebuild (split: RefitSplit) =
        let model = Model()
        let beta = model.Coefficients("beta", spec.Design.Schema, Normal(0.0, 1.0))

        let chance (rows: int seq) =
            let design = spec.SelectRows(System.ReadOnlySpan(Seq.toArray rows)).Design
            Binomial(Functions.Logistic(Functions.Dot(design, beta)))

        split.Prepare(model, chance split.TrainingRows, chance split.HeldOutRows)

    let settings = NutsOptions(7150UL, Warmup = 100, Draws = 100)
    let report = byGroup.RefitFlagged(settings, rebuild, checks = recipe.Checks)
    Assert.True(report.IsComplete, string report)
    Assert.NotEqual(0, byGroup.WarningCount)
    Assert.Equal(byGroup.WarningCount, report.Score.ExactRefitCount)
    Assert.True(ModelComparison.Compare(byGroup, report.Score).HasExactRefits)

[<Fact>]
let ``A small change to the prior has a sensitivity for each estimand`` () =
    let recipe = NutsRecipe(Warmup = 100, Draws = 100, Checks = SamplingCheckOptions(2.0, 0, 0.0, 100, 100))
    let method = BayesianLogit.Plan("nuts", CoefficientPrior.IndependentNormal(0.0, 1.0), recipe, 0.95, effect)

    let plan =
        AnalysisPlan
            .Create("sensitivity", plan.Formula)
            .WithUnit("age", "year")
            .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
            .WithEstimand(plan.Estimands[0])
            .WithMethod(method)

    let sensitivity = BayesianLogit.Run(bindOriginal plan "original", "nuts").Sensitivity()

    let found = sensitivity.Quantities |> Seq.filter (fun item -> item.Variable.Name = "estimands") |> Seq.exactlyOne
    Assert.Equal("estimands[B-A-at-12]", found.Name)
    Assert.True(found.Prior > 0.0 && found.Likelihood > 0.0)

    let mean (draws: UpdatedPosterior) = draws["estimands"].Summary().Mean
    Assert.True(mean sensitivity.WeakerPrior > mean sensitivity.StrongerPrior)
