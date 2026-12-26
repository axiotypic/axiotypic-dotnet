// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System
open System.Collections.Immutable
open System.Numerics.Tensors
open Axiotypic.Plot

[<RequireQualifiedAccess>]
module Column =
    let ofArray (values: 'T array) : Column<'T> = Column.Copy values

    let ofImmutableArray (values: ImmutableArray<'T>) : Column<'T> = Column.Share values

    let ofMasked (present: bool array) (values: 'T array) : Column<'T> = Column.Copy(values, present)

    let ofOptions (values: 'T option array) : Column<'T> =
        ArgumentNullException.ThrowIfNull(values, nameof values)

        // The column holds the placeholder but ignores it, because its flag is false.
        Column.Copy(Array.map (Option.defaultValue Unchecked.defaultof<'T>) values, Array.map Option.isSome values)

    let ofValueOptions (values: 'T voption array) : Column<'T> =
        ArgumentNullException.ThrowIfNull(values, nameof values)

        Column.Copy(
            Array.map (ValueOption.defaultValue Unchecked.defaultof<'T>) values,
            Array.map ValueOption.isSome values
        )

    let ofTensor (values: inref<ReadOnlyTensorSpan<'T>>) : Column<'T> = Column.FromTensor &values
