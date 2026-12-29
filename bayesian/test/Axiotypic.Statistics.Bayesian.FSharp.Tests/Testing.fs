// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.Testing

open System
open Axiotypic.Statistics.Bayesian

/// The log density and the gradient at a position.
let evaluate (model: Model) (position: float array) =
    let target = model.Compile()
    let gradient = Array.zeroCreate<float> target.CoordinateCount
    target.Evaluate(ReadOnlySpan<float>(position), Span<float>(gradient)), gradient
