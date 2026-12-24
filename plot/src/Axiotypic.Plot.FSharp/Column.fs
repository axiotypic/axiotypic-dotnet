// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System.Collections.Immutable
open System.Numerics.Tensors
open Axiotypic.Plot

[<RequireQualifiedAccess>]
module Column =
    let ofArray (values: 'T array) : Column<'T> = Column.Copy values

    let ofImmutableArray (values: ImmutableArray<'T>) : Column<'T> = Column.Share values

    let ofTensor (values: inref<ReadOnlyTensorSpan<'T>>) : Column<'T> = Column.FromTensor &values
