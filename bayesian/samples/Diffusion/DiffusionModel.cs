// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian.Samples;

/// <summary>
/// Evidence starts midway between two boundaries and drifts, with random noise, until it reaches one. README.md gives
/// the sources of the formulas and explains why the density needs two of them.
/// </summary>
internal static class DiffusionModel
{
    // Below this ratio of the decision time to the squared boundary distance, use the series for short times.
    private const double Switch = 0.5;

    /// <summary>One trial: the response time in seconds, negative if the evidence reached the lower boundary.</summary>
    internal static CustomDistribution Trial(Expr drift, Expr boundary, Expr delay) =>
        Create(drift, boundary, delay, ratio => LogShort(Min(ratio, Switch)) + LogLong(Max(ratio, Switch)) - LogShort(Switch));

    /// <summary>Do not copy this one. It uses the series for short times everywhere, which gives false answers.</summary>
    internal static CustomDistribution ShortSeriesOnly(Expr drift, Expr boundary, Expr delay, int terms = 11) =>
        Create(drift, boundary, delay, ratio => LogShort(ratio, terms));

    internal static Model Build(double[] trials, Func<Expr, Expr, Expr, CustomDistribution> trial)
    {
        var model = new Model();
        var drift = model.Parameter("drift", new Normal(0, 2));
        var boundary = model.Parameter("boundary", new HalfNormal(2));

        // Every response takes longer than the delay, so no value above the fastest response is possible.
        var delay = model.Parameter("delay", new Uniform(0, trials.Min(Math.Abs)));
        model.Observe("trials", trial(drift, boundary, delay), trials);
        return model;
    }

    /// <summary>The sampler's coordinates for a drift of zero and a delay of half the fastest response.</summary>
    internal static double[] Start(double boundary) => [0, Math.Log(boundary), 0];

    /// <summary>Draws one trial from its drift, boundary distance and delay, without stepping through time.</summary>
    internal static double Draw(ReadOnlySpan<double> inputs, IRandomSource rng)
    {
        var (drift, boundary, delay) = (inputs[0], inputs[1], inputs[2]);

        // From a start midway, the decision time has the same distribution at both boundaries. Draw the choice by itself.
        var choice = rng.NextDouble() * (1 + Math.Exp(-drift * boundary)) < 1 ? 1 : -1;
        double time;
        do
        {
            // Propose the time to the boundary ahead as if there were no other. At least half of these are kept.
            time = FirstPassage(boundary / 2, Math.Abs(drift), rng);
        }
        while (!AvoidsOtherBoundary(time / (boundary * boundary), rng));

        return choice * (delay + time);
    }

    private static CustomDistribution Create(Expr drift, Expr boundary, Expr delay, Func<Expr, Expr> logPassage) =>
        new("Diffusion", DistributionSupport.Real, [drift, boundary, delay], (trial, p) =>
        {
            var (v, a) = (p[0], p[1]);
            var response = Max(trial, -trial);
            var choice = trial / response;
            var decision = response - p[2];
            return (0.5 * v * ((choice * a) - (v * decision))) - (2 * Log(a)) + logPassage(decision / (a * a));
        }, Draw);

    // The next two return the same value for every ratio u. They give the log density of the time to one boundary, without
    // drift and with the boundaries one unit apart. For u up to 0.5 the first term left out here is below 1e-16 of the sum.
    private static Expr LogShort(Expr u, int terms = 6) =>
        (-0.5 * Math.Log(8 * Math.PI)) - (1.5 * Log(u)) - (0.125 / u) + LogSeries(1 / u, terms);

    private static Expr LogLong(Expr u) =>
        Math.Log(Math.PI) - (0.5 * Math.PI * Math.PI * u) + LogSeries(4 * Math.PI * Math.PI * u, 6);

    // Both series have this form after division by their largest exponential. The sum starts at 1, so it cannot round to
    // zero while the rate is large: 1 - 3 exp(-rate) + 5 exp(-3 rate) - 7 exp(-6 rate) + ...
    private static Expr LogSeries(Expr rate, int terms)
    {
        Expr sum = 1.0;
        for (var k = 1; k < terms; k++)
        {
            var factor = k % 2 == 0 ? (2 * k) + 1 : -((2 * k) + 1);
            sum += factor * Exp(-0.5 * k * (k + 1) * rate);
        }

        return Log(sum);
    }

    // The time that a path takes to move a distance forward for the first time. Its distribution is inverse Gaussian.
    // This form of the method of Michael, Schucany and Haas also works at a speed of zero, where the mean is infinite.
    private static double FirstPassage(double distance, double speed, IRandomSource rng)
    {
        var z = NormalDistribution.Standard.Sample(rng);
        var square = z * z;
        var sum = square + (2 * distance * speed);
        var time = 2 * distance * distance / (sum + Math.Sqrt(square * (square + (4 * distance * speed))));
        var other = distance / speed;
        return rng.NextDouble() * (distance + (speed * time)) < distance ? time : other * other / time;
    }

    // A path that reaches the boundary ahead at this time may have touched the other one on the way. The chance that it
    // did not is the product of (1 - exp(-n / ratio)) cubed over n = 1, 2, ... It equals the sum in LogSeries.
    private static bool AvoidsOtherBoundary(double ratio, IRandomSource rng)
    {
        var limit = rng.NextDouble();
        var step = Math.Exp(-1 / ratio);
        var chance = 1.0;
        for (var power = step; power > 1e-17; power *= step)
        {
            chance *= (1 - power) * (1 - power) * (1 - power);
            if (chance <= limit)
            {
                return false;
            }
        }

        return true;
    }
}
