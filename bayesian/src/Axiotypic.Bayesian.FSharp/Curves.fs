// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian.FSharp

open System
open Axiotypic.Bayesian
open Axiotypic.Numerics.GaussianProcesses

[<AutoOpen>]
module CurveProgram =
    let approximateGaussianProcess name (inputs: float array) (basis: HilbertSpaceBasis) lengthScale variance =
        let points = Array.copy inputs
        Step.ofFunc (
            Func<ModelScope, _>(fun context ->
                context.ApproximateGaussianProcess(name, ReadOnlySpan<float>(points), basis, lengthScale, variance))
        )
