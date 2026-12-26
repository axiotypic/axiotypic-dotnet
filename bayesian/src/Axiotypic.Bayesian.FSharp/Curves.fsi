// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian.FSharp

open Axiotypic.Bayesian
open Axiotypic.Numerics.GaussianProcesses

/// The Gaussian process prior of a curve. Name the arguments, because the first three all have the type Expr.
[<Sealed>]
type CurvePrior =
    /// The length scale has the unit of the inputs. The variance is not a standard deviation.
    /// The mean has one value, or one per observation, and is zero if omitted.
    /// The kernel is the squared exponential if omitted. Jitter is a variance, and is zero if omitted.
    new:
        lengthScale: Expr * variance: Expr * ?mean: Expr * ?kernel: GaussianProcessKernel * ?jitter: float -> CurvePrior

/// Smooth curves in a model program.
[<AutoOpen>]
module CurveProgram =
    /// A smooth curve that approximates a Gaussian process, with one input per row.
    /// The basis holds the interval and the number of functions. The kernel is the squared exponential.
    /// A prior with a mean, another kernel or jitter is refused. Add a mean to the values of the curve.
    val approximateGaussianProcess:
        name: string ->
        inputs: float array ->
        basis: HilbertSpaceBasis ->
        prior: CurvePrior ->
            Step<ApproximateGaussianProcess>
    /// An exact latent curve, with one input per row. Its mean is zero, so a prior with a mean is refused.
    /// Add a mean to the values of the curve.
    val gaussianProcess: name: string -> inputs: float array -> prior: CurvePrior -> Step<GaussianProcess>
    /// Register observations of a curve that the model integrates out. The noise is a variance, not a standard deviation.
    val observeGaussianProcess:
        name: string ->
        inputs: float array ->
        observed: float array ->
        prior: CurvePrior ->
        noiseVariance: Expr ->
            Step<unit>
