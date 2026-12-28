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

        // A null mean denotes diffuse rank one. Leading gaps leave that rank unchanged.
        var level = _initialLevel;
        var variance = _initialVariance;
        var stateRow = 0;
        var likelihood = new ExactProductSum();
        for (var i = 0; i < history.Length; i++)
        {
            var reading = history[i];
            if (double.IsNaN(reading))
            {
                continue;
            }

            if (level is null)
            {
                // Unit diffuse loading. The first reading leaves variance R, regardless of preceding gaps.
                // Include the normalizing constant, as in the exact diffuse likelihood with no burn-in.
                level = reading;
                variance = _measurementVariance;
                stateRow = i;
                likelihood.AddProduct(-0.5, Math.Log(2 * Math.PI));
                continue;
            }

            var prediction = PredictVariance(variance, i - stateRow);
            var update = Observe(level.Value, prediction, reading, i);
            level = update.Mean[0];
            variance = update.Covariance[0, 0];
            stateRow = i;
            likelihood.AddProduct(update.LogDensity, 1);
        }

        if (level is null)
        {
            throw new ArgumentException("An unknown starting level needs at least one known value.", nameof(history));
        }

        var logLikelihood = likelihood.GetSum();
        if (!double.IsFinite(logLikelihood))
        {
            throw new OverflowException("The log likelihood is too large in magnitude for a double.");
        }

        var terminal = PredictVariance(variance, history.Length - 1 - stateRow);
        return new LocalLevelModel(level.Value, terminal, logLikelihood, _levelVariance, _measurementVariance);
    }

    // A missing row contributes a step but no observation. Add all changes across the gap in one rounding.
    private double PredictVariance(double variance, int steps)
    {
        var prediction = Math.FusedMultiplyAdd(steps, _levelVariance, variance);
        return double.IsFinite(prediction)
            ? prediction
            : throw new OverflowException("The predicted level variance is too large for a double.");
    }

    private GaussianUpdate Observe(double mean, double variance, double reading, int row)
    {
        ReadOnlySpan<double> prior = [variance];
        ReadOnlySpan<double> design = [1.0];
        ReadOnlySpan<double> noise = [_measurementVariance];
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
