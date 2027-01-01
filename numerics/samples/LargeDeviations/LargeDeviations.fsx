#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Content
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

// Twelve people each answer four questions. Four get all of them right, six get none right, and two get some right.
let score = Series.Create([| 4; 4; 4; 4; 0; 0; 0; 0; 0; 0; 2; 1 |], name = "score")

let everyone = [| 1..12 |]
let person = Series.Create(everyone, name = "person", categories = CategorySet<int>(everyone))
let quiz = Binomial(score, 4).On(Intercept + Varying(Intercept, person))

let spread (fit: MixedModelFit) = sqrt fit.Varying[0].Covariance[ReadOnlySpan<nativeint> [| 0n; 0n |]]
let quick = GeneralizedLinearMixedModel.Fit(quiz).GetFitOrThrow()

let careful =
    GeneralizedLinearMixedModel.Fit(quiz, MixedModelMethod.AdaptiveQuadrature, quadratureOrder = 50).GetFitOrThrow()

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Is the standard deviation too large? {quick.IsVariationOverestimated}"
    page.WriteLineFormat $"Laplace approximation: {spread quick:F1}"
    page.WriteLineFormat $"Quadrature with 50 nodes: {spread careful:F1}"
