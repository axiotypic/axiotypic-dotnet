// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Categorical.FSharp.Tests.ModelGraphTests

open System
open Axiotypic.Statistics.Categorical
open Axiotypic.Statistics.Modeling.Tables
open Xunit

[<Fact>]
let ``an association survives pooling over the other arm of a chain`` () =
    let a = TableAxis.Create("A", [| 0; 1 |])
    let b = TableAxis.Create("B", [| 0; 1 |])
    let c = TableAxis.Create("C", [| 0; 1 |])
    let table = CountTable.Create([| a; b; c |], Array.create 8 1L)
    let ab = Generator.Of(a, b)
    let terms = GeneratorSet.Maximal(ab, Generator.Of(b, c))
    let graph = ModelGraph.Analyze(LogLinearSpec.Create(table, terms, SamplingPlan.FixedTotal))

    Assert.True(graph.IsDecomposable)
    Assert.True(graph.Separates([| a |], [| c |], b))
    Assert.Equal(3, graph.PerfectOrder.Count)
    let struct (axes, count) = Assert.Single(graph.Separators)
    Assert.Same(b, Assert.Single(axes))
    Assert.Equal(1, count)
    Assert.Equal(CollapseStatus.Preserved, graph.PlanCollapse([| a; b |], ab).Status)
    Assert.Equal(CollapseStatus.NotGuaranteed, graph.PlanCollapse([| a; c |]).Status)

    Assert.Throws<ArgumentException>("effects", fun () -> graph.PlanCollapse([| a; c |], ab) |> ignore) |> ignore

    let conditioned = ModelGraph.Analyze(LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(a, c)))
    Assert.False(conditioned.IsGraphical)
    Assert.True(conditioned.IsChordal)
    Assert.Equal(CollapseStatus.Unknown, conditioned.PlanCollapse([| a; b |], ab).Status)
