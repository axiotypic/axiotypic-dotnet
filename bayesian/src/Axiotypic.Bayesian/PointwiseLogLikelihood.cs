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
    int[]? Trials, Expr? ProcessMean = null, RealDistribution? Likelihood = null);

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
    /// <remarks>Use the fitted density and retain its parameters. One grouped binomial count is one observation.</remarks>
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

        if (source.DensityId != DensityId)
        {
            throw new ArgumentException("Use posterior draws from this fitted density.", nameof(source));
        }

        var observed = _observations.FirstOrDefault(o => o.Name == name)
            ?? throw new ArgumentException($"No observed likelihood named '{name}'.", nameof(name));
        var inputs = Bind(source, cancellationToken);
        var plan = CompileSteps([observed.Terms], out var size, out _, out var offsets);
        var width = observed.Terms.Length;
        var values = new double[checked(source.Chains * source.Draws * width)];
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

                for (var row = 0; row < width; row++)
                {
                    var term = workspace[offsets[0] + row];
                    if (!double.IsFinite(term))
                    {
                        throw new ArithmeticException($"Invalid '{name}' at chain {c}, draw {d}, observation {row}.");
                    }

                    values[index++] = term;
                }
            }
        }

        return new PointwiseLogLikelihood(source, observed, values);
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
        _target = new ScoringTarget(observed.Name, observed.Kind, observed.Data, observed.Trials, groups);
        IsGrouped = groups is not null;
        Units = Array.AsReadOnly(Enumerable.Range(0, observed.Terms.Length).ToArray());
    }

    private PointwiseLogLikelihood(PointwiseLogLikelihood rows, double[] values, int[] groups, int[] keys)
    {
        Source = rows.Source;
        Distribution = rows.Distribution;
        _values = values;
        _target = rows._target with { Groups = groups };
        IsGrouped = true;
        Units = Array.AsReadOnly(keys);
    }

    /// <summary>Gets the posterior, including its separate draw weights.</summary>
    public Posterior Source { get; }
    /// <summary>Gets the name supplied to Observe.</summary>
    public string Name => _target.Name;
    /// <summary>Gets the name of the distribution of the response, for display.</summary>
    /// <remarks>
    /// Built-in likelihoods give Normal, HalfNormal, LogNormal, Beta, Binomial, BetaBinomial, Poisson or
    /// GaussianProcess. Do not use the name to decide whether two models can be compared.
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
        PosteriorVariable.ValidateDestination(destination, [Source.Chains, Source.Draws, Units.Count]);
        AsTensorSpan().CopyTo(destination);
    }

    /// <summary>Sums rows within each group for joint deletion, for example all visits of a participant.</summary>
    public PointwiseLogLikelihood ByGroup(ReadOnlySpan<int> groups)
    {
        if (IsGrouped || groups.Length != Units.Count)
        {
            throw new ArgumentException("Supply one group per original observation.", nameof(groups));
        }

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

        // With one row per group only the labels change. The values are immutable.
        if (keys.Count == map.Length)
        {
            return new PointwiseLogLikelihood(this, _values, map, keys.ToArray());
        }

        var draws = Source.Chains * Source.Draws;
        var result = new double[draws * keys.Count];

        var processed = 0;
        if (keys.Count >= map.Length - keys.Count && TrySumPairs(map, keys.Count, draws, result))
        {
            processed = draws;
        }
        else if (Vector128.IsHardwareAccelerated)
        {
            // Each lane sums one draw in observation order.
            processed = Vector256.IsHardwareAccelerated
                ? SumBatches<Vector256<double>, Lanes256>(map, keys.Count, draws, result)
                : SumBatches<Vector128<double>, Lanes128>(map, keys.Count, draws, result);
        }

        // TwoSum can overflow when reconstructing a large addend even if the sum is finite.
        // Retry with the magnitude-ordered scalar formula before reporting an overflow.
        if (!VectorKernels.AllFinite(result.AsSpan(0, processed * keys.Count)))
        {
            processed = 0;
        }

        if (processed < draws)
        {
            SumRemaining(map, keys.Count, processed, draws, result);
        }

        // Compare the partition in first-appearance order and retain the original keys for display.
        return new PointwiseLogLikelihood(this, result, map, keys.ToArray());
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

    private void SumRemaining(int[] map, int groups, int first, int draws, double[] result)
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

    private int SumBatches<TVector, TLanes>(int[] map, int groups, int draws, Span<double> result)
        where TVector : unmanaged where TLanes : IDoubleLanes<TVector>
    {
        if (draws < TLanes.Count)
        {
            return 0;
        }

        // Bound stack use to 4 KiB regardless of the number of groups.
        if (groups <= 64)
        {
            return SumBatches<TVector, TLanes>(map, draws, result, stackalloc (TVector, TVector)[groups]);
        }

        var pool = ArrayPool<(TVector, TVector)>.Shared;
        var buffer = pool.Rent(groups);
        try
        {
            return SumBatches<TVector, TLanes>(map, draws, result, buffer.AsSpan(0, groups));
        }
        finally
        {
            pool.Return(buffer);
        }
    }

    private int SumBatches<TVector, TLanes>(int[] map, int draws, Span<double> result,
        Span<(TVector Sum, TVector Lost)> sums)
        where TVector : unmanaged where TLanes : IDoubleLanes<TVector>
    {
        var groups = sums.Length;
        Span<double> totals = stackalloc double[TLanes.Count];
        sums.Clear();
        var d = 0;
        for (; d <= draws - TLanes.Count; d += TLanes.Count)
        {
            var values = _values.AsSpan(d * map.Length, TLanes.Count * map.Length);
            for (var i = 0; i < map.Length; i++)
            {
                ref var group = ref sums[map[i]];
                var term = TLanes.Gather(values, i, map.Length);
                CompensatedLanes.Add<TVector, TLanes>(ref group.Sum, ref group.Lost, term);
            }

            for (var i = 0; i < groups; i++)
            {
                TLanes.Store(TLanes.Add(sums[i].Sum, sums[i].Lost), totals);
                sums[i] = default;
                for (var j = 0; j < TLanes.Count; j++)
                {
                    result[(d + j) * groups + i] = totals[j];
                }
            }
        }

        return d;
    }
}
