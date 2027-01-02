// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// The values that the design pages assume the reader already has.
module Context

open System.Collections.Immutable
open System.IO
open Axiotypic.Drawing
open Axiotypic.DataFrames
open Axiotypic.Plot
open Axiotypic.Typography

let private given<'T> : 'T = failwith "The examples are compiled and never run."

let fontStream: Stream = given
let output: Stream = given
let report: Stream = given
let svg: Stream = given
let png: Stream = given
let face: FontFace = given
let style: TextStyle = given
let label: string = given
let cancellationToken: System.Threading.CancellationToken = given
let picture: Picture = given
let figure: Figure = given
let prepared: PreparedFigure = given
let frame: IReadOnlyDataFrame = given
let x: int[] = given
let y: float[] = given

// The rest are for the table of typed input paths.
type Row = { Time: System.DateTimeOffset; Value: decimal }

let times: Series<int64> = given
let prices: Series<decimal> = given
let values: float[] = given
let start: int = given
let finish: int = given
let immutableValues: ImmutableArray<float> = given
let source: Source = given
let readings: float voption[] = given
let groups: (string | null)[] = given
let stageNames: string[] = given
let stageOrder: string[] = given
let present: bool[] = given
let points: DataPoint<float>[] = given
let rows: Row[] = given
