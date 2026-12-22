// Run after a Release build of numerics/numerics.slnf.
#I "../numerics/test/Axiotypic.Numerics.Regression.Tests/bin/Release/net11.0"
#r "System.Numerics.Tensors.dll"
#r "Axiotypic.Collections.dll"
#r "Axiotypic.Numerics.dll"
#r "Axiotypic.Modelling.dll"
#r "Axiotypic.Numerics.Regression.dll"
open Axiotypic.Numerics
open Axiotypic.Modelling
open Axiotypic.Numerics.Regression
open type Axiotypic.Modelling.Formulas.SeriesFormula

let check name expected actual =
    if not (abs (actual - expected) < 1e-9) then failwithf "%s expected %.15g, got %.15g" name expected actual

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
    let full = GeneralizedLinearModel.Fit(spec)
    if full.Status <> FitStatus.Success then failwithf "Fit failed with %A" full.Status
    let interaction = full.Schema.Interaction("age", "group")
    let reduced = spec.Without(interaction) |> GeneralizedLinearModel.Fit
    if full.Rank <> 6 || reduced.Rank <> 4 then failwith "Unexpected rank"
    let joint = full.WaldTest(Contrast.ForTerm(interaction).EqualTo())
    let comparison = LikelihoodRatioTest.Compare(reduced, full)
    check "deviance" 0.01384901940922294 full.Deviance
    check "Wald" 0.3874093594408039 joint.Statistic
    check "likelihood ratio" 0.8258528980313647 comparison.PValue
    check "B at 12" 0.7 (full.PredictMean(spec.Design)[5])
    let change = full.Estimate(Contrast.Difference(spec.Design, 5, 2))
    check "log odds ratio" (full.Coefficients[2] + 2. * full.Coefficients[4]) change[0].Estimate

printfn "F# grouped logistic regression passed for the builder, series formula and named formula."
