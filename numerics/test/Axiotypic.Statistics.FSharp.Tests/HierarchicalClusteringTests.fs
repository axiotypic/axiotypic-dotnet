// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.HierarchicalClusteringTests

open System
open System.Numerics.Tensors
open Axiotypic.Statistics
open Xunit

[<Fact>]
let ``clustering accepts the original calls and an explicit token`` () =
    let rows = ReadOnlyTensorSpan<double>([| 0.; 1.; 10.; 11. |], ReadOnlySpan [| 4n; 1n |])
    let distances = ReadOnlySpan(Distances.Pairwise &rows)
    let expected = HierarchicalClustering.Fit &rows
    let token = TestContext.Current.CancellationToken

    let check (tree: Dendrogram) =
        Assert.Equal<ClusterMerge>(expected.Merges.ToArray(), tree.Merges.ToArray())
        Assert.Equal<int>(expected.Leaves.ToArray(), tree.Leaves.ToArray())

    check (HierarchicalClustering.FromDistances distances)
    check (HierarchicalClustering.Fit(&rows, LinkageMethod.Single, DistanceMetric.Euclidean, token))
    check (HierarchicalClustering.FromDistances(distances, LinkageMethod.Single, cancellationToken = token))
