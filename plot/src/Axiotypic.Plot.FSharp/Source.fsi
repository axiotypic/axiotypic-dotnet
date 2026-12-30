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

    /// Finds a column by its case-sensitive name. An untitled axis uses the name if all named columns agree.
    /// Raises ArgumentException for an unknown or ambiguous name, a type mismatch or categories that cannot be copied.
    val column<'T when 'T :> IEquatable<'T> and 'T: not null> : name: string -> source: Source -> Column<'T>

    /// Finds a column by its zero-based position. Use it when columns share a name or have none.
    /// Raises ArgumentOutOfRangeException for an invalid position and ArgumentException for a type mismatch
    /// or categories that cannot be copied.
    val columnAt<'T when 'T :> IEquatable<'T> and 'T: not null> : index: int -> source: Source -> Column<'T>
