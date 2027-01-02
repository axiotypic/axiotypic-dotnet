// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Content;
using Axiotypic.MachineLearning.Explainability;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Divides each input's SHAP value between its interactions with other inputs and what is left.</summary>
/// <remarks>
/// Each query has a symmetric table with one row and one column per chosen input. Suppose a model returns 1 when
/// inputs a and b are both 1, and otherwise 0. Compare a query with both at 1 to a reference row with both at 0. Each
/// input has a SHAP value of 0.5. Neither changes the prediction alone, so the diagonal is 0 and the two cells for the
/// pair hold 0.5 each.
/// <para>A row of the table adds up to the SHAP value of that input. All of the cells and
/// <see cref="OtherContributions"/> add up to the prediction minus <see cref="BaseValue"/>. Both hold up to rounding.
/// The result owns its arrays. It retains neither the model nor the caller's data.</para>
/// </remarks>
public sealed class TreeShapInteractions : IContentSource
{
    private readonly double[] _predictions;
    private readonly int[] _inputs;
    private readonly double[] _values;
    private readonly double[] _others;

    // Takes over the arrays, so the caller must not change them later.
    internal TreeShapInteractions(double baseValue, double[] predictions, int[] inputs, double[] values, double[] others,
        int referenceCount, long nodeVisits)
    {
        BaseValue = baseValue;
        _predictions = predictions;
        _inputs = inputs;
        _values = values;
        _others = others;
        ReferenceCount = referenceCount;
        NodeVisits = nodeVisits;
    }

    /// <summary>Gets the mean prediction over the equally weighted reference rows.</summary>
    public double BaseValue { get; }

    /// <summary>Gets one prediction per query in the supplied row order.</summary>
    public ReadOnlySpan<double> Predictions => _predictions;

    /// <summary>Gets the zero-based feature column at each position of a table, in the order you chose.</summary>
    public ReadOnlySpan<int> Inputs => _inputs;

    /// <summary>Gets the tables in prediction units, indexed by zero-based query row and two positions in
    /// <see cref="Inputs"/>.</summary>
    /// <remarks>
    /// Cells <c>[row, i, j]</c> and <c>[row, j, i]</c> are equal. Each holds half the interaction of the pair, so add
    /// them for the whole. It is positive when switching both inputs to the query values changes the prediction by more,
    /// counting the sign, than the sum of switching each one alone.
    /// <para>The diagonal holds what remains of the SHAP value after the other cells in its row. That includes the
    /// interactions with any inputs you left out. When three or more inputs act together, it can also differ from the
    /// change that the input makes alone.</para>
    /// </remarks>
    public ReadOnlyTensorSpan<double> Values =>
        _values.AsReadOnlyTensorSpan([_predictions.Length, _inputs.Length, _inputs.Length]);

    /// <summary>Gets, for each query, the total of the SHAP values of the inputs you left out.</summary>
    /// <remarks>Every entry is zero when the table includes all of the feature columns.</remarks>
    public ReadOnlySpan<double> OtherContributions => _others;

    /// <summary>Gets the number of equally weighted reference rows.</summary>
    public int ReferenceCount { get; }

    /// <summary>Gets the number of splits and leaves read, counted as for <see cref="TreeShap.Exact"/>.</summary>
    public long NodeVisits { get; }

    /// <summary>Reads one input's row of a table without copying it.</summary>
    /// <param name="row">Zero-based index in the query matrix.</param>
    /// <param name="input">Zero-based position in <see cref="Inputs"/>.</param>
    /// <returns>One cell per chosen input. They add up to the SHAP value of this input up to rounding.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The row is outside the predictions or the position is outside
    /// the chosen inputs.</exception>
    public ReadOnlySpan<double> GetValues(int row, int input)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, _predictions.Length);
        ArgumentOutOfRangeException.ThrowIfNegative(input);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(input, _inputs.Length);
        return _values.AsSpan((row * _inputs.Length + input) * _inputs.Length, _inputs.Length);
    }

    /// <summary>Ranks every pair of chosen inputs by the average size of their interaction, largest first.</summary>
    /// <returns>One entry per pair. Ties keep the order of <see cref="Inputs"/>.</returns>
    /// <remarks>
    /// An interaction that adds 2 to one prediction and subtracts 4 from another has a mean absolute value of 3.
    /// Every explained row counts, so the ranking can change with the rows you explain. A large interaction shows that
    /// the model uses the two inputs together. It does not show that either one causes the outcome.
    /// <para>Each call calculates the ranking again.</para>
    /// </remarks>
    /// <exception cref="OverflowException">A mean is outside the double range.</exception>
    public IReadOnlyList<TreeShapPair> RankPairs() =>
        // This sort is stable, so ties keep their order.
        [.. MeasurePairs().OrderByDescending(pair => pair.MeanAbsolute)];

    /// <summary>Shows the ranking from <see cref="RankPairs"/> as a table.</summary>
    /// <param name="options">Number formatting and display limits for the table.</param>
    /// <returns>A table of feature columns and mean absolute interactions, with the number of explained rows.</returns>
    /// <remarks>Column numbers are zero-based. <see cref="ContentOptions.MaxRows"/> limits how many pairs appear.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="OverflowException">A mean is outside the double range.</exception>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var count = PairTotals.PairCount(_inputs.Length);
        var shown = Math.Min(count, options.MaxRows ?? count);
        var table = TableBlock.Create(options, shown < count ? RankLargest(shown) : RankPairs(),
            new("Input", pair => pair.First),
            new("Other input", pair => pair.Second),
            new("Mean absolute interaction", pair => pair.MeanAbsolute));
        var rows = _predictions.Length;
        return RichContent.Create(new TableBlock(table)
        {
            Notes =
            [
                options.Text($"Tree SHAP interactions for {rows} {(rows == 1 ? "row" : "rows")}. "
                    + $"Each number adds the two equal cells for a pair."),
            ],
            OmittedRows = shown < count ? new OmittedRows(shown, count - shown) : null,
        });
    }

    /// <summary>Formats the ranking from <see cref="ToContent"/> with the invariant culture and default limits.</summary>
    /// <returns>A plain text table of mean absolute interactions, largest first.</returns>
    /// <exception cref="OverflowException">A mean is outside the double range.</exception>
    public override string ToString() => TextContentWriter.Render(this);

    // Gives the start of the ranking without a list of every pair.
    private TreeShapPair[] RankLargest(int count)
    {
        // The first to leave the queue is the smallest, and the last in order among ties.
        var largest = new PriorityQueue<TreeShapPair, (double Mean, int Order)>(count);
        var order = 0;
        foreach (var pair in MeasurePairs())
        {
            var priority = (pair.MeanAbsolute, order--);
            if (largest.Count < count)
            {
                largest.Enqueue(pair, priority);
            }
            else
            {
                largest.EnqueueDequeue(pair, priority);
            }
        }

        var ranked = new TreeShapPair[count];
        while (count > 0)
        {
            ranked[--count] = largest.Dequeue();
        }

        return ranked;
    }

    // Goes through the pairs in the order of the inputs and stores totals for one input at a time.
    private IEnumerable<TreeShapPair> MeasurePairs()
    {
        var totals = new CompensatedTotal[_inputs.Length];
        for (var first = 0; first < _inputs.Length; first++)
        {
            totals.AsSpan().Clear();
            for (var row = 0; row < _predictions.Length; row++)
            {
                var cells = GetValues(row, first);
                for (var second = first + 1; second < cells.Length; second++)
                {
                    // Doubling a cell is exact and doubling the mean might not be, because the mean of small cells can
                    // round to zero. The total has room for two cells that are too large to double.
                    var size = Math.Abs(cells[second]);
                    ref var total = ref totals[second];
                    if (size <= double.MaxValue / 2)
                    {
                        total.Add(2 * size);
                    }
                    else
                    {
                        total.Add(size);
                        total.Add(size);
                    }
                }
            }

            for (var second = first + 1; second < _inputs.Length; second++)
            {
                var mean = totals[second].DivideBy(_predictions.Length);
                yield return double.IsFinite(mean) ? new TreeShapPair(_inputs[first], _inputs[second], mean)
                    : throw new OverflowException($"Mean interaction outside the double range for inputs {_inputs[first]} and {_inputs[second]}.");
            }
        }
    }
}
