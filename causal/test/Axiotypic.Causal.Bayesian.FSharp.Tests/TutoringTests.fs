// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Causal.Bayesian.FSharp.Tests.TutoringTests

open System
open System.Threading
open Axiotypic.Statistics.Bayesian
open Axiotypic.Causal
open Axiotypic.Causal.Bayesian
open Axiotypic.Causal.Modeling
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Xunit

let private comparisonForTutoring () =
    let builder = DagBuilder()
    let t = builder.Observed "tutoring"
    let s = builder.Observed "prior"
    let y = builder.Observed "passed"
    let question = builder.Arrow(s, t).Arrow(s, y).Arrow(t, y).Build().TotalEffect(t, y)

    let cell prior tutoring passes count = Array.init count (fun i -> prior, tutoring, if i < passes then 1 else 0)
    let rows = Array.concat [ cell 0 0 4 20; cell 0 1 32 80; cell 1 0 56 80; cell 1 1 16 20 ]
    let prior, tutoring, passed = Array.unzip3 rows
    let students = DataFrame()
    students.Add(Series.Create(prior, name = "prior"))
    students.Add(Series.Create(tutoring, name = "tutoring"))
    students.Add(Series.Create(passed, name = "passed"))
    let terms = Formula.Cross(Formula.Continuous<int>("tutoring"), Formula.Continuous<int>("prior"))
    let recipe = Formula.Bernoulli("passed").On(Formula.Intercept + terms)
    let plan = question.AdjustFor([| s |]).BindOutcome(recipe, students).RequirePlan()
    plan.Compare(treated = SeriesValue.FromInt32 1, control = SeriesValue.FromInt32 0)

let private normal = Normal(DistributionInput.FromDouble 0., DistributionInput.FromDouble 2.)

[<Fact>]
let ``An unchecked predictor changes only its own report`` () =
    let comparison = comparisonForTutoring ()
    let report = comparison.Plan.Report
    let unverified = report.WithUnverifiedInput "extra"

    Assert.Equal(ModelResult.Unverified, unverified.Result)
    let finding = Seq.last unverified.Diagnostics
    Assert.Equal(ModelCode.UnverifiedInput, finding.Code)
    Assert.Equal("extra", finding.SourceName)
    Assert.Same(report, comparison.Plan.Report)
    Assert.True(report.Passed)

[<Fact>]
let ``Draws with sampling warnings still have a posterior and a passing report`` () =
    // The sampling check always warns about fewer than 20 warm-up steps, whatever the draws are.
    let options = NutsOptions(8128UL, Chains = 2, Warmup = 10, Draws = 8)
    let result = comparisonForTutoring().SampleLogistic(normal, options, TestContext.Current.CancellationToken)

    Assert.True(result.Report.Passed)
    Assert.Equal(16, result.Posterior["difference"].Draws().Length)
    Assert.Equal(3, result.Summary.Count)
    let check = result.Posterior.CheckSampling(null, TestContext.Current.CancellationToken)
    Assert.False(check.Passed)
    Assert.Contains(check.Findings, fun finding -> finding.Diagnostic = SamplingDiagnostic.WarmupSteps)

[<Fact>]
let ``A canceled token stops the fit whether or not the call names it`` () =
    let comparison = comparisonForTutoring ()
    let options = NutsOptions(8128UL)
    let token = CancellationToken true
    let calls: (unit -> LogisticResult) list =
        [
            fun () -> comparison.SampleLogistic(normal, options, token)
            fun () -> comparison.SampleLogistic(normal, options, cancellationToken = token)
        ]

    for call in calls do
        let error = Assert.Throws<OperationCanceledException>(fun () -> call () |> ignore)
        Assert.Equal(token, error.CancellationToken)

[<Fact>]
[<Trait("Tier", "Slow")>]
let ``A call without a token gives the same draws as a call with one`` () =
    let comparison = comparisonForTutoring ()
    let options = NutsOptions(8128UL, Chains = 1, Warmup = 20, Draws = 8)
    let expected = comparison.SampleLogistic(normal, options, TestContext.Current.CancellationToken)

    for result in
        [
            comparison.SampleLogistic(normal, options)
            comparison.SampleLogistic(normal, options, Unchecked.defaultof<_>)
        ] do
        Assert.Equal<float>(expected.Posterior["difference"].Draws(), result.Posterior["difference"].Draws())

[<Fact>]
[<Trait("Tier", "Slow")>]
let ``The comparison keeps the two probabilities paired at each draw`` () =
    let comparison = comparisonForTutoring ()
    let options = NutsOptions(8128UL, Chains = 1, Warmup = 20, Draws = 8)
    match TestContext.Current.TestOutputHelper with
    | null -> ()
    | output -> output.WriteLine($"Seed {options.Seed}.")

    let result = comparison.SampleLogistic(normal, options, cancellationToken = TestContext.Current.CancellationToken)

    Assert.Same(comparison, result.Comparison)
    Assert.Same(comparison.Plan.Report, result.Report)
    Assert.Equal(ModelResult.Pass, result.Report.Result)
    Assert.Equal(EffectInterval.Credible, result.Summary[2].Interval)
    Assert.Equal(comparison.Plan.Target, result.Summary[2].Target)
    Assert.Equal(comparison.TreatedLabel, result.Summary[2].Treated)
    Assert.Equal(comparison.ControlLabel, result.Summary[2].Control)
    Assert.Contains("95% credible interval", sprintf "%O" result, StringComparison.Ordinal)

    let posterior = result.Posterior
    Assert.Same(posterior.Sampler, result.SamplerDiagnostics)
    Assert.Equal(options.Seed, posterior.Seed)

    for i = 0 to options.Draws - 1 do
        let draw = posterior.GetDraw(0, i)
        let control = draw["control"]
        let treated = draw["treated"]
        Assert.Equal(treated - control, draw["difference"], 1e-12)

    let difference = posterior["difference"]
    Assert.Equal(difference.Draws() |> Array.average, result.Summary[2].Value, 1e-12)

    // Interpolation puts the 2.5th percentile of eight draws 7 * 0.025 = 0.175 of the way from the first to the second.
    let sorted = Array.sort (difference.Draws())
    let row = difference.Summary(0, 0.95, TestContext.Current.CancellationToken)
    Assert.Equal(sorted[0] + 0.175 * (sorted[1] - sorted[0]), row.Lower, 1e-12)
    Assert.Equal(sorted[7] - 0.175 * (sorted[7] - sorted[6]), row.Upper, 1e-12)
    Assert.Equal(row.Lower, result.Summary[2].Lower.Value, 1e-12)
    Assert.Equal(row.Upper, result.Summary[2].Upper.Value, 1e-12)
    Assert.Equal(Nullable 0.95, row.IntervalLevel)
    Assert.Equal(Nullable SummaryInterval.Central, row.IntervalKind)
    Assert.Equal(Nullable QuantileMethod.Linear, row.QuantileMethod)
