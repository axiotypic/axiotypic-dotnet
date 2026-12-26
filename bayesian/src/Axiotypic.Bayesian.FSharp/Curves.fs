// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian.FSharp

open System
open Axiotypic.Bayesian
open Axiotypic.Numerics.GaussianProcesses

[<Sealed>]
type CurvePrior(lengthScale: Expr, variance: Expr, ?mean: Expr, ?kernel: GaussianProcessKernel, ?jitter: float) =
    member internal _.LengthScale = lengthScale
    member internal _.Variance = variance
    member internal _.Mean = mean
    member internal _.Kernel = defaultArg kernel GaussianProcessKernel.SquaredExponential
    member internal _.Jitter = defaultArg jitter 0.

[<AutoOpen>]
module CurveProgram =
    let private step (declare: ModelScope -> 'T) = Step.ofFunc (Func<ModelScope, 'T>(declare))

    let private refuseMean (prior: CurvePrior) =
        if Option.isSome prior.Mean then
            invalidArg (nameof prior) "A latent curve has a mean of zero. Add the mean to its values."

    let approximateGaussianProcess name (inputs: float array) (basis: HilbertSpaceBasis) (prior: CurvePrior) =
        refuseMean prior
        if prior.Kernel <> GaussianProcessKernel.SquaredExponential then
            invalidArg (nameof prior) "An approximate curve supports only the squared exponential kernel."
        if prior.Jitter <> 0. then invalidArg (nameof prior) "An approximate curve does not use jitter. Leave it out."
        let points = Array.copy inputs
        step (fun context ->
            context.ApproximateGaussianProcess(
                name,
                ReadOnlySpan<float>(points),
                basis,
                prior.LengthScale,
                prior.Variance
            ))

    let gaussianProcess name (inputs: float array) (prior: CurvePrior) =
        refuseMean prior
        let points = Array.copy inputs
        step (fun context ->
            context.GaussianProcess(
                name,
                ReadOnlySpan<float>(points),
                prior.LengthScale,
                prior.Variance,
                prior.Kernel,
                prior.Jitter
            ))

    let observeGaussianProcess name (inputs: float array) (observed: float array) (prior: CurvePrior) noiseVariance =
        let points = Array.copy inputs
        let data = Array.copy observed
        step (fun context ->
            context.ObserveGaussianProcess(
                name,
                ReadOnlySpan<float>(points),
                ReadOnlySpan<float>(data),
                prior.LengthScale,
                prior.Variance,
                noiseVariance,
                Option.toObj prior.Mean,
                prior.Kernel,
                prior.Jitter
            ))
