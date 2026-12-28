#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

// Models from Statistical Rethinking, second edition, by Richard McElreath. The names, such as m6.1, are the book's.
// Adapted from the Julia version by Max Lapan, under the MIT license. See THIRD-PARTY-NOTICES.txt.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
Legs();
Admissions();
Ponds();
Monks();

// m6.1: predict height from two legs that are almost the same length.
static void Legs()
{
    var rng = new Philox(61);
    double[] height = [.. Repeat(100, () => new NormalDistribution(10, 2).Sample(rng))];
    double[] leg = [.. height.Select(h => h * (0.4 + (0.1 * rng.NextDouble())))];
    double[] left = [.. leg.Select(length => length + new NormalDistribution(0, 0.02).Sample(rng))];
    double[] right = [.. leg.Select(length => length + new NormalDistribution(0, 0.02).Sample(rng))];

    var model = new Model();
    var a = model.Parameter("a", new Normal(10, 100));
    var bl = model.Parameter("bl", new Normal(2, 10));
    var br = model.Parameter("br", new Normal(2, 10));
    var sigma = model.Parameter("sigma", new Exponential(1));
    var mu = a + (bl * Expr.Constant(left)) + (br * Expr.Constant(right));
    model.Observe("height", new Normal(mu, sigma), height);
    model.Deterministic("bl + br", bl + br);

    // The two slopes trade off along a narrow ridge. The default limit of 10 cuts some of the long trajectories short.
    Precis("m6.1", model.Sample(new NutsOptions(61) { MaxDepth = 12 }));
}

// m11.7 and m11.8: compare admission by gender, first overall and then within departments. The counts are invented.
static void Admissions()
{
    string[] genders = ["male", "female", "male", "female", "male", "female"];
    string[] departments = ["A", "A", "B", "B", "C", "C"];
    var admitted = Response.Binomial([240, 64, 90, 88, 18, 80], [400, 100, 200, 200, 100, 400]);
    var gender = GroupIndex.Create(Series.Create(genders, name: "gender"), levels: ["male", "female"]);
    var department = GroupIndex.Create(Series.Create(departments, name: "department"), levels: ["A", "B", "C"]);

    foreach (var within in new[] { false, true })
    {
        var model = new Model();
        var a = model.Parameter("a", new Normal(0, 1.5), Dimension.ForGroups(gender));
        var logOdds = ByRow(gender, a);
        if (within)
        {
            var delta = model.Parameter("delta", new Normal(0, 1.5), Dimension.ForGroups(department));
            logOdds += ByRow(department, delta);
        }

        model.Observe("admitted", new Binomial(Logistic(logOdds)), admitted);
        model.Deterministic("male - female", Gather(a, [0]) - Gather(a, [1]));
        Precis(within ? "m11.8" : "m11.7", model.Sample(new NutsOptions(118) { Draws = 4000 }));
    }
}

// m13.3: estimate survival in 60 ponds, and compare the estimates with the truth.
static void Ponds()
{
    var rng = new Philox(133);
    int[] sizes = [5, 10, 25, 35];
    int[] tadpoles = [.. sizes.SelectMany(size => Enumerable.Repeat(size, 15))];
    double[] truth = [.. tadpoles.Select(_ => 1 / (1 + Math.Exp(-new NormalDistribution(1.5, 1.5).Sample(rng))))];
    int[] survived = [.. tadpoles.Zip(truth, (n, p) => Repeat(n, rng.NextDouble).Count(u => u < p))];

    var model = new Model();
    var aBar = model.Parameter("a_bar", new Normal(0, 1.5));
    var sigma = model.Parameter("sigma", new Exponential(1));
    var a = model.Parameter("a", new Normal(aBar, sigma), new Dimension("pond", tadpoles.Length));
    var p = model.Deterministic("p", Logistic(a));
    model.Observe("survived", new Binomial(p), Response.Binomial(survived, tadpoles));
    var fit = model.Sample(new NutsOptions(133));
    Precis("m13.3", fit, "a_bar", "sigma");

    var pooled = fit["p"].Summaries();
    foreach (var ponds in Enumerable.Range(0, tadpoles.Length).GroupBy(i => tadpoles[i]))
    {
        var raw = ponds.Average(i => Math.Abs(((double)survived[i] / tadpoles[i]) - truth[i]));
        var partial = ponds.Average(i => Math.Abs(pooled[i].Mean - truth[i]));
        Console.WriteLine($"Mean error in ponds of {ponds.Key}: {raw:F3} from the raw share, {partial:F3} from the model");
    }

    Console.WriteLine();
}

// m12.3: count finished manuscripts. A zero comes from a day of drinking, or from a day of work that finished none.
static void Monks()
{
    var rng = new Philox(123);
    int[] y = [.. Repeat(365, () => rng.NextDouble() < 0.2 ? 0 : new PoissonDistribution(1).Sample(rng))];

    var model = new Model();
    var ap = model.Parameter("ap", new Normal(-1.5, 1));
    var al = model.Parameter("al", new Normal(1, 0.5));
    double[] isZero = [.. y.Select(count => count == 0 ? 1.0 : 0.0)];
    var drank = LogLogistic(ap) + Log(Expr.Constant(isZero)); // The log of zero rules out a positive count.
    var worked = Log1mLogistic(ap) + new Poisson(Exp(al)).LogProbabilities(Response.Poisson(y));
    model.ObserveLogLikelihoods("y", LogAddExp(drank, worked), LikelihoodKind.Probability,
        [.. y.Select(count => (double)count)]);
    var drink = model.Deterministic("drink", Logistic(ap));
    var rate = model.Deterministic("rate", Exp(al));
    model.Deterministic("zeros", drink + ((1 - drink) * Exp(-rate)));
    Precis("m12.3", model.Sample(new NutsOptions(123)));
    Console.WriteLine($"Observed share of zeros: {isZero.Average():F3}");
}

// The book prints 89% intervals.
static void Precis(string name, Posterior fit, params string[] shown)
{
    Console.WriteLine($"{name}, {fit.Divergences} divergences");
    Console.WriteLine((shown.Length == 0 ? fit : fit.Keep(shown)).Summary(0.89));
    foreach (var finding in fit.CheckSampling().Findings)
    {
        Console.WriteLine($"Check: {finding}");
    }

    Console.WriteLine();
}

static IEnumerable<T> Repeat<T>(int count, Func<T> next) => Enumerable.Range(0, count).Select(_ => next());
