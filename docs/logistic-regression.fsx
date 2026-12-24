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
    cases.EnumerateArray() |> Seq.find (fun case -> case.GetProperty("name").GetString() = "binomial")

let expected (path: string) =
    let field = path.Split '.' |> Array.fold (fun (element: JsonElement) name -> element.GetProperty name) reference
    field.GetDouble()

let age = Series.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], name = "age")
let levels = CategorySet<string>([| "A"; "B"; "C" |])
let group = Series.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], name = "group", categories = levels)

let groups =
    DesignMatrixBuilder()
        .Intercept()
        .Continuous(age, center = Center.Mean)
        .Categorical(group)
        .Interaction(age, group)
        .Build()

let hits = Series.Create([| 2; 3; 4; 3; 5; 7; 4; 6; 8 |], name = "hits")
let trials = Series.Create(Array.create 9 10, name = "trials")
let built = RegressionSpec(groups, Response.Binomial(hits, trials), Link.Logit)
let centered = Continuous(age, center = Center.Mean)
let direct = Binomial(hits, trials).On(Intercept + centered * Effect group, Link.Logit)

let frame = DataFrame()
frame.Add age
frame.Add group
frame.Add hits
frame.Add trials
let a = Formula.Continuous<float>("age", center = Center.Mean)
let factor = Formula.Categorical<string>("group")
let recipe = Formula.Binomial("hits", "trials").On(Formula.Intercept + a * factor, Link.Logit)

for spec in [ built; direct; recipe.Bind(frame) ] do
    let full = GeneralizedLinearModel.Fit(spec).GetFitOrThrow()
    let interaction = full.Schema.Interaction("age", "group")
    let reduced = GeneralizedLinearModel.Fit(spec.Without(interaction)).GetFitOrThrow()
    if full.Rank <> 6 || reduced.Rank <> 4 then failwith "Unexpected rank"
    let joint = full.WaldTest(Contrast.ForTerm(interaction).EqualTo())
    let comparison = LikelihoodRatioTest.Compare(reduced, full)
    check "deviance" (expected "deviance") full.Deviance
    check "Wald" (expected "wald.statistic") joint.Statistic
    check "likelihood ratio" (expected "likelihoodRatio.pValue") comparison.PValue
    check "B at 12" 0.7 (full.PredictMean(spec.Design)[5])
    let change = full.Estimate(Contrast.Difference(spec.Design, 5, 2))
    check "log odds ratio" (full.Coefficients[2] + 2. * full.Coefficients[4]) change[0].Estimate

printfn "F# grouped logistic regression passed for the builder, series formula and named formula."
