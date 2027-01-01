#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Content
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression

// Six independent participants were allocated at random to two equal groups. The outcome is binary.
let treated = [| 0.; 0.; 0.; 1.; 1.; 1. |]
let assignment = DesignMatrixBuilder().Intercept().Continuous("treated", ReadOnlySpan treated).Build()
let outcomes = Response.Bernoulli(ReadOnlySpan [| 0; 0; 0; 1; 1; 1 |])
let binary = RegressionSpec(assignment, outcomes, Link.Logit)
let control = GeneralizedLinearModel.Fit(binary.Without(assignment.Schema.Term "treated")).GetFitOrThrow()
let test = RegressionPermutationTest.Compare(control, binary, permutations = 999, seed = 17UL)

// Suppose instead that participants 0 and 3, 1 and 4, and 2 and 5 are matched pairs. Shuffle within each pair.
let pairs = [| 0; 1; 2; 0; 1; 2 |]
let paired = RegressionPermutationTest.Compare(control, binary, permutations = 999, seed = 17UL, blocks = pairs)

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Any order: exact {test.IsExact}, statistic {test.Statistic:F3}"
    page.WriteLineFormat $"At least as extreme: {test.Extreme} of {test.Permutations}, p = {test.PValue:F3}"
    page.WriteLineFormat $"Within pairs: exact {paired.IsExact}, p = {paired.PValue:F3}"
