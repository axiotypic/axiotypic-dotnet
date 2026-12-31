#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Content
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression

// By what factor does a time grow for each step of a size?
let sizes = DesignMatrixBuilder().Intercept().Continuous("log size", ReadOnlySpan [| 0.; 1.; 2.; 3.; 4. |]).Build()
let minutes = Response.Gaussian(ReadOnlySpan [| 2.1; 3.9; 9.5; 14.8; 41. |])
let times = Glm.Fit(GlmSpec.Gamma(sizes, minutes, MeanLink.Log)).GetFitOrThrow()

// The variance need not follow a named law. Here it is proportional to the mean to the power of 1.5.
let law = VarianceLaw.Custom("power 1.5", (fun mean -> mean ** 1.5), lowestMean = 0.)
let quasi = Glm.Fit(GlmSpec.Quasi(sizes, minutes, MeanLink.Log, law)).GetFitOrThrow()

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Gamma: the time grows by a factor of {exp times.Coefficients[1]:F3}"
    page.WriteLineFormat $"Standard deviation as a proportion of the mean: {sqrt times.Dispersion.Value:F3}"
    page.WriteLineFormat $"Power of 1.5: the time grows by a factor of {exp quasi.Coefficients[1]:F3}"
