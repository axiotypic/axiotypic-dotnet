// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.Bayesian;

// Finds the mix of models with the largest sum of log scores, as in Yao et al. (2018), https://doi.org/10.1214/17-BA1091.
// The weights w minimize -mean(log(P w)) + sum(w) over w >= 0, where P holds the density of each unit under each model.
// The second term replaces the constraint that the weights add up to one: at the minimum they do so by themselves.
// The method is the primal-dual interior point method of Boyd and Vandenberghe (2004), section 11.7,
// https://web.stanford.edu/~boyd/cvxbook/. It needs no special case for identical models, which share their weight.
internal static class StackingWeights
{
    // The average product of a weight and its multiplier, and the largest slope that no multiplier explains.
    private const double WeightTolerance = 1e-12;
    private const double SlopeTolerance = 1e-12;

    // No other weights can raise the mean log score by more than this. Rounding can stop the search just short of the
    // tolerances above, so a result that meets this limit is still good.
    internal const double LargestGap = 1e-9;

    /// <summary>Gets one weight per model from the expected log predictive densities of each model in unit order.</summary>
    internal static double[] Solve(double[][] elpd)
    {
        // Each step needs a dense curvature matrix. Check its size before allocating the per-model workspaces.
        if ((long)elpd.Length * elpd.Length > Array.MaxLength)
        {
            throw new OverflowException("Too many models for the stacking matrix.");
        }

        var relative = RelativeDensities(elpd);
        var point = new Point(relative, Filled(elpd.Length, 1.0 / elpd.Length), Filled(elpd.Length, 1));
        for (var i = 0; i < 200 && !(point.Average <= WeightTolerance && point.LargestSlopeError <= SlopeTolerance); i++)
        {
            if (Next(point, relative) is not { } next)
            {
                break;
            }

            point = next;
        }

        var weights = point.Weights;
        PinnedPrimitives.Divide(weights, PinnedPrimitives.Sum(weights), weights);
        return GapOfRelative(relative, weights) <= LargestGap ? weights
            : throw new ArithmeticException("The search for the model weights did not converge.");
    }

    /// <summary>Bounds how much more the best weights could add to the mean log score.</summary>
    internal static double Gap(double[][] elpd, double[] weights) => GapOfRelative(RelativeDensities(elpd), weights);

    // The logarithm is concave, so for any other weights v the gain is at most log(sum(v * slope)). That is at most the
    // logarithm of the largest slope.
    private static double GapOfRelative(double[][] relative, double[] weights)
        => Math.Log(TensorPrimitives.Max<double>(new Point(relative, weights, new double[weights.Length]).Slopes));

    // Divides by the largest density of each unit. This changes the total by a constant and prevents overflow.
    private static double[][] RelativeDensities(double[][] elpd)
    {
        var largest = elpd[0].ToArray();
        foreach (var model in elpd.AsSpan(1))
        {
            PinnedPrimitives.Max(largest, model, largest);
        }

        return Array.ConvertAll(elpd, model =>
        {
            var relative = new double[model.Length];
            PinnedPrimitives.Subtract(model, largest, relative);
            ExponentialKernels.Exp(relative, relative);
            return relative;
        });
    }

    private static Point? Next(Point point, double[][] relative)
    {
        var (weights, multipliers) = (point.Weights, point.Multipliers);
        var count = weights.Length;
        var target = 0.1 * point.Average;
        var matrix = point.Curvature();
        var right = new double[count];
        for (var k = 0; k < count; k++)
        {
            matrix[k * count + k] += multipliers[k] / weights[k];
            right[k] = point.Slopes[k] - 1 + target / weights[k];
        }

        if (!CholeskyFactorization.TryCreate<double>(new ReadOnlyTensorSpan<double>(matrix, [count, count]), out var factor))
        {
            return null;
        }

        var weightStep = factor.Solve(right);
        var multiplierStep = new double[count];
        var length = 1.0;
        for (var k = 0; k < count; k++)
        {
            multiplierStep[k] = (target - multipliers[k] * weightStep[k]) / weights[k] - multipliers[k];
            length = Math.Min(length, Math.Min(Limit(weights[k], weightStep[k]), Limit(multipliers[k], multiplierStep[k])));
        }

        // Shorten the step until the conditions for a minimum come closer. This makes the search converge from any start.
        var error = point.Error(target);
        for (var i = 0; i < 50; i++, length /= 2)
        {
            var next = new Point(relative, Step(weights, weightStep, length), Step(multipliers, multiplierStep, length));
            if (next.Error(target) <= (1 - 0.01 * length) * error)
            {
                return next;
            }
        }

        return null;
    }

    // Goes at most 99% of the way to zero, so that every value stays positive.
    private static double Limit(double value, double step) => step < 0 ? 0.99 * value / -step : 1;

    private static double[] Step(double[] values, double[] step, double length)
    {
        var result = new double[values.Length];
        PinnedPrimitives.MultiplyAdd(step, length, values, result);
        return result;
    }

    private static double[] Filled(int length, double value)
    {
        var values = new double[length];
        Array.Fill(values, value);
        return values;
    }

    private sealed class Point
    {
        // The density of each unit under each model, divided by its density under the mix.
        private readonly double[][] _ratios;

        internal Point(double[][] relative, double[] weights, double[] multipliers)
        {
            (Weights, Multipliers) = (weights, multipliers);
            var units = relative[0].Length;
            var mix = new double[units];
            for (var k = 0; k < weights.Length; k++)
            {
                PinnedPrimitives.MultiplyAdd(relative[k], weights[k], mix, mix);
            }

            _ratios = Array.ConvertAll(relative, model =>
            {
                var ratios = new double[units];
                PinnedPrimitives.Divide(model, mix, ratios);
                return ratios;
            });
            Slopes = Array.ConvertAll(_ratios, ratios => PinnedPrimitives.Sum(ratios) / units);
            Average = PinnedPrimitives.Dot(weights, multipliers) / weights.Length;
        }

        internal double[] Weights { get; }
        internal double[] Multipliers { get; }
        // The derivatives of the mean log score.
        internal double[] Slopes { get; }
        internal double Average { get; }
        internal double LargestSlopeError => Enumerable.Range(0, Weights.Length).Max(k => Math.Abs(SlopeError(k)));

        internal double Error(double target)
        {
            var sum = 0.0;
            for (var k = 0; k < Weights.Length; k++)
            {
                var slope = SlopeError(k);
                var product = Weights[k] * Multipliers[k] - target;
                sum += slope * slope + product * product;
            }

            return Math.Sqrt(sum);
        }

        internal double[] Curvature()
        {
            var count = Weights.Length;
            var matrix = new double[count * count];
            for (var a = 0; a < count; a++)
            {
                for (var b = 0; b <= a; b++)
                {
                    matrix[a * count + b] = matrix[b * count + a] =
                        PinnedPrimitives.Dot(_ratios[a], _ratios[b]) / _ratios[a].Length;
                }
            }

            return matrix;
        }

        private double SlopeError(int k) => 1 - Slopes[k] - Multipliers[k];
    }
}
