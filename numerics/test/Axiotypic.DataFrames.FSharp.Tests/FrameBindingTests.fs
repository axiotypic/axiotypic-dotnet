// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.DataFrames.FSharp.Tests.FrameBindingTests

open System
open Axiotypic
open Axiotypic.Collections.Generic
open Axiotypic.DataFrames
open Axiotypic.DataFrames.FSharp
open Xunit

[<Fact>]
let ``a mixed list binds the same references in either order`` () =
    let hours = Col.Named<float>("hours")
    let site = Col.Named<string>("site")
    let schema = Frame.schema [ site; hours ]
    let times = Series.Create([| 1.0; 3.0 |], "hours")
    let frame = DataFrame.Create(times, Series.Create([| "A"; "B" |], "site"))
    let other =
        ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| "C" |], "site"), ReadOnlySeries.Create([| 4.0 |], "hours"))

    let bound = frame |> Frame.bindExact schema
    let values: IReadOnlySeries<float> = bound.Column hours
    Assert.Same(times, values)
    Assert.Same(times, frame.Column hours)
    Assert.Same(times, frame.Column<float>("hours"))
    Assert.Same(times, frame |> Frame.columnNamed<float> "hours")
    Assert.Equal("C", (other |> Frame.column site)[0])
    Assert.Equal(4.0, (other |> Frame.bind schema).Column(hours)[0])
    Assert.True((other |> Frame.checkExact schema).IsValid)
    Assert.Equal(2, bound.RowCount)

    times[0] <- 9.
    frame["hours"] <- Series.Create([| 5.; 6. |])
    Assert.Equal(9., values[0])
    Assert.Equal(5., (frame |> Frame.column hours)[0])

[<Fact>]
let ``a shared list can change the length of a column between bindings`` () =
    let hours = Col.Named<float>("hours")
    let schema = Frame.schema [ hours ]
    let columns = ListCollection<Series>()
    columns.Add(Series.Create([| 1; 2 |], "id"))
    columns.Add(Series.Create([| 2.; 4. |], "hours"))
    let frame = DataFrame(columns, "visits")
    let original = frame |> Frame.bind schema

    columns[1] <- Series.Create([| 5. |], "hours")
    Assert.Throws<ArgumentException>("frame", fun () -> frame |> Frame.check schema |> ignore) |> ignore
    Assert.Throws<ArgumentException>("frame", fun () -> frame |> Frame.bind schema |> ignore) |> ignore
    Assert.Equal(4., original.Column(hours)[1])

    columns[0] <- Series.Create([| 1 |], "id")
    let updated = frame |> Frame.bind schema
    Assert.Equal(1, updated.RowCount)
    Assert.Equal(5., updated.Column(hours)[0])

[<Fact>]
let ``name ambiguity comes before type and positions still work`` () =
    let first = ReadOnlySeries.Create([| 2 |], "hours")
    let second = ReadOnlySeries.Create([| 2.0 |], "hours")
    let frame = ReadOnlyDataFrame.Create(first, ReadOnlySeries.Create([| 7 |]), second)
    let hours = Col.Named<float>("hours")
    let error = Assert.Throws<ArgumentException>(fun () -> frame.Column hours |> ignore)
    Assert.Contains("0 and 2", error.Message, StringComparison.Ordinal)
    Assert.Same(first, frame["hours"])
    Assert.Same(second, frame.Column<float>(2))
    Assert.Equal(7, (frame |> Frame.columnAt<int> 1)[0])
    let descriptions = frame |> Frame.describeColumns
    Assert.Null(descriptions[1].Name)

    let schema = FrameSchema.Create(hours, Col.Named<int>("Hours"))
    let report = frame.Check(schema, exact = true)
    Assert.False(report.IsValid)
    Assert.Equal(FrameIssueCode.Ambiguous, report.Issues[0].Code)
    Assert.Equal(FrameIssueCode.Missing, report.Issues[1].Code)
    Assert.Equal(FrameIssueCode.Unexpected, report.Issues[2].Code)
    Assert.Throws<ArgumentException>(fun () -> frame.Bind(schema) |> ignore) |> ignore

[<Fact>]
let ``decimal and missing decimal are distinct even without rows`` () =
    let fee = Col.Named<NaValue<decimal>>("fee")
    let schema = FrameSchema.Create(fee)
    let plain = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(Array.empty<decimal>, "fee"))
    let mismatch = Assert.Single((plain |> Frame.check schema).Issues)
    Assert.Equal(FrameIssueCode.WrongType, mismatch.Code)
    Assert.Equal(typeof<decimal>, mismatch.ActualType)
    Assert.Equal(typeof<NaValue<decimal>>, mismatch.ExpectedType)

    let values = ReadOnlySeries.Create([| NaValue<decimal>.Na |], "fee")
    let frame = ReadOnlyDataFrame.Create(values)
    Assert.True(frame.Check(schema).IsValid)
    let fees = frame.Bind(schema).Column fee
    Assert.True(fees[0].IsNa)
    Assert.Throws<ArgumentException>(fun () -> Col.Named<Guid>("key") |> ignore) |> ignore
    Assert.Throws<ArgumentException>(fun () -> Col.Named<string>(" ") |> ignore) |> ignore

[<Fact>]
let ``an optional column is None only when no column has the name`` () =
    let hours = Col.Named<float>("hours")
    let times = Series.Create([| nan; nan |], "hours")
    let mutableFrame =
        DataFrame.Create(
            times,
            Series.Create([| "A"; "B" |], "site"),
            Series.Create([| 1; 2 |], "twice"),
            Series.Create([| 1.; 2. |], "twice")
        )
    let frames: IReadOnlyDataFrame list = [ mutableFrame; mutableFrame.AsReadOnly() ]

    for frame in frames do
        // Every value is missing, but the column is there.
        match frame |> Frame.tryColumn hours with
        | Some column -> Assert.Same(frame[0], column)
        | None -> failwith "The column is present."

        Assert.True((frame |> Frame.tryColumn (Col.Named<float>("weight"))).IsNone)

        for name in [ "site"; "twice" ] do
            let optional = Col.Named<float>(name)
            let required = Assert.Throws<ArgumentException>("frame", fun () -> frame |> Frame.column optional |> ignore)
            let error = Assert.Throws<ArgumentException>("frame", fun () -> frame |> Frame.tryColumn optional |> ignore)
            Assert.Equal(required.Message, error.Message)

    // The C# methods return a pair in F#.
    let found, column = mutableFrame.TryGetColumn hours
    Assert.True found
    Assert.Same(times, column)
    let found, _ = mutableFrame.TryGetColumn<float> "weight"
    Assert.False found

[<Fact>]
let ``missing storage and missing values are separate questions`` () =
    let hours = Col.Named<float>("hours")
    let times = Series.Create([| 0.; nan; infinity |], "hours")
    let counts = ReadOnlySeries.Create([| 0; 1; 2 |], "count")
    let frame = ReadOnlyDataFrame.Create(times.AsReadOnly(), counts)
    Assert.True(times.CanStoreMissing())
    Assert.False(counts.CanStoreMissing())
    let allowed = frame |> Frame.withColumn (Col.Named<int>("count").AllowMissing())
    Assert.True(allowed[1].CanStoreMissing())

    let gaps = frame |> Frame.selectRows (hours.IsMissing())
    Assert.Equal<int>([| 1 |], gaps.Indices)
    let profile = frame |> Frame.profile
    Assert.Equal(profile[0].MissingCount, gaps.Count)
