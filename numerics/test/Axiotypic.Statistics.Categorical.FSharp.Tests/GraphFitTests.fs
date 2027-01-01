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
