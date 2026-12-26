// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Reliability of the current importance ratios aggregated by original draw across all chains.</summary>
/// <param name="EffectiveSampleSize">Inverse sum of squared source masses, before accounting for serial dependence.</param>
/// <param name="MaximumWeight">Largest total normalized weight of one original draw and its descendants.</param>
/// <param name="ParetoK">Tail shape, negative infinity for constant ratios, NaN for a shared maximum across the tail and positive infinity for an unresolved tail.</param>
/// <param name="Threshold">Sample-size dependent warning threshold.</param>
/// <param name="Smoothed">Whether a fitted Pareto tail was used for estimates.</param>
public sealed record WeightCheck(double EffectiveSampleSize, double MaximumWeight, double ParetoK,
    double Threshold, bool Smoothed)
{
    /// <summary>Whether the maximum spans the whole nominal tail and its cutoff in a nonconstant sample.</summary>
    public bool HasTiedMaximum { get; internal init; }

    /// <summary>Whether the source weights pass the tail check.</summary>
    public bool Passed => HasTiedMaximum || ParetoK < Threshold;
}

/// <summary>Latest importance update. Original, input and output draw counts are per chain.</summary>
public sealed record UpdateDiagnostics(uint Update, int OriginalDraws, int InputDraws, int OutputDraws, ulong Seed, WeightCheck WeightCheck)
{
    /// <summary>Whether selection alone discarded raw weights that had failed an earlier check.</summary>
    /// <remarks>An import can leave out earlier updates. <see cref="ImportedRun.HasUnknownUpdates"/> shows this.</remarks>
    public bool EarlierWeightFailure { get; internal init; }

    /// <summary>Whether this check or an earlier failed resampling step calls for a joint refit.</summary>
    public bool RefitRecommended => EarlierWeightFailure || !WeightCheck.Passed;
}

public closed partial class ParameterDraws
{
    /// <summary>Gets the number of evidence updates since the original draws.</summary>
    public uint UpdateCount => this switch
    {
        UpdatedPosterior updated => updated.UpdateDiagnostics.Update,
        ResampledPosterior resampled => resampled.UpdateDiagnostics.Update,
        _ => Import?.UpdateCount ?? 0,
    };

    /// <summary>Begins a graph for new observations and optional new conditional parameters.</summary>
    public UpdateModel BeginUpdate() => new(this);

    /// <summary>Applies an incremental log ratio to each joint draw with Pareto smoothing.</summary>
    public UpdatedPosterior Reweight(Func<JointDraw, double> logRatio) =>
        Reweight(logRatio, smooth: true, CancellationToken.None);

    /// <summary>Applies an incremental log ratio to each joint draw with optional Pareto smoothing.</summary>
    public UpdatedPosterior Reweight(Func<JointDraw, double> logRatio, bool smooth) =>
        Reweight(logRatio, smooth, CancellationToken.None);

    /// <summary>Applies an incremental log ratio to each joint draw with Pareto smoothing.</summary>
    // As for the tensor overload, an untyped default in the second position means smooth: false.
    [OverloadResolutionPriority(-1)]
    public UpdatedPosterior Reweight(Func<JointDraw, double> logRatio, CancellationToken cancellationToken) =>
        Reweight(logRatio, smooth: true, cancellationToken);

    /// <summary>Applies an incremental log likelihood or log importance ratio to each joint draw.</summary>
    /// <param name="logRatio">Returns the increment for one joint draw.</param>
    /// <param name="smooth">Whether to use Pareto smoothing for estimates.</param>
    /// <param name="cancellationToken">Stops the calculation.</param>
    /// <remarks>
    /// Supply only the increment. Negative infinity excludes a draw. NaN and positive infinity are invalid.
    /// The callback skips excluded draws. If it throws, the exception propagates and the source draws are unchanged.
    /// </remarks>
    public UpdatedPosterior Reweight(Func<JointDraw, double> logRatio, bool smooth, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(logRatio);
        cancellationToken.ThrowIfCancellationRequested();
        var raw = new double[checked(Chains * Draws)];
        for (var c = 0; c < Chains; c++)
        {
            for (var d = 0; d < Draws; d++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                raw[c * Draws + d] = IsExcluded(c, d) ? double.NegativeInfinity
                    : Accumulate(c, d, logRatio(new JointDraw(this, c, d)));
            }
        }

        return new UpdatedPosterior(this, Variables.ToArray(), Parameters, raw, Seed, smooth, cancellationToken);
    }

    /// <summary>Applies a [chain, draw] tensor of incremental log ratios with Pareto smoothing.</summary>
    public UpdatedPosterior Reweight(ReadOnlyTensorSpan<double> logRatios) =>
        Reweight(logRatios, smooth: true, CancellationToken.None);

    /// <summary>Applies a [chain, draw] tensor of incremental log ratios with optional Pareto smoothing.</summary>
    public UpdatedPosterior Reweight(ReadOnlyTensorSpan<double> logRatios, bool smooth) =>
        Reweight(logRatios, smooth, CancellationToken.None);

    /// <summary>Applies a [chain, draw] tensor of incremental log ratios with Pareto smoothing.</summary>
    // Keep Reweight(ratios, default) binding to the Boolean overload, where default turns smoothing off.
    [OverloadResolutionPriority(-1)]
    public UpdatedPosterior Reweight(ReadOnlyTensorSpan<double> logRatios, CancellationToken cancellationToken) =>
        Reweight(logRatios, smooth: true, cancellationToken);

    /// <summary>Applies a [chain, draw] tensor of incremental log ratios, including strided views.</summary>
    /// <param name="logRatios">One increment per draw. Negative infinity excludes a draw.</param>
    /// <param name="smooth">Whether to use Pareto smoothing for estimates.</param>
    /// <param name="cancellationToken">Stops the calculation.</param>
    public UpdatedPosterior Reweight(ReadOnlyTensorSpan<double> logRatios, bool smooth, CancellationToken cancellationToken)
    {
        if (!logRatios.Lengths.SequenceEqual([Chains, Draws]))
        {
            throw new ArgumentException("Supply one log ratio per [chain, draw].", nameof(logRatios));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var raw = new double[checked(Chains * Draws)];
        for (var c = 0; c < Chains; c++)
        {
            for (var d = 0; d < Draws; d++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                raw[c * Draws + d] = IsExcluded(c, d) ? double.NegativeInfinity : Accumulate(c, d, logRatios[c, d]);
            }
        }

        return new UpdatedPosterior(this, Variables.ToArray(), Parameters, raw, Seed, smooth, cancellationToken);
    }

    // A finite log weight can recover even if its normalized weight rounded to zero.
    internal bool IsExcluded(int chain, int draw) => Importance?.Raw[chain * Draws + draw] == double.NegativeInfinity;

    // Recoverable rows still have conditional means, but cannot contribute to a simulation.
    internal bool SkipPrediction(int chain, int draw, bool simulate) =>
        IsExcluded(chain, draw) || simulate && Importance?.Normalized[chain * Draws + draw] == 0;

    internal double Accumulate(int chain, int draw, double increment)
    {
        var previous = Importance?.Raw[chain * Draws + draw] ?? 0;
        var sum = previous + increment;
        if (double.IsNaN(sum) || double.IsPositiveInfinity(sum) ||
            double.IsNegativeInfinity(sum) && double.IsFinite(previous) && double.IsFinite(increment))
        {
            throw new ArithmeticException($"Invalid log weight at chain {chain}, draw {draw}.");
        }

        return sum;
    }
}

/// <summary>Reweighted joint draws. Original sampler statistics stay on the original fit.</summary>
public sealed partial class UpdatedPosterior : ParameterDraws
{
    internal UpdatedPosterior(ParameterDraws source, VariableDraws[] variables, IReadOnlyList<ModelParameter> parameters,
        double[] raw, ulong seed, bool smooth, CancellationToken token, object? updateId = null)
        : base(source.Seed, variables, parameters, new ImportanceWeights(raw, source, smooth, token), source)
    {
        UpdateId = updateId;
        OriginalFit = source switch
        {
            UpdatedPosterior updated => updated.OriginalFit,
            ResampledPosterior resampled => resampled.OriginalFit,
            _ => source as Posterior,
        };
        UpdateDiagnostics = new(checked(source.UpdateCount + 1), Importance!.OriginalDraws, source.Draws, Draws, seed, Importance.Check)
        {
            EarlierWeightFailure = source switch
            {
                ResampledPosterior { MoveDiagnostics: null } selected => selected.UpdateDiagnostics.RefitRecommended,
                // Moves that never worked repair nothing, so the draws are still copies chosen by the failed weights.
                ResampledPosterior { MoveDiagnostics.Tuning.Succeeded: false } stuck => stuck.UpdateDiagnostics.RefitRecommended,
                ResampledPosterior moved => moved.UpdateDiagnostics.EarlierWeightFailure,
                UpdatedPosterior previous => previous.UpdateDiagnostics.EarlierWeightFailure,
                _ => false,
            },
        };
    }

    private UpdatedPosterior(UpdatedPosterior source, VariableDraws[] variables)
        : base(source.Seed, variables, source.Parameters, source.Importance, source)
    {
        UpdateId = source.UpdateId;
        OriginalFit = source.OriginalFit;
        UpdateDiagnostics = source.UpdateDiagnostics;
    }

    internal object? UpdateId { get; }

    /// <summary>Gets the original NUTS posterior, or null when starting from prior draws and for draws from a file.</summary>
    public Posterior? OriginalFit { get; }
    /// <summary>Gets diagnostics for the latest update.</summary>
    public UpdateDiagnostics UpdateDiagnostics { get; }
    /// <summary>Borrows accumulated unsmoothed log ratios in [chain, draw] order for sequential updating.</summary>
    public ReadOnlyTensorSpan<double> RawLogWeights() => new(Importance!.Raw, [Chains, Draws]);

    /// <summary>Keeps selected variables with unchanged weights and joint draw indices.</summary>
    public UpdatedPosterior Keep(params string[] names)
        => new(this, Select(names));
}

// Track whether the event covers the whole support, since even the exact sum of
// the rounded weights can be less than one. Zero weights do not count as misses.
internal struct EventMass(int draws)
{
    // Skip exact zeros for rare events. After draws / 32 matches, adding a masked weight
    // avoids branching on every predicate result for common events.
    private int _matchesUntilSwitch = draws / 32;
    private CompensatedSum _mass;

    internal bool HasMiss { readonly get; private set; }

    internal readonly bool IsSparse => _matchesUntilSwitch > 0;

    internal void StartAfterMiss(ReadOnlySpan<double> prefix)
    {
        HasMiss = true;
        foreach (var weight in prefix)
        {
            if (weight > 0)
            {
                AddMatch(weight);
            }
        }
    }

    internal void Add(double weight, bool included)
    {
        HasMiss |= !included;
        if (IsSparse)
        {
            if (included)
            {
                AddMatch(weight);
            }
        }
        else
        {
            AddMasked(weight, included);
        }
    }

    internal void AddMatch(double weight)
    {
        _mass.Add(weight);
        _matchesUntilSwitch--;
    }

    internal void AddMasked(double weight, bool included)
        => _mass.Add(weight * (included ? 1 : 0));

    internal readonly double Probability => HasMiss ? Math.Min(_mass.Value, 1) : 1;
}

// Vehtari et al. (2024), Algorithm 1, https://jmlr.org/papers/v25/19-556.html.
// Raw log weights carry evidence between updates. Smoothing affects estimates only.
internal sealed class ImportanceWeights
{
    internal double[] Raw { get; }
    internal double[] Normalized { get; }
    internal WeightCheck Check { get; }

    internal int OriginalDraws { get; }
    private bool Independent { get; }

    // A file holds the results of the calculation below, so that a reload does not depend on repeating it.
    internal ImportanceWeights(double[] raw, double[] normalized, WeightCheck check, int originalDraws, bool independent) =>
        (Raw, Normalized, Check, OriginalDraws, Independent) = (raw, normalized, check, originalDraws, independent);

    internal ImportanceWeights(double[] raw, ParameterDraws source, bool smooth, CancellationToken token)
        : this(raw, source.Chains, source.OriginalDraws, source is PriorDraws || source.Importance?.Independent == true,
            smooth, source.Lineage, source.ParticleRows, token)
    {
    }

    internal ImportanceWeights(double[] raw, int chains, int originalDraws, bool independent, bool smooth,
        ParticleLineage? lineage = null, bool particleRows = false, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var maximum = raw.Max();
        if (double.IsNegativeInfinity(maximum))
        {
            throw new InvalidOperationException("The update gives zero weight to every draw. Refit with all the evidence.");
        }

        Raw = raw;
        OriginalDraws = originalDraws;
        Independent = independent;
        var rows = chains * OriginalDraws;
        var n = lineage?.Counts.Length ?? rows;
        var copies = raw.Length / rows;
        var conditional = copies == 1 && lineage is null ? null : new double[raw.Length];
        var ratios = conditional is null ? raw : Pool(raw, conditional, copies, maximum, lineage, token);
        var peak = conditional is null ? maximum : ratios.Max();
        var weights = Array.ConvertAll(ratios, x => Math.Exp(x - peak));
        // Each original prior draw is independent. For NUTS estimate relative efficiency
        // on the original chains before sorting the pooled ratios.
        // Particles have no chain order. Use the default tail length in that case.
        var ess = Independent || particleRows ? n : ChainDiagnostics.EffectiveSampleSize(
            new ReadOnlyTensorSpan<double>(weights, [chains, OriginalDraws]));
        var efficiency = double.IsFinite(ess) && ess > 0 ? ess / n : 1;
        var sorted = Array.ConvertAll(ratios, x => peak - x);
        var order = Enumerable.Range(0, n).ToArray();
        Array.Sort(sorted, order);
        token.ThrowIfCancellationRequested();
        var (k, tail) = ParetoLeaveOneOut.FitTail(sorted, efficiency);
        if (smooth)
        {
            // Equal ratios must keep equal weights regardless of the sort order within a tie.
            for (var i = 0; i < tail.Length;)
            {
                var j = i + 1;
                var total = tail[i];
                while (j < tail.Length && sorted[i] == sorted[j])
                {
                    total += tail[j++];
                }

                var average = total / (j - i);
                while (i < j)
                {
                    weights[order[i++]] = average;
                }
            }
        }

        // Smooth the average increment per source, then restore the empirical frequency
        // of each source. Constant evidence must leave all particle weights equal.
        if (lineage is not null)
        {
            for (var i = 0; i < n; i++)
            {
                weights[i] *= lineage.Counts[i];
            }
        }

        var mass = SpanPrimitives.SumChecked<double, double>(weights, SummationCompensation.KahanBabushkaNeumaier);
        var squares = 0.0;
        for (var i = 0; i < n; i++)
        {
            weights[i] /= mass;
            squares += weights[i] * weights[i];
        }

        // A shared maximum covering the cutoff leaves no positive tail excesses.
        // Keep the usual warning for undersized tails, and leave LOO's sentinels unchanged.
        var count = ParetoLeaveOneOut.TailSize(n, efficiency);
        var tied = count >= 5 && sorted[0] == sorted[count] && sorted[0] != sorted[^1];
        Check = new(Math.Min(n, 1 / squares), weights.Max(), tied ? double.NaN : k,
            ParetoLeaveOneOut.Threshold(n), smooth && tail.Length > 0)
        {
            HasTiedMaximum = tied,
        };

        Normalized = conditional ?? weights;
        if (conditional is not null)
        {
            // Only the source mass is smoothed. Keep the raw relative weights within each family.
            for (var i = 0; i < conditional.Length; i++)
            {
                conditional[i] *= weights[lineage?.Groups[i / copies] ?? i / copies];
            }
        }
    }

    // Pool in log space. A resampled source may occupy non-contiguous slots after
    // parent moves. Keep the conditional proportions for distributing smoothed mass.
    private static double[] Pool(double[] raw, double[] conditional, int copies, double peak,
        ParticleLineage? lineage, CancellationToken token)
    {
        int Group(int i) => lineage?.Groups[i / copies] ?? i / copies;
        var pooled = new double[lineage?.Counts.Length ?? raw.Length / copies];
        Array.Fill(pooled, double.NegativeInfinity);
        for (var i = 0; i < raw.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var g = Group(i);
            pooled[g] = Math.Max(pooled[g], raw[i]);
        }

        var totals = new double[pooled.Length];
        for (var i = 0; i < raw.Length; i++)
        {
            var g = Group(i);
            if (double.IsFinite(pooled[g]))
            {
                conditional[i] = Math.Exp(raw[i] - pooled[g]);
                totals[g] += conditional[i];
            }
        }

        for (var g = 0; g < pooled.Length; g++)
        {
            var count = copies * (lineage?.Counts[g] ?? 1);
            pooled[g] = (pooled[g] - peak) + Math.Log(totals[g] / count);
        }

        for (var i = 0; i < raw.Length; i++)
        {
            if (conditional[i] > 0)
            {
                conditional[i] /= totals[Group(i)];
            }
        }

        return pooled;
    }

    // The weighted empirical distribution is discrete. Zero-mass extremes do not define its endpoints.
    internal static (double Lower, double Upper) Quantiles(double[] values, double[] sortedWeights, double lower, double upper)
    {
        // Both arrays are private copies. Keep each weight with its draw.
        Array.Sort(values, sortedWeights);
        var mass = 0.0;
        var correction = 0.0;
        var left = double.NaN;
        var last = double.NaN;
        for (var i = 0; i < values.Length; i++)
        {
            if (sortedWeights[i] > 0)
            {
                last = values[i];
                // Compensate the running sum and allow one ulp for rounded input weights.
                var increment = sortedWeights[i] - correction;
                var next = mass + increment;
                correction = (next - mass) - increment;
                mass = next;
                var boundary = Math.BitIncrement(mass);
                if (double.IsNaN(left) && lower < 1 && boundary >= lower)
                {
                    left = last;
                }

                if (upper < 1 && boundary >= upper)
                {
                    break;
                }
            }
        }

        return (double.IsNaN(left) ? last : left, last);
    }

    internal static (double Mean, double StandardDeviation) Moments(double[] values, double[] weights)
    {
        var minimum = double.PositiveInfinity;
        var maximum = double.NegativeInfinity;
        var support = 0;
        var total = new CompensatedSum();
        for (var i = 0; i < values.Length; i++)
        {
            if (weights[i] > 0)
            {
                support++;
                total.Add(weights[i]);
                minimum = Math.Min(minimum, values[i]);
                maximum = Math.Max(maximum, values[i]);
            }
        }

        if (minimum == maximum)
        {
            return (minimum, support == 1 ? double.NaN : 0);
        }

        var magnitude = Math.Max(Math.Abs(minimum), Math.Abs(maximum));
        // At 2^53 even a one-step difference has magnitude at least one, so multiplying it by a
        // tiny weight need not underflow. Limit the multiplier itself to a finite power of two.
        var scale = Math.ScaleB(1, Math.Min(1023, 53 - Math.ILogB(magnitude)));
        var (center, variance) = CenteredMoments(values, weights, total.Value, scale, 0);
        // The squared rounding error of a mean between adjacent doubles can affect the variance
        // when the spread is below about sqrt(epsilon) times the mean. Recenter on that mean,
        // even if a distant draw of negligible weight makes the overall range large.
        if (variance <= DoubleConstants.MachineEpsilon * center * center)
        {
            var (offset, corrected) = CenteredMoments(values, weights, total.Value, scale, center);
            center += offset;
            variance = corrected;
        }

        return (Math.Clamp(center / scale, minimum, maximum), Math.Sqrt(variance) / scale);
    }

    private static (double Center, double Variance) CenteredMoments(double[] values, double[] weights,
        double mass, double scale, double origin)
    {
        var sum = new CompensatedSum();
        for (var i = 0; i < values.Length; i++)
        {
            if (weights[i] > 0)
            {
                sum.Add(weights[i] * (values[i] * scale - origin));
            }
        }

        // A running mean can round to the last draw and erase all earlier contributions to the spread.
        var center = sum.Value / mass;
        var squares = new CompensatedSum();
        for (var i = 0; i < values.Length; i++)
        {
            if (weights[i] > 0)
            {
                var delta = values[i] * scale - origin - center;
                squares.Add(weights[i] * delta * delta);
            }
        }

        return (center, squares.Value / mass);
    }
}
