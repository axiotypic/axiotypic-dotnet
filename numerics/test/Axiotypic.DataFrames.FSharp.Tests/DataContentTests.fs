// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.DataFrames.FSharp.Tests.DataContentTests

open System
open System.IO
open Axiotypic
open Axiotypic.Content
open Axiotypic.Numerics
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Xunit

let private frame =
    let day = DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc)
    let dose = [| NaFloat<float>.op_Implicit 0.125; NaFloat<float>.Na |]

    let level = [| NaValue<string>.op_Implicit "low"; NaValue<string>.Na |]

    DataFrame.Create(
        Series.Create(dose, "dose"),
        Series.Create([| 1.5; nan |], "x"),
        Series.Create([| "north"; Unchecked.defaultof<string> |], "site"),
        Series.Create(level, "group", CategorySet<NaValue<string>>([| level[0] |])),
        Series.Create([| day; day.AddDays 1. |], "day")
    )

let private expected =
    [
        " dose    x  site   group  day"
        "-----  ---  -----  -----  ----------"
        "0.125  1.5  north  low    2026-12-08"
        "   NA  NaN  NULL   NA     2026-12-09"
        ""
        "2 rows and 5 columns."
        ""
    ]
    |> String.concat "\n"

[<Fact>]
let ``a frame prints as text`` () =
    use output = new StringWriter(NewLine = "\n")

    do
        use page = new TextContentWriter(output)
        page.Write frame

    Assert.Equal(expected, output.ToString())
    Assert.Equal(expected, string frame)
    Assert.Equal(expected, TextContentWriter.Render(frame.AsReadOnly()))

[<Fact>]
let ``a frame prints at a terminal`` () =
    use output = new StringWriter(NewLine = "\n")

    do
        use page = new ConsoleContentWriter(output, Terminal = TerminalSettings(Width = 30, UsesEscapes = true))

        page.Write frame

    let text = output.ToString()
    Assert.All(text.Split '\n', (fun line -> Assert.True(line.Length <= 30, line)))
    Assert.Contains("0.125", text)
    Assert.Contains("not fit", text)

[<Fact>]
let ``a series and its statistics print`` () =
    let series = Series.Create([| 1.; 2. |], "x")
    Assert.Equal("x\n-\n1\n2\n\n2 values.\n", string series)
    let statistics = Stats.Describe<float>(ReadOnlySpan [| 1.; 2. |])
    Assert.Contains("Median                   1.5\n", string statistics)
