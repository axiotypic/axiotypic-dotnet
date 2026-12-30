#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Forecasting/Axiotypic.Statistics.Forecasting.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Forecasting;

// Invented monthly income in thousands of dollars. Each line runs from January through December.
var history = Series.Create(
[
    361.0, 365, 405, 391, 415, 386, 341, 349, 427, 434, 451, 486,
    367, 388, 433, 419, 446, 417, 377, 383, 451, 453, 488, 521,
    404, 414, 454, 446, 455, 426, 392, 376, 455, 449, 483, 518,
    387, 406, 453, 434, 463, 436, 394, 392, 480, 481, 497, 513,
]);
var method = Forecasters.Structural(Trend.Linear, season: 12, levelVariance: 16, measurementVariance: 36);
var year = method.Fit(history).Forecast(horizon: 12).Total;

// In this model the total is normal. Its own range already allows for months that move together.
var (low, high) = year.GetInterval(0.90);
var income = NormalDistribution.FromInterval(low, high, level: 0.90);

// Running costs have a low, a likely and a high estimate. Repairs should be from 100 to 400 in 90% of years.
var running = new TriangularDistribution(low: 4800, mode: 5000, high: 5400);
var repairs = LogNormalDistribution.FromInterval(lower: 100, upper: 400, level: 0.90);

// Each input has its own stream of random numbers, so changing one input leaves the draws of the others as they were.
static Series<double> Simulate(ContinuousDistribution income, ContinuousDistribution running, ContinuousDistribution repairs)
{
    const int Years = 100_000;
    var incomes = income.Sample(Years, new Philox(seed: 42, stream: 0));
    var runnings = running.Sample(Years, new Philox(seed: 42, stream: 1));
    var repairBills = repairs.Sample(Years, new Philox(seed: 42, stream: 2));
    return Series.Create([.. Enumerable.Range(0, Years).Select(i => incomes[i] - runnings[i] - repairBills[i])]);
}

var surplus = Simulate(income, running, repairs);

(string Name, double Mean, double Deviation)[] parts =
[
    ("Income", income.Mean, income.StandardDeviation),
    ("Running costs", running.Mean, running.StandardDeviation),
    ("Repairs", repairs.Mean, repairs.StandardDeviation),
    ("Surplus, exact", income.Mean - running.Mean - repairs.Mean,
        Math.Sqrt(income.Variance + running.Variance + repairs.Variance)),
    ("Surplus, simulated", surplus.Mean(), Math.Sqrt(surplus.Variance())),
];

// Each case after the first changes one input and keeps the other two.
(string Name, Series<double> Surplus)[] cases =
[
    ("As planned", surplus),
    ("Income 5% lower", Simulate(
        new NormalDistribution(0.95 * income.Mean, 0.95 * income.StandardDeviation), running, repairs)),
    ("Running costs up to 5800", Simulate(income, new TriangularDistribution(low: 4800, mode: 5000, high: 5800), repairs)),
    ("Repairs twice as high", Simulate(
        income, running, LogNormalDistribution.FromInterval(lower: 200, upper: 800, level: 0.90))),
];

using var page = new ConsoleContentWriter(Console.Out);
page.WriteTable(parts,
    new("Amount", row => row.Name),
    new("Mean", row => row.Mean) { Format = "F1" },
    new("Standard deviation", row => row.Deviation) { Format = "F1" });
page.WriteTable(cases,
    new("Case", row => row.Name),
    new("Mean", row => row.Surplus.Mean()) { Format = "F0" },
    new("Lower", row => row.Surplus.Quantile(0.05)) { Format = "F0" },
    new("Upper", row => row.Surplus.Quantile(0.95)) { Format = "F0" },
    new("Deficits", row => row.Surplus.Count(value => value < 0) / (double)row.Surplus.Length) { Format = "P0" });
page.WriteLine("90% of the simulated years are between Lower and Upper. Deficits is the share of years below zero.");
