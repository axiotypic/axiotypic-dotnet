// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Conditioning;

namespace Axiotypic.Statistics.Forecasting;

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

    internal static void CheckVariance(double value, string parameter)
    {
        if (!double.IsFinite(value) || value < 0)
        {
            throw new ArgumentOutOfRangeException(parameter, value, "A variance must be nonnegative and finite.");
        }
    }

    protected override ForecastModel FitCore(ReadOnlySpan<double> history) => Filter(history);

    internal LocalLevelModel Filter(ReadOnlySpan<double> history, LocalLevelProfile? profile = null)
    {
        if (history.IsEmpty)
        {
            throw new ArgumentException("The local level needs at least one period.", nameof(history));
        }

        var diffuse = !_initialLevel.HasValue;
        var level = new LocalLevelMean(_initialLevel.GetValueOrDefault());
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

            if (diffuse)
            {
                // Unit diffuse loading. Leading gaps do not change the rank or the first contribution.
                diffuse = false;
                level = new LocalLevelMean(reading);
                variance = new Scaled(_measurementVariance, 0);
                stateRow = i;
                likelihood.AddProduct(-0.5, Math.Log(2 * Math.PI));
                continue;
            }

            var steps = i - stateRow;
            var prediction = PredictVariance(variance, steps);
            variance = Observe(ref level, prediction, reading, i, ref likelihood, steps, profile);
            stateRow = i;
        }

        if (diffuse)
        {
            throw new ArgumentException("An unknown starting level needs at least one known value.", nameof(history));
        }

        var logLikelihood = likelihood.GetSum();
        if (!double.IsFinite(logLikelihood))
        {
            throw new OverflowException("The log likelihood is too large in magnitude for a double.");
        }

        var terminal = PredictVariance(variance, history.Length - 1 - stateRow);
        if (!double.IsFinite(terminal.Restore()))
        {
            throw new OverflowException("The predicted level variance is too large for a double.");
        }

        return new LocalLevelModel(level, terminal, logLikelihood, _levelVariance, _measurementVariance);
    }

    // The largest history contains fewer than 2^31 changes. Leave 32 exponent bits
    // for their sum and the innovation. Lift small variances before rounding a posterior.
    private static int UnitShift(int exponent) => exponent switch
    {
        int.MinValue => 0,
        >= 990 => -16,
        < -990 => 64,
        _ => 0,
    };

    private Scaled PredictVariance(Scaled variance, int steps)
    {
        var exponent = variance.Value == 0 ? int.MinValue : Math.ILogB(variance.Value) + variance.Exponent;
        if (steps > 0)
        {
            exponent = Math.Max(exponent, Math.ILogB(_levelVariance));
        }

        var shift = UnitShift(exponent);
        var prior = variance.Restore(2 * shift);
        var prediction = steps == 0 ? prior : Math.FusedMultiplyAdd(steps, Math.ScaleB(_levelVariance, 2 * shift), prior);
        return new Scaled(prediction, -2 * shift);
    }

    private Scaled Observe(ref LocalLevelMean level, Scaled prediction, double reading, int row,
        ref ExactProductSum likelihood, int steps, LocalLevelProfile? profile)
    {
        // The innovation is the sum of independent state and measurement errors.
        // Condition the error with the finer units, so neither variance is lost
        // when the other needs a large change of scale. For a measurement error
        // the posterior state is the reading minus that error, with its variance.
        var stateShift = -prediction.Exponent / 2;
        var noiseShift = UnitShift(Math.ILogB(_measurementVariance));
        if (_measurementVariance == 0)
        {
            noiseShift = stateShift;
        }
        else if (prediction.Value == 0)
        {
            stateShift = noiseShift;
        }

        var measurement = Math.ScaleB(_measurementVariance, 2 * noiseShift);
        var conditionNoise = noiseShift > stateShift || (noiseShift == stateShift && measurement < prediction.Value);
        var latentShift = Math.Max(stateShift, noiseShift);
        var observationShift = Math.Min(stateShift, noiseShift);
        var loading = Math.ScaleB(1, observationShift - latentShift);

        var residual = level.Residual(reading, observationShift, out var difference);
        var update = Condition(conditionNoise ? measurement : prediction.Value, loading,
            conditionNoise ? prediction.Value : measurement, residual, row);
        likelihood.AddProduct(update.LogDensity, 1);
        likelihood.AddProduct(observationShift, Math.Log(2));
        profile?.Add(steps, prediction.Restore(), Math.ScaleB(residual, -observationShift));

        if (_measurementVariance == 0)
        {
            level = new LocalLevelMean(reading);
        }
        else if (prediction.Value > 0)
        {
            if (_levelVariance == 0)
            {
                // With no transitions, all readings have identical precision. Keep
                // their exact first moment so order cannot affect the fitted mean.
                level.AddReading(reading, _initialLevel.HasValue ? _initialVariance : _measurementVariance,
                    _measurementVariance);
            }
            else
            {
                var change = new Scaled(update.Mean[0], -latentShift);
                level.Move(reading, change, conditionNoise, difference, prediction, _measurementVariance);
            }
        }

        return new Scaled(update.Covariance[0, 0], -2 * latentShift);
    }

    private static GaussianConditioningResult Condition(double variance, double loading, double noiseVariance,
        double residual, int row)
    {
        if (!double.IsFinite(residual))
        {
            throw new ArithmeticException($"The residual at row {row} is too large for a double.");
        }

        ReadOnlySpan<double> prior = [variance];
        ReadOnlySpan<double> design = [loading];
        ReadOnlySpan<double> noise = [noiseVariance];
        var update = GaussianConditioning.Linear([0.0],
            new ReadOnlyTensorSpan<double>(prior, [1, 1]), new ReadOnlyTensorSpan<double>(design, [1, 1]),
            [0], new ReadOnlyTensorSpan<double>(noise, [1, 1]), [residual]);
        return update.Status switch
        {
            GaussianConditioningStatus.Success => update,
            GaussianConditioningStatus.SingularInnovation => throw new InvalidOperationException(
                $"The observation at row {row} has zero predictive variance."),
            var status => throw new ArithmeticException($"Conditioning failed at row {row} ({status})."),
        };
    }
}
