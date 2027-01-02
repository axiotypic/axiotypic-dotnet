// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.FSharp

open System
open Axiotypic.DataFrames

[<RequireQualifiedAccess>]
module Frame =
    let column (reference: ColumnRef<'T>) (frame: IReadOnlyDataFrame) = frame.Column reference

    let tryColumn (reference: ColumnRef<'T>) (frame: IReadOnlyDataFrame) =
        // The column is null only when no column has the name.
        let _, column = frame.TryGetColumn reference
        Option.ofObj column

    let columnNamed<'T when 'T :> IEquatable<'T>> (name: string) (frame: IReadOnlyDataFrame) = frame.Column<'T> name

    let columnAt<'T when 'T :> IEquatable<'T>> (index: int) (frame: IReadOnlyDataFrame) = frame.Column<'T> index

    let schema (fields: IFrameField list) = FrameSchema.Create(List.toArray fields)

    let describeColumns (frame: IReadOnlyDataFrame) = frame.DescribeColumns()

    let profile (frame: IReadOnlyDataFrame) = frame.Profile()

    let check (schema: FrameSchema) (frame: IReadOnlyDataFrame) = frame.Check(schema)

    let checkExact (schema: FrameSchema) (frame: IReadOnlyDataFrame) = frame.Check(schema, exact = true)

    let bind (schema: FrameSchema) (frame: IReadOnlyDataFrame) = frame.Bind(schema)

    let bindExact (schema: FrameSchema) (frame: IReadOnlyDataFrame) = frame.Bind(schema, exact = true)

    let selectColumns (columns: ColumnRef list) (frame: IReadOnlyDataFrame) = frame.SelectColumns(List.toArray columns)

    let dropColumns (columns: ColumnRef list) (frame: IReadOnlyDataFrame) = frame.DropColumns(List.toArray columns)

    let renameColumn (column: ColumnRef) (name: string) (frame: IReadOnlyDataFrame) = frame.RenameColumn(column, name)

    let renameColumnAt (index: int) (name: string) (frame: IReadOnlyDataFrame) = frame.RenameColumn(index, name)

    let withColumn (expression: ColumnExpression) (frame: IReadOnlyDataFrame) = frame.WithColumn(expression)

    let withSeries (column: IReadOnlySeries<'T>) (frame: IReadOnlyDataFrame) = frame.WithColumn(column)

    let selectRows (predicate: RowPredicate) (frame: IReadOnlyDataFrame) = frame.SelectRows(predicate)

    let selectMask (mask: bool array) (frame: IReadOnlyDataFrame) = frame.SelectRows(mask)

    let takeRows (selection: RowSelection) (frame: IReadOnlyDataFrame) = frame.TakeRows(selection)

    let takeIndices (indices: int array) (frame: IReadOnlyDataFrame) = frame.TakeRows(indices)

    let filterRows (predicate: RowPredicate) (frame: IReadOnlyDataFrame) = frame.FilterRows(predicate)

    let filterMask (mask: bool array) (frame: IReadOnlyDataFrame) = frame.FilterRows(mask)

    let sliceRows (start: int) (length: int) (frame: IReadOnlyDataFrame) = frame.SliceRows(start, length)

    let snapshot (frame: IReadOnlyDataFrame) = frame.Snapshot()

    let dropMissing (columns: ColumnRef list) (frame: IReadOnlyDataFrame) = frame.DropMissing(List.toArray columns)

    let sortRows (order: RowSort list) (frame: IReadOnlyDataFrame) = frame.SortRows(List.toArray order)

    let distinctRows keep (keys: ColumnRef list) (frame: IReadOnlyDataFrame) =
        frame.DistinctRows(keep, List.toArray keys)

    let groupByColumns (keys: ColumnRef list) (frame: IReadOnlyDataFrame) = frame.GroupByColumns(List.toArray keys)

    let duplicateRows (groups: FrameGroups) = groups.DuplicateRows()

    let members group (groups: FrameGroups) = groups.Members(group)

    let summarize (summaries: GroupSummary list) (groups: FrameGroups) = groups.Summarize(List.toArray summaries)

    let appendRows (second: IReadOnlyDataFrame) (frame: IReadOnlyDataFrame) = frame.AppendRows(second)

    let join
        kind
        relationship
        maxRows
        (leftKey: ColumnRef<'T>)
        (rightKey: ColumnRef<'T>)
        (right: IReadOnlyDataFrame)
        (left: IReadOnlyDataFrame)
        =
        left.Join(right, leftKey, rightKey, kind, relationship, maxRows)

    let joinWithPositions
        kind
        relationship
        maxRows
        (leftKey: ColumnRef<'T>)
        (rightKey: ColumnRef<'T>)
        (right: IReadOnlyDataFrame)
        (left: IReadOnlyDataFrame)
        =
        left.JoinWithPositions(right, leftKey, rightKey, kind, relationship, maxRows)

    let private pairs (keys: (ColumnRef * ColumnRef) list) =
        keys |> List.map (fun (a, b) -> struct (a, b)) |> List.toArray

    let reconcileKeys
        relationship
        (leftKey: ColumnRef<'T>)
        (rightKey: ColumnRef<'T>)
        (right: IReadOnlyDataFrame)
        (left: IReadOnlyDataFrame)
        =
        left.ReconcileKeys(right, leftKey, rightKey, relationship)

    let reconcileKeysOn relationship keys (right: IReadOnlyDataFrame) (left: IReadOnlyDataFrame) =
        left.ReconcileKeys(right, pairs keys, relationship)

    let joinOn kind relationship maxRows keys (right: IReadOnlyDataFrame) (left: IReadOnlyDataFrame) =
        left.Join(right, pairs keys, kind, relationship, maxRows)

    let joinOnWithPositions kind relationship maxRows keys (right: IReadOnlyDataFrame) (left: IReadOnlyDataFrame) =
        left.JoinWithPositions(right, pairs keys, kind, relationship, maxRows)

    let joinAsOf
        exactTimes
        (maxAge: TimeSpan)
        maxRows
        (leftTime: ColumnRef)
        (rightTime: ColumnRef)
        keys
        (right: IReadOnlyDataFrame)
        (left: IReadOnlyDataFrame)
        =
        left.JoinAsOf(right, struct (leftTime, rightTime), pairs keys, exactTimes, maxAge, maxRows)

    let pivotLonger namesTo valuesTo (columns: ColumnRef<'T> list) (frame: IReadOnlyDataFrame) =
        frame.PivotLonger(namesTo, valuesTo, List.toArray columns)

    let pivotWider (namesFrom: ColumnRef<string>) (valuesFrom: ColumnRef<'T>) maxColumns (frame: IReadOnlyDataFrame) =
        frame.PivotWider(namesFrom, valuesFrom, maxColumns)
