// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.FSharp

open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.GaussianProcesses

/// Smooth curves in a model program.
[<AutoOpen>]
module CurveProgram =
    /// Declare a latent curve with the given kernel and diagonal jitter. The step copies the inputs.
    val gaussianProcessWith:
        name: string ->
        inputs: float array ->
        lengthScale: Expr ->
        variance: Expr ->
        kernel: GaussianProcessKernel ->
        jitter: float ->
            Step<GaussianProcess>

    /// Declare a latent curve with the squared exponential kernel and no jitter.
    val gaussianProcess:
        name: string -> inputs: float array -> lengthScale: Expr -> variance: Expr -> Step<GaussianProcess>

    /// Add the joint likelihood of an integrated curve. Both arrays are copied when the step is created.
    /// The noise is an observation variance. Jitter adjusts only the training covariance.
    val observeGaussianProcessWith:
        name: string ->
        inputs: float array ->
        observed: float array ->
        lengthScale: Expr ->
        variance: Expr ->
        noiseVariance: Expr ->
        mean: Expr option ->
        kernel: GaussianProcessKernel ->
        jitter: float ->
            Step<unit>

    /// Add the joint likelihood with zero mean, the squared exponential kernel and no jitter.
    val observeGaussianProcess:
        name: string ->
        inputs: float array ->
        observed: float array ->
        lengthScale: Expr ->
        variance: Expr ->
        noiseVariance: Expr ->
            Step<unit>

    /// A smooth curve that approximates a Gaussian process, with one input per row.
    /// The basis holds the interval and the number of functions. The variance is not a standard deviation.
    val approximateGaussianProcess:
        name: string ->
        inputs: float array ->
        basis: HilbertSpaceBasis ->
        lengthScale: Expr ->
        variance: Expr ->
            Step<ApproximateGaussianProcess>
