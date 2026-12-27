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
