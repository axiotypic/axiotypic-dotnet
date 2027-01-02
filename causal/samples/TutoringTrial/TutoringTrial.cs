#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Causal/Axiotypic.Causal.csproj
#:project ../../../bayesian/src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;

var graph = new DagBuilder();
var motivation = graph.AddLatentVariable("motivation");
var tutoring = graph.AddObservedVariable("tutoring");
var score = graph.AddObservedVariable("score");

// In a trial, chance decides who gets tutoring, so motivation does not affect it. In the records, it may.
graph.AddArrow(motivation, score);
graph.AddArrow(tutoring, score);
var trial = graph.Build();
graph.AddArrow(motivation, tutoring);
var records = graph.Build();

Console.WriteLine(records.TotalEffect(tutoring, score).HasAdjustmentSet()); // False
Console.WriteLine(trial.TotalEffect(tutoring, score).HasAdjustmentSet());   // True

var test = PlannedTTest.TwoSample(standardDeviation: 10, AlternativeHypothesis.Greater, level: 0.025);
Console.WriteLine(test.FindSize(target: 0.8, effect: 5).Size); // 64 in each group, if the gain is exactly 5 points.

// We expect a gain of about 5 points, but it could well be 2 or 8.
var belief = new NormalDistribution(mean: 5, standardDeviation: 3);
Console.WriteLine($"{test.GetProbabilityOfSuccess(64, belief):F2}"); // 0.67, the assurance with 64 in each group.
Console.WriteLine(test.FindSize(target: 0.8, belief).Size);          // 148 in each group, for an assurance of 80%.

var random = new Philox(seed: 1);
double[] usual = new NormalDistribution(mean: 50, standardDeviation: 10).Sample(148, random);
double[] tutored = new NormalDistribution(mean: 54, standardDeviation: 10).Sample(148, random);

var model = new Model();
var average = model.Parameter("average", new Normal(50, 20));
var gain = model.Parameter("gain", new Normal(0, 5));
var noise = model.Parameter("noise", new HalfNormal(20));
model.Observe("usual", new Normal(average, noise), usual);
model.Observe("tutored", new Normal(average + gain, noise), tutored);

var fit = model.Sample(new NutsOptions(1)); // 1 is the seed of the random numbers.
Console.WriteLine(fit.CheckSampling().Passed); // True. Check this before you read the estimates.

var points = fit["gain"];
Console.WriteLine($"{points.Quantile(0.025):F1} to {points.Quantile(0.975):F1}"); // 1.5 to 5.9
