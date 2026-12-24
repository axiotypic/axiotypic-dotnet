// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Scalar or vector draws stored in a separate contiguous buffer per chain.</summary>
public sealed partial class PosteriorVariable
{
    private readonly double[][] _values;
    private double[]? _weights;
    private bool _particleRows;

    // Preserved by views and row selection. A later output with the same name cannot
    // silently replace a fitted input in a prediction.
    internal object Origin { get; private init; } = new();

    // Draw buffers are immutable after construction. A new view can safely change
    // the weights without rewriting the samples or altering the source summaries.
    internal PosteriorVariable WithEstimation(double[]? weights, bool particleRows)
    {
        var view = (PosteriorVariable)MemberwiseClone();
        view._weights = weights;
        view._particleRows = particleRows;
        return view;
    }

    internal PosteriorVariable EmptyCopy(int draws)
        => new(Chains, draws, Name, Length, Dimension, Schema, IsDeterministic)
        {
            Origin = Origin,
            KeepsLogOdds = KeepsLogOdds,
            EffectColumn = EffectColumn,
        };

    internal void CopyRowFrom(PosteriorVariable source, int index, int chain, int draw)
    {
        var (c, d) = Math.DivRem(index, source.DrawsPerChain);
        source._values[c].AsSpan(d * Length, Length).CopyTo(_values[chain].AsSpan(draw * Length));
        if (source._positions?[c] is { } positions)
        {
            _positions ??= new double[Chains][];
            _positions[chain] ??= new double[_values[chain].Length];
            positions.AsSpan(d * Length, Length).CopyTo(_positions[chain].AsSpan(draw * Length));
        }
    }

    internal PosteriorVariable Repeat(int copies, CancellationToken token)
    {
        if (copies == 1)
        {
            return this;
        }

        var expanded = EmptyCopy(checked(DrawsPerChain * copies));
        for (var c = 0; c < Chains; c++)
        {
            for (var i = 0; i < expanded.DrawsPerChain; i++)
            {
                token.ThrowIfCancellationRequested();
                expanded.CopyRowFrom(this, c * DrawsPerChain + i / copies, c, i);
            }
        }

        return expanded;
    }

    // Keep the original log or logit coordinate. Taking log(exp(z)) can lose information on replay.
    private double[][]? _positions;

    // Whether the kept coordinate is the log odds. Copies carry this before they receive any rows.
    internal bool KeepsLogOdds { get; private set; }

    internal static double Logistic(double logit)
    {
        var tail = Math.Exp(-Math.Abs(logit));
        return (logit < 0 ? tail : 1) / (1 + tail);
    }

    internal PosteriorVariable(int chains, int draws, string name, int length, Dimension? dimension, DesignSchema? schema, bool derived)
    {
        Name = name;
        Length = length;
        Dimension = dimension;
        Schema = schema;
        IsDeterministic = derived;
        DrawsPerChain = draws;
        _values = new double[chains][];
        for (var chain = 0; chain < chains; chain++)
        {
            _values[chain] = new double[checked(length * DrawsPerChain)];
        }
    }

    internal void Store(int chain, int draw, ReadOnlySpan<double> values, ParameterTransform transform)
    {
        if (transform != ParameterTransform.Identity)
        {
            _positions ??= new double[Chains][];
            _positions[chain] ??= new double[_values[chain].Length];
            values.CopyTo(_positions[chain].AsSpan(draw * Length, Length));
            KeepsLogOdds = transform == ParameterTransform.Logit;
        }

        var destination = _values[chain].AsSpan(draw * Length, Length);
        for (var i = 0; i < Length; i++)
        {
            var value = transform switch
            {
                ParameterTransform.Log => Math.Exp(values[i]),
                // A value can round to 0 or 1. The logit still tells draws apart, so only a logit out of range fails.
                ParameterTransform.Logit when double.IsFinite(values[i]) => Logistic(values[i]),
                ParameterTransform.Logit => double.NaN,
                _ => values[i],
            };
            if (!double.IsFinite(value) || (transform == ParameterTransform.Log && value == 0))
            {
                throw new ArithmeticException($"Invalid '{Name}' at chain {chain}, draw {draw}, element {i}.");
            }

            destination[i] = value;
        }
    }

    // The raw log weight is permanently negative infinity. No new value exists at this index.
    internal void MarkExcluded(int chain, int draw)
        => _values[chain].AsSpan(draw * Length, Length).Fill(double.NaN);

    // An update graph applies the inverse logit to the log odds itself, because the value can round to 0 or 1.
    internal void CopyFittedInput(int chain, int draw, Span<double> destination)
        => (KeepsLogOdds ? _positions! : _values)[chain].AsSpan(draw * Length, Length).CopyTo(destination);

    internal void RestorePosition(int chain, int draw, Span<double> destination)
        => (_positions ?? _values)[chain].AsSpan(draw * Length, Length).CopyTo(destination);

    /// <summary>Gets the declared variable name.</summary>
    public string Name { get; }
    /// <summary>Gets the number of elements per draw, one for scalars.</summary>
    public int Length { get; }
    /// <summary>Gets the optional declared dimension.</summary>
    public Dimension? Dimension { get; }
    /// <summary>Gets the design and its column labels for a coefficient block.</summary>
    public DesignSchema? Schema { get; }
    /// <summary>Gets the column that a group effect multiplies, or null for any other variable.</summary>
    /// <remarks>
    /// The column belongs to <see cref="EffectSchema"/>. An intercept has the constant column. A calculation from a group
    /// effect has no column.
    /// </remarks>
    public DesignColumn? EffectColumn { get; internal init; }
    /// <summary>Gets the design of the varying block that a group effect belongs to, or null for any other variable.</summary>
    /// <remarks>Use it to encode new rows with the centers and scales of the training rows.</remarks>
    public DesignSchema? EffectSchema => EffectColumn?.Owner;
    /// <summary>Whether this variable was derived from the sampled parameters.</summary>
    public bool IsDeterministic { get; }
    /// <summary>Gets the number of chains.</summary>
    public int Chains => _values.Length;
    /// <summary>Gets the number of retained draws per chain.</summary>
    public int DrawsPerChain { get; }

    /// <summary>Borrows one [draw, element] tensor. Scalars retain the element axis.</summary>
    public ReadOnlyTensorSpan<double> ChainValues(int chain)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(chain);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(chain, Chains);
        return new(_values[chain], [DrawsPerChain, Length]);
    }

    /// <summary>Copies every element to [chain, draw, element], including strided destinations.</summary>
    public void CopyDrawsTo(TensorSpan<double> destination)
    {
        ValidateDestination(destination, [Chains, DrawsPerChain, Length]);
        for (var c = 0; c < Chains; c++)
        {
            for (var d = 0; d < DrawsPerChain; d++)
            {
                for (var e = 0; e < Length; e++)
                {
                    destination[c, d, e] = _values[c][d * Length + e];
                }
            }
        }
    }

    /// <summary>Copies one element to [chain, draw] for diagnostics.</summary>
    public void CopyDrawsTo(int element, TensorSpan<double> destination)
    {
        CheckElement(element);
        ValidateDestination(destination, [Chains, DrawsPerChain]);
        for (var c = 0; c < Chains; c++)
        {
            for (var d = 0; d < DrawsPerChain; d++)
            {
                destination[c, d] = _values[c][d * Length + element];
            }
        }
    }

    internal static void ValidateDestination(TensorSpan<double> destination, ReadOnlySpan<nint> shape)
    {
        if (!destination.Lengths.SequenceEqual(shape))
        {
            throw new ArgumentException("Incorrect posterior destination shape.", nameof(destination));
        }

        for (var i = 0; i < shape.Length; i++)
        {
            if (shape[i] > 1 && destination.Strides[i] == 0)
            {
                throw new ArgumentException("Destination cells must be distinct.", nameof(destination));
            }
        }
    }

    /// <summary>Exports independent arrays for one element, one per chain.</summary>
    public IReadOnlyList<double[]> ByChain(int element = 0)
    {
        CheckElement(element);
        var result = new double[Chains][];
        for (var c = 0; c < Chains; c++)
        {
            result[c] = new double[DrawsPerChain];
            for (var d = 0; d < DrawsPerChain; d++)
            {
                result[c][d] = _values[c][d * Length + element];
            }
        }

        return result;
    }

    /// <summary>Exports one element in chain-major order.</summary>
    public double[] Draws(int element = 0)
    {
        CheckElement(element);
        var result = new double[checked(Chains * DrawsPerChain)];
        CopyDrawsTo(element, new TensorSpan<double>(result, [Chains, DrawsPerChain]));
        return result;
    }

    /// <summary>Uses the weighted empirical CDF after reweighting and linear interpolation for ordinary samples.</summary>
    public double Quantile(double probability, int element = 0)
    {
        if (probability is not (>= 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(probability));
        }

        var values = Draws(element);
        return _weights is null ? SpanPrimitives.Quantile<double>(values, probability)
            : ImportanceWeights.Quantiles(values, _weights, probability, probability).Lower;
    }

    /// <summary>Estimates the probability of an event for a single element.</summary>
    public double Probability(Func<double, bool> predicate, int element = 0)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        CheckElement(element);
        var count = 0.0;
        for (var c = 0; c < Chains; c++)
        {
            var chain = _values[c];
            for (var i = element; i < chain.Length; i += Length)
            {
                var weight = _weights?[c * DrawsPerChain + i / Length] ?? 1;
                if (weight > 0 && predicate(chain[i]))
                {
                    count += weight;
                }
            }
        }

        return _weights is null ? count / ((double)Chains * DrawsPerChain) : Math.Clamp(count, 0, 1);
    }

    /// <summary>Gets summaries in element order, with a central interval of the specified probability.</summary>
    public IReadOnlyList<ElementSummary> Summaries(double level = 0.9) =>
        Enumerable.Range(0, Length).Select(i => Summary(i, level)).ToArray();

    /// <summary>Summarizes one element, retaining chain boundaries for R-hat and ESS.</summary>
    /// <remarks>
    /// The name shows the design column, the group key or the element name if there is one. Otherwise it shows the
    /// position. <paramref name="element"/> is always the position.
    /// </remarks>
    public ElementSummary Summary(int element = 0, double level = 0.9)
    {
        if (level is not (> 0 and < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(level));
        }

        var values = Draws(element);
        var matrix = new ReadOnlyTensorSpan<double>(values, [Chains, DrawsPerChain]);
        var label = Schema is not null ? $"{Name}[{Schema.Columns[element].DisplayName}]"
            : Length == 1 && Dimension is null ? Name
            : Dimension?.ElementLabel(element) is { } text ? $"{Name}[{text}]" : $"{Name}[{element}]";
        var tail = (1 - level) / 2;
        if (_weights is not null)
        {
            var size = _particleRows ? double.NaN
                : ChainDiagnostics.EffectiveSampleSize(matrix, new ReadOnlyTensorSpan<double>(_weights, matrix.Lengths));
            var (mean, deviation) = ImportanceWeights.Moments(values, _weights);
            mean = CorrectMean(mean, values, _weights);

            // This sorts the values, which then no longer match their weights.
            var (lower, upper) = ImportanceWeights.Quantiles(values, _weights, tail, 1 - tail);
            return new ElementSummary(label, mean, deviation, lower, upper, size, double.NaN);
        }

        // Resampling creates dependent particles. Their storage order is not a Markov chain.
        var diagnostics = _particleRows ? (RHat: double.NaN, EffectiveSampleSize: double.NaN) : ChainDiagnostics.Evaluate(matrix);
        var ranks = _particleRows ? RankDiagnostics.Undefined : ChainDiagnostics.EvaluateRanks(matrix);
        return new ElementSummary(label, CorrectMean(SpanPrimitives.Mean<double>(values), values, null),
            values.Length == 1 ? double.NaN : SpanPrimitives.StandardDeviation<double>(values),
            SpanPrimitives.Quantile<double>(values, tail), SpanPrimitives.Quantile<double>(values, 1 - tail),
            diagnostics.EffectiveSampleSize, diagnostics.RHat)
        {
            RankNormalizedRHat = ranks.RankNormalizedRHat,
            BulkEffectiveSampleSize = ranks.BulkEffectiveSampleSize,
            TailEffectiveSampleSize = ranks.TailEffectiveSampleSize,
        };
    }

    /// <summary>Adds the average deviation from a mean to the mean, which removes most of its rounding error.</summary>
    /// <remarks>
    /// Draws can be large for their spread. Rounding in a plain sum can then move the mean by more than the standard
    /// deviation, but each deviation is small and keeps its digits.
    /// </remarks>
    private static double CorrectMean(double mean, double[] values, double[]? weights)
    {
        var sum = 0.0;
        var mass = 0.0;
        for (var i = 0; i < values.Length; i++)
        {
            // An excluded draw has no weight, and its value is NaN.
            var weight = weights?[i] ?? 1;
            if (weight > 0)
            {
                sum += weight * (values[i] - mean);
                mass += weight;
            }
        }

        // The deviations of the largest values can overflow although their mean is finite.
        var corrected = mean + sum / mass;
        return double.IsFinite(corrected) ? corrected : mean;
    }

    private void CheckElement(int element)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(element);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(element, Length);
    }
}
