#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Causal.Bayesian/Axiotypic.Causal.Bayesian.csproj
#:include ../TutoringStudy.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal.Bayesian;
using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian;

// Give each coefficient an independent normal prior with mean 0 and standard deviation 2.
var comparison = TutoringStudy.Compare();
var result = comparison.SampleLogistic(new Normal(0, 2), new NutsOptions(8128));
var posterior = result.Posterior ?? throw new InvalidOperationException(result.Report.ToString());

// Each draw compares tutoring with no tutoring for the same students.
var estimates = posterior.Quantities.Where(quantity => quantity.Name is "control" or "treated" or "difference");

using var page = new ConsoleContentWriter(Console.Out);
page.WriteHeading(1, "Chance of passing without tutoring (control) and with it (treated)");
page.Write(estimates.Summary(level: 0.95));

// Check the behavior of the sampler across the whole fit.
page.WriteHeading(1, "Can we trust the draws?");
page.WriteLine($"Divergences: {posterior.Divergences}. Hits on the depth limit: {posterior.MaximumDepthHits}.");
page.Write(posterior.CheckSampling());
