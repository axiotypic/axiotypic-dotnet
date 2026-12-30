// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Compares a predictor with its model in every draw, before a caller gets the predictor.</summary>
/// <remarks>
/// It finds a mistake in the export, such as two parts in the wrong places. It also finds numbers that lose too much in 4 bytes,
/// because it reads the numbers of the predictor itself.
/// </remarks>
internal sealed class PosteriorExportCheck
{
    private const int MaximumRows = 1000;

    private readonly PredictorPosterior _posterior;
    private readonly RegressionParts _parts;
    private readonly int[] _rows;
    private readonly PredictorRow[] _inputs;
    private readonly DrawAgreement _predictors;
    private readonly BlockCheck[] _blocks;

    public PosteriorExportCheck(PredictorPosterior posterior, RegressionParts parts)
    {
        (_posterior, _parts) = (posterior, parts);
        var rows = parts.Predictor.Total.Length;
        var count = Math.Min(rows, MaximumRows);
        // Evenly spaced, with the first and the last row.
        _rows = [.. Enumerable.Range(0, count).Select(i => count == 1 ? 0 : (int)((long)i * (rows - 1) / (count - 1)))];
        _inputs = Array.ConvertAll(_rows, ReadRow);
        _predictors = new DrawAgreement(count);
        _blocks = [.. parts.Varying.Select((effect, b) => new BlockCheck(effect, posterior.Effects[b], posterior.Factors[b]))];
        Roots = [new("linear predictor", parts.Predictor.Total), .. _blocks.SelectMany(block => block.Roots)];
    }

    public PosteriorRoot[] Roots { get; }

    /// <summary>Compares the values of one root in one draw of the predictor.</summary>
    public void Compare(int draw, int root, ReadOnlySpan<double> values)
    {
        var weight = _posterior.Weights is { } weights ? weights.Span[draw] : 1;
        if (root == 0)
        {
            Span<double> predictor = stackalloc double[1];
            _predictors.Start(draw, weight);
            for (var i = 0; i < _inputs.Length; i++)
            {
                _posterior.Evaluate(_inputs[i], draw, predictor);
                if (_predictors.Compare(i, values[_rows[i]], predictor[0]))
                {
                    _predictors.SetSize(i, SumSizes(_inputs[i], draw));
                }
            }

            return;
        }

        var column = root - 1;
        var b = 0;
        while (column >= _blocks[b].Roots.Length)
        {
            column -= _blocks[b++].Roots.Length;
        }

        _blocks[b].Compare(draw, weight, column, values);
    }

    /// <summary>Refuses the predictor if any difference is above its limit.</summary>
    /// <param name="kept">The position of each draw of the predictor among those of the source.</param>
    /// <param name="drawsPerChain">The number of draws in each chain of the source.</param>
    public void ThrowIfDifferent(int[] kept, int drawsPerChain)
    {
        if (_predictors.FindFailure() is { } row)
        {
            throw Different($"The linear predictor of training row {_rows[row.Index]}", row);
        }

        foreach (var block in _blocks)
        {
            if (block.Agreement.FindFailure() is { } effect)
            {
                var (group, column) = Math.DivRem(effect.Index, block.Roots.Length);
                throw Different($"The effect of column {column} for group {group} of '{block.Name}'", effect);
            }
        }

        InvalidOperationException Different(string what, DrawAgreement.Failure failure)
        {
            var (chain, draw) = Math.DivRem(kept[failure.Draw], drawsPerChain);
            return new InvalidOperationException($"The predictor does not agree with the model. {what} differs by " +
                $"{failure.Difference:g3} at chain {chain}, draw {draw}, and the limit is {failure.Limit:g3}. " +
                (_posterior.UseDoublePrecision
                    ? "This is a fault in the library. Please report it."
                    : "Four bytes for each number can be too few. Center each predictor that has a large average and a small spread, " +
                        $"or set {nameof(PredictorOptions)}.{nameof(PredictorOptions.UseDoublePrecision)}."));
        }
    }

    /// <summary>Copies one training row from the expression and the group effects, which already have the offset as a log.</summary>
    private PredictorRow ReadRow(int index)
    {
        var row = new PredictorRow(_parts.Schema) { Offset = _parts.TrainingOffset?.Values[index] };
        var population = _parts.Predictor.Population;
        for (var j = 0; j < row.Population.Length; j++)
        {
            row.Population[j] = population.Data![(j * population.Length) + index];
        }

        for (var b = 0; b < row.Blocks.Length; b++)
        {
            var effect = _parts.Varying[b];
            effect.Design.RowSpan(index).CopyTo(row.Blocks[b]);
            row.Groups[b] = effect.Groups.Codes[index];
        }

        return row;
    }

    /// <summary>Adds the sizes of the terms of one linear predictor.</summary>
    private double SumSizes(PredictorRow row, int draw)
    {
        var sum = Math.Abs(row.Offset ?? 0) + Add(_posterior.Coefficients, row.Population, 0);
        for (var b = 0; b < row.Blocks.Length; b++)
        {
            sum += Add(_posterior.Effects[b], row.Blocks[b], row.Groups[b] * row.Blocks[b].Length);
        }

        return sum;

        double Add(PredictorNumbers numbers, double[] columns, int start)
        {
            var first = (draw * (numbers.Count / _posterior.DrawCount)) + start;
            var sizes = 0.0;
            for (var j = 0; j < columns.Length; j++)
            {
                sizes += Math.Abs(columns[j] * numbers[first + j]);
            }

            return sizes;
        }
    }

    /// <summary>Calculates the effects of one block again, from the numbers that new groups need.</summary>
    /// <remarks>
    /// In each draw, the effects of a group are T z. The predictor has T, and the model has the standard normal values z.
    /// </remarks>
    private sealed class BlockCheck(GroupEffect effect, PredictorNumbers effects, PredictorNumbers factor)
    {
        private readonly int _columns = effect.Effects.Count;
        private readonly double[] _standard = new double[effect.Block.Groups.Count * effect.Effects.Count];

        public string Name => effect.Block.Groups.Name;

        /// <summary>Gets one root for each column, which gives z for every group.</summary>
        public PosteriorRoot[] Roots { get; } =
            [.. effect.Standard.ToArray().Select(values => new PosteriorRoot($"standard effects of '{effect.Block.Groups.Name}'", values))];

        /// <summary>Gets the comparison, by group and then by column.</summary>
        public DrawAgreement Agreement { get; } = new(effect.Block.Groups.Count * effect.Effects.Count, effect.Effects.Count);

        /// <summary>Compares every group once the last column of a draw is there.</summary>
        public void Compare(int draw, double weight, int column, ReadOnlySpan<double> values)
        {
            for (var group = 0; group < values.Length; group++)
            {
                _standard[(group * _columns) + column] = values[group];
            }

            if (column < _columns - 1)
            {
                return;
            }

            Agreement.Start(draw, weight);
            for (var i = 0; i < _standard.Length; i++)
            {
                var (value, size) = Transform(draw, i);
                if (Agreement.Compare(i, effects[(draw * _standard.Length) + i], value))
                {
                    Agreement.SetSize(i, size);
                }
            }
        }

        private (double Value, double Size) Transform(int draw, int index)
        {
            var column = index % _columns;
            var first = (draw * PredictorPosterior.TriangleLength(_columns)) + PredictorPosterior.TriangleLength(column);
            var (value, size) = (0.0, 0.0);
            for (var j = 0; j <= column; j++)
            {
                var term = factor[first + j] * _standard[index - column + j];
                value += term;
                size += Math.Abs(term);
            }

            return (value, size);
        }
    }
}
