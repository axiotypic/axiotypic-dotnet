// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.Comparison;

/// <summary>The mean and variance of a quantity and of its square.</summary>
internal readonly record struct Moments(double Mean, double Variance, double Square, double SquareVariance)
{
    internal static Moments Normal(double variance) => new(0, variance, variance, 2 * variance * variance);
}

/// <summary>A target and the quantities to score. Each one is a weighted sum of unconstrained coordinates.</summary>
internal sealed record LapsProblem(string Name, ILogDensity Density, double[][] Weights, Moments[] References)
{
    /// <summary>Gets whether the first coordinate is the log variance ω of a funnel.</summary>
    internal bool IsFunnel { get; init; }

    /// <summary>Gets whether each evaluation is slow enough to need fewer seeds.</summary>
    internal bool IsCostly { get; init; }

    /// <summary>
    /// Returns the squared error of each average over the variance of the quantity, as in equation 12 of the paper. For
    /// n independent draws the expected value is 1/n.
    /// </summary>
    internal (double[] Means, double[] Squares) Errors(ReadOnlySpan<double> positions)
    {
        var averages = Average(Weights, positions, Density.CoordinateCount);
        return ([.. References.Select((r, k) => Math.Pow(averages[k].Mean - r.Mean, 2) / r.Variance)],
            [.. References.Select((r, k) => Math.Pow(averages[k].Square - r.Square, 2) / r.SquareVariance)]);
    }

    /// <summary>Returns normals with standard deviations spaced evenly on the log scale.</summary>
    internal static LapsProblem Independent(int coordinates, double narrow, double wide)
    {
        var variances = Enumerable.Range(0, coordinates)
            .Select(i => Math.Pow(narrow * Math.Pow(wide / narrow, i / (coordinates - 1.0)), 2)).ToArray();
        return new($"independent-{coordinates}", new FunctionDensity(coordinates, (x, gradient) =>
        {
            var logDensity = 0.0;
            for (var i = 0; i < x.Length; i++)
            {
                gradient[i] = -x[i] / variances[i];
                logDensity += x[i] * gradient[i] / 2;
            }

            return logDensity;
        }), Axes(coordinates), [.. variances.Select(Moments.Normal)]);
    }

    /// <summary>Returns the rotated normal of the NUTS comparison, scored on both coordinates and both axes.</summary>
    internal static LapsProblem Rotated()
    {
        const double Narrow = 1.0 / 16;
        const double Wide = 16;
        const double Marginal = (Narrow + Wide) / 2;
        var h = Math.Sqrt(0.5);
        return new("rotated", new FunctionDensity(2, (x, gradient) =>
        {
            var a = h * (x[0] + x[1]);
            var b = h * (x[0] - x[1]);
            gradient[0] = -h * ((a / Narrow) + (b / Wide));
            gradient[1] = -h * ((a / Narrow) - (b / Wide));
            return -0.5 * ((a * a / Narrow) + (b * b / Wide));
        }), [[1, 0], [0, 1], [h, h], [h, -h]],
            [Moments.Normal(Marginal), Moments.Normal(Marginal), Moments.Normal(Narrow), Moments.Normal(Wide)]);
    }

    /// <summary>Returns Neal's funnel, scored on the log variance ω, which is normal with variance 9.</summary>
    /// <remarks>See equation 29 in https://www.jmlr.org/papers/volume27/25-1452/25-1452.pdf.</remarks>
    internal static LapsProblem Funnel(bool centered)
    {
        const int Coordinates = 10;
        return new(centered ? "centered" : "noncentered", new FunctionDensity(Coordinates, (x, gradient) =>
        {
            var omega = x[0];
            var precision = centered ? Math.Exp(-omega) : 1;
            var logDensity = (-omega * omega / 18) - (centered ? (Coordinates - 1) * omega / 2 : 0);
            gradient[0] = -omega / 9;
            for (var i = 1; i < x.Length; i++)
            {
                gradient[i] = -x[i] * precision;
                logDensity += x[i] * gradient[i] / 2;
                gradient[0] += centered ? ((x[i] * x[i] * precision) - 1) / 2 : 0;
            }

            return logDensity;
        }), [Axes(Coordinates)[0]], [Moments.Normal(9)])
        {
            IsFunnel = true,
        };
    }

    /// <summary>Returns the published radon regression, on the log scale for its standard deviation.</summary>
    internal static LapsProblem Radon(string fixture)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(fixture));
        var data = document.RootElement.GetProperty("cases").EnumerateArray()
            .Single(item => item.GetProperty("name").GetString() == PublishedRadon.Name).GetProperty("data");
        return new("radon", PublishedRadon.Build(data).Compile(), Axes(3), []) { IsCostly = true };
    }

    /// <summary>
    /// Returns a logistic regression on 1,000 simulated rows, with five predictors and 30 noncentered group intercepts.
    /// </summary>
    internal static LapsProblem Logistic()
    {
        const int Rows = 1000;
        const int Predictors = 5;
        const int Groups = 30;
        // The coordinates are the intercept, the slopes, the log of the group deviation and the standardized effects.
        const int LogDeviation = Predictors + 1;
        const int FirstEffect = Predictors + 2;
        const int Coordinates = FirstEffect + Groups;
        var rng = PhiloxStreams.Create(4242, RandomStreamOperation.BayesianPrior);
        var x = new double[Rows * Predictors];
        NormalDistribution.Standard.Sample(x, rng);
        var effects = new double[Groups];
        NormalDistribution.Standard.Sample(effects, rng);
        double[] slopes = [0.8, -0.5, 0.3, 0, 0.2];
        var successes = new bool[Rows];
        for (var row = 0; row < Rows; row++)
        {
            var logOdds = -0.4 + (0.7 * effects[row % Groups]);
            for (var j = 0; j < Predictors; j++)
            {
                logOdds += slopes[j] * x[(row * Predictors) + j];
            }

            successes[row] = rng.NextDouble() < 1 / (1 + Math.Exp(-logOdds));
        }

        return new("logistic", new FunctionDensity(Coordinates, (q, gradient) =>
        {
            // The deviation has a standard half-normal prior. Its log Jacobian is q[LogDeviation].
            var deviation = Math.Exp(q[LogDeviation]);
            var logDensity = q[LogDeviation] - (deviation * deviation / 2);
            for (var i = 0; i < q.Length; i++)
            {
                if (i != LogDeviation)
                {
                    gradient[i] = -q[i];
                    logDensity -= q[i] * q[i] / 2;
                }
            }

            gradient[LogDeviation] = 1 - (deviation * deviation);
            for (var row = 0; row < Rows; row++)
            {
                var predictors = x.AsSpan(row * Predictors, Predictors);
                var effect = FirstEffect + (row % Groups);
                var logOdds = q[0] + (deviation * q[effect]);
                for (var j = 0; j < predictors.Length; j++)
                {
                    logOdds += q[1 + j] * predictors[j];
                }

                var decay = Math.Exp(-Math.Abs(logOdds));
                logDensity += (successes[row] ? logOdds : 0) - Math.Max(logOdds, 0) - double.LogP1(decay);
                var residual = (successes[row] ? 1 : 0) - ((logOdds > 0 ? 1 : decay) / (1 + decay));
                gradient[0] += residual;
                for (var j = 0; j < predictors.Length; j++)
                {
                    gradient[1 + j] += residual * predictors[j];
                }

                gradient[LogDeviation] += residual * deviation * q[effect];
                gradient[effect] += residual * deviation;
            }

            return logDensity;
        }), Axes(Coordinates), [])
        {
            IsCostly = true,
        };
    }

    /// <summary>Estimates the references from a long NUTS fit, for a target without exact ones.</summary>
    internal LapsProblem WithLongReference(ulong seed, CancellationToken cancellationToken)
    {
        var options = new NutsOptions(seed) { Chains = 8, Warmup = 1000, Draws = 10000 };
        var positions = LapsTrial.Flatten(NutsSampler.Sample(Density, options, cancellationToken: cancellationToken));
        return this with
        {
            References = [.. Average(Weights, positions, Density.CoordinateCount).Select(a =>
                new Moments(a.Mean, a.Square - (a.Mean * a.Mean), a.Square, a.Fourth - (a.Square * a.Square)))],
        };
    }

    private static (double Mean, double Square, double Fourth)[] Average(double[][] weights,
        ReadOnlySpan<double> positions, int coordinates)
    {
        var sums = new (double Mean, double Square, double Fourth)[weights.Length];
        var count = positions.Length / coordinates;
        for (var draw = 0; draw < count; draw++)
        {
            var position = positions.Slice(draw * coordinates, coordinates);
            for (var k = 0; k < sums.Length; k++)
            {
                var value = 0.0;
                for (var i = 0; i < position.Length; i++)
                {
                    value += weights[k][i] * position[i];
                }

                var square = value * value;
                sums[k].Mean += value / count;
                sums[k].Square += square / count;
                sums[k].Fourth += square * square / count;
            }
        }

        return sums;
    }

    private static double[][] Axes(int coordinates) => [.. Enumerable.Range(0, coordinates).Select(axis =>
        Enumerable.Range(0, coordinates).Select(i => i == axis ? 1.0 : 0).ToArray())];
}

internal delegate double LogDensityFunction(ReadOnlySpan<double> position, Span<double> gradient);

/// <summary>Applies the rejection rule of <see cref="ILogDensity"/> to a function without shared state.</summary>
internal sealed class FunctionDensity(int coordinateCount, LogDensityFunction function) : ILogDensity
{
    public int CoordinateCount => coordinateCount;

    public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
    {
        var logDensity = function(position, gradient);
        if (double.IsFinite(logDensity) && !gradient.ContainsAnyExceptInRange(-double.MaxValue, double.MaxValue))
        {
            return logDensity;
        }

        gradient.Fill(double.NaN);
        return double.NegativeInfinity;
    }
}
