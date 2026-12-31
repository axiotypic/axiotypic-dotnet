// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Finds how much of the evidence about a pair of items the other values of a fit take up.</summary>
/// <remarks>
/// The test of a pair allows for the values of its two items. In a short test the values of the other items and of the curves of
/// ability take up evidence too. With three items and no allowance for this, a two-parameter fit gave no p-value below 5% in
/// 1,000 sets from a right model. <see cref="JointInformation"/> says how the numbers here come about.
/// </remarks>
internal sealed class PairShares
{
    // Less than this share of a variance is the rounding of the sums.
    private const double SmallestShare = 1e-6;

    private readonly ValueLayout _layout;
    private readonly double[] _fitted;
    private readonly double[]? _inverse;
    private readonly AnswerSimulator _simulator;

    // The people that answered each item, with the place of the item among theirs.
    private readonly List<(SetPairs Set, int Place)>[] _setsOfItem;
    private readonly List<(AnswerDraws Draws, int Place)>[] _drawsOfItem;

    /// <param name="layout">The rows of the values of the fit.</param>
    /// <param name="fitted">The information about those values.</param>
    /// <param name="sets">The products from every pattern of answers.</param>
    /// <param name="draws">The answers that stand for the other people.</param>
    /// <param name="simulator">What drew those answers.</param>
    /// <param name="workers">The most threads.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    internal PairShares(ValueLayout layout, double[] fitted, List<SetPairs> sets, List<AnswerDraws> draws, AnswerSimulator simulator,
        int workers, CancellationToken cancellationToken)
    {
        _layout = layout;
        _fitted = fitted;
        _simulator = simulator;
        if (CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(fitted, [layout.Count, layout.Count], []),
            Triangle.Lower, out var factor))
        {
            _inverse = new double[fitted.Length];
            factor.GetInverse().AsTensorSpan().FlattenTo(_inverse);
            ReplicateLoop.Run(draws.Count, workers, () => new double[layout.Count], (part, buffer) => FindLeverages(draws[part], buffer),
                finish: null, progress: null, cancellationToken);
        }

        _setsOfItem = Sort(sets, set => set.Items);
        _drawsOfItem = Sort(draws, part => part.Set.Items);

        List<(T, int)>[] Sort<T>(List<T> parts, Func<T, int[]> getItems)
        {
            var sorted = Enumerable.Range(0, layout.ItemCount).Select(_ => new List<(T, int)>()).ToArray();
            foreach (var part in parts)
            {
                foreach (var (place, item) in getItems(part).Index())
                {
                    sorted[item].Add((part, place));
                }
            }

            return sorted;
        }
    }

    /// <summary>Finds the share for each pair of an item and one after it.</summary>
    /// <param name="first">The item.</param>
    /// <param name="getLong">
    /// Gets the products of the derivative for a pair with itself and with the values of its two items, from the people with many
    /// answers.
    /// </param>
    /// <param name="isNeeded">Whether the share for a later item is needed.</param>
    /// <returns>For each later item, the share, or NaN if nothing is left or the share is not needed.</returns>
    internal double[] Find(int first, Func<int, int, double> getLong, Func<int, bool> isNeeded)
    {
        var shares = new double[_layout.ItemCount - first - 1];
        if (_inverse is null)
        {
            Array.Fill(shares, double.NaN);
            return shares;
        }

        // For each later item, the square of the derivative for the pair, the part of it that the values of the fit take up by chance
        // because there are only so many draws, and its products with those values.
        var squares = new double[shares.Length];
        var chances = new double[shares.Length];
        var products = new double[checked(shares.Length * _layout.Count)];
        for (var i = 0; i < shares.Length; i++)
        {
            var second = first + 1 + i;
            var own = products.AsSpan(i * _layout.Count, _layout.Count);
            squares[i] = getLong(0, second);
            own[_layout.GetIntercept(first)] += getLong(1, second);
            own[_layout.GetSlope(first)] += getLong(2, second);
            own[_layout.GetIntercept(second)] += getLong(3, second);
            own[_layout.GetSlope(second)] += getLong(4, second);
        }

        foreach (var (set, place) in _setsOfItem[first])
        {
            for (var other = place + 1; other < set.Items.Length; other++)
            {
                var pair = ItemPairChecks.GetPlace(place, other, set.Items.Length);
                var i = set.Items[other] - first - 1;
                squares[i] += set.Squares[pair];
                AddTo(products.AsSpan(i * _layout.Count, _layout.Count), set.Rows,
                    set.Cross.AsSpan(pair * set.Rows.Length, set.Rows.Length));
            }
        }

        foreach (var (draws, place) in _drawsOfItem[first])
        {
            AddDraws(draws, place, squares, chances, products);
        }

        for (var i = 0; i < shares.Length; i++)
        {
            shares[i] = isNeeded(first + 1 + i)
                ? FindShare(first, first + 1 + i, squares[i], chances[i], products.AsSpan(i * _layout.Count, _layout.Count))
                : double.NaN;
        }

        return shares;
    }

    private void FindLeverages(AnswerDraws draws, double[] buffer)
    {
        var rows = draws.Rows;
        var inverse = new double[rows.Length * rows.Length];
        for (var i = 0; i < rows.Length; i++)
        {
            for (var j = 0; j < rows.Length; j++)
            {
                inverse[i * rows.Length + j] = _inverse![rows[i] * _layout.Count + rows[j]];
            }
        }

        var sums = buffer.AsSpan(0, rows.Length);
        for (var draw = 0; draw < draws.Count; draw++)
        {
            ReadOnlySpan<double> derivatives = draws.GetDerivatives(draw);
            for (var i = 0; i < rows.Length; i++)
            {
                sums[i] = PinnedPrimitives.Dot(derivatives, inverse.AsSpan(i * rows.Length, rows.Length));
            }

            draws.Leverages[draw] = draws.People * PinnedPrimitives.Dot(derivatives, sums);
        }
    }

    private static void AddTo(Span<double> target, int[] rows, ReadOnlySpan<double> values)
    {
        for (var i = 0; i < rows.Length; i++)
        {
            target[rows[i]] += values[i];
        }
    }

    /// <summary>Adds the products for the pairs of the item at a place with the later items of the same draws.</summary>
    private void AddDraws(AnswerDraws draws, int place, double[] squares, double[] chances, double[] products)
    {
        var (items, rows) = (draws.Set.Items, draws.Rows);
        var after = items.Length - place - 1;
        if (after == 0)
        {
            return;
        }

        // What is left of an answer is 1 for a yes and 0 for a no, less the chance of a yes. Multiply that of the first item by the
        // weights, and find the average of its product with that of each later item.
        var yes = _simulator.GetYes(items[place]);
        var nodes = yes.Length;
        using var left = new PooledBuffer<double>(draws.Count * nodes);
        for (var draw = 0; draw < draws.Count; draw++)
        {
            var target = left.Values.Slice(draw * nodes, nodes);
            PinnedPrimitives.Subtract(draws.GetAnswers(draw)[place] ? 1.0 : 0, yes, target);
            PinnedPrimitives.Multiply(draws.GetWeights(draw), target, target);
        }

        using var chancesOfYes = new PooledBuffer<double>(nodes * after);
        for (var i = 0; i < after; i++)
        {
            var values = _simulator.GetYes(items[place + 1 + i]);
            for (var node = 0; node < nodes; node++)
            {
                chancesOfYes.Values[node * after + i] = values[node];
            }
        }

        using var derivatives = new PooledBuffer<double>(draws.Count * after);
        var allDerivatives = new TensorSpan<double>(derivatives.Values, [draws.Count, after], []);
        Axiotypic.Numerics.LinearAlgebra.Matrix.Multiply(new ReadOnlyTensorSpan<double>(left.Values, [draws.Count, nodes], []),
            new ReadOnlyTensorSpan<double>(chancesOfYes.Values, [nodes, after], []), allDerivatives);
        for (var draw = 0; draw < draws.Count; draw++)
        {
            var answers = draws.GetAnswers(draw)[(place + 1)..];
            var all = PinnedPrimitives.Sum((ReadOnlySpan<double>)left.Values.Slice(draw * nodes, nodes));
            var target = derivatives.Values.Slice(draw * after, after);
            for (var i = 0; i < after; i++)
            {
                target[i] = (answers[i] ? all : 0) - target[i];
                var square = draws.People * target[i] * target[i];
                squares[items[place + 1 + i] - items[place] - 1] += square;
                chances[items[place + 1 + i] - items[place] - 1] += draws.Leverages[draw] * square;
            }
        }

        using var allSums = new PooledBuffer<double>(after * rows.Length);
        var sums = allSums.Values;
        Axiotypic.Numerics.LinearAlgebra.Matrix.Multiply(allDerivatives, draws.AllDerivatives,
            new TensorSpan<double>(sums, [after, rows.Length], []), draws.People, 0, transposeLeft: true);
        for (var i = 0; i < after; i++)
        {
            AddTo(products.AsSpan((items[place + 1 + i] - items[place] - 1) * _layout.Count, _layout.Count), rows,
                sums.Slice(i * rows.Length, rows.Length));
        }
    }

    private double FindShare(int first, int second, double square, double chance, ReadOnlySpan<double> products)
    {
        int[] own = _layout.IsShared
            ? [_layout.GetIntercept(first), _layout.GetIntercept(second)]
            : [_layout.GetIntercept(first), _layout.GetSlope(first), _layout.GetIntercept(second), _layout.GetSlope(second)];

        // Take out what the values of the two items explain, and then what all the values do.
        var size = own.Length + 1;
        Span<double> alone = stackalloc double[size * size];
        alone[0] = square;
        for (var i = 0; i < own.Length; i++)
        {
            alone[i + 1] = alone[(i + 1) * size] = products[own[i]];
            for (var j = 0; j < own.Length; j++)
            {
                alone[(i + 1) * size + j + 1] = _fitted[own[i] * _layout.Count + own[j]];
            }
        }

        var before = TakeOutOthers(alone, size);
        var after = square + chance;
        for (var row = 0; row < products.Length; row++)
        {
            if (products[row] != 0)
            {
                after -= products[row] * PinnedPrimitives.Dot(_inverse.AsSpan(row * _layout.Count, _layout.Count), products);
            }
        }

        return after > SmallestShare * before ? Math.Min(1, after / before) : double.NaN;
    }

    /// <summary>Takes what all the later rows of a symmetric matrix explain out of its first entry.</summary>
    /// <returns>What is left, or NaN if the later rows are not independent.</returns>
    internal static double TakeOutOthers(Span<double> matrix, int size)
    {
        Span<double> before = stackalloc double[size];
        for (var row = 0; row < size; row++)
        {
            before[row] = matrix[row * size + row];
        }

        for (var pivot = size - 1; pivot > 0; pivot--)
        {
            var square = matrix[pivot * size + pivot];
            if (!(square > ItemCurveSearch.Rounding * before[pivot]))
            {
                return double.NaN;
            }

            for (var row = 0; row < pivot; row++)
            {
                var factor = matrix[row * size + pivot] / square;
                for (var column = 0; column < pivot; column++)
                {
                    matrix[row * size + column] -= factor * matrix[pivot * size + column];
                }
            }
        }

        return matrix[0] > ItemCurveSearch.Rounding * before[0] ? matrix[0] : double.NaN;
    }

    /// <summary>The expected products for the pairs of items that some people answered.</summary>
    /// <param name="Items">The items, in increasing order.</param>
    /// <param name="Rows">The rows of the values of the fit.</param>
    /// <param name="Squares">For each pair, the square of its derivative.</param>
    /// <param name="Cross">For each pair, the products of its derivative with those of <paramref name="Rows"/>.</param>
    internal sealed record SetPairs(int[] Items, int[] Rows, double[] Squares, double[] Cross);
}
