// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// The F# view of the rule for a category with no intercept. The C# tests with this name cover each message.
module Axiotypic.Statistics.Modeling.FSharp.Tests.CodingWithoutInterceptTests

open System
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Xunit
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let private y = Series.Create([| 10.; 11.; 12.; 13.; 14.; 15. |], name = "y")

let private g =
    Series.Create([| "A"; "A"; "B"; "B"; "C"; "C" |], name = "g", categories = CategorySet<string>([| "A"; "B"; "C" |]))

let private columns (spec: RegressionSpec) = spec.Design.ColumnCount

[<Fact>]
let ``the builder reports a category with no chosen coding`` () =
    let error =
        Assert.Throws<InvalidOperationException>(fun () -> DesignMatrixBuilder().Categorical(g).Build() |> ignore)

    Assert.Contains("the category 'g'", error.Message, StringComparison.Ordinal)
    Assert.Equal(3, DesignMatrixBuilder().Categorical(g).Intercept().Build().ColumnCount)
    Assert.Equal(3, DesignMatrixBuilder().Categorical(g, Coding.Indicators()).Build().ColumnCount)
    Assert.Equal(2, DesignMatrixBuilder().Categorical(g, Coding.Treatment "A").Build().ColumnCount)
    Assert.Equal(2, DesignMatrixBuilder().Categorical(g, Coding.Sum()).Build().ColumnCount)

[<Fact>]
let ``a named formula reports a category with no chosen coding`` () =
    let group coding = Formula.Categorical<string>("g", ?coding = coding)

    let error = Assert.Throws<ArgumentException>(fun () -> Formula.Gaussian("y").On(group None) |> ignore)

    Assert.Contains("the category 'g'", error.Message, StringComparison.Ordinal)

    let frame = DataFrame()
    frame.Add y
    frame.Add g
    let bind terms = Formula.Gaussian("y").On(terms).Bind frame |> columns
    Assert.Equal(3, bind (Formula.Intercept + group None))
    Assert.Equal(3, bind (group (Some(Coding.Indicators()))))
    Assert.Equal(2, bind (group (Some(Coding.Treatment "A"))))
    Assert.Equal(2, bind (group (Some(Coding.Sum()))))

[<Fact>]
let ``a series formula reports a category with no chosen coding`` () =
    let error = Assert.Throws<ArgumentException>(fun () -> Gaussian(y).On(Effect g) |> ignore)

    Assert.Contains("the category 'g'", error.Message, StringComparison.Ordinal)
    Assert.Equal(3, Gaussian(y).On(Intercept + Effect g) |> columns)
    Assert.Equal(3, Gaussian(y).On(Categorical(g, Coding.Indicators())) |> columns)
    Assert.Equal(2, Gaussian(y).On(Categorical(g, Coding.Treatment "A")) |> columns)
    Assert.Equal(2, Gaussian(y).On(Categorical(g, Coding.Sum())) |> columns)
