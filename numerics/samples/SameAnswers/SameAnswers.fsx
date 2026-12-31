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
// Ten people each answer four questions. Four people get all of them right, and six get none right.
let correct = [| 4; 4; 4; 4; 0; 0; 0; 0; 0; 0 |]
let right = correct |> Array.collect (fun n -> Array.init 4 (fun question -> if question < n then 1 else 0))
let ids = Array.init 40 (fun row -> 1 + row / 4)
let isRight = Series.Create(right, name = "right")
let person = Series.Create(ids, name = "person", categories = CategorySet<int>([| 1..10 |]))

let answers = Bernoulli(isRight).On(Intercept + Varying(Intercept, person))
let quiz = GeneralizedLinearMixedModel.Fit(answers).GetFitOrThrow()
let spread = sqrt quiz.Varying[0].Covariance[ReadOnlySpan<nativeint> [| 0n; 0n |]]

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Do the groups separate the answers? {quiz.IsSeparated}"
    page.WriteLineFormat $"Standard deviation between people: {spread:F0}"
