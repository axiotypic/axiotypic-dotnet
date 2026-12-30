// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.DataFrames.FSharp.Tests.FrameCombineTests

open System
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.DataFrames.FSharp
open Xunit

let private id = Col.Named<int>("id")
let private site = Col.Named<string>("site")
let private measure = Col.Named<string>("measure")
let private value = Col.Named<float>("value")

let private visits =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| 2; 1; 3 |], "id"),
        ReadOnlySeries.Create([| "B"; "A"; "B" |], "site")
    )

[<Fact>]
let ABlankFeeStillHasARecord () =
    let code = Col.Named<string>("code")
    let visits = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| "A"; "B" |], "site"))
    let fees =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| "B"; "C" |], "code"),
            ReadOnlySeries.Create([| nan; 5. |], "amount")
        )
    let check = visits |> Frame.reconcileKeys JoinRelationship.ManyToOne site code fees
    Assert.Equal(1L, check.PairCount)
    Assert.Equal<int>([| 0 |], check.LeftOnly.Indices)
    Assert.Equal<int>([| 1 |], check.MatchedLeft.Indices)
    Assert.Equal<int>([| 1 |], check.RightOnly.Indices)
    Assert.Equal<int>([| 0 |], check.MatchedRight.Indices)
    let needsFee = visits |> Frame.takeRows check.LeftOnly
    let unusedFees = fees |> Frame.takeRows check.RightOnly
    Assert.Equal<string>([| "A" |], needsFee.Column(site))
    Assert.Equal<string>([| "C" |], unusedFees.Column(code))

[<Fact>]
let FullJoinDistinguishesAMissingFeeFromAMissingRecord () =
    let code = Col.Named<string>("code")
    let visits = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| "A"; "B" |], "site"))
    let fees =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| "B"; "C" |], "code"),
            ReadOnlySeries.Create([| nan; 5. |], "amount")
        )
    let result = visits |> Frame.joinWithPositions JoinKind.Full JoinRelationship.OneToOne 3 site code fees
    let joined = visits |> Frame.join JoinKind.Full JoinRelationship.OneToOne 3 site code fees
    Assert.Equal<int>([| 0; 1; -1 |], result.LeftRows)
    Assert.Equal<int>([| -1; 0; 1 |], result.RightRows)
    for frame in [ result.Frame; joined ] do
        Assert.Equal<string>([| "A"; "B"; "C" |], frame.Column(site))
        Assert.Equal<float>([| nan; nan; 5. |], frame.Column<float>("amount"))

[<Fact>]
let FullJoinCopiesBothRightKeyPartsIntoTheLeftColumns () =
    let code = Col.Named<string>("code")
    let regions =
        ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| "B"; "A" |], "code"), ReadOnlySeries.Create([| 2; 3 |], "id"))
    let keys: (ColumnRef * ColumnRef) list = [ site, code; id, id ]
    let result = visits |> Frame.joinOnWithPositions JoinKind.Full JoinRelationship.OneToOne 4 keys regions
    let joined = visits |> Frame.joinOn JoinKind.Full JoinRelationship.OneToOne 4 keys regions
    Assert.Equal<int>([| 0; 1; 2; -1 |], result.LeftRows)
    Assert.Equal<int>([| 0; -1; -1; 1 |], result.RightRows)
    for frame in [ result.Frame; joined ] do
        Assert.Equal<string>([| "B"; "A"; "B"; "A" |], frame.Column(site))
        Assert.Equal<int>([| 2; 1; 3; 3 |], frame.Column(id))

[<Fact>]
let RightJoinKeepsFeesWithAndWithoutVisits () =
    let code = Col.Named<string>("code")
    let visits = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| "A"; "B" |], "site"))
    let fees =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| "B"; "C" |], "code"),
            ReadOnlySeries.Create([| nan; 5. |], "amount")
        )
    let result = visits |> Frame.joinWithPositions JoinKind.Right JoinRelationship.ManyToOne 2 site code fees
    let joined = visits |> Frame.join JoinKind.Right JoinRelationship.ManyToOne 2 site code fees
    Assert.Equal<int>([| 1; -1 |], result.LeftRows)
    Assert.Equal<int>([| 0; 1 |], result.RightRows)
    for frame in [ result.Frame; joined ] do
        Assert.Equal<string>([| "B"; "C" |], frame.Column(site))
        Assert.Equal<float>([| nan; 5. |], frame.Column<float>("amount"))

[<Fact>]
let RightJoinKeepsUnmatchedPairsInPlaceAndChecksTheOriginalSide () =
    let code = Col.Named<string>("code")
    let regions =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| "A"; "C"; "A"; "B" |], "code"),
            ReadOnlySeries.Create([| 1; 4; 1; 2 |], "id")
        )
    let keys: (ColumnRef * ColumnRef) list = [ site, code; id, id ]
    let result = visits |> Frame.joinOnWithPositions JoinKind.Right JoinRelationship.OneToMany 4 keys regions
    let joined = visits |> Frame.joinOn JoinKind.Right JoinRelationship.OneToMany 4 keys regions
    Assert.Equal<int>([| 1; -1; 1; 0 |], result.LeftRows)
    Assert.Equal<int>([| 0; 1; 2; 3 |], result.RightRows)
    for frame in [ result.Frame; joined ] do
        Assert.Equal<string>([| "A"; "C"; "A"; "B" |], frame.Column(site))
        Assert.Equal<int>([| 1; 4; 1; 2 |], frame.Column(id))
    Assert.Throws<ArgumentException>(
        "right",
        fun () -> visits |> Frame.joinOn JoinKind.Right JoinRelationship.ManyToOne 4 keys regions |> ignore
    )
    |> ignore

[<Fact>]
let MatchedSelectionsKeepTheInputOrderOnEachSide () =
    let sites (values: string array) = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(values, "site"))
    let left = sites [| "A"; "B" |]
    let right = sites [| "B"; "A" |]
    let check = left |> Frame.reconcileKeys JoinRelationship.OneToOne site site right
    Assert.Equal<int>([| 0; 1 |], check.MatchedLeft.Indices)
    Assert.Equal<int>([| 0; 1 |], check.MatchedRight.Indices)
    let pairs = left |> Frame.joinWithPositions JoinKind.Inner JoinRelationship.OneToOne 2 site site right
    Assert.Equal<int>([| 0; 1 |], pairs.LeftRows)
    Assert.Equal<int>([| 1; 0 |], pairs.RightRows)

[<Fact>]
let ARepeatedSiteCountsEveryPairButSelectsEachVisitOnce () =
    let code = Col.Named<string>("code")
    let fees = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| "B"; "B"; "C" |], "code"))
    let check = visits |> Frame.reconcileKeys JoinRelationship.ManyToMany site code fees
    Assert.Equal(4L, check.PairCount)
    Assert.Equal<int>([| 0; 2 |], check.MatchedLeft.Indices)
    Assert.Equal<int>([| 0; 1 |], check.MatchedRight.Indices)
    Assert.Equal<int>([| 1 |], check.LeftOnly.Indices)
    Assert.Equal<int>([| 2 |], check.RightOnly.Indices)

[<Fact>]
let LeftJoinRetainsPositionsAndFillsOnlyTheUnmatchedFee () =
    let costs =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| "B" |], "code"),
            ReadOnlySeries.Create([| NaValue<decimal>.op_Implicit 1.25M |], "fee")
        )
    let code = Col.Named<string>("code")
    let result = visits |> Frame.joinWithPositions JoinKind.Left JoinRelationship.ManyToOne 3 site code costs
    Assert.Equal<int>([| 0; 1; 2 |], result.LeftRows)
    Assert.Equal<int>([| 0; -1; 0 |], result.RightRows)
    let fee = result.Frame.Column<NaValue<decimal>>("fee")
    Assert.Equal(1.25M, fee[0].Value)
    Assert.True(fee[1].IsNa)
    Assert.Equal(1.25M, fee[2].Value)
    let matched = visits |> Frame.join JoinKind.Inner JoinRelationship.ManyToOne 2 site code costs
    Assert.Equal<int>([| 2; 3 |], matched.Column(id))

[<Fact>]
let RepeatedMissingDecimalKeysNeitherMatchNorViolateUniqueness () =
    let key = Col.Named<NaValue<decimal>>("key")
    let missing = NaValue<decimal>.Na
    let present = NaValue<decimal>.op_Implicit 0M
    let keys (values: NaValue<decimal> array) = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(values, "key"))
    let left = keys [| missing; present; missing |]
    let right = keys [| missing; missing; present |]
    let result = left |> Frame.joinWithPositions JoinKind.Left JoinRelationship.OneToOne 3 key key right
    Assert.Equal<int>([| -1; 2; -1 |], result.RightRows)
    let inner = left |> Frame.join JoinKind.Inner JoinRelationship.OneToOne 1 key key right
    Assert.Equal<NaValue<decimal>>([| present |], inner.Column(key))

[<Fact>]
let RepeatedLookupsNeedBothPermissionAndSpace () =
    let sites = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| "B"; "B" |], "site"))
    let join relationship limit = visits.Join(sites, site, site, JoinKind.Left, relationship, limit)
    Assert.Throws<ArgumentException>(fun () -> join JoinRelationship.ManyToOne 5 |> ignore) |> ignore
    Assert.Throws<InvalidOperationException>(fun () -> join JoinRelationship.ManyToMany 4 |> ignore) |> ignore
    Assert.Equal<int>([| 2; 2; 1; 3; 3 |], (join JoinRelationship.ManyToMany 5).Column(id))

[<Fact>]
let AppendAndPivotKeepTheRequestedOrder () =
    let later = visits |> Frame.takeIndices [| 0; 1 |] |> Frame.selectColumns [ site; id ]
    let all = visits |> Frame.takeIndices [| 2 |] |> Frame.appendRows later
    Assert.Equal<int>([| 3; 2; 1 |], all.Column(id))
    let long =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| 3; 3; 1; 1 |], "id"),
            ReadOnlySeries.Create([| "a"; "b"; "a"; "b" |], "measure"),
            ReadOnlySeries.Create([| 5.; nan; 1.; 0. |], "value")
        )
    let wide = long |> Frame.pivotWider measure value 3
    Assert.Equal<float>([| 5.; 1. |], wide.Column<float>("a"))
    let again = wide |> Frame.pivotLonger "measure" "value" [ Col.Named<float>("a"); Col.Named<float>("b") ]
    Assert.Equal<int>(long.Column(id), again.Column(id))
    Assert.Equal<string>(long.Column(measure), again.Column(measure))
    Assert.Equal<float>(long.Column(value), again.Column(value))

[<Fact>]
let RepeatedCellsNeedACombiningFunction () =
    let data =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| "a"; "a" |], "measure"),
            ReadOnlySeries.Create([| 2.; 3. |], "value")
        )
    Assert.Throws<ArgumentException>(fun () -> data.PivotWider(measure, value, 1) |> ignore) |> ignore
    let result = data.PivotWider(measure, value, 1, Func<float, float, float>(fun x y -> x + y))
    Assert.Equal(5., result.Column<float>("a")[0])

[<Fact>]
let BothSiteAndIdMustMatchForARegion () =
    let code = Col.Named<string>("code")
    let regions =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| "B"; "A" |], "code"),
            ReadOnlySeries.Create([| 2; 3 |], "id"),
            ReadOnlySeries.Create([| "North"; "South" |], "region")
        )
        |> Frame.withColumn (Col.Named<string>("region").AllowMissing())
    let keys: (ColumnRef * ColumnRef) list = [ site, code; id, id ]
    let check = visits |> Frame.reconcileKeysOn JoinRelationship.ManyToOne keys regions
    Assert.Equal(1L, check.PairCount)
    Assert.Equal<int>([| 1; 2 |], check.LeftOnly.Indices)
    Assert.Equal<int>([| 1 |], check.RightOnly.Indices)
    Assert.Equal<int>([| 0 |], check.MatchedLeft.Indices)
    Assert.Equal<int>([| 0 |], check.MatchedRight.Indices)
    let result = visits |> Frame.joinOnWithPositions JoinKind.Left JoinRelationship.ManyToOne 3 keys regions
    Assert.Equal<int>([| 0; -1; -1 |], result.RightRows)
    let region = result.Frame.Column<NaValue<string>>("region")
    Assert.Equal("North", region[0].Value)
    Assert.True(region[1].IsNa)
    Assert.True(region[2].IsNa)
    let matched = visits |> Frame.joinOn JoinKind.Inner JoinRelationship.ManyToOne 1 keys regions
    Assert.Equal<int>([| 2 |], matched.Column(id))
