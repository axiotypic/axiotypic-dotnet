// Run after a Release build of numerics/numerics.slnf.
#I "../numerics/test/Axiotypic.Numerics.Regression.Tests/bin/Release/net11.0"
#r "System.Numerics.Tensors.dll"
#r "Axiotypic.Collections.dll"
#r "Axiotypic.Numerics.dll"
#r "Axiotypic.Modeling.dll"
#r "Axiotypic.Numerics.Regression.dll"
open System.IO
open System.Text.Json
open Axiotypic.Numerics
open Axiotypic.Modeling
open Axiotypic.Numerics.Regression
open type Axiotypic.Modeling.Formulas.SeriesFormula

let check name expected actual =
    if not (abs (actual - expected) < 1e-9) then failwithf "%s expected %.15g, got %.15g" name expected actual

// The expected values come from R. ReferenceValues/linear_models.R writes the file.
let reference =
    let file = "../numerics/test/Axiotypic.Numerics.Regression.Tests/ReferenceValues/linear_models.json"
    let cases =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(__SOURCE_DIRECTORY__, file))).RootElement.GetProperty("cases")
    cases.EnumerateArray() |> Seq.find (fun case -> case.GetProperty("name").GetString() = "poisson")

let field (path: string) =
    path.Split '.' |> Array.fold (fun (element: JsonElement) name -> element.GetProperty name) reference

let expected path = (field path).GetDouble()
let last path = (Seq.last ((field path).EnumerateArray())).GetDouble()

let events = Series.Create([| 0; 2; 4; 3; 1; 5; 7; 10 |], name = "events")
let x = Series.Create([| -1.; 0.; 1.; 2.; -1.; 0.; 1.; 2. |], name = "x")
let g = Series.Create([| 0.; 0.; 0.; 0.; 1.; 1.; 1.; 1. |], name = "g")
let time = Series.Create([| 1.; 2.; 1.; 1.; 1.; 2.; 2.; 1. |], name = "time")
let offset = Offset.LogExposure(time)
let design = DesignMatrixBuilder().Intercept().Continuous(x).Continuous(g).Build()
let built = RegressionSpec(design, Response.Poisson(events), Link.Log, offset)
let direct = Poisson(events).On(Intercept + Effect x + Effect g, offset = offset)
let frame = DataFrame()
frame.Add events
frame.Add x
frame.Add g
frame.Add time
let terms = Formula.Intercept + Formula.Continuous<float>("x") + Formula.Continuous<float>("g")
let named = Formula.Poisson("events").On(terms, offset = Formula.LogExposure("time")).Bind(frame)
for spec in [ built; direct; named ] do
    let full = GeneralizedLinearModel.FitPoisson(spec).GetFitOrThrow()
    let group = full.Schema.Term("g")
    let reduced = GeneralizedLinearModel.Fit(spec.Without(group)).GetFitOrThrow()
    check "deviance" (expected "deviance") full.Deviance
    check "score" (expected "score.statistic") (ScoreTest.Compare(reduced, spec).Statistic)
    check
        "likelihood ratio"
        (expected "likelihoodRatio.statistic")
        (LikelihoodRatioTest.Compare(reduced, full).Statistic)
    check "count" (last "fittedValues") full.FittedValues[7]
    check "leverage" (last "leverage") full.Leverage[7]
    let bootstrap = ParametricBootstrapTest.Compare(reduced, full, replicates = 32, seed = 173UL)
    check "bootstrap statistic" (expected "likelihoodRatio.statistic") bootstrap.Statistic
    if bootstrap.Replicates.Count <> 32 then failwith "A replicate was lost"
    if bootstrap.Failed = 0 then check "bootstrap tail" ((float bootstrap.Extreme + 1.) / 33.) bootstrap.PValue
    elif not (System.Double.IsNaN bootstrap.PValue) then failwith "Incomplete bootstrap"
    let pairs =
        PairsBootstrap.ConfidenceIntervals(full, replicates = 64, seed = 173UL, contrast = Contrast.ForTerm(group))
    check "pairs log rate ratio" full.Coefficients[2] pairs.Intervals[0].Estimate
    if pairs.Replicates.Count <> 64 then failwith "A resampled fit was lost"
    if pairs.Failed = 0 || not (System.Double.IsNaN pairs.Intervals[0].Lower) then
        failwith "Expected a failed refit and unavailable limits for the sparse design"

// Two groups with equal exposure and 12 independent observations each.
let counts =
    Series.Create([| 2; 1; 3; 4; 2; 1; 5; 2; 3; 4; 2; 1; 4; 5; 3; 6; 4; 3; 2; 7; 5; 4; 3; 6 |], name = "events")
let treated = Series.Create(Array.init 24 (fun i -> if i < 12 then 0. else 1.), name = "treated")
let rates = GeneralizedLinearModel.FitPoisson(Poisson(counts).On(Intercept + Effect treated)).GetFitOrThrow()
let effect = Contrast.ForTerm(rates.Schema.Term("treated"))
let intervals = PairsBootstrap.ConfidenceIntervals(rates, replicates = 1999, seed = 173UL, contrast = effect)
if intervals.Failed <> 0 then failwithf "%d failed pairs refits" intervals.Failed
let interval = intervals.Intervals[0]
check "log rate ratio" (log (52. / 30.)) interval.Estimate
if not (interval.Lower < interval.Estimate && interval.Estimate < interval.Upper) then
    failwith "Expected an interval around the log rate ratio"
printfn "Log rate ratio %.3f, 95%% pairs interval [%.3f, %.3f]." interval.Estimate interval.Lower interval.Upper

printfn "F# Poisson regression and exposure checks passed."
