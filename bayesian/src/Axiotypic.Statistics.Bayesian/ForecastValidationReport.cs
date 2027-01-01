// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Forecasts from ordered origins with one joint score per window.</summary>
/// <remarks>
/// Each forecast uses only the history available at its origin. With a horizon of two,
/// a forecast after month 6 predicts months 7 and 8 together. The forecast after month 7
/// also scores month 8. Overlapping windows share data, so treating these scores as
/// independent would give a misleading standard error.
/// See <see href="https://doi.org/10.1080/00949655.2020.1783262">Bürkner, Gabry and Vehtari (2020)</see>, section 2.
/// </remarks>
public sealed class ForecastValidationReport : IContentSource
{
    private readonly ScoringTarget _target;

    internal ForecastValidationReport(ScoringTarget target, int horizon, ForecastAttempt[] attempts)
    {
        _target = Through(target, attempts[^1].TrainingCutoff + horizon);
        Horizon = horizon;
        Attempts = Array.AsReadOnly(attempts);

        // Equal-length windows finish in origin order. Taking the earliest available finish
        // leaves the most room for the remaining disjoint windows.
        var available = 0;
        foreach (var attempt in attempts)
        {
            if (attempt.TrainingCutoff >= available)
            {
                SeparateOrigins++;
                available = attempt.TrainingCutoff + horizon;
            }
        }

        if (attempts.All(a => a.Status == RefitStatus.Succeeded))
        {
            Elpd = PredictiveScore.Total(Array.ConvertAll(attempts, a => a.Elpd!.Value));
        }
    }

    private static ScoringTarget Through(ScoringTarget target, int end)
    {
        var identity = target.Identity!;
        if (end == identity.RowKeys.Count)
        {
            return target;
        }

        // Only later rows may have ranges or different entry limits. Use the same representation as a model
        // declared with just the rows through the last forecast window.
        var data = target.Data![..end];
        var ranges = target.Ranges is { } reports && Array.FindIndex(reports, 0, end, r => r.Lower != r.Upper) >= 0
            ? reports[..end] : null;
        return target with
        {
            Data = data,
            Trials = target.Trials?[..end],
            UpperCounts = target.UpperCounts is { } upper && Enumerable.Range(0, end).Any(i => upper[i] != data[i])
                ? upper[..end] : null,
            Ranges = ranges,
            Kind = target.Kind == LikelihoodKind.Censored && ranges is null ? LikelihoodKind.Density : target.Kind,
            Selection = target.Selection is { Length: > 1 } limits ? Truncated.CompactSelection(limits[..end]) : target.Selection,
            Identity = new ObservationTarget(identity.Name, identity.RowKeys.Take(end).ToArray(),
                identity.Scale, identity.Conditioning, identity.Horizon),
        };
    }

    /// <summary>Gets the response keys through the last forecast window, scale, conditioning rule and optional horizon label.</summary>
    public ObservationTarget Target => _target.Identity!;
    /// <summary>Gets the number of periods forecast from each origin.</summary>
    public int Horizon { get; }
    /// <summary>Gets every scheduled origin in chronological order.</summary>
    public IReadOnlyList<ForecastAttempt> Attempts { get; }
    /// <summary>Gets the largest number of windows that share no forecast rows. Their training histories still overlap.</summary>
    public int SeparateOrigins { get; }
    /// <summary>Gets whether every origin supplied a checked forecast.</summary>
    public bool IsComplete => Elpd.HasValue;
    /// <summary>Gets the sum of the window scores only when every forecast succeeded.</summary>
    public double? Elpd { get; }
    /// <summary>Unavailable. A single origin gives only one score, and multiple origins share training rows.</summary>
    public double? StandardError { get; }
    /// <summary>Gets the exception that the progress callback threw, or null. Its message can include caller data.</summary>
    /// <remarks>It does not affect the attempts. The callback got no more reports. See <see cref="RefitProgress"/>.</remarks>
    public Exception? ProgressFailure { get; internal init; }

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

        if (!Attempts.Select(a => a.TrainingCutoff).SequenceEqual(reference.Attempts.Select(a => a.TrainingCutoff)))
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

    /// <summary>Describes the forecasts at each origin and why there is no standard error.</summary>
    /// <param name="options">The culture for numbers and the maximum number of attempts to list.</param>
    /// <returns>The attempts and any warnings, with a total only if every origin succeeded.</returns>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var note = Attempts.Count == 1
            ? "There is no standard error with only one forecast origin."
            : SeparateOrigins == Attempts.Count
                ? "There is no standard error. The training histories overlap."
                : "There is no standard error. The training histories overlap and some forecast windows share observations.";
        return AttemptContent.Describe(options, Attempts, attempt => attempt.Status, attempt => attempt.Options,
            options.Text($"Forecast horizon of {Horizon} {(Horizon == 1 ? "period" : "periods")}"),
            new("Origin", attempt => attempt.Origin),
            new("Status", attempt => AttemptContent.Status(attempt.Status, attempt.Failure)),
            new("ELPD", attempt => attempt.Elpd) { Format = "G8" },
            new("Refit reason", attempt => attempt.RefitReason))
            .WithProgressFailure(ProgressFailure, options)
            .WithTotal(Elpd, options)
            .Add(new CalloutBlock(CalloutKind.Note, note));
    }

    /// <summary>Writes the content from <see cref="ToContent"/> as plain text in the invariant culture.</summary>
    /// <returns>The text. Each line ends with <c>\n</c>.</returns>
    public override string ToString() => TextContentWriter.Render(this);
}
