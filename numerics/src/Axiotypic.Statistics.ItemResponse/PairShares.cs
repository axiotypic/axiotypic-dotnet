// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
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
    private readonly List<SetPairs> _sets;

    // The sets of people that answered each item, with the place of the item in the set.
    private readonly List<(int Set, int Place)>[] _setsOfItem;

    /// <param name="layout">The rows of the values of the fit.</param>
    /// <param name="fitted">The information about those values.</param>
    /// <param name="sets">The people with few answers.</param>
    internal PairShares(ValueLayout layout, double[] fitted, List<SetPairs> sets)
    {
        _layout = layout;
        _fitted = fitted;
        _sets = sets;
        if (CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(fitted, [layout.Count, layout.Count], []),
            Triangle.Lower, out var factor))
        {
            _inverse = new double[fitted.Length];
            factor.GetInverse().AsTensorSpan().FlattenTo(_inverse);
        }

        _setsOfItem = [.. Enumerable.Range(0, layout.ItemCount).Select(_ => new List<(int, int)>())];
        for (var set = 0; set < sets.Count; set++)
        {
            for (var place = 0; place < sets[set].Items.Length; place++)
            {
                _setsOfItem[sets[set].Items[place]].Add((set, place));
            }
        }
    }

    /// <summary>Finds the share for each pair of an item and one after it.</summary>
    /// <param name="first">The item.</param>
    /// <param name="cross">
    /// Gets the products of the derivative for a pair with itself and with the values of its two items, from the people with many
    /// answers.
    /// </param>
    /// <returns>For each later item, the share, or NaN if nothing is left.</returns>
    internal double[] Find(int first, Func<int, int, double> cross)
    {
        var shares = new double[_layout.ItemCount - first - 1];
        Array.Fill(shares, double.NaN);
        if (_inverse is null)
        {
            return shares;
        }

        var places = new List<(int Set, int Pair)>[shares.Length];
        foreach (var (set, place) in _setsOfItem[first])
        {
            var items = _sets[set].Items;
            for (var other = place + 1; other < items.Length; other++)
            {
                (places[items[other] - first - 1] ??= []).Add((set, ItemPairChecks.GetPlace(place, other, items.Length)));
            }
        }

        var products = new double[_layout.Count];
        var used = new List<int>();
        for (var i = 0; i < shares.Length; i++)
        {
            shares[i] = FindShare(first, first + i + 1, places[i] ?? [], row => cross(row, first + i + 1), products, used);
        }

        return shares;
    }

    private double FindShare(int first, int second, List<(int Set, int Pair)> places, Func<int, double> cross, double[] products,
        List<int> used)
    {
        var square = cross(0);
        int[] own = _layout.IsShared
            ? [_layout.GetIntercept(first), _layout.GetIntercept(second)]
            : [_layout.GetIntercept(first), _layout.GetSlope(first), _layout.GetIntercept(second), _layout.GetSlope(second)];
        Add(_layout.GetIntercept(first), cross(1));
        Add(_layout.GetSlope(first), cross(2));
        Add(_layout.GetIntercept(second), cross(3));
        Add(_layout.GetSlope(second), cross(4));
        foreach (var (set, pair) in places)
        {
            var values = _sets[set];
            square += values.Squares[pair];
            for (var i = 0; i < values.Rows.Length; i++)
            {
                Add(values.Rows[i], values.Cross[pair * values.Rows.Length + i]);
            }
        }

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
        var after = square;
        foreach (var row in used)
        {
            var sum = 0.0;
            foreach (var column in used)
            {
                sum += _inverse![row * _layout.Count + column] * products[column];
            }

            after -= products[row] * sum;
        }

        foreach (var row in used)
        {
            products[row] = 0;
        }

        used.Clear();
        return after > SmallestShare * before ? after / before : double.NaN;

        void Add(int row, double value)
        {
            if (value == 0)
            {
                return;
            }

            if (products[row] == 0)
            {
                used.Add(row);
            }

            products[row] += value;
        }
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
