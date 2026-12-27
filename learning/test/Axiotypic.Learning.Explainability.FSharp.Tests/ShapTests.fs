// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Learning.Explainability.FSharp.Tests.ShapTests

open System
open System.Numerics.Tensors
open Axiotypic.Learning
open Axiotypic.Learning.Explainability
open Xunit

[<Fact>]
let StandardizedRidgeHasTheSameContributionsAsInCSharp () =
    let reference = Tensor.Create([| 8.; 1.; 8.; 7.; 12.; 1.; 12.; 7. |], ReadOnlySpan [| 4n; 2n |])

    let rows = Tensor.Create([| 12.; 7. |], ReadOnlySpan [| 1n; 2n |])
    let plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty = 1.))
    let model = plan.Fit(reference, [| 2.; 4.; 5.; 15. |])
    let result = Shap.Exact(model, reference, rows)
    let values = result.GetValues(0)
    Assert.Equal(6.5, result.BaseValue, 1e-12)
    Assert.Equal(2.8, values[0], 1e-12)
    Assert.Equal(2.4, values[1], 1e-12)
    Assert.Equal(11.7, result.Predictions[0], 1e-12)

[<Fact>]
let GroupedProbabilityUsesThePositiveLabel () =
    let reference = Tensor.Create([| 1.; 2.; 3.; 4.; 5.; 6. |], ReadOnlySpan [| 3n; 2n |])
    let rows = Tensor.Create([| 3.; 4. |], ReadOnlySpan [| 1n; 2n |])
    let model = Classifiers.PositiveShare(LabelRule(2., 7.)).Fit(reference, [| 7.; 2.; 7. |])

    let result = Shap.ExactBinary(model, reference, rows, ShapOutput.Probability, groups = [| [| 1; 0 |] |])

    Assert.Equal(2., result.PositiveLabel.Value)
    Assert.Equal(1. / 3., result.BaseValue, 1e-12)
    Assert.Equal(0., result.GetValues(0)[0])
    Assert.Equal<int>([| 1; 0 |], result.GetColumns(0).ToArray())
