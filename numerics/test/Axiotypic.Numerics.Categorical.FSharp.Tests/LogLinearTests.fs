// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.Categorical.FSharp.Tests.LogLinearTests

open System
open Axiotypic.Modeling
open Axiotypic.Modeling.Tables
open Axiotypic.Numerics.Categorical
open Axiotypic.Numerics.Regression
open Xunit

[<Fact>]
let ``the count controls and coding belong to the table request`` () =
    let counts = CountFitOptions(RankTolerance = Nullable 1e-13)
    let options = LogLinearOptions(Counts = counts, Coding = CodingOptions.Sum)
    Assert.Same(counts, options.Counts)
    Assert.Same(CodingOptions.Sum, options.Coding)
    Assert.Equal(268435456L, options.MaxWorkspaceBytes)
