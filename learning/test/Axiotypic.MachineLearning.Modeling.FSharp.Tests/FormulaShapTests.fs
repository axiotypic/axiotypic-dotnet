// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.Modeling.FSharp.Tests.FormulaShapTests

open System
open Axiotypic.Content
open Axiotypic.MachineLearning.Modeling
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Statistics.Regression
open Xunit

[<Fact>]
let AgeAndGroupHaveTheSameContributionsAsInCSharp () =
    let reference = DataFrame()
    reference.Add(Series.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], name = "age"))
    reference.Add(Series.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], name = "group"))
    reference.Add(Series.Create([| 2; 3; 4; 3; 5; 7; 4; 6; 8 |], name = "hits"))
    let age = Formula.Continuous<float>("age", Center.Mean)
    let group = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
    let spec = Formula.Binomial("hits", 10).On(Formula.Intercept + age * group).Bind(reference)
    let fit = GeneralizedLinearModel.FitBinomial(spec, tolerance = 1e-13).GetFitOrThrow()

    let query = DataFrame()
    query.Add(Series.Create([| "B" |], name = "group"))
    query.Add(Series.Create([| 12. |], name = "age"))
    let result = FormulaShap.Exact(fit, reference, query, PredictionScale.Probability)
    Assert.Contains("Mean absolute SHAP", result.ToString(), StringComparison.Ordinal)
    Assert.Equal(TextContentWriter.Render(result), result.ToString())
    let values = result.GetValues(0)
    Assert.Equal("age", result.InputNames[0])
    Assert.Equal("group", result.InputNames[1])
    Assert.Equal(0.4666666666666667, result.BaseValues[0], 5e-13)
    Assert.Equal(0.18283714669617768, values[0], 1e-12)
    Assert.Equal(0.050496186637155605, values[1], 1e-12)
    Assert.Equal(0.7, result.Predictions[0], 5e-13)

    let missing = DataFrame()
    missing.Add(Series.Create([| "A"; "B" |], name = "group"))
    missing.Add(Series.Create([| 12.; nan |], name = "age"))
    let explain () = FormulaShap.Exact(fit, reference, missing, PredictionScale.Probability) |> ignore
    let error = Assert.Throws<ArgumentException>("rows", explain)
    Assert.Contains("Missing 'age' at row 1.", error.Message, StringComparison.Ordinal)

[<Fact>]
let OppositeContributionsOfTwoHaveAMeanMagnitudeOfTwo () =
    let training = DataFrame()
    training.Add(Series.Create([| 0.; 2.; 4. |], name = "x"))
    training.Add(Series.Create([| 1.; 3.; 5. |], name = "y"))
    let x = Formula.Continuous<float>("x")
    let spec = Formula.Gaussian("y").On(Formula.Intercept + x).Bind(training)
    let fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow()
    let queries = DataFrame()
    queries.Add(Series.Create([| 0.; 4. |], name = "x"))
    let result = FormulaShap.Exact(fit, training, queries, PredictionScale.Mean)
    Assert.Equal(-2., result.GetValues(0)[0], 1e-12)
    Assert.Equal(2., result.GetValues(1)[0], 1e-12)
    Assert.Equal(2., result.GetMeanAbsoluteContribution 0, 1e-12)
    let outside () = result.GetMeanAbsoluteContribution 1 |> ignore
    Assert.Throws<ArgumentOutOfRangeException>("input", outside) |> ignore
