#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Numerics.Regression/Axiotypic.Numerics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Modeling;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Regression;
using static Axiotypic.Modeling.Formulas.SeriesFormula;

// Counts come from observation periods of different lengths. Model the rate per unit of time.
var events = Series.Create([0, 2, 4, 3, 1, 5, 7, 10], name: "events");
var x = Series.Create([-1d, 0, 1, 2, -1, 0, 1, 2], name: "x");
var g = Series.Create([0d, 0, 0, 0, 1, 1, 1, 1], name: "g");
var time = Series.Create([1d, 2, 1, 1, 1, 2, 2, 1], name: "time");
var offset = Offset.LogExposure(time);
var design = new DesignMatrixBuilder().Intercept().Continuous(x).Continuous(g).Build();
var built = new RegressionSpec(design, Response.Poisson(events), Link.Log, offset);
var direct = Poisson(events).On(Intercept + x + g, offset: offset);
DataFrame frame = [events, x, g, time];
var terms = Formula.Intercept + Formula.Continuous<double>("x") + Formula.Continuous<double>("g");
var named = Formula.Poisson("events").On(terms, offset: Formula.LogExposure("time")).Bind(frame);

foreach (var (name, spec) in new[] { ("Builder", built), ("Series", direct), ("Frame", named) })
{
    var full = GeneralizedLinearModel.FitPoisson(spec).GetFitOrThrow();
    var group = full.Schema.Term("g");
    var reduced = GeneralizedLinearModel.Fit(spec.Without(group)).GetFitOrThrow();
    Console.WriteLine(name);
    Print($"Deviance {full.Deviance:F12}");
    Print($"Score statistic {ScoreTest.Compare(reduced, spec).Statistic:F12}");
    Print($"Likelihood ratio {LikelihoodRatioTest.Compare(reduced, full).Statistic:F12}");
    Print($"Last fitted count {full.FittedValues[7]:F12}");
    Print($"Last leverage {full.Leverage[7]:F12}");

    // Small runs illustrate what happens when a resampled fit fails.
    var bootstrap = ParametricBootstrapTest.Compare(reduced, full, replicates: 32, seed: 173);
    Print($"Bootstrap statistic {bootstrap.Statistic:F12}");
    Print($"Bootstrap runs {bootstrap.Replicates.Count} failed {bootstrap.Failed} extreme {bootstrap.Extreme} p {bootstrap.PValue:F12}");
    var pairs = PairsBootstrap.ConfidenceIntervals(full, replicates: 64, seed: 173, contrast: Contrast.ForTerm(group));
    Print($"Pairs runs {pairs.Replicates.Count} failed {pairs.Failed}");
    Print($"Log rate ratio {pairs.Intervals[0].Estimate:F12} lower limit {pairs.Intervals[0].Lower:F12}");
}

// Two groups with equal exposure and 12 independent observations each.
var counts = Series.Create([2, 1, 3, 4, 2, 1, 5, 2, 3, 4, 2, 1, 4, 5, 3, 6, 4, 3, 2, 7, 5, 4, 3, 6], name: "events");
var treated = Series.Create([0d, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1], name: "treated");
var rates = GeneralizedLinearModel.FitPoisson(Poisson(counts).On(Intercept + treated)).GetFitOrThrow();
var effect = Contrast.ForTerm(rates.Schema.Term("treated"));
var intervals = PairsBootstrap.ConfidenceIntervals(rates, replicates: 1999, seed: 173, contrast: effect);
if (intervals.Failed != 0)
{
    throw new InvalidOperationException($"{intervals.Failed} failed pairs refits");
}

var interval = intervals.Intervals[0];
Print($"Equal exposure log rate ratio {interval.Estimate:F12}");
Print($"95% pairs interval {interval.Lower:F12} {interval.Upper:F12}");

static void Print(FormattableString line) => Console.WriteLine(line.ToString(CultureInfo.InvariantCulture));
