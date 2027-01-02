// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Categorical.FSharp.Tests.BoundaryFitTests

open System
open Axiotypic.Statistics.Categorical
open Axiotypic.Statistics.Modeling.Tables
open Xunit

let private token () = TestContext.Current.CancellationToken
let private a = TableAxis.Create("a", [| 0; 1 |])
let private b = TableAxis.Create("b", [| 0; 1 |])
let private c = TableAxis.Create("c", [| 0; 1 |])
let private counts = [| 0L; 9L; 14L; 6L; 11L; 8L; 5L; 0L |]

// Every pair total is positive. The two empty cells are at opposite corners.
let private corners = CountTable.Create([| a; b; c |], counts)

let private pairs = GeneratorSet.Maximal(Generator.Of(a, b), Generator.Of(a, c), Generator.Of(b, c))
let private spec = LogLinearSpec.Create(corners, pairs, SamplingPlan.FixedTotal)
let private extend = LogLinearOptions(Boundary = BoundaryPolicy.Extend)

let private near (expected: float) (actual: float) = Assert.Equal(expected, actual, 1e-10 + 1e-8 * abs expected)

let private boundary spec =
    match LogLinear.Fit(spec, extend, token ()) with
    | :? TableFitResult.Extended as result -> result.Fit
    | other -> failwith $"Expected a boundary fit, not {other}"

[<Fact>]
let ``a boundary fit has two counts of degrees of freedom`` () =
    let result = LogLinear.Fit(spec, extend, token ())
    let error = Assert.Throws<InvalidOperationException>(fun () -> result.GetRegularFitOrThrow() |> ignore)
    Assert.Contains("boundary", error.Message, StringComparison.OrdinalIgnoreCase)
    let fit = boundary spec
    Assert.Equal<int>([| 0; 7 |], fit.Support.ForcedZeros.ToArray())
    Assert.Equal((1, 0), (fit.NominalDegreesOfFreedom, fit.FaceDegreesOfFreedom))
    near 0.0 fit.Deviance

    for cell in 0..7 do
        near (float counts[cell]) fit.FittedCounts[cell]

    // By default the same table is a failure.
    match LogLinear.Fit(spec, LogLinearOptions(), token ()) with
    | :? TableFitResult.Failure as failure -> Assert.Equal(TableFitError.Separated, failure.Error)
    | other -> failwith $"Expected separation, not {other}"

[<Fact>]
let ``only some functions of the coefficients are finite`` () =
    let fit = boundary spec
    // The log mean of cell 1, that of a forced zero, and the ratio of the two forced zeros. The model fixes the last one.
    let weights = [| 1.0; 0.0; 0.0; 0.0; 1.0; 0.0; 0.0; 1.0; -1.0 |]

    let estimates =
        fit.Estimate(fit.NominalBasis.Contrast(ReadOnlySpan [| 1; 0; 7 |], ReadOnlySpan weights))
        |> Seq.map (fun estimate -> estimate.Status, Option.ofNullable estimate.Value)
        |> Seq.toList

    match estimates with
    | [ BoundaryEstimateStatus.Finite, Some mean
        BoundaryEstimateStatus.Divergent, None
        BoundaryEstimateStatus.Finite, Some ratio ] ->
        near (log 9.0) mean
        near (log (9.0 * 14.0 * 11.0 / (6.0 * 8.0 * 5.0))) ratio
    | other -> failwith $"Expected a finite, a divergent and a finite value, not {other}"

[<Fact>]
let ``margins give the same boundary fit`` () =
    let margins = [| corners.Project(a, b); corners.Project(a, c); corners.Project(b, c) |]
    let problem = MarginProblem.Create([| a; b; c |], margins)

    match Ipf.Fit(problem, IpfOptions(Boundary = BoundaryPolicy.Extend), token ()) with
    | :? MarginFitResult.Extended as result ->
        Assert.Equal<int>([| 0; 7 |], result.Fit.Support.ForcedZeros.ToArray())
        Assert.Equal((7, 6), (result.Fit.NominalRank, result.Fit.FaceRank))

        for cell in 0..7 do
            near (float counts[cell]) result.Fit.FittedCounts[cell]
    | other -> failwith $"Expected a boundary fit, not {other}"

[<Fact>]
let ``a search that stops early gives no fit`` () =
    let limited = LogLinearOptions(Boundary = BoundaryPolicy.Extend, Support = SupportOptions(MaxPivots = 1))

    match LogLinear.Fit(spec, limited, token ()) with
    | :? TableFitResult.Failure as failure ->
        Assert.Equal(TableFitError.SupportIndeterminate, failure.Error)

        match failure.Support with
        | :? SupportResult.Indeterminate as stopped -> Assert.Equal(SupportError.PivotLimit, stopped.Error)
        | other -> failwith $"Expected a search that stopped, not {other}"
    | other -> failwith $"Expected a failure, not {other}"

[<Fact>]
let ``splitting categories splits the deviance`` () =
    let road = TableAxis.Create("road", [| "wet"; "dry" |])
    let injury = TableAxis.Create("injury", [| "none"; "minor"; "severe" |])
    let injured = TableAxis.Create("injured", [| "no"; "yes" |])
    let severity = TableAxis.Create("severity", [| "minor"; "severe" |])
    let table = CountTable.Create([| road; injury |], [| 30L; 14L; 6L; 50L; 6L; 4L |])
    let levels = [| struct (0, 0); struct (1, 0); struct (1, 1) |]

    let split = SplitCategories.Recode(table, injury, injured, severity, ReadOnlySpan levels)

    Assert.Equal<int64>([| 30L; 0L; 14L; 6L; 50L; 0L; 6L; 4L |], split.Counts.ToArray())
    Assert.False split.Support[1]

    let regular (table: CountTable) (term: Generator) =
        match LogLinear.Fit(LogLinearSpec.Create(table, GeneratorSet.Maximal term, SamplingPlan.FixedBy road)) with
        | :? TableFitResult.Regular as result -> result.Fit
        | other -> failwith $"Expected a fit, not {other}"

    let whole = regular split (Generator.Of(injured, severity))
    let pooled = regular (split.Project(road, injured)) (Generator.Of injured)
    let struct (between, within) = SplitCategories.Partition(whole, severity)
    near pooled.Deviance between
    near (whole.Deviance - pooled.Deviance) within
    Assert.Equal((2, 1), (whole.DegreesOfFreedom, pooled.DegreesOfFreedom))
