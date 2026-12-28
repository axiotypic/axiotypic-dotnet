// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.Categorical.FSharp.Tests.LogLinearSpecTests

open System
open Axiotypic.Modeling
open Axiotypic.Modeling.Tables
open Xunit

[<Fact>]
let ``a joint conditioning margin includes both parents and the pair`` () =
    let a = TableAxis.Create("a", [| 1; 2 |])
    let b = TableAxis.Create("b", [| "no"; "yes" |])
    let c = TableAxis.Create("c", [| 0; 1 |])
    let table = CountTable.Create([| a; b; c |], Array.create 8 1L)
    let terms = GeneratorSet.Maximal(Generator.Of(a, c), Generator.Of(b, c))
    let plan = SamplingPlan.FixedBy(b, a)
    let spec = LogLinearSpec.Create(table, terms, sampling = plan)

    Assert.Equal(7, spec.CandidateColumnCount)
    Assert.Equal(4, spec.Terms |> Seq.filter _.IsProtected |> Seq.length)
    Assert.True(spec.Terms[4].IsProtected)

    Assert.Throws<ArgumentOutOfRangeException>(fun () ->
        LogLinearSpec.Create(table, terms, plan, maxColumns = 6) |> ignore)
    |> ignore

[<Fact>]
let ``a named reference and sum contrasts build a real triple`` () =
    let a = TableAxis.Create("a", [| 0; 1 |])
    let b = TableAxis.Create("b", [| "x"; "y" |])
    let c = TableAxis.Create("c", [| false; true |])
    let table = CountTable.Create([| a; b; c |], Array.create 8 1L)
    let terms = GeneratorSet.Maximal(Generator.Of(c, b, a))
    let spec = LogLinearSpec.Create(table, terms, SamplingPlan.Poisson)
    let options = CodingOptions.Sum.With(b, Coding.Treatment("y"))
    let design = spec.Compile(coding = options)

    Assert.Equal(8, design.Columns.Count)
    Assert.Equal(3, design.Columns[7].Term.Axes.Count)
    Assert.Equal<double>([| 1.0; -1.0; 0.0; 0.0; -1.0; 1.0; 0.0; 0.0 |], design.GetColumn(7))
    Assert.Equal(7, design.CellToRow[7])
