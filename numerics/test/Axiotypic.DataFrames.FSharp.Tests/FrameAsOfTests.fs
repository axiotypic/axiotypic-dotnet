// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.DataFrames.FSharp.Tests.FrameAsOfTests

open System
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.DataFrames.FSharp
open Xunit

let private participant = Col.Named<string>("participant")
let private visited = Col.Named<DateTimeOffset>("visited")
let private measured = Col.Named<NaValue<DateTimeOffset>>("measured")
let private reading = Col.Named<float>("reading")
let private byParticipant: (ColumnRef * ColumnRef) list = [ (participant, participant) ]
let private start = DateTimeOffset(2024, 2, 29, 9, 0, 0, TimeSpan.Zero)
let private at (minute: int) = start.AddMinutes(float minute)

let private visitsAt rows =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create(rows |> List.map fst |> List.toArray, "participant"),
        ReadOnlySeries.Create(rows |> List.map (snd >> at) |> List.toArray, "visited")
    )

let private readingsAt rows =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create(rows |> List.map (fun (name, _, _) -> name) |> List.toArray, "participant"),
        ReadOnlySeries.Create(rows |> List.map (fun (_, minute, _) -> at minute) |> List.toArray, "measured"),
        ReadOnlySeries.Create(rows |> List.map (fun (_, _, value) -> value) |> List.toArray, "reading")
    )
    |> Frame.withColumn (Col.Named<DateTimeOffset>("measured").AllowMissing())

let private visits = visitsAt [ "A", 4; "B", 5; "A", 6; "A", 9; "A", 10; "C", 6; "A", 13 ]
let private readings = readingsAt [ "A", 1, 10.; "B", 4, 20.; "A", 6, 30.; "A", 6, nan; "A", 12, 50. ]

[<Fact>]
let EachVisitGetsTheLatestReadingOfTheSameParticipant () =
    let latest =
        visits
        |> Frame.joinAsOf ExactTimeHandling.Include (TimeSpan.FromMinutes 3.) 7 visited measured byParticipant readings
    Assert.Equal<int>([| 0..6 |], latest.LeftRows)
    Assert.Equal<int>([| 0; 1; 3; 3; -1; -1; 4 |], latest.RightRows)
    Assert.Equal<DateTimeOffset>(visits.Column(visited), latest.Frame.Column(visited))
    // The visits at minutes 6 and 9 match a reading that has no value. The next two match no reading at all.
    Assert.Equal<float>([| 10.; 20.; nan; nan; nan; nan; 50. |], latest.Frame.Column(reading))
    let times = latest.Frame.Column(measured)
    Assert.Equal<bool>([| true; true; true; true; false; false; true |], times |> Seq.map _.HasValue)
    Assert.Equal(at 6, times[3].Value)

[<Fact>]
let ExactMatchesAndTheAgeLimitAreChosenByTheCaller () =
    let rows exactTimes maxAge =
        (visits |> Frame.joinAsOf exactTimes maxAge 7 visited measured byParticipant readings).RightRows
    Assert.Equal<int>([| 0; 1; -1; 3; -1; -1; 4 |], rows ExactTimeHandling.Exclude (TimeSpan.FromMinutes 3.))
    Assert.Equal<int>([| 0; 1; 0; 3; 3; -1; 4 |], rows ExactTimeHandling.Exclude TimeSpan.MaxValue)
    Assert.Equal<int>([| -1; -1; 3; -1; -1; -1; -1 |], rows ExactTimeHandling.Include TimeSpan.Zero)

[<Fact>]
let AnEmptyKeyListPutsEveryRowOnOneTimeline () =
    let visits = visitsAt [ "A", 4; "B", 5; "C", 6 ]
    let readings = readings |> Frame.dropColumns [ participant ]
    let latest = visits |> Frame.joinAsOf ExactTimeHandling.Include TimeSpan.MaxValue 3 visited measured [] readings
    Assert.Equal<int>([| 1; 1; 3 |], latest.RightRows)

[<Fact>]
let EveryKeyPairMustMatch () =
    let known (site: string) = NaValue<string>.op_Implicit site
    let unknown = NaValue<string>.Na
    let withSite (name: string) (sites: NaValue<string> array) frame =
        frame |> Frame.withSeries (ReadOnlySeries.Create(sites, name))
    let visits = visitsAt [ "A", 4; "A", 5; "A", 6 ] |> withSite "site" [| known "North"; known "South"; unknown |]
    let readings =
        readingsAt [ "A", 1, 10.; "A", 2, 20.; "A", 3, 30. ]
        |> withSite "place" [| known "South"; known "North"; unknown |]
    let keys: (ColumnRef * ColumnRef) list =
        [ participant, participant; Col.Named<NaValue<string>>("site"), Col.Named<NaValue<string>>("place") ]
    let latest = visits |> Frame.joinAsOf ExactTimeHandling.Include TimeSpan.MaxValue 3 visited measured keys readings
    Assert.Equal<int>([| 1; 0; -1 |], latest.RightRows)

[<Fact>]
let ErrorsNameTheSideAndTheLimit () =
    let join maxRows readings visits =
        visits
        |> Frame.joinAsOf ExactTimeHandling.Include TimeSpan.MaxValue maxRows visited measured byParticipant readings
        |> ignore
    let late = visitsAt [ "A", 4; "B", 1; "A", 3 ]
    let error = Assert.Throws<ArgumentException>("left", fun () -> late |> join 3 readings)
    Assert.Contains("from row 0 to row 2", error.Message, StringComparison.Ordinal)
    let unsorted = readingsAt [ "B", 4, 1.; "A", 5, 2.; "A", 4, 3. ]
    let error = Assert.Throws<ArgumentException>("right", fun () -> visits |> join 7 unsorted)
    Assert.Contains("from row 1 to row 2", error.Message, StringComparison.Ordinal)
    Assert.Throws<InvalidOperationException>(fun () -> visits |> join 6 readings) |> ignore
