#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Bayesian/Axiotypic.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Bayesian;
using Axiotypic.Modeling;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Distributions;
using static Axiotypic.Bayesian.Functions;

// Four examples of kinds of model that Statistical Rethinking teaches. The data are simulated or invented.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
Heating();
Couriers();
Trays();
Helpline();

// Predict the heat that a building uses from two thermometers on the same wall.
static void Heating()
{
    var rng = new Philox(1);
    double[] outside = Draw(80, new NormalDistribution(5, 4), rng);
    double[] north = Add(outside, Draw(80, new NormalDistribution(0, 0.1), rng));
    double[] south = Add(outside, Draw(80, new NormalDistribution(0, 0.1), rng));
    double[] heat = Add([.. outside.Select(degrees => 60 - (2 * degrees))], Draw(80, new NormalDistribution(0, 3), rng));

    var model = new Model();
    var level = model.Parameter("level", new Normal(50, 25));
    var perNorth = model.Parameter("north", new Normal(0, 5));
    var perSouth = model.Parameter("south", new Normal(0, 5));
    var noise = model.Parameter("noise", new Exponential(0.2));
    var mean = level + (perNorth * Expr.Constant(north)) + (perSouth * Expr.Constant(south));
    model.Observe("heat", new Normal(mean, noise), heat);
    model.Deterministic("north + south", perNorth + perSouth);
    Print("Heating", model.Sample(new NutsOptions(11)));
}

// Compare two couriers, first over all their parcels and then within each kind of route.
static void Couriers()
{
    string[] couriers = ["Red", "Blue", "Red", "Blue", "Red", "Blue"];
    string[] routes = ["city", "city", "town", "town", "island", "island"];
    var onTime = Response.Binomial([240, 64, 90, 88, 18, 80], [400, 100, 200, 200, 100, 400]);
    var courier = GroupIndex.Create(Series.Create(couriers, name: "courier"), levels: ["Red", "Blue"]);
    var route = GroupIndex.Create(Series.Create(routes, name: "route"), levels: ["city", "town", "island"]);

    foreach (var byRoute in new[] { false, true })
    {
        var model = new Model();
        var skill = model.Parameter("skill", new Normal(0, 2), Dimension.ForGroups(courier));
        var logOdds = ByRow(courier, skill);
        if (byRoute)
        {
            var ease = model.Parameter("ease", new Normal(0, 1), Dimension.ForGroups(route));
            logOdds += ByRow(route, ease);
        }

        model.Observe("on time", new Binomial(Logistic(logOdds)), onTime);
        model.Deterministic("Red - Blue", Gather(skill, [0]) - Gather(skill, [1]));
        Print(byRoute ? "Couriers by route" : "Couriers", model.Sample(new NutsOptions(12) { Draws = 4000 }));
    }
}

// Estimate the chance that a seed sprouts in each of 45 trays, and compare the estimates with the truth.
static void Trays()
{
    var rng = new Philox(3);
    int[] sizes = [4, 12, 40];
    int[] seeds = [.. sizes.SelectMany(size => Enumerable.Repeat(size, 15))];
    double[] chance = [.. Draw(45, new NormalDistribution(0.5, 0.8), rng).Select(x => 1 / (1 + Math.Exp(-x)))];
    int[] sprouted = [.. seeds.Zip(chance, (count, p) => new BinomialDistribution(count, p).Sample(rng))];

    var model = new Model();
    var typical = model.Parameter("typical", new Normal(0, 1));
    var spread = model.Parameter("spread", new HalfNormal(1));
    var tray = model.Parameter("tray", new Normal(typical, spread), new Dimension("tray", seeds.Length));
    var sprouts = model.Deterministic("sprouts", Logistic(tray));
    model.Observe("sprouted", new Binomial(sprouts), Response.Binomial(sprouted, seeds));
    var fit = model.Sample(new NutsOptions(13));
    Print("Trays", fit, "typical", "spread");

    var estimates = fit["sprouts"].Summaries();
    foreach (var size in sizes)
    {
        int[] rows = [.. Enumerable.Range(0, seeds.Length).Where(row => seeds[row] == size)];
        var share = rows.Average(row => Math.Abs(((double)sprouted[row] / size) - chance[row]));
        var shared = rows.Average(row => Math.Abs(estimates[row].Mean - chance[row]));
        Console.WriteLine($"Mean error in trays of {size}: {share:F3} from the share that sprouted, {shared:F3} from the model");
    }

    Console.WriteLine();
}

// Count calls to a helpline. On some days the line is down, and nobody can call.
static void Helpline()
{
    var rng = new Philox(4);
    int[] calls = [.. Enumerable.Range(0, 200).Select(_ => rng.NextDouble() < 0.25 ? 0 : new PoissonDistribution(2).Sample(rng))];

    var model = new Model();
    var down = model.Parameter("down", new Beta(2, 6));
    var rate = model.Parameter("rate", new Exponential(0.5));
    double[] quiet = [.. calls.Select(count => count == 0 ? 1.0 : 0.0)];
    var lineDown = Log(down) + Log(Expr.Constant(quiet)); // The log of zero rules out a day with calls.
    var lineUp = Log(1 - down) + new Poisson(rate).LogProbabilities(Response.Poisson(calls));
    model.ObserveLogLikelihoods("calls", LogAddExp(lineDown, lineUp), LikelihoodKind.Probability,
        [.. calls.Select(count => (double)count)]);
    model.Deterministic("quiet days", down + ((1 - down) * Exp(-rate)));
    Print("Helpline", model.Sample(new NutsOptions(14)));
    Console.WriteLine($"Observed share of quiet days: {quiet.Average():F3}");
}

static void Print(string name, Posterior fit, params string[] shown)
{
    Console.WriteLine($"{name}, {fit.Divergences} divergences");
    Console.WriteLine((shown.Length == 0 ? fit : fit.Keep(shown)).Summary());
    foreach (var finding in fit.CheckSampling().Findings)
    {
        Console.WriteLine($"Check: {finding}");
    }

    Console.WriteLine();
}

static double[] Draw(int count, NormalDistribution distribution, Philox rng) =>
    [.. Enumerable.Range(0, count).Select(_ => distribution.Sample(rng))];

static double[] Add(double[] x, double[] y) => [.. x.Zip(y, (a, b) => a + b)];
