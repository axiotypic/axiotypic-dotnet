// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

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
        var ess = Independent || particleRows ? n : ChainDiagnostics.MeanEffectiveSampleSize(
            new ReadOnlyTensorSpan<double>(weights, [chains, OriginalDraws]));
        var efficiency = double.IsFinite(ess) && ess > 0 ? ess / n : 1;
        var sorted = Array.ConvertAll(ratios, x => peak - x);
        var order = Enumerable.Range(0, n).ToArray();
        Array.Sort(sorted, order);
        token.ThrowIfCancellationRequested();
        var (k, tail) = ParetoLeaveOneOut.FitTail(sorted, efficiency);
        if (smooth)
        {
            ParetoLeaveOneOut.AverageTies(sorted, tail);
            for (var i = 0; i < tail.Length; i++)
            {
                weights[order[i]] = tail[i];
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

        var mass = Stats.SumChecked<double, double>(weights, SummationCompensation.KahanBabushkaNeumaier);
        // Scale by the largest weight before squaring. Equal weights then contribute exactly one each,
        // so rounding 1 / n cannot push the effective count below an inclusive minimum of n.
        var largest = weights.Max();
        var squares = new CompensatedSum();
        for (var i = 0; i < n; i++)
        {
            var ratio = weights[i] / largest;
            squares.Add(ratio * ratio);
            weights[i] /= mass;
        }

        var scaledMass = mass / largest;
        // A shared maximum covering the cutoff leaves no positive tail excesses.
        // Keep the usual warning for undersized tails, and leave LOO's sentinels unchanged.
        var count = ParetoLeaveOneOut.TailSize(n, efficiency);
        var tied = count >= 5 && sorted[0] == sorted[count] && sorted[0] != sorted[^1];
        Check = new(Math.Min(n, scaledMass * scaledMass / squares.Value), largest / mass, tied ? double.NaN : k,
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
    internal static (double Lower, double Upper) Quantiles(double[] values, double[] sortedWeights, double lower,
        double upper, SummaryCancellation cancellation = default)
    {
        // Both arrays are private copies. Keep each weight with its draw.
        cancellation.Start(SummaryPhase.SortInterval);
        Array.Sort(values, sortedWeights);
        cancellation.Start(SummaryPhase.ScanInterval);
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
