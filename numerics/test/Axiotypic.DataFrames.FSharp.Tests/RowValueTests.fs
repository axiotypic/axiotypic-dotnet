// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.DataFrames.FSharp.Tests.RowValueTests

open System
open Axiotypic
open Axiotypic.DataFrames
open Xunit

[<Fact>]
let ``a typed cell keeps the kind of a time and the offset of an arrival`` () =
    let nine = DateTime(2024, 5, 1, 9, 0, 0, DateTimeKind.Local)
    let halfPastMidnight = DateTimeOffset(2024, 5, 1, 0, 30, 0, TimeSpan.FromHours 1.)
    let opened = Series.Create([| nine |], "opened")
    let arrived = Series.Create([| halfPastMidnight |], "arrived")
    let frame = DataFrame.Create(opened, arrived)
    let row = frame.Rows[0]
    let readOnlyRow = frame.AsReadOnly().Rows[0]

    for value in [ row.GetValue<DateTime>(0); readOnlyRow.GetValue<DateTime>(0); frame.Column<DateTime>("opened")[0] ] do
        Assert.Equal(nine.Ticks, value.Ticks)
        Assert.Equal(DateTimeKind.Local, value.Kind)

    for value in
        [
            row.GetValue<DateTimeOffset>(1)
            readOnlyRow.GetValue<DateTimeOffset>(1)
            frame.Column<DateTimeOffset>("arrived")[0]
        ] do
        Assert.True(value.EqualsExact halfPastMidnight)

    let shifted = row[1].ToDateTimeOffset()
    Assert.True(shifted.EqualsExact(DateTimeOffset(2024, 4, 30, 23, 30, 0, TimeSpan.Zero)))

[<Fact>]
let ``a typed cell of a column that allows NA is present or missing`` () =
    let nine = DateTime(2024, 5, 1, 9, 0, 0, DateTimeKind.Unspecified)
    let times = [| NaValue<DateTime>.op_Implicit nine; NaValue<DateTime>.Na |]
    let frame = DataFrame.Create(Series.Create(times, "opened"))
    let present = frame.Rows[0].GetValue<NaValue<DateTime>>(0)
    Assert.Equal(nine.Ticks, present.Value.Ticks)
    Assert.Equal(DateTimeKind.Unspecified, present.Value.Kind)
    Assert.True(frame.Rows[1].GetValue<NaValue<DateTime>>(0).IsNa)
