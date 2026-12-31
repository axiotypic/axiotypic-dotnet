// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// The package checks also publish this program for the browser, where it must print the same lines. The last bits of a
// result can differ there, so a result is checked to a tolerance and printed with six decimals.
//
// Keep formatting simple so the browser build can trim unused code.

open System
open System.Globalization
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Statistics.FSharp
open Axiotypic.Statistics.Regression
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

// The expected values lie between 0 and 6 and are exactly representable.
let tolerance = 1e-12

let text (value: float) = value.ToString("R", CultureInfo.InvariantCulture)

// The comparison is false for NaN, so NaN fails too.
let near label name expected actual =
    if not (abs (actual - expected) <= tolerance) then
        failwith (label + ": expected the " + name + " to be " + text expected + ", found " + text actual + ".")

    Console.WriteLine(label + ", " + name + ": " + actual.ToString("F6", CultureInfo.InvariantCulture))

// The shared Gaussian test in docs/statistical-modelling-plan.md.
let scores = [| 1.; 4.; 4. |]
let x = Series.Create([| -1.; 0.; 1. |], name = "x")
let y = Series.Create(scores, name = "y")
let future = DataFrame()
future.Add(Series.Create([| 2. |], name = "x"))

let check label (spec: RegressionSpec) =
    let near = near label
    let schema = spec.Design.Schema
    let rows = schema.Transform(future)
    let known = schema.BindCoefficients(ReadOnlySpan<float>([| 1.; 2. |]))
    near "prediction at 2 for the coefficients 1 and 2" 5. (spec.PredictMean(rows, known)[0])

    let fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow()

    if fit.Coefficients.Length <> 2 || fit.DegreesOfFreedom <> 1 then
        let coefficients = fit.Coefficients.Length.ToString()
        let degrees = fit.DegreesOfFreedom.ToString()
        failwith (label + ": found " + coefficients + " coefficients and " + degrees + " residual degrees of freedom.")

    let covariance (row: int) (column: int) =
        fit.Covariance[ReadOnlySpan<nativeint>([| nativeint row; nativeint column |])]

    near "intercept" 3. fit.Coefficients[0]
    near "slope" 1.5 fit.Coefficients[1]
    near "residual sum of squares" 1.5 fit.ResidualSumOfSquares
    near "intercept variance" 0.5 (covariance 0 0)
    near "slope variance" 0.75 (covariance 1 1)
    near "covariance of intercept and slope" 0. (covariance 0 1)
    near "covariance of slope and intercept" 0. (covariance 1 0)
    near "fitted mean at 2" 6. (fit.PredictMean(rows)[0])
    // The predictor has mean zero, so the intercept is the mean response.
    near "mean response" fit.Coefficients[0] (Measured.mean scores)

let design = DesignMatrixBuilder().Intercept().Continuous(x).Build()
RegressionSpec(design, Response.Gaussian(y), Link.Identity) |> check "builder"

let spec = Gaussian(y).On(Intercept + Effect x, Link.Identity)
spec |> check "series formula"

let observations = DataFrame()
observations.Add x
observations.Add y
Formula.Gaussian("y").On(Formula.Intercept + Formula.Continuous<float>("x"), Link.Identity).Bind(observations)
|> check "frame formula"

let printed = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow().ToString()

if not (printed.Contains "3 rows, 1 residual degree of freedom.") then
    failwith ("printed fit: the notes have no number of rows in:\n" + printed)

Console.WriteLine printed

// F# matches the cases of a C# union through its Value.
let aliased =
    DesignMatrixBuilder().Intercept().Continuous(x).Continuous("copy", ReadOnlySpan<float>([| -1.; 0.; 1. |])).Build()

match GeneralizedLinearModel.Fit(RegressionSpec(aliased, Response.Gaussian(y), Link.Identity)).Value with
| :? RankDeficient -> Console.WriteLine "aliased design: rank deficient"
| other -> failwith ("aliased design: expected a rank-deficient result, found " + string other + ".")

// The row at zero stands for two observations. The mean of the predictor stays zero, and the mean response is 13/4.
let weights = ObservationWeights.Frequency(ReadOnlySpan<int>([| 1; 2; 1 |]))

let weighted =
    let response = Response.Gaussian(y)
    let model = GlmSpec.Create(design, response, MeanLink.Identity, VarianceLaw.Constant, weights = weights)
    Glm.Fit(model).GetFitOrThrow()

near "weighted fit" "intercept" 3.25 weighted.Coefficients[0]
near "weighted fit" "slope" 1.5 weighted.Coefficients[1]
near "weighted fit" "slope variance" 0.5625 (weighted.Covariance[ReadOnlySpan<nativeint>([| 1n; 1n |])])

match Glm.Fit(GlmSpec.From(RegressionSpec(aliased, Response.Gaussian(y), Link.Identity), weights)) with
| :? ExtendedGlmResult.Failure as failure when failure.Error = ExtendedGlmError.RankDeficient ->
    Console.WriteLine "weighted aliased design: rank deficient"
| other -> failwith ("weighted aliased design: expected a rank-deficient result, found " + string other + ".")

// The mean of 1, 2, 4 and 5 is 3, and the squared relative residuals add up to 10/9 over three degrees of freedom.
let times =
    let positive = Response.Gaussian(ReadOnlySpan<float>([| 1.; 2.; 4.; 5. |]))
    Glm.Fit(GlmSpec.Gamma(DesignMatrixBuilder(4).Intercept().Build(), positive, MeanLink.Log)).GetFitOrThrow()

near "gamma fit" "mean" 3. (exp times.Coefficients[0])
near "gamma fit" "dispersion" (10. / 27.) (times.WithDispersion(Dispersion.Pearson).Dispersion)

// Only the intercept is uncertain here, so the limits are the solution of 2 with two standard errors of 0.1 on each side.
let dose = InverseResponse.Fieller(LinearEstimatePair(-2., 1., 0.01, 0., 0.), 0., 2., DoseTransform.Identity)
near "dose" "lower limit" 1.8 dose.Ranges[0].Lower
near "dose" "upper limit" 2.2 dose.Ranges[0].Upper

// A slope of zero has no estimate.
match
    InverseResponse.Delta(LinearEstimatePair(1., 0., 1., 0., 1.), 0., 2., DoseTransform.Log, DoseScale.Original).Kind
with
| ConfidenceSetKind.Unidentified -> Console.WriteLine "flat line: no estimate"
| other -> failwith ("flat line: expected no estimate, found " + string other + ".")

// Fit takes one argument, so it also works as a function value.
let fits = [ spec ] |> List.map GeneralizedLinearModel.Fit
near "Fit as a function" "slope" 1.5 (fits.Head.GetFitOrThrow().Coefficients[1])
