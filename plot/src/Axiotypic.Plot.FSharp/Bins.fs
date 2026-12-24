// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System.Numerics
open Axiotypic.Plot

[<RequireQualifiedAccess>]
module Bins =
    let edges (edges: 'T array) : Bins = Bins.Edges edges
