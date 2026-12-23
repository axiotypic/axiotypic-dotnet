// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System.Collections.Immutable
open Axiotypic.Plot

/// Makes columns, which are a figure's own copy of the caller's data.
[<RequireQualifiedAccess>]
module Column =
    /// Copies an array. A later change to the array does not change the column.
    val ofArray: values: 'T array -> Column<'T> when 'T: not null

    /// Keeps the storage of an immutable array, with no copy.
    val ofImmutableArray: values: ImmutableArray<'T> -> Column<'T> when 'T: not null
