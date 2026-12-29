// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System
open Axiotypic.DataFrames
open Axiotypic.Plot

/// Reads typed columns from a data frame. A source copies each column the first time that it is asked for, and returns the
/// same copy after that. A value that changes before the first call shows in the figure, and one that changes after it does
/// not. Do not change the frame until you have asked for every column that you need.
[<RequireQualifiedAccess>]
module Source =
    /// A source for the columns that a frame has now. It copies no values yet.
    val ofFrame: frame: IReadOnlyDataFrame -> Source

    /// The column that has a name. An axis with no title takes that name. Raises ArgumentException if no column has the
    /// name, if several do, or if the column holds another type.
    val column<'T when 'T :> IEquatable<'T> and 'T: not null> : name: string -> source: Source -> Column<'T>

    /// The column at a position, counted from zero. Use it when columns share a name or have none. Raises
    /// ArgumentException for a position that the frame does not have, or if the column holds another type.
    val columnAt<'T when 'T :> IEquatable<'T> and 'T: not null> : index: int -> source: Source -> Column<'T>
