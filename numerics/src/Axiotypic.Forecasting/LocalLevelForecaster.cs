// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Conditioning;

namespace Axiotypic.Forecasting;

/// <summary>A random walk observed with independent measurement errors.</summary>
internal sealed class LocalLevelForecaster : Forecaster
{
    private readonly double _levelVariance;
    private readonly double _measurementVariance;
    private readonly double? _initialLevel;
    private readonly double _initialVariance;

    internal LocalLevelForecaster(double levelVariance, double measurementVariance, double? initialLevel,
        double initialVariance) : base("Local level")
    {
        CheckVariance(levelVariance, nameof(levelVariance));
        CheckVariance(measurementVariance, nameof(measurementVariance));
        CheckVariance(initialVariance, nameof(initialVariance));
        if (initialLevel is double initial && !double.IsFinite(initial))
        {
            throw new ArgumentOutOfRangeException(nameof(initialLevel), initial, "The starting level must be finite.");
        }

        _levelVariance = levelVariance;
        _measurementVariance = measurementVariance;
        _initialLevel = initialLevel;
        _initialVariance = initialVariance;
    }

    private static void CheckVariance(double value, string parameter)
    {
        if (!double.IsFinite(value) || value < 0)
        {
            throw new ArgumentOutOfRangeException(parameter, value, "A variance must be nonnegative and finite.");
        }
    }

    protected override ForecastModel FitCore(ReadOnlySpan<double> history)
    {
        if (history.IsEmpty)
        {
            throw new ArgumentException("The local level needs at least one period.", nameof(history));
        }

        // The origin is in the original units. A null origin denotes diffuse rank one.
        var origin = _initialLevel;
        var displacement = default(Scaled);
        var variance = new Scaled(_initialVariance, 0);
        var stateRow = 0;
        var likelihood = new ExactProductSum();
        for (var i = 0; i < history.Length; i++)
        {
            var reading = history[i];
            if (double.IsNaN(reading))
            {
                continue;
            }

            if (origin is null)
            {
                // Unit diffuse loading. The first reading leaves variance R, regardless of preceding gaps.
                // Include the normalizing constant, as in the exact diffuse likelihood with no burn-in.
                origin = reading;
                variance = new Scaled(_measurementVariance, 0);
                stateRow = i;
                likelihood.AddProduct(-0.5, Math.Log(2 * Math.PI));
                continue;
            }

            var steps = i - stateRow;
            var shift = UnitShift(variance, steps);
            var prediction = PredictVariance(variance, steps, shift);
            var noise = Math.ScaleB(_measurementVariance, 2 * shift);

            // Nearby readings subtract exactly. Carry the small displacement between updates
            // instead of rounding it into a large level every month. If the reading is far
            // away, use the absolute coordinates so a small reading keeps all its digits.
            var difference = reading - origin.Value;
            var nearby = Math.Abs(difference) <= 0.5 * Math.Abs(origin.Value);
            var mean = displacement.Restore(shift);
            if (!nearby)
            {
                mean += Math.ScaleB(origin.Value, shift);
            }

            var observation = Math.ScaleB(nearby ? difference : reading, shift);
            var update = Observe(mean, prediction, noise, observation, i);
            if (noise == 0)
            {
                // An exact observation fixes the level even if changing units rounded the reading.
                origin = reading;
                displacement = default;
            }
            else if (prediction > 0)
            {
                var posterior = new Scaled(update.Mean[0], -shift);
                if (nearby)
                {
                    displacement = posterior;
                }
                else
                {
                    origin = posterior.Restore();
                    displacement = default;
                }
            }

            variance = new Scaled(update.Covariance[0, 0], -2 * shift);
            stateRow = i;
            likelihood.AddProduct(update.LogDensity, 1);
            // Only finite densities transform with the observation units.
            likelihood.AddProduct(shift, Math.Log(2));
        }

        if (origin is null)
        {
            throw new ArgumentException("An unknown starting level needs at least one known value.", nameof(history));
        }

        var logLikelihood = likelihood.GetSum();
        if (!double.IsFinite(logLikelihood))
        {
            throw new OverflowException("The log likelihood is too large in magnitude for a double.");
        }

        var remaining = history.Length - 1 - stateRow;
        var forecastShift = UnitShift(variance, remaining + 1);
        var terminal = PredictVariance(variance, remaining, forecastShift);
        if (!double.IsFinite(Math.ScaleB(terminal, -2 * forecastShift)))
        {
            throw new OverflowException("The predicted level variance is too large for a double.");
        }

        var level = origin.Value + displacement.Restore();
        return new LocalLevelModel(level, terminal, logLikelihood, Math.ScaleB(_levelVariance, 2 * forecastShift),
            Math.ScaleB(_measurementVariance, 2 * forecastShift), forecastShift);
    }

    private int UnitShift(Scaled variance, int steps)
    {
        // Change units after a large initial uncertainty contracts. Judge the two
        // innovation terms separately so a small positive noise never becomes zero.
        var prior = variance.Value == 0 ? int.MinValue : Math.ILogB(variance.Value) + variance.Exponent;
        if (steps > 0)
        {
            prior = Math.Max(prior, Math.ILogB(_levelVariance));
        }

        var noise = Math.ILogB(_measurementVariance);
        var largest = Math.Max(prior, noise);
        var smallest = Math.Min(prior, noise);
        if (smallest == int.MinValue)
        {
            smallest = largest;
        }

        // Leave 32 exponent bits for up to 2^31 transitions and the innovation.
        // Scaling a level by 2^64 lifts even the smallest variance into the normal
        // range with room for another 2^31 observations of a constant level.
        const int Limit = 1022 - 32;
        if (largest >= Limit && smallest >= -Limit)
        {
            return -16;
        }

        return smallest != int.MinValue && smallest < -Limit && largest < Limit - 128 ? 64 : 0;
    }

    // A missing row contributes a step but no observation. Add all changes across the gap in one rounding.
    private double PredictVariance(Scaled variance, int steps, int shift)
    {
        var prior = variance.Restore(2 * shift);
        var prediction = steps == 0 ? prior : Math.FusedMultiplyAdd(steps, Math.ScaleB(_levelVariance, 2 * shift), prior);
        return double.IsFinite(prediction)
            ? prediction
            : throw new OverflowException("The predicted level variance is too large for a double.");
    }

    private static GaussianUpdate Observe(double mean, double variance, double measurementVariance, double reading, int row)
    {
        ReadOnlySpan<double> prior = [variance];
        ReadOnlySpan<double> design = [1.0];
        ReadOnlySpan<double> noise = [measurementVariance];
        var (status, update) = GaussianConditioning.Linear([mean],
            new ReadOnlyTensorSpan<double>(prior, [1, 1]), new ReadOnlyTensorSpan<double>(design, [1, 1]),
            [0], new ReadOnlyTensorSpan<double>(noise, [1, 1]), [reading]);
        return status switch
        {
            ConditioningStatus.Success => update!,
            ConditioningStatus.SingularInnovation => throw new InvalidOperationException(
                $"The observation at row {row} has zero predictive variance."),
            _ => throw new ArithmeticException($"Conditioning failed at row {row} ({status})."),
        };
    }
}
