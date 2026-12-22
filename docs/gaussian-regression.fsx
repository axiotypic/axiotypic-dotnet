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
    if not (abs (actual - expected) < 1e-12) then failwithf "%s expected %.15g, got %.15g" name expected actual

let x = Series.Create([| -1.; 0.; 1. |], name = "x")
let y = Series.Create([| 2.; 3.; 6. |], name = "score")
let shifts = Series.Create([| 1.; -1.; 2. |], name = "baseline")
let spec = Gaussian(y).On(Intercept + Effect x, Link.Identity, Offset.Fixed(shifts))
let fit = spec |> GeneralizedLinearModel.FitGaussian
if fit.Status <> FitStatus.Success then failwithf "Fit failed with %A" fit.Status
check "intercept" 3. fit.Coefficients[0]
check "slope" 1.5 fit.Coefficients[1]
check "slope variance" 0.75 fit.Covariance[System.ReadOnlySpan<nativeint>([| 1n; 1n |])]
let slope = fit.Schema.Term("x")
let change = Contrast.ForTerm(slope)
let reduced = spec.Without(slope) |> GeneralizedLinearModel.FitGaussian
check "slope t" (sqrt 3.) (fit.TTest(change.EqualTo()).Statistic)
check "Wald F" 3. (fit.WaldTest(change.EqualTo()).Statistic)
check "nested F" 3. (fit.CompareNested(reduced).Statistic)

let assignment = Series.Create([| 0.; 0.; 0.; 1.; 1.; 1. |], name = "treated")
let assigned = DesignMatrixBuilder().Intercept().Continuous(assignment).Build()
let outcomes = Response.Bernoulli(System.ReadOnlySpan<int>([| 0; 0; 0; 1; 1; 1 |]))
let binary = RegressionSpec(assigned, outcomes, Link.Logit)
let control = binary.Without(assigned.Schema.Term("treated")) |> GeneralizedLinearModel.Fit
let permutation = RegressionPermutationTest.Compare(control, binary, permutations = 999, seed = 17UL)
if not permutation.IsExact || permutation.Extreme <> 72 then failwith "Permutation count"
check "permutation tail" 0.1 permutation.PValue
let residuals =
    RegressionPermutationTest.Compare(
        reduced,
        fit.Specification,
        permutations = 6,
        seed = 17UL,
        scheme = PermutationScheme.FreedmanLane
    )
check "observed partial F" 3. residuals.Statistic
if residuals.Permutations <> 6 || residuals.Failed <> 0 then failwith "Residual permutations"

let frame = DataFrame()
frame.Add(Series.Create([| 2. |], name = "x"))
let future = fit.Schema.Transform(frame)
let offset = Offset.Fixed(Series.Create([| 0. |], name = "baseline"))
let observation = fit.GetPredictionIntervals(future, offset, level = 0.5)[0]
check "mean" 6. observation.Mean
check "upper" (6. + sqrt 5.) observation.Upper
printfn "F# Gaussian regression passed. Fitted mean at x = 2 with zero offset is %.3f." observation.Mean
