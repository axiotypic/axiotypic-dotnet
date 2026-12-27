// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>What the exponential of one log likelihood term measures.</summary>
public enum LikelihoodKind
{
    /// <summary>The probability of a value that can be counted, such as a number of successes.</summary>
    Probability,
    /// <summary>The probability density of a continuous value. It depends on the unit of measurement.</summary>
    Density,
}

internal sealed record ObservedFactor(string Name, string Distribution, LikelihoodKind Kind, Expr Terms, double[] Data,
    int[]? Trials, Expr? ProcessMean = null, RealDistribution? Continuous = null, int[]? UpperCounts = null);

public sealed partial class Model
{
    /// <summary>Evaluates one named observation factor at every posterior draw, including normalizing constants.</summary>
    public PointwiseLogLikelihood LogLikelihood(Posterior source, string name,
        CancellationToken cancellationToken = default) => Compile().LogLikelihood(source, name, cancellationToken);
}

public sealed partial class CompiledModel
{
    private readonly ObservedFactor[] _observations;
    internal object DensityId { get; }

    /// <summary>Evaluates only the selected likelihood in [chain, draw, observation] order.</summary>
    /// <remarks>Use the fitted density and retain its parameters. A row of counts or measurements is one observation.</remarks>
    public PointwiseLogLikelihood LogLikelihood(Posterior source, string name,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        cancellationToken.ThrowIfCancellationRequested();
        if (source.DensityId is null)
        {
            throw new InvalidOperationException("TrainingDataRequired. These draws come from a file, which does not keep the " +
                "training data. Evaluate the log likelihood on the original fit, and add it with WithLogLikelihoods before " +
                "you save. Then get it from the reloaded draws with Posterior.LogLikelihood.");
        }

        CheckDensity(source);
        var observed = _observations.FirstOrDefault(o => o.Name == name)
            ?? throw new ArgumentException($"No observed likelihood named '{name}'.", nameof(name));
        var inputs = Bind(source, cancellationToken);
        var width = observed.Terms.Length;
        var values = new double[checked(source.Chains * source.Draws * width)];
        EvaluateTerms(source, inputs, [(name, observed.Terms)],
            (index, _, terms) => terms.CopyTo(values.AsSpan(index * width)), cancellationToken);
        return new PointwiseLogLikelihood(source, observed, values);
    }

    private void CheckDensity(Posterior source)
    {
        if (source.DensityId != DensityId)
        {
            throw new ArgumentException("Use posterior draws from this fitted density.", nameof(source));
        }
    }

    // Sensitivity uses the same terms as LogLikelihood, but only needs their sum at each draw.
    private void EvaluateTerms(Posterior source, VariableDraws[] inputs, (string Name, Expr Terms)[] factors,
        Action<int, int, ReadOnlySpan<double>> record, CancellationToken cancellationToken)
    {
        var plan = CompileSteps(Array.ConvertAll(factors, f => f.Terms), out var size, out _, out var offsets);
        var position = new double[CoordinateCount];
        var workspace = new double[size];
        var index = 0;
        for (var c = 0; c < source.Chains; c++)
        {
            for (var d = 0; d < source.Draws; d++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                RestorePosition(inputs, position, c, d);
                Run(plan, position, workspace);

                for (var i = 0; i < factors.Length; i++)
                {
                    var terms = workspace.AsSpan(offsets[i], factors[i].Terms.Length);
                    for (var row = 0; row < terms.Length; row++)
                    {
                        if (!double.IsFinite(terms[row]))
                        {
                            throw new ArithmeticException($"Invalid '{factors[i].Name}' at chain {c}, draw {d}, observation {row}.");
                        }
                    }

                    record(index, i, terms);
                }

                index++;
            }
        }
    }
}

/// <summary>Log probability masses or densities for one named response, with posterior weights kept separate.</summary>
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
        _target = new ScoringTarget(observed.Name, observed.Kind, observed.Data, observed.Trials, groups,
            observed.UpperCounts, observed.Terms.Multivariate?.Columns ?? 1);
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
        ReadOnlySpan<int> groups = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (kind is not (LikelihoodKind.Probability or LikelihoodKind.Density))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        if (observations.IsEmpty || !VectorKernels.AllFinite(observations))
        {
            throw new ArgumentException("Supply finite responses in row order.", nameof(observations));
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
        if (!VectorKernels.AllFinite(terms) || (kind == LikelihoodKind.Probability && TensorPrimitives.Max(terms) > 0))
        {
            throw new ArgumentException("Supply finite terms. Log probabilities cannot be positive.", nameof(values));
        }

        var target = new ScoringTarget(name, kind, observations.ToArray(), trials.IsEmpty ? null : trials.ToArray(), map);
        return new PointwiseLogLikelihood(source, "Custom", terms, target, keys ?? Enumerable.Range(0, units).ToArray());
    }

    /// <summary>Gets the posterior, including its separate draw weights.</summary>
    public Posterior Source { get; }
    /// <summary>Gets the name of the response.</summary>
    public string Name => _target.Name;
    /// <summary>Gets the name of the distribution of the response, for display.</summary>
    /// <remarks>
    /// Built-in likelihoods give Normal, MultivariateNormal, HalfNormal, LogNormal, Beta, Uniform, Binomial, BetaBinomial,
    /// DirichletMultinomial, Poisson or GaussianProcess. <see cref="FromValues"/> gives Custom.
    /// Do not use the name to decide whether two models can be compared.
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

    private static (int[] Map, int[] Keys) Partition(ReadOnlySpan<int> groups)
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
        if (!VectorKernels.AllFinite(result.AsSpan(0, processed * keys.Length)))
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
