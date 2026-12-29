#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../../../eng/samples/Sample.fs"
#load "../BuildBayesian.fs"
#load "../References.fsx"

#r "Axiotypic.Core.dll"
#r "Axiotypic.Statistics.GaussianProcesses.dll"
#r "Axiotypic.Statistics.Bayesian.dll"
#r "Axiotypic.Causal.Bayesian.dll"

#load "../TutoringStudy.fs"

open System
open Axiotypic.Statistics.Bayesian
open Axiotypic.Causal.Bayesian
open Axiotypic.Content

// Give each coefficient an independent normal prior with mean 0 and standard deviation 2.
let comparison = TutoringStudy.compareTutoring ()
let prior = Normal(DistributionInput.FromDouble 0., DistributionInput.FromDouble 2.)
let result = comparison.SampleLogistic(prior, NutsOptions(8128UL))
let posterior =
    match result.Posterior with
    | null -> failwith (result.Report.ToString())
    | fit -> fit

// Each draw compares tutoring with no tutoring for the same students.
let isEstimate (quantity: ElementDraws) = List.contains quantity.Name [ "control"; "treated"; "difference" ]
let estimates = posterior.Quantities |> Seq.filter isEstimate

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteHeading(1, "Chance of passing without tutoring (control) and with it (treated)")
    page.Write(estimates.Summary(level = 0.95))

    // Check the behavior of the sampler across the whole fit.
    page.WriteHeading(1, "Can we trust the draws?")
    page.WriteLineFormat $"Divergences: {posterior.Divergences}. Hits on the depth limit: {posterior.MaximumDepthHits}."
    page.Write(posterior.CheckSampling())
