// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.FSharp

open System
open Axiotypic.Numerics

[<RequireQualifiedAccess>]
module Frame =
    let column (reference: ColumnRef<'T>) (frame: IReadOnlyDataFrame) = frame.Column reference

    let columnNamed<'T when 'T :> IEquatable<'T>> (name: string) (frame: IReadOnlyDataFrame) = frame.Column<'T> name

    let columnAt<'T when 'T :> IEquatable<'T>> (index: int) (frame: IReadOnlyDataFrame) = frame.Column<'T> index

    let schema (fields: IFrameField list) = FrameSchema.Create(List.toArray fields)

    let describeColumns (frame: IReadOnlyDataFrame) = frame.DescribeColumns()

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
