// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// The F# examples of the guides. The C# tests with this name check more codings.
module Axiotypic.Statistics.Regression.FSharp.Tests.InterceptChoiceTests

open System.IO
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics.Regression
open Axiotypic.Numerics.Serialization
open Xunit
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let private x = Series.Create([| 1.0; 2.0; 3.0 |], name = "x")
let private y = Series.Create([| 3.0; 4.0; 5.0 |], name = "y")
let private fit (spec: RegressionSpec) = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow()

let private countResiduals (fit: RegressionFit) = if fit.HasTrainingRows then Some fit.Residuals.Length else None

[<Fact>]
let ``a formula has an intercept only if it names one`` () =
    let line = Gaussian(y).On(Intercept + Effect x) |> fit
    let throughZero = Gaussian(y).On x |> fit
    Assert.Equal((2, 1), (line.Rank, throughZero.Rank))
    Assert.Equal(2.0, line.Coefficients[0], 1e-14)
    Assert.Equal(1.0, line.Coefficients[1], 1e-14)
    Assert.Equal(13.0 / 7.0, throughZero.Coefficients[0], 1e-14)

[<Fact>]
let ``a reloaded fit says that it has no rows`` () =
    let line = Gaussian(y).On(Intercept + Effect x) |> fit
    use stream = new MemoryStream()
    line.Save stream
    stream.Position <- 0L
    let loaded = GeneralizedLinearModel.Load<GaussianFit> stream
    Assert.Equal(Some 3, countResiduals line)
    Assert.Equal(None, countResiduals loaded)
    Assert.Equal(SavedTrainingData.None, line.TrainingData)
    Assert.Equal(SavedTrainingData.None, loaded.TrainingData)
