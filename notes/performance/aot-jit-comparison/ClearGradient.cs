#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:project ../../../bayesian/src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Distributions;

// Times NUTS on a Poisson regression written by hand. The cases give the same draws and differ only in how they set the
// gradient to zero and call Math.Exp. Test one case in each process, because the JIT optimizes the density for the case
// that it has seen.
var mode = args is ["fill" or "clear" or "fill-delegate" or "clear-delegate"]
    ? args[0] : throw new ArgumentException("Name one case: fill, clear, fill-delegate or clear-delegate.");
const int Rows = 5_000;
const int Columns = 20;
var random = new Philox(5);
var design = new double[Rows * Columns];
var counts = new double[Rows];
for (var i = 0; i < Rows; i++)
{
    var eta = 0.0;
    for (var j = 0; j < Columns; j++)
    {
        var x = j == 0 ? 1 : NormalDistribution.Standard.Sample(random);
        design[i * Columns + j] = x;
        eta += 0.3 / Math.Sqrt(Columns) * x;
    }

    counts[i] = random.NextPoisson(Math.Exp(eta));
}

var target = new PoissonDensity(design, counts, Columns, mode is "clear" or "clear-delegate",
    mode is "fill-delegate" or "clear-delegate" ? Math.Exp : null);
var options = new NutsOptions(3) { Chains = 1, Warmup = 200, Draws = 200, MaxDegreeOfParallelism = 1 };

// Two runs give the JIT time to finish optimizing. The median is over the next three.
var seconds = new double[5];
NutsChain? chain = null;
for (var run = 0; run < seconds.Length; run++)
{
    var start = Stopwatch.GetTimestamp();
    chain = NutsSampler.Sample(target, options).Chains[0];
    seconds[run] = Stopwatch.GetElapsedTime(start).TotalSeconds;
}

var evaluations = target.Evaluations / seconds.Length;
Array.Sort(seconds, 2, 3);
Console.WriteLine(FormattableString.Invariant(
    $"{mode}: {seconds[3]:F3} s, {evaluations} evaluations, last coordinate {chain!.Positions[^1, ^1]:R}"));

/// <summary>A Poisson regression with a log link and standard normal priors, without the constant terms.</summary>
internal sealed class PoissonDensity(double[] design, double[] counts, int columns, bool clear, Func<double, double>? exp)
    : ILogDensity
{
    public int CoordinateCount => columns;
    public int Evaluations { get; private set; }

    public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
    {
        Evaluations++;
        if (clear)
        {
            gradient.Clear();
        }
        else
        {
#pragma warning disable CA1855 // Clear is the method that this program compares with Fill.
            gradient.Fill(0);
#pragma warning restore CA1855
        }

        var density = 0.0;
        for (var i = 0; i < counts.Length; i++)
        {
            var row = design.AsSpan(i * columns, columns);
            var eta = 0.0;
            for (var j = 0; j < columns; j++)
            {
                eta += row[j] * position[j];
            }

            var mean = exp is null ? Math.Exp(eta) : exp(eta);
            density += counts[i] * eta - mean;
            for (var j = 0; j < columns; j++)
            {
                gradient[j] += (counts[i] - mean) * row[j];
            }
        }

        for (var j = 0; j < columns; j++)
        {
            density -= 0.5 * position[j] * position[j];
            gradient[j] -= position[j];
        }

        return density;
    }
}
