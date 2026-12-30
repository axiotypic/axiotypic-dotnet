// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.DataFrames.Spss.FSharp.Tests.SpssTests

open System
open System.IO
open System.Text
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.DataFrames.Import
open Axiotypic.DataFrames.Spss
open Xunit

let private survey () = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "survey.sav"))

// The values are those in numerics/samples/SpssSurvey/fixture/survey.json, which pyreadstat wrote.
[<Fact>]
let ``reads typed columns and their descriptions`` () =
    use file = survey ()
    let data = SpssFrames.Read file
    let clinic = data.Frame.Column(Col.Named<string> "clinic")
    let visit = data.Frame.Column(Col.Named<NaValue<DateOnly>> "visit")
    let height = Col.Named<float> "größe"
    Assert.Equal("Clinic survey", data.Label)
    Assert.Null data.WeightColumn
    Assert.Equal(7, data.Frame.RowCount)
    Assert.Equal("A", clinic[0])
    Assert.Equal(DateOnly(2024, 2, 29), visit[0].Value)
    Assert.True visit[2].IsNa
    Assert.Equal(171.0, data.Frame.Column(height)[0])
    Assert.Equal("DATE11", data.Variable("visit").Format)
    Assert.Equal(data.Variables[5], data.Variable height)

[<Fact>]
let ``reads codes, labels and reasons`` () =
    use file = survey ()
    let data = SpssFrames.Read file
    let satisfaction = Col.Named<float> "satisfaction"
    let described = data.Variable satisfaction
    let missing =
        [
            for code in described.Codes do
                if code.IsMissing then code.Value.ToFloat64(), code.Label
        ]
    Assert.Equal<(float * (string | null)) list>([ 98.0, "Don't know"; 99.0, "Refused" ], missing)
    Assert.Equal("Very poor", data.Frame.Column(satisfaction).ValueLabels[1.0])

    match described.ReasonColumn with
    | null -> failwith "The survey declares missing codes."
    | name ->
        let reasons = data.Frame.Column(Col.Named<NaValue<string>> name)
        let present =
            [
                for reason in reasons do
                    if not reason.IsNa then reason.Value
            ]
        Assert.Equal<string list>([ "Don't know"; "Refused" ], List.sort present)

    let range = data.Variable("wait").MissingRange
    Assert.Equal(Nullable(SpssMissingRange(900.0, 999.0)), range)
    let options = SpssOptions(MissingCodes = SpssMissingCodes.Keep, ReasonSuffix = "_why")
    use again = survey ()
    Assert.Equal(6, SpssFrames.Read(again, options).Frame.ColumnCount)

[<Fact>]
let ``takes options and a token`` () =
    task {
        let token = TestContext.Current.CancellationToken
        use first = survey ()
        let! data = SpssFrames.ReadAsync(first, token)
        Assert.Equal(6, data.Variables.Count)

        use second = survey ()
        let options =
            SpssOptions(
                Encoding = Encoding.UTF8,
                DropTimeFromDates = true,
                Limits = FrameImportOptions(MaxRows = 6),
                MaxBytes = 10_000L
            )
        let read () = SpssFrames.ReadAsync(second, options, token) :> Threading.Tasks.Task
        let! error = Assert.ThrowsAsync<InvalidOperationException>(read)
        Assert.Contains("6 rows", error.Message)
    }
