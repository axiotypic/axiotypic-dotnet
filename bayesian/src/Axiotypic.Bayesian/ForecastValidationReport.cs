// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

/// <summary>Forecasts from consecutive origins with one joint score per window.</summary>
public sealed class ForecastValidationReport
{
    private readonly ScoringTarget _target;

    internal ForecastValidationReport(ScoringTarget target, int horizon, ForecastAttempt[] attempts)
    {
        _target = target;
        Horizon = horizon;
        Attempts = Array.AsReadOnly(attempts);
        if (attempts.All(a => a.Status == RefitStatus.Succeeded))
        {
            Elpd = PredictiveScore.Total(Array.ConvertAll(attempts, a => a.Elpd!.Value));
        }
    }

    /// <summary>Gets the response keys, scale, conditioning rule and optional horizon label.</summary>
    public ObservationTarget Target => _target.Identity!;
    /// <summary>Gets the number of periods forecast from each origin.</summary>
    public int Horizon { get; }
    /// <summary>Gets every scheduled origin in chronological order.</summary>
    public IReadOnlyList<ForecastAttempt> Attempts { get; }
    /// <summary>Gets the largest number of windows that share no forecast rows. Their training histories still overlap.</summary>
    public int SeparateOrigins => (Attempts.Count - 1) / Horizon + 1;
    /// <summary>Gets whether every origin supplied a checked forecast.</summary>
    public bool IsComplete => Elpd.HasValue;
    /// <summary>Gets the sum of the window scores only when every forecast succeeded.</summary>
    public double? Elpd { get; }
    /// <summary>Unavailable. Overlapping windows and nested histories do not give independent contributions.</summary>
    public double? StandardError { get; }

    /// <summary>Subtracts a reference total for the same ordered observations and forecast schedule.</summary>
    /// <exception cref="ArgumentException">The cutoffs, horizon, responses or prediction questions differ.</exception>
    /// <exception cref="InvalidOperationException">Either report is incomplete.</exception>
    /// <exception cref="OverflowException">The difference overflows.</exception>
    public double ElpdDifference(ForecastValidationReport reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        if (Horizon != reference.Horizon)
        {
            throw new ArgumentException("The forecast horizons differ.", nameof(reference));
        }

        if (Attempts.Count != reference.Attempts.Count || Attempts[0].TrainingCutoff != reference.Attempts[0].TrainingCutoff)
        {
            throw new ArgumentException("The training cutoffs differ.", nameof(reference));
        }

        if (_target.Mismatch(reference._target) is { } mismatch)
        {
            throw new ArgumentException(mismatch, nameof(reference));
        }

        if (!IsComplete || !reference.IsComplete)
        {
            throw new InvalidOperationException("Both reports need a checked score at every origin.");
        }

        return PredictiveScore.Total(Attempts.Zip(reference.Attempts, (a, b) => a.Elpd!.Value - b.Elpd!.Value).ToArray());
    }
}
