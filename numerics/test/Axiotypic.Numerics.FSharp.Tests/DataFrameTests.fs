// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.FSharp.Tests.DataFrameTests

open System
open Axiotypic.Collections.Generic
open Axiotypic.Numerics
open Xunit

// The declared type of each frame checks that the call compiles without an upcast or a type argument.

[<Fact>]
let ``a read-only frame takes its columns as arguments`` () =
    let age = ReadOnlySeries.Create([| 34; 51 |], "age")
    let income = ReadOnlySeries.Create([| 31.5; 48.0 |], "income")
    let frame: ReadOnlyDataFrame = ReadOnlyDataFrame.Create(age, income)
    Assert.Equal<ReadOnlySeries>([| age :> ReadOnlySeries; income |], frame)
    Assert.Same(age, Assert.Single(ReadOnlyDataFrame.Create age))
    Assert.Empty(ReadOnlyDataFrame.Create())
    let pair first second = ReadOnlyDataFrame.Create(first, second)
    Assert.Equal(2, (pair age income).Count)

[<Fact>]
let ``a read-only frame takes an array or a span of columns`` () =
    let age = ReadOnlySeries.Create([| 34; 51 |], "age")
    let income = ReadOnlySeries.Create([| 31.5; 48.0 |], "income")
    let columns: ReadOnlySeries array = [| age; income |]
    Assert.Equal<ReadOnlySeries>(columns, ReadOnlyDataFrame.Create columns)
    Assert.Equal<ReadOnlySeries>(columns, columns |> ReadOnlyDataFrame.Create)
    Assert.Equal<ReadOnlySeries>(columns, ReadOnlyDataFrame.Create(ReadOnlySpan columns))
    Assert.Equal<ReadOnlySeries>(columns, ReadOnlyDataFrame.Create(ReadOnlySpan [| age :> ReadOnlySeries; income |]))
    Assert.Equal<ReadOnlySeries>(columns, ReadOnlyDataFrame.Create [| for column in columns -> column |])
    let missing: ReadOnlySeries array | null = null
    Assert.Empty(ReadOnlyDataFrame.Create missing)

[<Fact>]
let ``a mutable frame takes its columns as arguments, an array, a span or a list`` () =
    let age = Series.Create([| 34; 51 |], "age")
    let income = Series.Create([| 31.5; 48.0 |], "income")
    let columns: Series array = [| age; income |]
    let frame: DataFrame = DataFrame.Create(age, income)
    Assert.Equal<Series>(columns, frame)
    Assert.Same(age, Assert.Single(DataFrame.Create age))
    Assert.Empty(DataFrame.Create())
    Assert.Equal<Series>(columns, DataFrame.Create columns)
    Assert.Equal<Series>(columns, DataFrame.Create(ReadOnlySpan columns))
    let missing: Series array | null = null
    Assert.Empty(DataFrame.Create missing)
    let list = ListCollection<Series>(columns)
    Assert.Equal<Series>(columns, DataFrame.Create list)
    Assert.Equal("named", DataFrame.Create(list, "named").Name)
