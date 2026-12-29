// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.FSharp

open System
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.GaussianProcesses

[<AutoOpen>]
module CurveProgram =
    let gaussianProcessWith name (inputs: float array) lengthScale variance kernel jitter =
        let points = Arguments.copy "inputs" inputs
        Step.ofFunc (
            Func<ModelScope, _>(fun context ->
                context.GaussianProcess(name, ReadOnlySpan<float>(points), lengthScale, variance, kernel, jitter))
        )

    let gaussianProcess name inputs lengthScale variance =
        gaussianProcessWith name inputs lengthScale variance GaussianProcessKernel.SquaredExponential 0.

    let observeGaussianProcessWith
        name
        (inputs: float array)
        (observed: float array)
        lengthScale
        variance
        noiseVariance
        (mean: Expr option)
        kernel
        jitter
        =
        let points = Arguments.copy "inputs" inputs
        let values = Arguments.copy "observed" observed
        Step.ofFunc (
            Func<ModelScope, unit>(fun context ->
                context.ObserveGaussianProcess(
                    name,
                    ReadOnlySpan<float>(points),
                    ReadOnlySpan<float>(values),
                    lengthScale,
                    variance,
                    noiseVariance,
                    ?mean = mean,
                    kernel = kernel,
                    jitter = jitter
                ))
        )

    let observeGaussianProcess name inputs observed lengthScale variance noiseVariance =
        observeGaussianProcessWith
            name
            inputs
            observed
            lengthScale
            variance
            noiseVariance
            None
            GaussianProcessKernel.SquaredExponential
            0.

    let approximateGaussianProcess name (inputs: float array) (basis: HilbertSpaceBasis) lengthScale variance =
        let points = Arguments.copy "inputs" inputs
        Step.ofFunc (
            Func<ModelScope, _>(fun context ->
                context.ApproximateGaussianProcess(name, ReadOnlySpan<float>(points), basis, lengthScale, variance))
        )
