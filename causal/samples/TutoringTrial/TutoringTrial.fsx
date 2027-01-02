#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../../../eng/samples/Sample.fs"
#load "../BuildBayesian.fs"
#load "../References.fsx"

#r "Axiotypic.Core.dll"
#r "Axiotypic.Statistics.GaussianProcesses.dll"
#r "Axiotypic.Statistics.Bayesian.dll"

open System
open Axiotypic.Causal
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Distributions

let graph = DagBuilder()
let motivation = graph.AddLatentVariable "motivation"
let tutoring = graph.AddObservedVariable "tutoring"
let score = graph.AddObservedVariable "score"

// In a trial, chance decides who gets tutoring, so motivation does not affect it. In the records, it may.
graph.AddArrow(motivation, score)
graph.AddArrow(tutoring, score)
let trial = graph.Build()
graph.AddArrow(motivation, tutoring)
let records = graph.Build()

Console.WriteLine(records.TotalEffect(tutoring, score).HasAdjustmentSet()) // False
Console.WriteLine(trial.TotalEffect(tutoring, score).HasAdjustmentSet()) // True

let test = PlannedTTest.TwoSample(standardDeviation = 10., alternative = AlternativeHypothesis.Greater, level = 0.025)
Console.WriteLine(test.FindSize(target = 0.8, effect = 5.).Size) // 64 in each group, if the gain is exactly 5 points.

// We expect a gain of about 5 points, but it could well be 2 or 8.
let belief = NormalDistribution(mean = 5., standardDeviation = 3.)
Console.WriteLine $"{test.GetProbabilityOfSuccess(64, belief):F2}" // 0.67, the assurance with 64 in each group.
Console.WriteLine(test.FindSize(0.8, belief).Size) // 148 in each group, for an assurance of 80%.

let random = Philox(seed = 1UL)
let usual = NormalDistribution(mean = 50., standardDeviation = 10.).Sample(148, random)
let tutored = NormalDistribution(mean = 54., standardDeviation = 10.).Sample(148, random)

let model = Model()
let average = model.Parameter("average", Normal(50., 20.))
let gain = model.Parameter("gain", Normal(0., 5.))
let noise = model.Parameter("noise", HalfNormal(20.))
model.Observe("usual", Normal(average, noise), usual)
let tutoredAverage = average + gain
model.Observe("tutored", Normal(tutoredAverage, noise), tutored)

let fit = model.Sample(NutsOptions(1UL)) // 1 is the seed of the random numbers.
Console.WriteLine(fit.CheckSampling().Passed) // True. Check this before you read the estimates.

let points = fit["gain"]
Console.WriteLine $"{points.Quantile(0.025):F1} to {points.Quantile(0.975):F1}" // 1.5 to 5.9
