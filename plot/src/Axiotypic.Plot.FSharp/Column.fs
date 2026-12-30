// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System
open System.Collections.Immutable
open System.Numerics.Tensors
open System.Runtime.InteropServices
open Axiotypic.Plot

[<RequireQualifiedAccess>]
module Column =
    let ofArray (values: 'T array) : Column<'T> = Column.Copy values

    let ofImmutableArray (values: ImmutableArray<'T>) : Column<'T> = Column.Share values

    let ofMasked (present: bool array) (values: 'T array) : Column<'T> = Column.Copy(values, present)

    let inline private copyOptions read (values: 'Option array) : Column<'T> =
        ArgumentNullException.ThrowIfNull(values, nameof values)

        let copy = Array.zeroCreate<'T> values.Length
        let mutable present = Array.empty<bool>

        for row = 0 to values.Length - 1 do
            match read values[row] with
            | ValueSome value -> copy[row] <- value
            | ValueNone ->
                if present.Length = 0 then present <- Array.create values.Length true
                present[row] <- false

        // Only absent options need a mask. The column itself checks for missing values such as NaN.
        if present.Length = 0 then
            Column.Share(ImmutableCollectionsMarshal.AsImmutableArray copy)
        else
            Column.Copy(copy, present)

    let ofOptions (values: 'T option array) : Column<'T> = copyOptions ValueOption.ofOption values

    let ofValueOptions (values: 'T voption array) : Column<'T> = copyOptions id values

    let ofTensor (values: inref<ReadOnlyTensorSpan<'T>>) : Column<'T> = Column.FromTensor &values
