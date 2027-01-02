// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>All draws of one named variable, with one or more elements at each draw.</summary>
/// <remarks>
/// Element indices start at zero. For example, for a vector of regression coefficients,
/// <c>Summary(element: 1)</c> summarizes the second coefficient over every chain and draw.
/// Use <see cref="Summaries()"/> for all of them, or <see cref="DrawSet.GetQuantity(string, string)"/> to choose one by
/// its label. A method that needs one element can leave out the index only if the variable has a single element.
/// <see cref="ChainValues(int)"/> borrows storage. <see cref="ToArray()"/> and <see cref="ToChainArrays()"/> return copies.
/// </remarks>
public sealed partial class VariableDraws
{
    private readonly double[][] _values;
    private double[]? _weights;
    private RowOrder _order;

    // Preserved by views and row selection. A later output with the same name cannot
    // silently replace a fitted input in a prediction.
    internal object Origin { get; private init; } = new();

    // Draw buffers are immutable after construction. A new view can safely change
    // the weights without rewriting the samples or altering the source summaries.
    internal VariableDraws WithEstimation(double[]? weights, RowOrder order)
    {
        var view = (VariableDraws)MemberwiseClone();
        view._weights = weights;
        view._order = order;
        return view;
    }

    internal VariableDraws EmptyCopy(int draws)
        => new(Chains, draws, Name, Length, Dimension, Schema, IsDeterministic)
        {
            Origin = Origin,
            KeepsLogOdds = KeepsLogOdds,
            CoordinateCount = CoordinateCount,
            ColumnSupports = ColumnSupports,
            EffectColumn = EffectColumn,
            IsImported = IsImported,
            CurveBasis = CurveBasis,
        };

    internal void CopyRowFrom(VariableDraws source, int index, int chain, int draw)
    {
        var (c, d) = Math.DivRem(index, source.DrawsPerChain);
        source._values[c].AsSpan(d * Length, Length).CopyTo(_values[chain].AsSpan(draw * Length));
        if (source._positions?[c] is { } positions)
        {
            _positions ??= new double[Chains][];
            _positions[chain] ??= new double[DrawsPerChain * CoordinateCount];
            positions.AsSpan(d * CoordinateCount, CoordinateCount).CopyTo(_positions[chain].AsSpan(draw * CoordinateCount));
        }
    }

    internal VariableDraws Repeat(int copies, CancellationToken token)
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

    internal int CoordinateCount { get; private init; }
    internal bool IsProportions => CoordinateCount != Length;

    // A mixed block keeps the whole coordinate row, even for its untransformed columns.
    internal Support[]? ColumnSupports { get; private init; }

    internal static double Logistic(double logit)
    {
        var tail = Math.Exp(-Math.Abs(logit));
        return (logit < 0 ? tail : 1) / (1 + tail);
    }

    internal static double LogOdds(double probability) => Math.Log(probability) - VectorFunctions.LogOnePlus(-probability);

    internal VariableDraws(int chains, int draws, ModelParameter block)
        : this(chains, draws, block.Name, block.ValueCount, block.Dimension, block.Schema, false)
    {
        CoordinateCount = block.Length;
        ColumnSupports = block.ColumnSupports;
        KeepsLogOdds = block.Transform == ParameterTransform.Logit;
    }

    internal VariableDraws(int chains, int draws, string name, int length, Dimension? dimension, DesignSchema? schema, bool derived)
    {
        Name = name;
        Length = length;
        CoordinateCount = length;
        Dimension = dimension;
        Schema = schema;
        IsDeterministic = derived;
        DrawsPerChain = draws;
        var count = (long)length * draws;
        if (count > Array.MaxLength)
        {
            throw new OverflowException($"'{name}' has {length} values and {draws} draws in a chain, which is more than one " +
                "array can hold. Use fewer rows or fewer draws in a call.");
        }

        _values = new double[chains][];
        for (var chain = 0; chain < chains; chain++)
        {
            _values[chain] = new double[count];
        }
    }

    internal void Store(int chain, int draw, ReadOnlySpan<double> values, ParameterTransform transform, Interval? bounds = null)
    {
        if (transform != ParameterTransform.Identity)
        {
            _positions ??= new double[Chains][];
            _positions[chain] ??= new double[DrawsPerChain * CoordinateCount];
            values.CopyTo(_positions[chain].AsSpan(draw * CoordinateCount, CoordinateCount));
        }

        var destination = _values[chain].AsSpan(draw * Length, Length);
        if (IsProportions)
        {
            if (!Numerics.VectorKernels.AllFinite(values))
            {
                throw new ArithmeticException($"Invalid '{Name}' at chain {chain}, draw {draw}.");
            }

            StickBreaking.LogProportions(values, destination);
            ExponentialKernels.Exp(destination, destination);
            return;
        }

        for (var i = 0; i < Length; i++)
        {
            var support = ColumnSupports?[i] ?? new Support(transform, bounds);
            var value = FromCoordinate(values[i], support.Transform, support.Bounds);
            if (!double.IsFinite(value) || (support.Transform == ParameterTransform.Log && value == 0))
            {
                throw new ArithmeticException($"Invalid '{Name}' at chain {chain}, draw {draw}, element {i}.");
            }

            destination[i] = value;
        }
    }

    internal static double FromCoordinate(double coordinate, ParameterTransform transform, Interval? bounds) => transform switch
    {
        ParameterTransform.Log => Math.Exp(coordinate),
        ParameterTransform.LowerLog => bounds!.Value.Lower + Math.Exp(coordinate),
        ParameterTransform.UpperLog => bounds!.Value.Upper - Math.Exp(-coordinate),
        // A value can round to 0 or 1. The logit still tells draws apart, so only a logit out of range fails.
        ParameterTransform.Logit when double.IsFinite(coordinate) => Logistic(coordinate),
        ParameterTransform.ScaledLogit when double.IsFinite(coordinate) => bounds!.Value.FromCoordinate(coordinate),
        ParameterTransform.Logit or ParameterTransform.ScaledLogit => double.NaN,
        _ => coordinate,
    };

    // The raw log weight is permanently negative infinity. No new value exists at this index.
    internal void MarkExcluded(int chain, int draw)
        => _values[chain].AsSpan(draw * Length, Length).Fill(double.NaN);

    // An update graph applies the inverse logit to the log odds itself, because the value can round to 0 or 1.
    internal void CopyFittedInput(int chain, int draw, Span<double> destination)
        => (KeepsLogOdds || IsProportions || ColumnSupports is not null ? _positions! : _values)[chain]
            .AsSpan(draw * CoordinateCount, CoordinateCount).CopyTo(destination);

    internal void RestorePosition(int chain, int draw, Span<double> destination)
        => (_positions ?? _values)[chain].AsSpan(draw * CoordinateCount, CoordinateCount).CopyTo(destination);

    /// <summary>Gets the declared variable name.</summary>
    public string Name { get; }
    /// <summary>Gets the number of elements in each draw, one for a scalar.</summary>
    public int ElementCount => Length;
    /// <summary>Gets the number of elements per draw. Use <see cref="ElementCount"/>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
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
    /// <summary>Gets the number of draws across all chains for each element.</summary>
    public long TotalDraws => (long)Chains * DrawsPerChain;

    /// <summary>Borrows one [draw, element] tensor. Scalars retain the element axis.</summary>
    public ReadOnlyTensorSpan<double> ChainValues(int chain)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(chain);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(chain, Chains);
        return new(_values[chain], [DrawsPerChain, Length]);
    }

    // Each step along the view skips the other elements of a draw. A tensor refuses a step that would leave the buffer, even
    // when there is only one draw and so no step to take.
    internal ReadOnlyTensorSpan<double> ChainValues(int chain, int element)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(chain);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(chain, Chains);
        CheckElement(element);
        return new(_values[chain].AsSpan(element), [DrawsPerChain], [DrawsPerChain == 1 ? 0 : Length]);
    }

    internal ReadOnlySpan<double> Row(int chain, int draw) => _values[chain].AsSpan(draw * Length, Length);

    /// <summary>Copies every element to [chain, draw, element], including strided destinations.</summary>
    /// <exception cref="ArgumentException">The destination has another shape, or its cells overlap.</exception>
    public void CopyDrawsTo(TensorSpan<double> destination)
    {
        ValidateDestination(destination, [Chains, DrawsPerChain, Length]);
        for (var c = 0; c < Chains; c++)
        {
            CopyChain(_values[c], c, destination);
        }
    }

    internal static void CopyChain(ReadOnlySpan<double> values, int chain, TensorSpan<double> destination)
    {
        if (destination.TryGetSpan([chain, 0, 0], values.Length, out Span<double> row))
        {
            values.CopyTo(row);
        }
        else
        {
            CopyStrided(values, chain, destination);
        }
    }

    // TensorSpan.CopyTo takes about twice as long as this loop when the destination is strided.
    private static void CopyStrided(ReadOnlySpan<double> values, int chain, TensorSpan<double> destination)
    {
        var length = (int)destination.Lengths[2];
        for (var d = 0; d < values.Length / length; d++)
        {
            for (var e = 0; e < length; e++)
            {
                destination[chain, d, e] = values[d * length + e];
            }
        }
    }

    /// <summary>Copies one element to [chain, draw] for diagnostics, including strided destinations.</summary>
    /// <exception cref="ArgumentOutOfRangeException">There is no such element.</exception>
    /// <exception cref="ArgumentException">The destination has another shape, or its cells overlap.</exception>
    public void CopyDrawsTo(int element, TensorSpan<double> destination)
    {
        CheckElement(element);
        ValidateDestination(destination, [Chains, DrawsPerChain]);
        for (var c = 0; c < Chains; c++)
        {
            if (destination.TryGetSpan([c, 0], DrawsPerChain, out Span<double> row))
            {
                CopyElement(c, element, row);
            }
            else
            {
                CopyStridedElement(c, element, destination);
            }
        }
    }

    private void CopyElement(int chain, int element, Span<double> destination)
    {
        var values = _values[chain];
        for (var d = 0; d < destination.Length; d++)
        {
            destination[d] = values[d * Length + element];
        }
    }

    // This loop takes about 1.4 times as long inside a method that also calls TryGetSpan.
    private void CopyStridedElement(int chain, int element, TensorSpan<double> destination)
    {
        var values = _values[chain];
        for (var d = 0; d < DrawsPerChain; d++)
        {
            destination[chain, d] = values[d * Length + element];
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

    /// <inheritdoc cref="ToChainArrays()"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public IReadOnlyList<double[]> ByChain() => ToChainArrays();

    /// <inheritdoc cref="ToChainArrays(int)"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public IReadOnlyList<double[]> ByChain(int element) => ToChainArrays(element);

    /// <summary>Copies a scalar into a new array for each chain, preserving draw order.</summary>
    /// <exception cref="InvalidOperationException">The variable has more than one element.</exception>
    public IReadOnlyList<double[]> ToChainArrays() => ToChainArrays(OnlyElement());

    /// <summary>Copies one element into a separate new array for each chain, preserving draw order.</summary>
    /// <exception cref="ArgumentOutOfRangeException">There is no such element.</exception>
    public IReadOnlyList<double[]> ToChainArrays(int element)
    {
        CheckElement(element);
        var result = new double[Chains][];
        for (var c = 0; c < Chains; c++)
        {
            result[c] = new double[DrawsPerChain];
            CopyElement(c, element, result[c]);
        }

        return result;
    }

    /// <inheritdoc cref="ToArray()"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public double[] Draws() => ToArray();

    /// <inheritdoc cref="ToArray(int)"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public double[] Draws(int element) => ToArray(element);

    /// <summary>Copies a scalar to a new array, one chain after another, without the weights.</summary>
    /// <exception cref="InvalidOperationException">The variable has more than one element.</exception>
    /// <exception cref="OverflowException">The total number of draws exceeds <see cref="int.MaxValue"/>.</exception>
    public double[] ToArray() => ToArray(OnlyElement());

    /// <summary>Copies one element into a new array in chain order, with all draws of each chain together.</summary>
    /// <remarks>
    /// Draw <c>d</c> of chain <c>c</c> is at position <c>c * DrawsPerChain + d</c>.
    /// The array contains values only. After reweighting, averaging it directly ignores the weights.
    /// Use <see cref="Mean(int)"/> for the weighted mean.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">There is no such element.</exception>
    /// <exception cref="OverflowException">The total number of draws exceeds <see cref="int.MaxValue"/>.</exception>
    public double[] ToArray(int element)
    {
        CheckElement(element);
        var result = new double[checked((int)TotalDraws)];
        CopyDrawsTo(element, new TensorSpan<double>(result, [Chains, DrawsPerChain]));
        return result;
    }

    /// <summary>Estimates a percentile of a scalar. For example, probability 0.5 gives the median.</summary>
    /// <remarks>Follows the same rules as <see cref="Quantile(double, int)"/>.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The probability is outside [0, 1] or NaN.</exception>
    /// <exception cref="InvalidOperationException">The variable has more than one element.</exception>
    public double Quantile(double probability) => Quantile(probability, OnlyElement());

    /// <summary>Estimates a percentile of one element. For example, probability 0.5 gives the median.</summary>
    /// <remarks>
    /// Ordinary draws use linear interpolation between sorted values. After reweighting, the result is the first
    /// value whose cumulative share of the weight reaches the requested probability, ignoring zero weights.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The probability is outside [0, 1] or NaN, or the element index is out of range.
    /// </exception>
    public double Quantile(double probability, int element)
    {
        if (probability is not (>= 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(probability));
        }

        var values = ToArray(element);
        return _weights is null ? Stats.Quantile<double>(values, probability)
            : ImportanceWeights.Quantiles(values, _weights.ToArray(), probability, probability).Lower;
    }

    /// <summary>Estimates the probability of an event for a scalar.</summary>
    /// <remarks>
    /// For example, <c>fit["p"].Probability(p =&gt; p &gt; 0.5)</c> gives the fraction of draws with p above
    /// one half. Weights count as in <see cref="Probability(Func{double, bool}, int)"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The predicate is null.</exception>
    /// <exception cref="InvalidOperationException">The variable has more than one element.</exception>
    public double Probability(Func<double, bool> predicate) => Probability(predicate, OnlyElement());

    /// <summary>Estimates the probability of an event for a single element.</summary>
    /// <remarks>
    /// For example, <c>fit["beta"].Probability(b =&gt; b &gt; 0, element: 1)</c> gives the fraction of draws with a
    /// positive second coefficient. With weights, it sums the normalized weights of matching draws and skips
    /// zero-weight draws. Exceptions from the predicate propagate to the caller.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The predicate is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The element index is out of range.</exception>
    public double Probability(Func<double, bool> predicate, int element)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        CheckElement(element);
        if (_weights is not null)
        {
            return WeightedProbability(predicate, element, _weights);
        }

        long count = 0;
        foreach (var chain in _values)
        {
            for (var d = 0; d < DrawsPerChain; d++)
            {
                count += predicate(chain[d * Length + element]) ? 1 : 0;
            }
        }

        return count / ((double)Chains * DrawsPerChain);
    }

    private double WeightedProbability(Func<double, bool> predicate, int element, ReadOnlySpan<double> weights)
    {
        var mass = new EventMass(weights.Length);
        var offset = 0;
        foreach (var chain in _values)
        {
            var rows = weights.Slice(offset, DrawsPerChain);
            var d = 0;
            if (!mass.HasMiss)
            {
                // An event covering the support needs no summation. On the first miss,
                // sum the matching prefix without repeating any predicate calls.
                for (; d < rows.Length; d++)
                {
                    if (rows[d] > 0 && !predicate(chain[d * Length + element]))
                    {
                        mass.StartAfterMiss(weights[..(offset + d)]);
                        d++;
                        break;
                    }
                }
            }

            // Only a match can end the sparse phase. Once it ends, mask the
            // remaining contributions without checking the threshold again.
            var index = element + d * Length;
            if (mass.IsSparse)
            {
                while (d < rows.Length)
                {
                    var weight = rows[d++];
                    var included = weight > 0 && predicate(chain[index]);
                    index += Length;
                    if (!included)
                    {
                        continue;
                    }

                    mass.AddMatch(weight);
                    if (!mass.IsSparse)
                    {
                        break;
                    }
                }
            }

            foreach (var weight in rows[d..])
            {
                if (weight > 0)
                {
                    mass.AddMasked(weight, predicate(chain[index]));
                }

                index += Length;
            }

            offset += rows.Length;
        }

        return mass.Probability;
    }

    /// <summary>Gets summaries in element order, with central 90% intervals.</summary>
    public SummaryTable Summaries() => Summaries(new SummaryOptions());

    /// <summary>Gets summaries in element order, with a central interval of the specified probability.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside (0, 1).</exception>
    public SummaryTable Summaries(double level) => Summaries(new SummaryOptions(level));

    /// <summary>Summarizes the variable in element order with the requested intervals.</summary>
    /// <exception cref="ArgumentNullException">The options are null.</exception>
    public SummaryTable Summaries(SummaryOptions options) => Summaries(options, CancellationToken.None);

    /// <summary>Summarizes the elements with central 90% intervals, checking for cancellation during the work.</summary>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    public SummaryTable Summaries(CancellationToken cancellationToken) =>
        Summaries(new SummaryOptions(), cancellationToken);

    /// <summary>Computes central intervals at the requested level, checking for cancellation.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside (0, 1).</exception>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    public SummaryTable Summaries(double level, CancellationToken cancellationToken) =>
        Summaries(new SummaryOptions(level), cancellationToken);

    /// <summary>Summarizes the variable in element order with the requested intervals.</summary>
    /// <remarks>
    /// Checks between quantities and between steps of the diagnostics and interval calculations. A sort in progress
    /// can finish. Cancellation leaves the draws unchanged and returns no partial table.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The options are null.</exception>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    public SummaryTable Summaries(SummaryOptions options, CancellationToken cancellationToken) =>
        SummariesCore(options, new SummaryCancellation(cancellationToken));

    internal SummaryTable SummariesCore(SummaryOptions options, SummaryCancellation cancellation)
    {
        ArgumentNullException.ThrowIfNull(options);
        cancellation.Start(SummaryPhase.Setup);
        var table = new SummaryTable(Summaries(options, CreateRankWorkspace(), cancellation), options, Chains == 1 ? _ => true : null);
        cancellation.Check();
        return table;
    }

    // Only the draws of whole chains have rank diagnostics. The variables of one source can share the result.
    internal RankWorkspace? CreateRankWorkspace() => _weights is null && _order == RowOrder.Steps
        ? new RankWorkspace(Chains, DrawsPerChain) : null;

    internal IEnumerable<ElementSummary> Summaries(SummaryOptions options, RankWorkspace? workspace,
        SummaryCancellation cancellation) =>
        Enumerable.Range(0, Length).Select(i => Summary(i, options.Level, workspace, options.Interval, cancellation));

    /// <summary>Summarizes a scalar with a central 90% interval. For a vector, use <see cref="Summaries()"/>.</summary>
    /// <remarks>Gives the same result as <see cref="Summary(int, double)"/> for element 0 and level 0.9.</remarks>
    /// <exception cref="InvalidOperationException">The variable has more than one element.</exception>
    public ElementSummary Summary() => Summary(OnlyElement());

    /// <summary>Summarizes a scalar with a central interval of the specified probability.</summary>
    /// <remarks>Gives the same result as <see cref="Summary(int, double)"/> for element 0.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside (0, 1).</exception>
    /// <exception cref="InvalidOperationException">The variable has more than one element.</exception>
    public ElementSummary Summary(double level) => Summary(OnlyElement(), level);

    /// <summary>Summarizes one element with a central 90% interval.</summary>
    /// <remarks>Gives the same result as <see cref="Summary(int, double)"/> for level 0.9.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">There is no such element.</exception>
    public ElementSummary Summary(int element) => Summary(element, 0.9);

    /// <summary>Summarizes one element with a central interval, retaining chain boundaries for R-hat and ESS.</summary>
    /// <remarks>
    /// A 90% interval uses the 5th and 95th percentiles from <see cref="Quantile(double, int)"/>.
    /// For a continuous posterior, this estimates the middle 90% of the distribution given the model and data.
    /// The two endpoints can be different distances from the mean.
    /// For the shortest contiguous interval, use <see cref="ShortestInterval(double, int)"/>.
    /// The name shows the design column, the group key or the element name if there is one. For a prediction of counts in
    /// several categories it shows the row and the category. Otherwise it shows the position.
    /// <paramref name="element"/> is always the position. After a selection there is no ESS, and R-hat exists only if
    /// there are several chains and each one selected from its own draws.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">Invalid element or level outside (0, 1).</exception>
    public ElementSummary Summary(int element, double level) => Summary(element, level, CancellationToken.None);

    /// <summary>Summarizes one element with a central interval, checking for cancellation.</summary>
    /// <remarks>
    /// Uses the same chain diagnostics and interval as <see cref="Summary(int, double)"/>. Checks between steps of
    /// the calculation. A sort in progress can finish. Cancellation leaves the draws unchanged.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">Invalid element or level outside (0, 1).</exception>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    public ElementSummary Summary(int element, double level, CancellationToken cancellationToken) =>
        SummaryCore(element, level, new SummaryCancellation(cancellationToken));

    internal ElementSummary SummaryCore(int element, double level, SummaryCancellation cancellation)
    {
        SummaryOptions.CheckLevel(level);
        CheckElement(element);
        cancellation.Start(SummaryPhase.Setup);
        var row = Summary(element, level, CreateRankWorkspace(), SummaryInterval.Central, cancellation);
        cancellation.Check();
        return row;
    }

    internal string? ElementLabel(int element) => ElementLabel(Schema, Dimension, Length, element);

    // Finds an element by the text that the caller or the design gave it. A position in a summary's name is not a label,
    // and neither is the key of a group when another key has the same text.
    internal int FindLabel(string label, string parameter)
    {
        if (Schema is null && !(Dimension is { HasLabels: true } && Dimension.ElementLabel(0) is not null))
        {
            throw new ArgumentException($"The elements of '{Name}' have no labels, or two groups have the same one. Choose " +
                "an element by its position.", parameter);
        }

        var found = -1;
        for (var i = 0; i < Length; i++)
        {
            if (!string.Equals(ElementLabel(i), label, StringComparison.Ordinal))
            {
                continue;
            }

            if (found >= 0)
            {
                throw new ArgumentException($"Elements {found} and {i} of '{Name}' both have the label '{label}'. Choose " +
                    "one by its position.", parameter);
            }

            found = i;
        }

        return found >= 0 ? found : throw new KeyNotFoundException($"'{Name}' has no element with the label '{label}'.");
    }

    internal static string? ElementLabel(DesignSchema? schema, Dimension? dimension, int length, int element) =>
        schema is not null ? schema.Columns[element].DisplayName
        : length == 1 && dimension is null ? null
        : dimension?.ElementLabel(element) ?? $"{element}";

    internal string ElementName(int element) => ElementLabel(element) is { } label ? $"{Name}[{label}]" : Name;

    internal ElementSummary Summary(int element, double level, RankWorkspace? workspace, SummaryInterval interval,
        SummaryCancellation cancellation)
    {
        cancellation.Start(SummaryPhase.Quantity);
        var values = workspace?.Values ?? new double[checked(Chains * DrawsPerChain)];
        CopyDrawsTo(element, new TensorSpan<double>(values, [Chains, DrawsPerChain]));
        var matrix = new ReadOnlyTensorSpan<double>(values, [Chains, DrawsPerChain]);
        var label = ElementLabel(element);
        var tail = (1 - level) / 2;
        QuantileMethod? method = interval == SummaryInterval.Shortest ? null
            : _weights is null ? QuantileMethod.Linear : QuantileMethod.InvertedCdf;
        cancellation.Start(SummaryPhase.Chains);
        if (_weights is not null)
        {
            // Once ESS has consumed the residuals, reuse their space for the weights sorted with the draws.
            var scratch = new double[values.Length];
            var size = _order != RowOrder.Steps ? double.NaN
                : ChainDiagnostics.WeightedSize(matrix, new ReadOnlyTensorSpan<double>(_weights, matrix.Lengths), scratch);
            cancellation.Start(SummaryPhase.Moments);
            var (mean, deviation) = Moments(values);
            var (lower, upper) = Limits(scratch);
            return new ElementSummary(Name, mean, deviation, lower, upper, size, double.NaN)
            {
                Element = label,
                IntervalLevel = level,
                IntervalKind = interval,
                QuantileMethod = method,
            };
        }

        // Resampling creates dependent particles. Their storage order is not a Markov chain, so they have no effective
        // sample size. R-hat compares whole chains, and needs only that they share no ancestor.
        var diagnostics = (RHat: double.NaN, EffectiveSampleSize: double.NaN);
        var ranks = RankDiagnostics.Undefined;
        if (_order == RowOrder.Steps)
        {
            diagnostics = ChainDiagnostics.Evaluate(matrix, workspace);
            ranks = ChainDiagnostics.EvaluateRanks(matrix, workspace, cancellation);
        }
        else if (_order == RowOrder.SelectedWithinChains && Chains > 1)
        {
            diagnostics.RHat = ChainDiagnostics.ClassicSplitRHat(matrix);
            ranks = ranks with { RankNormalizedRHat = ChainDiagnostics.RankNormalizedRHat(matrix, cancellation) };
        }

        cancellation.Start(SummaryPhase.Moments);
        var (average, spread) = Moments(values);
        var (start, end) = Limits(null);
        return new ElementSummary(Name, average, spread, start, end,
            diagnostics.EffectiveSampleSize, diagnostics.RHat)
        {
            Element = label,
            IntervalLevel = level,
            IntervalKind = interval,
            QuantileMethod = method,
            RankNormalizedRHat = ranks.RankNormalizedRHat,
            BulkEffectiveSampleSize = ranks.BulkEffectiveSampleSize,
            TailEffectiveSampleSize = ranks.TailEffectiveSampleSize,
        };

        // The interval may reorder the draws, so compute it after the chain diagnostics. Those can leave a sorted copy.
        (double Lower, double Upper) Limits(double[]? scratch)
        {
            cancellation.Start(SummaryPhase.Interval);
            var sorted = workspace is { IsSorted: true } ? workspace.Sorted : null;
            if (interval == SummaryInterval.Shortest)
            {
                var shortest = sorted is null ? FindShortestInterval(values, level, scratch, cancellation)
                    : ShortestWindow(sorted, null, level);
                return (shortest.Lower, shortest.Upper);
            }

            if (_weights is not null && scratch is not null)
            {
                _weights.CopyTo(scratch, 0);
                return ImportanceWeights.Quantiles(values, scratch, tail, 1 - tail, cancellation);
            }

            Span<double> limits = stackalloc double[2];
            Stats.Quantiles(sorted ?? values, [tail, 1 - tail], limits, QuantileMethod.Linear);
            return (limits[0], limits[1]);
        }
    }

    // The summaries and the single estimates share this, so that they agree to the last bit.
    private (double Mean, double StandardDeviation) Moments(double[] values)
    {
        if (_weights is not null)
        {
            return ImportanceWeights.Moments(values, _weights);
        }

        var deviation = values.Length == 1 ? double.NaN : Stats.StandardDeviation<double>(values);
        return (CorrectedMean(values, deviation), deviation);
    }

    private static double CorrectedMean(ReadOnlySpan<double> values, double standardDeviation)
    {
        // Adding the average deviation from the rounded mean restores lost digits, unless the
        // deviations are larger than the mean and their own rounding can add more error.
        var mean = Stats.Mean<double>(values);
        if (!(Math.Abs(mean) >= standardDeviation))
        {
            return mean;
        }

        // A power of two keeps the sum in range. A single deviation can still overflow for opposite signs.
        var unit = Math.ScaleB(1, -Math.Clamp(Math.ILogB(mean), -1000, 1000));
        var sum = InterleavedSums.Deviations(values, mean, unit).Sum;
        var corrected = mean + sum / values.Length / unit;
        return double.IsFinite(corrected) ? corrected : mean;
    }

    private void CheckElement(int element)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(element);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(element, Length);
    }
}
