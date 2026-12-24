// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System.Numerics
open Axiotypic.Plot

/// Makes the bins of a histogram.
[<RequireQualifiedAccess>]
module Bins =
    /// Bins between edges that increase. A bin includes its left edge, and the last bin also includes its right edge. Raises
    /// ArgumentException for fewer than two edges, for edges that do not increase, and for one that is missing or infinite.
    val edges: edges: 'T array -> Bins when 'T :> INumber<'T>
