// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.DataFrames.FSharp.Tests.DataFrameTests

open System
open Axiotypic.Collections.Generic
open Axiotypic.Numerics
open Axiotypic.DataFrames
open Axiotypic.Statistics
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

[<Fact>]
let ``integer statistics keep fractions and accept a fractional center`` () =
    let values = [| 1; 2 |]
    let series = Series.Wrap values
    let mean = series.MeanAsDouble()
    Assert.Equal(1.5, mean)
    Assert.Equal(0.5, series.VarianceAsDouble(Nullable mean))
    Assert.Equal(0.25, series.PopulationVarianceAsDouble())
    Assert.Equal(1.25, series.Quantile<int, float>(0.25))
    Assert.Equal(1, series.Mean<int>())
    Assert.Equal(1.5, series.Mean<int, float>())
    Assert.Equal(0.5, series.Variance<int, float>())
    let span = ReadOnlySpan values
    Assert.Equal(1.5, Stats.MeanAsDouble span)
    Assert.Equal(0.625, Stats.VarianceAsDouble(span, Nullable 1.25))
    Assert.Equal(0.25, Stats.PopulationVarianceAsDouble span)
    Assert.Equal(1.5, Sequence.MeanAsDouble values)
    Assert.Equal(0.5, Sequence.VarianceAsDouble values)
    Assert.Equal(0.3125, Sequence.PopulationVarianceAsDouble(values, Nullable 1.25))

[<Fact>]
let ``sharing a column preserves its original name and copied values`` () =
    let values = [| 1; 2 |]
    let source = Series.Wrap(values, "original")
    let copy = Series.Copy values
    let slice = source.CopySlice(0, 1)
    let shared = source.SliceWithCopiedMetadata(0, 1)
    let first = DataFrame.Create source
    let second = DataFrame()
    second.SetSharedColumn("other", source)
    let view = second.AsReadOnly()
    values[0] <- 3
    Assert.Equal(1, copy[0])
    Assert.Equal(1, slice[0])
    Assert.Equal(3, shared[0])
    Assert.Equal("original", first[0].Name)
    Assert.Equal("other", view[0].Name)
    Assert.Equal(2, second.RowCount)
    Assert.Equal(1, second.ColumnCount)
    Assert.Equal(second.RowCount, view.RowCount)
    Assert.Equal(second.ColumnCount, view.ColumnCount)
    let colors = Series.Repeat("red", 2)
    Assert.Equal("red", colors[1])
    colors.ValueLabels.Add("red", "Red")

    match colors.ValueLabels.TryGetValue "Red" with
    | true, color -> Assert.Equal("red", color)
    | _ -> Assert.Fail("Expected a value for Red")

[<Fact>]
let ``a reserved integer fails and an absent one converts to NA`` () =
    let ok, value = NaInt<int>.TryFromValue 42
    Assert.True(ok)
    Assert.Equal(NaInt<int>.FromValue 42, value)
    let accepted, _ = NaInt<int>.TryFromValue Int32.MaxValue
    Assert.False(accepted)
    let missing: NaInt<int> = NaInt<int>.op_Implicit(Nullable<int>())
    Assert.True(missing.IsNa)
