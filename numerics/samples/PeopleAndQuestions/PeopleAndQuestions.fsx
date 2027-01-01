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

// Of 25 people with two questions each, eight get none right, nine get one right and eight get both right.
let right = Array.concat [ Array.create 8 0; Array.create 9 1; Array.create 8 2 ]
let people = [| 1..25 |]
let correct = Series.Create(right, name = "correct")
let person = Series.Create(people, name = "person", categories = CategorySet<int>(people))
let tests = Binomial(correct, 2).On(Intercept + Varying(Intercept, person))

// Laplace uses one point for each person. Quadrature uses 25 here.
let laplace = GeneralizedLinearMixedModel.Fit(tests).GetFitOrThrow()

let better =
    GeneralizedLinearMixedModel.Fit(tests, MixedModelMethod.AdaptiveQuadrature, quadratureOrder = 25).GetFitOrThrow()

let spread (fit: MixedModelFit) = sqrt fit.Varying[0].Covariance[ReadOnlySpan<nativeint> [| 0n; 0n |]]

// Now each person answers a hard question and then an easy one.
let hard = Array.append (Array.create 14 0) (Array.create 11 1)
let easy = Array.concat [ Array.create 5 0; Array.create 9 1; Array.create 2 0; Array.create 9 1 ]
let answer = Series.Create(Array.append hard easy, name = "answer")
let isEasy = Series.Create(Array.append (Array.create 25 0.) (Array.create 25 1.), name = "easy")
let who = Series.Create(Array.append people people, name = "person", categories = CategorySet<int>(people))
let answers = Bernoulli(answer).On(Intercept + Effect isEasy + Varying(Intercept, who))
let easyError (fit: MixedModelFit) = sqrt fit.Covariance[ReadOnlySpan<nativeint> [| 1n; 1n |]]

let options = MixedFitOptions(Method = MixedModelMethod.AdaptiveQuadrature)
let usual = GeneralizedLinearMixedModel.Fit(answers, options).GetFitOrThrow()

let faster =
    MixedFitOptions(
        Method = MixedModelMethod.AdaptiveQuadrature,
        CovarianceMethod = MixedCovarianceMethod.KnownVariances
    )

let known = GeneralizedLinearMixedModel.Fit(answers, faster).GetFitOrThrow()

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Standard deviation between people, Laplace: {spread laplace:F2}"
    page.WriteLineFormat $"Standard deviation between people, quadrature: {spread better:F2}"

    for fit in [ usual; known ] do
        page.WriteLineFormat $"Standard error of the easy question, {fit.CovarianceMethod}: {easyError fit:F2}"
