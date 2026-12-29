// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System
open Axiotypic.DataFrames
open Axiotypic.Plot

[<RequireQualifiedAccess>]
module Source =
    let ofFrame (frame: IReadOnlyDataFrame) : Source = Source.FromFrame frame

    let column<'T when 'T :> IEquatable<'T> and 'T: not null> (name: string) (source: Source) : Column<'T> =
        source.Column<'T> name

    let columnAt<'T when 'T :> IEquatable<'T> and 'T: not null> (index: int) (source: Source) : Column<'T> =
        source.Column<'T> index
