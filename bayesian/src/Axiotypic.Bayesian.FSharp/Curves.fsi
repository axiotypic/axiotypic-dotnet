// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian.FSharp

open Axiotypic.Bayesian
open Axiotypic.Numerics.GaussianProcesses

/// Smooth curves in a model program.
[<AutoOpen>]
module CurveProgram =
    /// A smooth curve that approximates a Gaussian process, with one input per row.
    /// The basis holds the interval and the number of functions. The variance is not a standard deviation.
    val approximateGaussianProcess:
        name: string ->
        inputs: float array ->
        basis: HilbertSpaceBasis ->
        lengthScale: Expr ->
        variance: Expr ->
            Step<ApproximateGaussianProcess>
