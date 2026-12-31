// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

internal sealed record ObservedFactor(string Name, string Distribution, LikelihoodKind Kind, Expr Terms, double[] Data,
    int[]? Trials, Expr? ProcessMean = null, RealDistribution? Continuous = null, int[]? UpperCounts = null,
    ObservationTarget? Target = null, ValueRange[]? Ranges = null)
{
    internal Interval[]? Selection => (Continuous as Truncated)?.Selection;

    /// <summary>Gets whether the caller supplied the log likelihoods, so that there is no distribution.</summary>
    public bool ScoresOnly { get; init; }

    /// <summary>Gets the parts of the regression, or null for any other likelihood.</summary>
    public RegressionParts? Regression { get; init; }

    /// <summary>Gets the labels of ordered answers, whose data are positions in this list, or null for other data.</summary>
    public string[]? Answers { get; init; }
}

/// <summary>The log likelihood of each observation or group at each posterior draw.</summary>
/// <remarks>
/// For counts, each entry is the natural logarithm of the probability of the observed count. For a continuous
/// response each exact row gives a log density, which can be positive. Each censored row gives a log probability.
/// Compare densities only for the same measurement in the same units. <see cref="AsTensorSpan"/> indexes entries
/// by chain, draw and scoring unit.
/// </remarks>
public sealed partial class PointwiseLogLikelihood
{
    private readonly double[] _values;
    private readonly ScoringTarget _target;

    internal PointwiseLogLikelihood(Posterior source, ObservedFactor observed, double[] values)
    {
        Source = source;
        Distribution = observed.Distribution;
        _values = values;
        // A marginalized Gaussian process is one correlated observation block.
        var groups = observed.Terms.Process is null ? null : new int[observed.Data.Length];
        _target = ScoringTarget.For(observed, groups) with
        {
            DensityId = source.DensityId,
            FitSeed = source.Seed,
        };
        IsGrouped = groups is not null;
        Units = Array.AsReadOnly(Enumerable.Range(0, observed.Terms.Length).ToArray());
    }

    private PointwiseLogLikelihood(Posterior source, string distribution, double[] values, ScoringTarget target, int[] keys)
    {
        Source = source;
        Distribution = distribution;
        _values = values;
        _target = target;
        IsGrouped = target.Groups is not null;
        Units = Array.AsReadOnly(keys);
    }

    // Only the method that sampled a bound study can say which study the rows are from.
    internal PointwiseLogLikelihood From(ScoredStudy study) =>
        new(Source, Distribution, _values, _target with { Study = study }, [.. Units]);

    // One joint term for each group, from this library's own evaluation of the rows.
    internal static PointwiseLogLikelihood ForGroups(Posterior source, ObservedFactor observed, double[] values, int[] map, int[] keys)
    {
        var rows = new PointwiseLogLikelihood(source, observed, []);
        return new PointwiseLogLikelihood(source, rows.Distribution, values, rows._target with { Groups = map }, keys);
    }

    /// <summary>Copies log likelihoods computed by the caller for the draws in <paramref name="source"/>.</summary>
    /// <param name="source">The posterior whose chains and draws index the tensor. The result retains it.</param>
    /// <param name="name">The name of the response.</param>
    /// <param name="kind">Whether the terms are log probabilities or log densities.</param>
    /// <param name="values">Finite [chain, draw, unit] terms, including normalizing constants.</param>
    /// <param name="observations">The original responses in row order, even when a unit is a group.</param>
    /// <param name="trials">For successes out of a known number of trials, the trial count of each row.</param>
    /// <param name="groups">For joint scores, one key per row. Supply one term per distinct key in first-appearance order.</param>
    /// <returns>A likelihood that owns a copy of the terms, responses, trial counts and grouping.</returns>
    /// <remarks>
    /// The observations, trial counts and grouping identify the data for comparison. When supplying integrated group
    /// likelihoods, average the joint likelihood of all rows over the same new group effect before taking its logarithm.
    /// </remarks>
    /// <exception cref="ArgumentException">The name, kind, shape, values or response data are invalid.</exception>
    public static PointwiseLogLikelihood FromValues(Posterior source, string name, LikelihoodKind kind,
        ReadOnlyTensorSpan<double> values, ReadOnlySpan<double> observations, ReadOnlySpan<int> trials = default,
        ReadOnlySpan<int> groups = default) => Create(source, name, kind, null, values, observations, trials, groups);

    /// <summary>Copies one likelihood per row for a declared target without trial counts or groups.</summary>
    /// <exception cref="ArgumentException">The keys, kind, shape, values or response data are invalid.</exception>
    /// <exception cref="InvalidOperationException">The draws come from a file, so nothing can verify the rows.</exception>
    public static PointwiseLogLikelihood FromValues(Posterior source, LikelihoodKind kind, ObservationTarget target,
        ReadOnlyTensorSpan<double> values, ReadOnlySpan<double> observations) =>
        FromValues(source, kind, target, values, observations, []);

    /// <summary>Copies supplied likelihoods and binds their original rows to a declared prediction target.</summary>
    /// <remarks>
    /// Supply one key per original observation, even for a joint score. Terms have shape [chain, draw, unit],
    /// with groups ordered by first appearance. The caller must verify the source data and compute the terms
    /// for these rows. Pass an empty span for absent groups. Keys alone cannot verify a saved score.
    /// </remarks>
    /// <exception cref="ArgumentException">The keys, kind, shape, values or response data are invalid.</exception>
    /// <exception cref="InvalidOperationException">The draws come from a file, so nothing can verify the rows.</exception>
    public static PointwiseLogLikelihood FromValues(Posterior source, LikelihoodKind kind, ObservationTarget target,
        ReadOnlyTensorSpan<double> values, ReadOnlySpan<double> observations, ReadOnlySpan<int> groups)
    {
        CheckTarget(source, target, observations.Length);
        return Create(source, target.Name, kind, target, values, observations, [], groups);
    }

    /// <summary>Copies supplied log probabilities with row keys, successes and trial counts.</summary>
    /// <remarks>Supply one group label per row for joint predictions, or an empty span for individual rows.</remarks>
    /// <exception cref="ArgumentException">The keys, kind, shape, values or response data are invalid.</exception>
    /// <exception cref="InvalidOperationException">The draws come from a file, so nothing can verify the rows.</exception>
    public static PointwiseLogLikelihood FromValues(Posterior source, ObservationTarget target,
        ReadOnlyTensorSpan<double> values, BinomialResponse counts, ReadOnlySpan<int> groups)
    {
        ArgumentNullException.ThrowIfNull(counts);
        CheckTarget(source, target, counts.Count);
        SuccessDistribution.CheckComplete(counts);
        return Create(source, target.Name, LikelihoodKind.Probability, target, values,
            NumericValues.ToDoubles(counts.Successes, nameof(counts)), counts.Trials, groups);
    }

    private static void CheckTarget(Posterior source, ObservationTarget target, int rows)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(source);
        ObservationTarget.CheckCount(target, rows);
        if (source.DensityId is null)
        {
            throw new InvalidOperationException("TrainingDataRequired. Rebind the original data and recompute " +
                "the likelihoods before assigning observation keys. A saved posterior cannot verify the rows.");
        }
    }

    private static PointwiseLogLikelihood Create(Posterior source, string name, LikelihoodKind kind,
        ObservationTarget? identity, ReadOnlyTensorSpan<double> values, ReadOnlySpan<double> observations,
        ReadOnlySpan<int> trials, ReadOnlySpan<int> groups)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        CheckObservations(kind, observations, trials);

        if (!groups.IsEmpty && groups.Length != observations.Length)
        {
            throw new ArgumentException("Supply one group per original observation.", nameof(groups));
        }

        var (map, keys) = groups.IsEmpty ? (null, null) : Partition(groups);
        var units = keys?.Length ?? observations.Length;
        if (!values.Lengths.SequenceEqual([source.Chains, source.Draws, units]))
        {
            throw new ArgumentException("Supply one log likelihood per [chain, draw, unit].", nameof(values));
        }

        var terms = new double[checked(source.Chains * source.Draws * units)];
        values.FlattenTo(terms);
        if (!Numerics.VectorKernels.AllFinite(terms) || (kind == LikelihoodKind.Probability && TensorPrimitives.Max(terms) > 0))
        {
            throw new ArgumentException("Supply finite terms. Log probabilities cannot be positive.", nameof(values));
        }

        var target = new ScoringTarget(name, kind, observations.ToArray(), trials.IsEmpty ? null : trials.ToArray(), map,
            Identity: identity)
        {
            FitSeed = source.Seed,
        };
        return new PointwiseLogLikelihood(source, "Custom", terms, target, keys ?? Enumerable.Range(0, units).ToArray());
    }

    internal static void CheckObservations(LikelihoodKind kind, ReadOnlySpan<double> observations, ReadOnlySpan<int> trials,
        [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(observations))] string? parameter = null)
    {
        if (kind is not (LikelihoodKind.Probability or LikelihoodKind.Density))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        if (observations.IsEmpty || !Numerics.VectorKernels.AllFinite(observations))
        {
            throw new ArgumentException("Supply finite responses in row order.", parameter);
        }

        if (!trials.IsEmpty)
        {
            if (kind != LikelihoodKind.Probability || trials.Length != observations.Length)
            {
                throw new ArgumentException("Supply one trial count per observed success count.", nameof(trials));
            }

            for (var i = 0; i < trials.Length; i++)
            {
                if (!double.IsInteger(observations[i]) || observations[i] < 0 || observations[i] > trials[i])
                {
                    throw new ArgumentException($"Invalid successes or trials at row {i}.", nameof(trials));
                }
            }
        }
    }

    /// <summary>Gets the posterior, including its separate draw weights.</summary>
    public Posterior Source { get; }
    /// <summary>Gets the name of the response.</summary>
    public string Name => _target.Name;
    /// <summary>Gets the name of the distribution of the response, for display.</summary>
    /// <remarks>
    /// <c>FromValues</c> gives Custom.
    /// Do not use the name to decide whether two models can be compared.
    /// For example, Poisson and NegativeBinomial can describe the same counts.
    /// </remarks>
    public string Distribution { get; }
    /// <summary>Gets whether each term is the logarithm of a probability or of a density.</summary>
    public LikelihoodKind Kind => _target.Kind;
    /// <summary>Gets zero-based row numbers, or group keys in first-appearance order after grouping.</summary>
    public IReadOnlyList<int> Units { get; }
    /// <summary>Borrows the dense [chain, draw, unit] tensor, retaining a singleton unit axis.</summary>
    public ReadOnlyTensorSpan<double> AsTensorSpan() => new(_values, [Source.Chains, Source.Draws, Units.Count]);

    /// <summary>Copies the log likelihood into caller-owned storage, including strided views.</summary>
    public void CopyTo(TensorSpan<double> destination)
    {
        VariableDraws.ValidateDestination(destination, [Source.Chains, Source.Draws, Units.Count]);
        AsTensorSpan().CopyTo(destination);
    }

    internal static (int[] Map, int[] Keys) Partition(ReadOnlySpan<int> groups)
    {
        var lookup = new Dictionary<int, int>(SeededEqualityComparer<int>.Instance);
        var keys = new List<int>();
        var map = new int[groups.Length];
        for (var i = 0; i < groups.Length; i++)
        {
            ref var index = ref CollectionsMarshal.GetValueRefOrAddDefault(lookup, groups[i], out var found);
            if (!found)
            {
                index = keys.Count;
                keys.Add(groups[i]);
            }

            map[i] = index;
        }

        return (map, keys.ToArray());
    }

    /// <summary>Sums rows within each group for joint deletion, for example all visits of a participant.</summary>
    /// <remarks>
    /// Rows with the same key form one unit. For example, groups [5, 2, 5] give two units, the first combining
    /// rows zero and two. Adding the row log likelihoods multiplies their likelihoods at the same draw.
    /// <para>
    /// If the model has an effect for each group, this still uses the effect that was fitted to the rows of that group.
    /// To score a group that the model has not seen, average over the effect with
    /// <see cref="Model.LogLikelihood(Posterior, string, string, CancellationToken)"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The likelihood already has groups, or there is not one group per row.</exception>
    /// <example>
    /// Six visits come from three people. Holding out one visit leaves another visit from
    /// the same person in training. Grouping by person instead holds out both visits at
    /// once. The two scores answer different questions.
    /// <code language="csharp">
    /// using System;
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Modeling;
    ///
    /// var model = new Model();
    /// var rate = model.Parameter("rate", new Gamma(2, 1));
    /// model.Observe("events", new Poisson(rate), Response.Poisson([1, 2, 2, 3, 1, 3]));
    /// var fit = model.Sample(new NutsOptions(42));
    /// var visits = model.LogLikelihood(fit, "events");
    /// var people = visits.ByGroup([1, 1, 2, 2, 3, 3]);
    /// var byVisit = visits.Loo(); // Six contributions
    /// var byPerson = people.Loo(); // Three contributions
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let model = Model()
    /// let rate = model.Parameter("rate", Gamma(2., 1.))
    /// let events = Response.Poisson(ReadOnlySpan [| 1; 2; 2; 3; 1; 3 |])
    /// model.Observe("events", Poisson rate, events)
    /// let fit = model.Sample(NutsOptions 42UL)
    /// let visits = model.LogLikelihood(fit, "events")
    /// let people = visits.ByGroup(ReadOnlySpan [| 1; 1; 2; 2; 3; 3 |])
    /// let byVisit = visits.Loo()  // Six contributions
    /// let byPerson = people.Loo()  // Three contributions
    /// </code>
    /// </example>
    public PointwiseLogLikelihood ByGroup(ReadOnlySpan<int> groups)
    {
        if (IsGrouped || groups.Length != Units.Count)
        {
            throw new ArgumentException("Supply one group per original observation.", nameof(groups));
        }

        var (map, keys) = Partition(groups);
        var target = _target with { Groups = map };
        // With one row per group only the labels change. The values are immutable.
        if (keys.Length == map.Length)
        {
            return new PointwiseLogLikelihood(Source, Distribution, _values, target, keys);
        }

        var draws = Source.Chains * Source.Draws;
        var result = new double[draws * keys.Length];

        var processed = 0;
        if (keys.Length >= map.Length - keys.Length && TrySumPairs(map, keys.Length, draws, result))
        {
            processed = draws;
        }
        else if (map.Length <= 1024 - keys.Length)
        {
            // Keep up to 4 KiB of links on the stack. For larger inputs, scanning the
            // observations in order avoids chasing indices across distant cache lines.
            SumLinked(map, keys.Length, draws, result);
            processed = draws;
        }
        else if (Vector128.IsHardwareAccelerated)
        {
            processed = SumInOrder(map, keys.Length, draws, result);
        }

        // TwoSum can overflow when reconstructing a large addend even if the sum is finite.
        // Retry with the magnitude-ordered scalar formula before reporting an overflow.
        if (!Numerics.VectorKernels.AllFinite(result.AsSpan(0, processed * keys.Length)))
        {
            processed = 0;
        }

        if (processed < draws)
        {
            SumInOrderScalar(map, keys.Length, processed, draws, result);
        }

        // Compare the partition in first-appearance order and retain the original keys for display.
        return new PointwiseLogLikelihood(Source, Distribution, result, target, keys);
    }

    private bool TrySumPairs(int[] map, int groups, int draws, double[] result)
    {
        // Count in the first output row. The compensated path overwrites it if any group has a third term.
        var counts = result.AsSpan(0, groups);
        foreach (var group in map)
        {
            if (++counts[group] > 2)
            {
                return false;
            }
        }

        counts.Clear();
        // A single addition already gives the correctly rounded sum of two terms.
        for (var d = 0; d < draws; d++)
        {
            var terms = _values.AsSpan(d * map.Length, map.Length);
            var totals = result.AsSpan(d * groups, groups);
            for (var i = 0; i < map.Length; i++)
            {
                totals[map[i]] += terms[i];
            }
        }

        return true;
    }

    private void SumLinked(int[] map, int groups, int draws, Span<double> result)
    {
        // Walking backwards links each group in observation order.
        Span<int> next = stackalloc int[map.Length];
        Span<int> starts = stackalloc int[groups];
        starts.Fill(-1);
        for (var i = map.Length - 1; i >= 0; i--)
        {
            ref var head = ref starts[map[i]];
            next[i] = head;
            head = i;
        }

        var processed = Vector128.IsHardwareAccelerated ? SumLinkedBatches(next, starts, draws, result) : 0;
        for (var d = processed; d < draws; d++)
        {
            var terms = _values.AsSpan(d * next.Length, next.Length);
            for (var g = 0; g < groups; g++)
            {
                var first = starts[g];
                var sum = new CompensatedSum(terms[first]);
                for (var i = next[first]; i >= 0; i = next[i])
                {
                    sum.Add(terms[i]);
                }

                result[d * groups + g] = sum.Value;
            }
        }
    }

    // Each lane sums one draw. On 128-bit hardware the runtime can split the
    // four draws into two vectors that share the same index lookups.
    private int SumLinkedBatches(ReadOnlySpan<int> next, ReadOnlySpan<int> starts, int draws, Span<double> result)
    {
        var groups = starts.Length;
        var d = 0;
        for (; d <= draws - Lanes256.Count; d += Lanes256.Count)
        {
            var values = _values.AsSpan(d * next.Length, Lanes256.Count * next.Length);
            for (var g = 0; g < groups; g++)
            {
                var first = starts[g];
                var sum = Lanes256.Gather(values, first, next.Length);
                var lost = Lanes256.Zero;
                for (var i = next[first]; i >= 0; i = next[i])
                {
                    var term = Lanes256.Gather(values, i, next.Length);
                    CompensatedLanes.Add<Vector256<double>, Lanes256>(ref sum, ref lost, term);
                }

                StoreDraws(sum + lost, result, d * groups + g, groups);
            }
        }

        return d;
    }

    private void SumInOrderScalar(int[] map, int groups, int first, int draws, double[] result)
    {
        Span<CompensatedSum> sums = groups <= 64 ? stackalloc CompensatedSum[groups] : new CompensatedSum[groups];
        sums.Clear();
        for (var d = first; d < draws; d++)
        {
            var terms = _values.AsSpan(d * map.Length, map.Length);
            for (var i = 0; i < map.Length; i++)
            {
                sums[map[i]].Add(terms[i]);
            }

            var totals = result.AsSpan(d * sums.Length, sums.Length);
            for (var i = 0; i < sums.Length; i++)
            {
                totals[i] = sums[i].Value;
                sums[i] = default;
                if (!double.IsFinite(totals[i]))
                {
                    throw new OverflowException("The joint log likelihood overflowed.");
                }
            }
        }
    }

    private int SumInOrder(int[] map, int groups, int draws, Span<double> result)
    {
        if (draws < Lanes256.Count)
        {
            return 0;
        }

        // Bound stack use to 4 KiB regardless of the number of groups.
        if (groups <= 64)
        {
            return SumInOrder(map, draws, result, stackalloc (Vector256<double>, Vector256<double>)[groups]);
        }

        var pool = ArrayPool<(Vector256<double>, Vector256<double>)>.Shared;
        var buffer = pool.Rent(groups);
        try
        {
            return SumInOrder(map, draws, result, buffer.AsSpan(0, groups));
        }
        finally
        {
            pool.Return(buffer);
        }
    }

    private int SumInOrder(int[] map, int draws, Span<double> result,
        Span<(Vector256<double> Sum, Vector256<double> Lost)> sums)
    {
        var groups = sums.Length;
        sums.Clear();
        var d = 0;
        for (; d <= draws - Lanes256.Count; d += Lanes256.Count)
        {
            var values = _values.AsSpan(d * map.Length, Lanes256.Count * map.Length);
            for (var i = 0; i < map.Length; i++)
            {
                ref var group = ref sums[map[i]];
                var term = Lanes256.Gather(values, i, map.Length);
                CompensatedLanes.Add<Vector256<double>, Lanes256>(ref group.Sum, ref group.Lost, term);
            }

            for (var i = 0; i < groups; i++)
            {
                StoreDraws(sums[i].Sum + sums[i].Lost, result, d * groups + i, groups);
                sums[i] = default;
            }
        }

        return d;
    }

    private static void StoreDraws(Vector256<double> totals, Span<double> result, int index, int groups)
    {
        for (var j = 0; j < Lanes256.Count; j++)
        {
            result[index + j * groups] = totals[j];
        }
    }
}
