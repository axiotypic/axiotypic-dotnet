// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.DataFrames.Import.FSharp.Tests.FixedWidthTests

open System
open System.IO
open System.Text
open Axiotypic.DataFrames
open Axiotypic.DataFrames.Import
open Axiotypic.Numerics
open Xunit

let private year = Col.Named<int>("year")
let private age = Col.Named<NaInt<int>>("age")
let private weight = Col.Named<float>("weight")

// The weight has one decimal place, and the file has no point.
let private layout =
    FixedWidthLayout
        .Create(recordLength = 10)
        .Field(year, 1, 4)
        .Field(age, 5, 2, "99", "")
        .Field(weight.Import().ConvertFrom<int>(fun tenths -> float tenths / 10.), 7, 4)

let private input (text: string) = new MemoryStream(Encoding.ASCII.GetBytes text)

[<Fact>]
let ``a layout gives typed columns, missing values and converted values`` () =
    task {
        let ct = TestContext.Current.CancellationToken
        use file = input "2023310034\n202499  12\n2024  1005\n"
        let batches = FixedWidthFrames.ReadBatchesAsync(file, layout, 2, ct)
        let years, ages, weights = ResizeArray(), ResizeArray(), ResizeArray()
        use batch = batches.GetAsyncEnumerator ct
        while! batch.MoveNextAsync() do
            years.AddRange(batch.Current.Column year)
            ages.AddRange(batch.Current.Column age)
            weights.AddRange(batch.Current.Column weight)
        Assert.Equal<int>([ 2023; 2024; 2024 ], years)
        Assert.Equal<NaInt<int>>([ NaInt<int> 31; NaInt<int>.Na; NaInt<int>.Na ], ages)
        Assert.Equal<float>([ 3.4; 1.2; 100.5 ], weights)
    }

[<Fact>]
let ``errors give the record, the field and the position`` () =
    use file = input "2023310034\n2024x10034\n20243100"
    let report = FixedWidthFrames.ReadWithReport(file, layout)
    Assert.Equal(1, report.AcceptedCount)
    Assert.Equal<(int * string * int * FrameImportReason) list>(
        [ 1, "age", 5, FrameImportReason.InvalidFormat; 2, "weight", 9, FrameImportReason.WrongRecordLength ],
        [ for issue in report.Issues -> issue.RecordIndex, issue.Column, issue.Position.Value, issue.Reason ]
    )
    let overlap = Assert.Throws<ArgumentException>(fun () -> layout.Field(Col.Named<int>("month"), 4, 2) |> ignore)
    Assert.Contains(
        "Field 'month' covers positions 4 to 5 and overlaps field 'year' at positions 1 to 4",
        overlap.Message
    )
