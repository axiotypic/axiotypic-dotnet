// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Goes through every pattern of answers to a few items. Each thread needs an object of its own.</summary>
/// <remarks>
/// The rows of the products are three functions for each item, two for the curve of ability, and one for each pair of items if
/// asked. The value of a pair is the product of what is left of its two answers.
/// </remarks>
internal sealed class PatternWalk
{
    private const int Functions = ItemCurveSearch.Functions;
    private const int MostItems = JointInformation.MostListedItems;

    private readonly FittedAnswers _answers;
    private readonly int _nodeCount;

    // The weights of the nodes after each answer so far, one row for each number of answers.
    private readonly double[] _weights;

    // For each item of the set, the chance of a yes and that of a no, and the chance of a yes times each function.
    private readonly double[] _yes;
    private readonly double[] _no;
    private readonly double[] _parts;
    private readonly double[] _powers;
    private readonly double[] _curve;
    private readonly double[] _derivatives = new double[Functions * MostItems + 2 + ItemPairChecks.CountPairs(MostItems)];
    private readonly double[] _left;
    private readonly bool _hasPairs;
    private double[] _products = [];

    internal PatternWalk(FittedAnswers answers, bool hasPairs)
    {
        _hasPairs = hasPairs;
        _answers = answers;
        _nodeCount = answers.Likelihood.NodeCount;
        _weights = new double[(MostItems + 1) * _nodeCount];
        _yes = new double[MostItems * _nodeCount];
        _no = new double[MostItems * _nodeCount];
        _parts = new double[MostItems * Functions * _nodeCount];
        _powers = new double[Functions * _nodeCount];
        _curve = new double[2 * _nodeCount];
        _left = new double[_nodeCount];
        var abilities = answers.Likelihood.Abilities;
        for (var node = 0; node < _nodeCount; node++)
        {
            _powers[node] = 1;
            _powers[_nodeCount + node] = abilities[node];
            _powers[2 * _nodeCount + node] = abilities[node] * abilities[node];
        }
    }

    /// <summary>Gets the number of rows for a number of items.</summary>
    internal static int CountRows(int items, bool hasPairs) =>
        Functions * items + 2 + (hasPairs ? ItemPairChecks.CountPairs(items) : 0);

    /// <summary>Gets the expected products of the derivatives for one person, in rows.</summary>
    internal double[] Add(AnsweredSet set)
    {
        var abilities = _answers.Likelihood.Abilities;
        for (var place = 0; place < set.Items.Length; place++)
        {
            var (slope, intercept) = (_answers.Values.Slopes[set.Items[place]], _answers.Values.Intercepts[set.Items[place]]);
            var yes = _yes.AsSpan(place * _nodeCount, _nodeCount);
            for (var node = 0; node < _nodeCount; node++)
            {
                yes[node] = 1 / (1 + Math.Exp(-(slope * abilities[node] + intercept)));
                _no[place * _nodeCount + node] = 1 / (1 + Math.Exp(slope * abilities[node] + intercept));
            }

            for (var function = 0; function < Functions; function++)
            {
                PinnedPrimitives.Multiply(yes, _powers.AsSpan(function * _nodeCount, _nodeCount), GetPart(place, function));
            }
        }

        var density = _weights.AsSpan(0, _nodeCount);
        _answers.Curves.WriteLogDensity(set.Curve, abilities, density);
        PinnedPrimitives.Exp(density, density);
        PinnedPrimitives.Divide(density, PinnedPrimitives.Sum((ReadOnlySpan<double>)density), density);
        var isFree = _answers.Curves.GetFreePlace(set.Curve) >= 0;
        if (isFree)
        {
            _answers.Curves.WriteDerivatives(set.Curve, abilities, _curve.AsSpan(0, _nodeCount), _curve.AsSpan(_nodeCount));
        }

        var rows = CountRows(set.Items.Length, _hasPairs);
        _products = new double[rows * rows];
        Walk(set.Items.Length, 0, 0, isFree);
        return _products;
    }

    private Span<double> GetPart(int place, int function) =>
        _parts.AsSpan((place * Functions + function) * _nodeCount, _nodeCount);

    private void Walk(int count, int place, int pattern, bool isFree)
    {
        var weights = _weights.AsSpan(place * _nodeCount, _nodeCount);
        if (place == count)
        {
            AddPattern(count, pattern, weights, isFree);
            return;
        }

        var next = _weights.AsSpan((place + 1) * _nodeCount, _nodeCount);
        PinnedPrimitives.Multiply(weights, _yes.AsSpan(place * _nodeCount, _nodeCount), next);
        Walk(count, place + 1, pattern | 1 << place, isFree);
        PinnedPrimitives.Multiply(weights, _no.AsSpan(place * _nodeCount, _nodeCount), next);
        Walk(count, place + 1, pattern, isFree);
    }

    private void AddPattern(int count, int pattern, ReadOnlySpan<double> weights, bool isFree)
    {
        var chance = PinnedPrimitives.Sum(weights);
        if (!(chance > 0))
        {
            return;
        }

        // Each derivative is the mean of a function over the abilities of the people with this pattern, times the chance.
        var rows = CountRows(count, _hasPairs);
        var derivatives = _derivatives.AsSpan(0, rows);
        for (var function = 0; function < Functions; function++)
        {
            var sum = PinnedPrimitives.Dot(weights, _powers.AsSpan(function * _nodeCount, _nodeCount));
            for (var place = 0; place < count; place++)
            {
                derivatives[Functions * place + function] =
                    ((pattern >> place & 1) == 1 ? sum : 0) - PinnedPrimitives.Dot(weights, GetPart(place, function));
            }
        }

        var curve = Functions * count;
        derivatives[curve] = isFree ? PinnedPrimitives.Dot(weights, _curve.AsSpan(0, _nodeCount)) : 0;
        derivatives[curve + 1] = isFree ? PinnedPrimitives.Dot(weights, _curve.AsSpan(_nodeCount)) : 0;
        if (_hasPairs)
        {
            AddPairs(count, pattern, weights, derivatives[(curve + 2)..]);
        }

        for (var row = 0; row < rows; row++)
        {
            var products = _products.AsSpan(row * rows, rows);
            PinnedPrimitives.MultiplyAdd(derivatives, derivatives[row] / chance, products, products);
        }
    }

    private void AddPairs(int count, int pattern, ReadOnlySpan<double> weights, Span<double> derivatives)
    {
        var pair = 0;
        for (var first = 0; first < count; first++)
        {
            // What is left of an answer is the chance of the other answer, with a minus if the answer is no.
            PinnedPrimitives.Multiply(weights, GetOther(first), _left);
            for (var second = first + 1; second < count; second++)
            {
                var isAlike = (pattern >> first & 1) == (pattern >> second & 1);
                var product = PinnedPrimitives.Dot<double>(_left, GetOther(second));
                derivatives[pair++] = isAlike ? product : -product;
            }
        }

        ReadOnlySpan<double> GetOther(int place) =>
            ((pattern >> place & 1) == 1 ? _no : _yes).AsSpan(place * _nodeCount, _nodeCount);
    }
}
