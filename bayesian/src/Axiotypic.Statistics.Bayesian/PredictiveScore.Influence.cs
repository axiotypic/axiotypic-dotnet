// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class PredictiveScore
{
    /// <summary>Refits without each selected row and measures the change in a named scalar posterior mean.</summary>
    /// <remarks>
    /// Supply the original row-wise LOO score, even for units without warnings. This operation does not replace
    /// scores. The builder must preserve the meaning and scale of the quantity and learn only on training data.
    /// </remarks>
    /// <param name="full">The posterior that supplied this score. Its sampling check must pass.</param>
    /// <param name="target">The ordered observation keys, scalar name, reporting scale and population requirements.</param>
    /// <param name="rowKeys">Distinct observation keys in the desired report order.</param>
    /// <param name="options">
    /// Fit settings. Seeds use the original row positions as offsets. Use at least two chains, because a fit with one chain
    /// never passes its check.
    /// </param>
    /// <param name="rebuild">A fresh model per split. Use Model.LeaveOut for fixed, common inputs.</param>
    /// <param name="workers">Maximum concurrent builders and fits. Each sampler runs its chains on one worker.</param>
    /// <param name="checks">Sampling checks for both the full and omitted fits, or null for defaults.</param>
    /// <param name="progress">Optional synchronous reports, one at a time, on the threads that run the attempts. See <see cref="RefitProgress"/>.</param>
    /// <param name="cancellationToken">Interrupts refits and returns completed work and all unfinished keys.</param>
    /// <exception cref="ArgumentException">The posterior, target, keys, scalar or schedule is incompatible.</exception>
    /// <exception cref="InvalidOperationException">The score does not support row influence or the full fit failed its check.</exception>
    /// <exception cref="OverflowException">The seed schedule overflows.</exception>
    public InfluenceReport Influence(Posterior full, InfluenceTarget target, ReadOnlySpan<string> rowKeys, NutsOptions options,
        Func<RefitSplit, RefitModel> rebuild, int workers = 1, SamplingCheckOptions? checks = null,
        Action<RefitProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(full);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(rebuild);
        var indices = SelectRows(full, target, rowKeys);
        var scalar = target.Scalar(full);
        // Even a pre-canceled request reports the full estimate and every reserved stream, so this work ignores the token.
        var check = full.CheckSampling(checks, CancellationToken.None);
        if (!check.Passed)
        {
            var reason = check.Findings.Count > 0 ? check.Findings[0].ToString() : check.Unavailable[0].ToString();
            throw new InvalidOperationException($"The full fit failed its sampling check. {reason}");
        }

        var summary = scalar.Summary(element: 0, level: 0.9, CancellationToken.None);
        if (!double.IsFinite(summary.Mean))
        {
            throw new InvalidOperationException($"The full mean of '{target.Name}' is not finite.");
        }

        var (attempts, progressFailure) = RunRefits(indices, options, Prepare, workers, checks, progress, cancellationToken, Estimate);
        return new InfluenceReport(target, this, summary, attempts) { ProgressFailure = progressFailure };

        RefitModel Prepare(RefitSplit split)
        {
            target.CheckPopulation(split);
            return rebuild(split);
        }

        ElementSummary Estimate(Posterior training)
        {
            var omitted = target.Scalar(training);
            if (omitted.IsDeterministic != scalar.IsDeterministic)
            {
                throw new InvalidOperationException($"'{target.Name}' changed between a parameter and a calculation.");
            }

            var result = omitted.Summary(element: 0, level: 0.9, cancellationToken);
            if (!double.IsFinite(result.Mean - summary.Mean))
            {
                throw new ArithmeticException($"The change in '{target.Name}' is not finite.");
            }

            return result;
        }
    }

    private int[] SelectRows(Posterior full, InfluenceTarget target, ReadOnlySpan<string> rowKeys)
    {
        RequireRows();
        if (Target.Groups is not null || ExactRefitCount != 0 || Target.Identity is not { } identity)
        {
            throw new InvalidOperationException("Supply the original row-wise LOO score with observation keys, before any score replacements.");
        }

        if (Target.FitId != full.FitId)
        {
            throw new ArgumentException("Supply the posterior used to compute this score.", nameof(full));
        }

        if (identity.Name != target.Observations.Name)
        {
            throw new ArgumentException("The response names differ.", nameof(target));
        }

        if (identity.Mismatch(target.Observations) is { } mismatch)
        {
            throw new ArgumentException(mismatch, nameof(target));
        }

        var selected = ObservationKeys.Copy(rowKeys);
        var positions = Enumerable.Range(0, identity.RowKeys.Count).ToDictionary(i => identity.RowKeys[i], StringComparer.Ordinal);
        var indices = new int[selected.Count];
        for (var i = 0; i < indices.Length; i++)
        {
            if (!positions.TryGetValue(selected[i], out indices[i]))
            {
                throw new ArgumentException($"Unknown observation key '{selected[i]}'.", nameof(rowKeys));
            }
        }

        return indices;
    }
}
