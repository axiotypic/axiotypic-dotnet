// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Categorical.FSharp.Tests.CorrespondenceAnalysisTests

open System
open Axiotypic.Statistics.Categorical
open Axiotypic.Statistics.Modeling.Tables
open Xunit

let private age = TableAxis.Create("age", [| "18 to 34"; "35 to 59"; "60 and over" |])
let private source = TableAxis.Create("source", [| "online"; "television"; "radio"; "print" |])

[<Fact>]
let ``a map gives each residual and correspondence analysis gives each distance`` () =
    let table =
        CountTable.Create([| age; source |], [| 110L; 30L; 50L; 10L; 60L; 90L; 110L; 40L; 30L; 130L; 30L; 60L |])

    let token = TestContext.Current.CancellationToken
    let analysis = CorrespondenceAnalysis.Fit(table, cancellationToken = token)
    Assert.Equal(2, analysis.Rank)
    Assert.Equal(538921. / 2090000., analysis.TotalInertia, 1e-9)
    let points = analysis.Rows.Principal
    Assert.Equal(0.45818028857118092, analysis.SingularValues[0], 1e-9)
    Assert.Equal(0.54950900507487800, analysis.Rows.Contributions[0, 0], 1e-9)

    // The squared distance between two age groups, from their profiles and the shares of the four sources.
    let shares = [| 200.; 250.; 190.; 110. |] |> Array.map (fun total -> total / 750.)
    let young = [| 110.; 30.; 50.; 10. |] |> Array.map (fun count -> count / 200.)
    let old = [| 30.; 130.; 30.; 60. |] |> Array.map (fun count -> count / 250.)
    let expected = Array.map3 (fun a b share -> (a - b) ** 2. / share) young old shares |> Array.sum
    Assert.Equal(expected, (points[0, 0] - points[2, 0]) ** 2. + (points[0, 1] - points[2, 1]) ** 2., 1e-9)

    // The expected count of the first cell is 200 × 200 / 750.
    let map = ResidualMap.Fit(table, cancellationToken = token)
    let residual = map.Rows[0, 0] * map.Columns[0, 0] + map.Rows[0, 1] * map.Columns[0, 1]
    Assert.Equal((110. - 160. / 3.) / sqrt (160. / 3.), residual, 1e-8)

[<Fact>]
let ``an age group with no answers is refused or left out`` () =
    let table = CountTable.Create([| age; source |], [| 110L; 30L; 50L; 10L; 0L; 0L; 0L; 0L; 30L; 130L; 30L; 60L |])

    Assert.Throws<ArgumentException>("table", (fun () -> CorrespondenceAnalysis.Fit(table) |> ignore)) |> ignore

    let analysis = CorrespondenceAnalysis.Fit(table, MapOptions(OmitEmptyLevels = true, MaxDimensions = Nullable 1))

    Assert.Equal((1, 3, 1), (analysis.Rank, analysis.Rows.Principal.RowCount, analysis.Rows.Principal.ColumnCount))
    Assert.True(Double.IsNaN analysis.Rows.Principal[1, 0])
    Assert.Equal(1., analysis.Rows.SquaredCosines[2, 0], 1e-9)
