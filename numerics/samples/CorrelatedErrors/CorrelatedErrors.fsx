#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Content
open Axiotypic.Numerics.LinearAlgebra
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression

let design = DesignMatrixBuilder().Intercept().Continuous("x", ReadOnlySpan [| 0.; 1.; 2. |]).Build()
let spec = RegressionSpec(design, Response.Gaussian(ReadOnlySpan [| 1.; 5.; 4. |]), Link.Identity)

// The first two errors have a part in common. The numbers 4, 6 and 9 identify the rows.
let matrix = NumericMatrix<float>([| 1.; 1.; 0.; 1.; 2.; 0.; 0.; 0.; 1. |], 3, 3)
let ids = [| 4; 6; 9 |]
let errors = ObservationCovariance(ReadOnlySpan ids, matrix.AsReadOnlyTensorSpan())
let fit = GeneralizedLeastSquares.Fit(spec, ReadOnlySpan ids, errors, CovarianceScale.Known).GetFitOrThrow()
let ordinary = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow()

// The variance of the second mean, and of a new observation at the same x.
let means = fit.MeanCovariance design
let predictions = fit.PredictiveCovariance(design, ReadOnlySpan ids, errors)

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Slope: {fit.Coefficients[1]:F3}, or {ordinary.Coefficients[1]:F3} by ordinary least squares"
    page.WriteLineFormat $"Variance of the mean {means[1, 1]:F1}, of a new observation {predictions[1, 1]:F1}"
