// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Categorical.FSharp.Tests.GraphFitTests

open System
open Axiotypic.Statistics.Categorical
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Tables
open Xunit

let private a = TableAxis.Create("A", [| 0; 1 |])
let private b = TableAxis.Create("B", [| 0; 1 |])
let private c = TableAxis.Create("C", [| 0; 1 |])
let private table = CountTable.Create([| a; b; c |], [| 18L; 18L; 2L; 2L; 2L; 2L; 18L; 18L |])

let private model (terms: Generator array) =
    LogLinearSpec.Create(table, GeneratorSet.Maximal(terms), SamplingPlan.FixedTotal)

let private main = model [| Generator.Of(a); Generator.Of(b); Generator.Of(c) |]
let private largest = model [| Generator.Of(a, b, c) |]

[<Fact>]
let ``conditional stages give the same probabilities as the clique product`` () =
    let first =
        LogLinearSpec.Create(table.Project(a, b), GeneratorSet.Maximal(Generator.Of(a, b)), SamplingPlan.FixedTotal)

    let last = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(c)), SamplingPlan.FixedBy(a, b))
    let joint = StageFit.Combine(RecursiveSpec.Create(first, last))
    let direct = Decomposable.Fit(last)
    Assert.Null(joint.Rejection)
    Assert.Null(direct.Ineligibility)
    Assert.Equal(3, joint.DegreesOfFreedom.Value)

    for i in 0..7 do
        Assert.Equal(float table.Counts[i] / 80.0, joint.JointProbabilities[i], 1e-9)
        Assert.Equal(float table.Counts[i], direct.FittedCounts[i], 1e-9)

    Assert.Throws<ArgumentException>(fun () -> RecursiveSpec.Create(last, first) |> ignore) |> ignore

[<Fact>]
let ``C20 an offset interaction rules out the clique product`` () =
    let counts = CountTable.Create([| a; b |], [| 10L; 10L; 10L; 10L |])
    let terms = GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b))
    let offset = Offset.Fixed(ReadOnlySpan [| 1e17; 1e17; 0.; log 4. |])
    let fit = Decomposable.Fit(LogLinearSpec.Create(counts, terms, SamplingPlan.FixedTotal, offset))
    Assert.Contains("offset", fit.Ineligibility, StringComparison.Ordinal)
    Assert.True(fit.FittedCounts.IsEmpty)

[<Fact>]
let ``C21 three stages preserve the joint response block and reject a different order`` () =
    let axis name = TableAxis.Create(name, [| 0; 1 |])
    let m, d, w, t = axis "M", axis "D", axis "W", axis "T"
    let counts = [| 8L; 2L; 5L; 6L; 7L; 3L; 10L; 12L; 6L; 4L; 3L; 11L; 8L; 5L; 13L; 18L |]
    let data = CountTable.Create([| m; d; w; t |], counts)

    let first =
        LogLinearSpec.Create(
            data.Project(d, m),
            GeneratorSet.Maximal(Generator.Of(m), Generator.Of(d)),
            SamplingPlan.FixedTotal
        )

    let second =
        LogLinearSpec.Create(
            data.Project(w, m, d),
            GeneratorSet.Maximal(Generator.Of(w, m)),
            SamplingPlan.FixedBy(m, d)
        )

    let last = LogLinearSpec.Create(data, GeneratorSet.Maximal(Generator.Of(t, m, d)), SamplingPlan.FixedBy(w, m, d))
    let ok, spec, reason = RecursiveSpec.TryCreate([| first; second; last |])
    Assert.True(ok, reason)
    let fit = StageFit.Combine(nonNull spec)
    Assert.Null(fit.Rejection)
    Assert.Equal(7, fit.DegreesOfFreedom.Value)
    Assert.Equal(12.29402363204, fit.Deviance, 1e-8)
    Assert.Equal(1., Array.sum (fit.JointProbabilities.ToArray()), 1e-12)
    Assert.Equal(45. / 121. * 20. / 121. * 13. / 21., fit.JointProbabilities[0], 1e-10)
    let accepted, invalid, problem = RecursiveSpec.TryCreate([| second; first; last |])
    Assert.False(accepted)
    Assert.Null(invalid)
    Assert.Contains("Stage 1", problem, StringComparison.Ordinal)

[<Fact>]
let ``hierarchical and graph searches leave the one associated pair`` () =
    let family = CandidateSet.Create(main, largest)
    let cutoffs = System.Collections.Generic.Dictionary<int, float>(dict [ 3, 1.0; 2, 1.0 ])

    for trace in
        [
            Selection.Stepwise(family, SearchDirection.Forward)
            Selection.Aitkin(family, cutoffs)
            GraphBackward.Wermuth(family)
            GraphBackward.EdwardsKreiner(family)
        ] do
        Assert.True(trace.Complete, trace.StoppingReason)
        let fit = Assert.Single(trace.Models)
        Assert.Equal(3, fit.DegreesOfFreedom)
        let diagnostics = TableDiagnostics.From(fit)
        Assert.Equal(8, diagnostics.Series.Count)
        Assert.NotNull(diagnostics.DeleteCell(0).Ineligibility)
        Assert.Null(diagnostics.OneStep(0).Ineligibility)
        Assert.Null(diagnostics.CellOutlier(0).Ineligibility)

    Assert.Equal(3, Selection.TestOrder(family, 2).DegreesOfFreedom)
    let limited = SelectionOptions(MaxCandidates = 1)
    Assert.False(Selection.Stepwise(family, SearchDirection.Backward, limited).Complete)

[<Fact>]
let ``C24 thresholds lead to the minimal model and contradictory ceilings are reported`` () =
    let family = CandidateSet.Create(main, largest)
    let token = TestContext.Current.CancellationToken

    let thresholds = Selection.AitkinThresholds(family, 0.05, AitkinCorrection.TermCount, cancellationToken = token)

    Assert.Equal<(int * int) list>([ 3, 1; 2, 3 ], [ for row in thresholds -> row.Order, row.TermCount ])
    Assert.Equal(1. - 0.95 ** 3., thresholds[1].Probability, 1e-14)
    let cutoffs = readOnlyDict [ for row in thresholds -> row.Order, row.Cutoff ]
    let trace = Selection.Aitkin(family, cutoffs, cancellationToken = token)
    Assert.True(trace.Complete, trace.StoppingReason)
    Assert.Equal(SearchMethod.Aitkin, trace.Method)
    Assert.Equal(thresholds[1].Cutoff, (nonNull trace.Cutoffs)[2])
    Assert.Equal(3, Assert.Single(trace.Models).DegreesOfFreedom)

    let byOrder = readOnlyDict [ for row in thresholds -> row.Order, row.Probability ]
    let same = Selection.AitkinThresholdsByOrder(family, byOrder, cancellationToken = token)
    Assert.Equal(thresholds[1].Cutoff, same[1].Cutoff, 1e-9)

    // The model with all three pairs has a deviance below 50, so ABC goes. It is not zero, as the next ceiling requires.
    let counts = CountTable.Create([| a; b; c |], [| 80L; 5L; 5L; 5L; 5L; 5L; 5L; 80L |])
    let spec terms = LogLinearSpec.Create(counts, GeneratorSet.Maximal(terms: Generator array), SamplingPlan.FixedTotal)
    let other =
        CandidateSet.Create(
            spec [| Generator.Of(a); Generator.Of(b); Generator.Of(c) |],
            spec [| Generator.Of(a, b, c) |]
        )
    let limited = Selection.Aitkin(other, readOnlyDict [ 3, 50.; 2, 0. ], cancellationToken = token)
    Assert.False(limited.Complete)
    Assert.Empty(limited.Models)
    Assert.Contains("ceiling for order 2", limited.StoppingReason, StringComparison.Ordinal)

    Assert.Throws<ArgumentException>(fun () ->
        Selection.AitkinThresholdsByOrder(family, readOnlyDict [ 3, 0.05 ]) |> ignore)
    |> ignore

[<Fact>]
let ``an indicator preserves each site total and leaves the empty site in place`` () =
    let site = TableAxis.Create("Site", [| 0; 1; 2 |])
    let counts = [| 12L; 8L; 0L; 0L; 8L; 12L |]
    let observed = CountTable.Create([| site; b |], counts)
    let spec = LogLinearSpec.Create(observed, GeneratorSet.Maximal(Generator.Of(b)), SamplingPlan.FixedBy(site))
    let fit = Assert.IsType<TableFitResult.Regular>(LogLinear.Fit(spec)).Fit
    let cells = TableDiagnostics.From(fit)
    // Each active mean is 10. Fixing its site total removes 10²/20 from its variance of 10 × 3/4.
    Assert.Equal(sqrt 2.5, cells.Series[4].StandardError, 1e-9)
    Assert.Equal("Empty fixed profile.", cells.Series[2].Ineligibility)
    Assert.Equal("Deletion would change a fixed total.", cells.DeleteCell(4).Ineligibility)
    Assert.Equal(6., cells.OneStep(4).FittedChanges[4], 1e-9)
    let indicator = cells.CellOutlier(4)
    Assert.Null(indicator.Ineligibility)
    Assert.Equal(fit.Deviance, indicator.OutlierTest.Value.Statistic, 1e-9)

    for i in 0..5 do
        Assert.Equal(float counts[i], fit.FittedCounts[i] + indicator.FittedChanges[i], 1e-9)

[<Fact>]
let ``term tests accept fit controls and positional cancellation tokens`` () =
    let family = CandidateSet.Create(main, largest)
    let pairs = family.AllOfOrder(2)
    let term = Generator.Of(a, b)
    let token = TestContext.Current.CancellationToken
    let statistic = NestedStatistic.LikelihoodRatio
    let coding = CodingOptions.Treatment.With(c, Coding.Treatment(1))
    let options = LogLinearOptions(Boundary = BoundaryPolicy.Extend, Coding = coding)
    let expected = Selection.Marginal(largest, term, statistic, token)
    let marginal = Selection.Marginal(largest, term, options = options, cancellationToken = token)
    let partial = Selection.Partial(pairs, term, options = options, cancellationToken = token)
    let order = Selection.TestOrder(family, 2, options = options, cancellationToken = token)
    Assert.Equal(expected.Statistic, marginal.Statistic, 1e-9)
    Assert.Equal(Selection.Partial(pairs, term, statistic, token).Statistic, partial.Statistic, 1e-9)
    Assert.Equal(Selection.TestOrder(family, 2, statistic, token).Statistic, order.Statistic, 1e-9)

[<Fact>]
let ``a trace preserves the start and controls even if the cache cannot hold the first fit`` () =
    let family = CandidateSet.Create(main, largest)
    let start = family.AllOfOrder(2)
    let token = TestContext.Current.CancellationToken
    let options = SelectionOptions(Rule = SelectionRule.Aic, MaxCacheBytes = 1L)
    let path = Selection.Stepwise(family, SearchDirection.Alternating, options, start, token)
    Assert.False(path.Complete)
    Assert.Null(path.Start)
    Assert.Equal(start.Terms.Count, path.StartSpec.Terms.Count)
    Assert.Equal(1L, path.Options.MaxCacheBytes)
    Assert.Equal(SelectionRule.Aic, path.Options.Rule)
    Assert.Equal(SearchDirection.Alternating, path.StepwiseDirection.Value)
    Assert.False(path.Dispersion.HasValue)
    let retry = SelectionOptions(Rule = path.Options.Rule)
    let result = Selection.Stepwise(path.Candidates, path.StepwiseDirection.Value, retry, path.StartSpec, token)
    Assert.True(result.Complete, result.StoppingReason)
    Assert.Equal(3, Assert.Single(result.Models).DegreesOfFreedom)

[<Fact>]
let ``a boundary estimate requires a certificate and a separate result`` () =
    let zero = CountTable.Create([| a; b |], [| 0L; 2L; 3L; 4L |])
    let spec = LogLinearSpec.Create(zero, GeneratorSet.Maximal(Generator.Of(a, b)), SamplingPlan.Poisson)
    let options = LogLinearOptions(Boundary = BoundaryPolicy.Extend)
    let result = Assert.IsType<TableFitResult.Extended>(LogLinear.Fit(spec, options))
    Assert.Equal(CellSupport.ForcedZero, result.Fit.Support.Cells[0])
    Assert.True(Double.IsNaN(TableDiagnostics.FromExtended(result.Fit).Series[0].CookDistance))

    let design = DesignMatrixBuilder().Intercept().Continuous<int>("x", [| 0; 1 |]).Build()
    let products = SufficientStatistics.Create(design, ReadOnlySpan [| 6.0; 4.0 |])

    let fit = Assert.IsType<MatrixFitResult.Regular>(MatrixIpf.Fit(products))
    Assert.Equal(2.0, fit.FittedCounts[0], 1e-9)
    Assert.Equal(4.0, fit.FittedCounts[1], 1e-9)
