// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Draws answers from a fit, and works out the derivatives of the logarithm of their chance.</summary>
/// <remarks>Several threads can use an object at the same time.</remarks>
internal sealed class AnswerSimulator
{
    private const int Functions = ItemCurveSearch.Functions;

    // The chances of this many answers can multiply without getting too small for a number.
    private const int AnswersPerScale = 32;

    private readonly FittedAnswers _answers;
    private readonly ValueLayout _layout;
    private readonly int _nodeCount;

    // For each item, the chances of a yes and of a no at each node, and the chance of a yes times each function of ability.
    private readonly double[] _yes;
    private readonly double[] _no;
    private readonly double[] _parts;
    private readonly double[] _powers;

    // For each curve, the share of the people at each node, the share below it, and the two derivatives if the curve is free.
    private readonly double[] _shares;
    private readonly double[] _below;
    private readonly double[] _moves;

    internal AnswerSimulator(FittedAnswers answers, ValueLayout layout)
    {
        (_answers, _layout) = (answers, layout);
        _nodeCount = answers.Likelihood.NodeCount;
        var abilities = answers.Likelihood.Abilities;
        _powers = new double[Functions * _nodeCount];
        for (var node = 0; node < _nodeCount; node++)
        {
            _powers[node] = 1;
            _powers[_nodeCount + node] = abilities[node];
            _powers[2 * _nodeCount + node] = abilities[node] * abilities[node];
        }

        var items = layout.ItemCount;
        _yes = new double[items * _nodeCount];
        _no = new double[_yes.Length];
        _parts = new double[Functions * _yes.Length];
        for (var item = 0; item < items; item++)
        {
            for (var node = 0; node < _nodeCount; node++)
            {
                var logOdds = GetLogOdds(item, abilities[node]);
                _yes[item * _nodeCount + node] = 1 / (1 + Math.Exp(-logOdds));
                _no[item * _nodeCount + node] = 1 / (1 + Math.Exp(logOdds));
            }

            for (var function = 0; function < Functions; function++)
            {
                PinnedPrimitives.Multiply(GetYes(item), GetPower(function),
                    _parts.AsSpan((item * Functions + function) * _nodeCount, _nodeCount));
            }
        }

        var curves = answers.Curves.Count;
        _shares = new double[curves * _nodeCount];
        _below = new double[curves * _nodeCount];
        _moves = new double[2 * curves * _nodeCount];
        for (var curve = 0; curve < curves; curve++)
        {
            FillCurve(curve);
        }
    }

    /// <summary>Gets the chance of a yes to an item at each node.</summary>
    internal ReadOnlySpan<double> GetYes(int item) => _yes.AsSpan(item * _nodeCount, _nodeCount);

    /// <summary>Draws a part of the answers for a set of people.</summary>
    /// <param name="set">The people.</param>
    /// <param name="draws">The number of draws in all the parts.</param>
    /// <param name="part">The place of this part.</param>
    /// <param name="mostDraws">The number of draws in each part but the last.</param>
    /// <param name="keepsFunctions">Whether to keep the derivatives for all three functions of ability.</param>
    internal AnswerDraws Draw(AnsweredSet set, int draws, int part, int mostDraws, bool keepsFunctions)
    {
        // Go through the items by name, and take the seed from the names. The order of the data then changes nothing.
        var names = _answers.Names;
        int[] order = [.. Enumerable.Range(0, set.Items.Length)];
        Array.Sort(order, (one, other) => string.CompareOrdinal(names[set.Items[one]], names[set.Items[other]]));
        var random = new Philox(GetSeed(order.Select(place => names[set.Items[place]])), (uint)part);

        var from = part * mostDraws;
        var count = Math.Min(mostDraws, draws - from);
        var result = new AnswerDraws(set, GetRows(set), count, (double)set.People / draws, _nodeCount, keepsFunctions);
        var abilities = _answers.Likelihood.Abilities;
        for (var draw = 0; draw < count; draw++)
        {
            // Spread the abilities evenly over the people.
            var ability = FindAbility(set.Curve, (from + draw + random.NextDouble()) / draws, abilities);
            var answers = result.GetAnswers(draw);
            foreach (var place in order)
            {
                answers[place] = random.NextDouble() < 1 / (1 + Math.Exp(-GetLogOdds(set.Items[place], ability)));
            }

            Weigh(set, answers, result.GetWeights(draw));
        }

        Differentiate(result);
        return result;
    }

    private double GetLogOdds(int item, double ability) =>
        _answers.Values.Slopes[item] * ability + _answers.Values.Intercepts[item];

    private ReadOnlySpan<double> GetPower(int function) => _powers.AsSpan(function * _nodeCount, _nodeCount);

    private void FillCurve(int curve)
    {
        var abilities = _answers.Likelihood.Abilities;
        var shares = _shares.AsSpan(curve * _nodeCount, _nodeCount);
        _answers.Curves.WriteLogDensity(curve, abilities, shares);
        PinnedPrimitives.Exp(shares, shares);
        PinnedPrimitives.Divide(shares, PinnedPrimitives.Sum((ReadOnlySpan<double>)shares), shares);
        for (var node = 1; node < _nodeCount; node++)
        {
            _below[curve * _nodeCount + node] = _below[curve * _nodeCount + node - 1] + (shares[node - 1] + shares[node]) / 2;
        }

        if (_answers.Curves.GetFreePlace(curve) >= 0)
        {
            _answers.Curves.WriteDerivatives(curve, abilities, _moves.AsSpan(2 * curve * _nodeCount, _nodeCount),
                _moves.AsSpan((2 * curve + 1) * _nodeCount, _nodeCount));
        }
    }

    private double FindAbility(int curve, double share, ReadOnlySpan<double> abilities)
    {
        var below = _below.AsSpan(curve * _nodeCount, _nodeCount);
        var target = share * below[^1];
        var found = below.BinarySearch(target);
        var after = Math.Clamp(found >= 0 ? found : ~found, 1, _nodeCount - 1);
        var width = below[after] - below[after - 1];
        return width > 0
            ? abilities[after - 1] + (abilities[after] - abilities[after - 1]) * Math.Clamp((target - below[after - 1]) / width, 0, 1)
            : abilities[after];
    }

    /// <summary>Gets the rows of the values of the fit that the answers of these people depend on.</summary>
    private int[] GetRows(AnsweredSet set)
    {
        var rows = new List<int>();
        foreach (var item in set.Items)
        {
            rows.Add(_layout.GetIntercept(item));
            if (!_layout.IsShared)
            {
                rows.Add(_layout.GetSlope(item));
            }
        }

        if (_layout.IsShared)
        {
            rows.Add(_layout.GetSlope(0));
        }

        if (_answers.Curves.GetFreePlace(set.Curve) is >= 0 and var place)
        {
            rows.Add(_layout.GetCurve(place));
            rows.Add(_layout.GetCurve(place) + 1);
        }

        return [.. rows];
    }

    private void Weigh(AnsweredSet set, ReadOnlySpan<bool> answers, Span<double> weights)
    {
        _shares.AsSpan(set.Curve * _nodeCount, _nodeCount).CopyTo(weights);
        for (var place = 0; place < answers.Length; place++)
        {
            PinnedPrimitives.Multiply(weights, (answers[place] ? _yes : _no).AsSpan(set.Items[place] * _nodeCount, _nodeCount), weights);
            if (place % AnswersPerScale == AnswersPerScale - 1 || place == answers.Length - 1)
            {
                PinnedPrimitives.Divide(weights, PinnedPrimitives.Sum((ReadOnlySpan<double>)weights), weights);
            }
        }
    }

    /// <summary>Fills the derivatives of all the draws.</summary>
    private void Differentiate(AnswerDraws draws)
    {
        // Under the weights of each draw, find the average of the chance of a yes to each item times each function of ability.
        var items = draws.Set.Items;
        var functions = draws.HasFunctions ? Functions : 2;
        var width = items.Length * functions;
        using var parts = new PooledBuffer<double>(_nodeCount * width);
        for (var place = 0; place < items.Length; place++)
        {
            for (var function = 0; function < functions; function++)
            {
                var values = _parts.AsSpan((items[place] * Functions + function) * _nodeCount, _nodeCount);
                for (var node = 0; node < values.Length; node++)
                {
                    parts.Values[node * width + place * functions + function] = values[node];
                }
            }
        }

        using var averages = new PooledBuffer<double>(draws.Count * width);
        Axiotypic.Numerics.LinearAlgebra.Matrix.Multiply(draws.AllWeights,
            new ReadOnlyTensorSpan<double>(parts.Values, [_nodeCount, width], []),
            new TensorSpan<double>(averages.Values, [draws.Count, width], []));
        for (var draw = 0; draw < draws.Count; draw++)
        {
            Differentiate(draws, draw, functions, averages.Values.Slice(draw * width, width));
        }
    }

    private void Differentiate(AnswerDraws draws, int draw, int functions, ReadOnlySpan<double> averages)
    {
        var set = draws.Set;
        var weights = draws.GetWeights(draw);
        var answers = draws.GetAnswers(draw);
        var target = draws.GetDerivatives(draw);
        Span<double> means = stackalloc double[Functions];
        for (var function = 0; function < functions; function++)
        {
            means[function] = PinnedPrimitives.Dot(weights, GetPower(function));
        }

        Span<double> parts = stackalloc double[Functions];
        var slope = 0.0;
        for (var place = 0; place < answers.Length; place++)
        {
            for (var function = 0; function < functions; function++)
            {
                parts[function] = (answers[place] ? means[function] : 0) - averages[place * functions + function];
            }

            if (draws.HasFunctions)
            {
                parts.CopyTo(draws.GetFunctions(draw)[(place * Functions)..]);
            }

            if (_layout.IsShared)
            {
                target[place] = parts[0];
                slope += parts[1];
            }
            else
            {
                target[2 * place] = parts[0];
                target[2 * place + 1] = parts[1];
            }
        }

        if (_layout.IsShared)
        {
            target[answers.Length] = slope;
        }

        if (_answers.Curves.GetFreePlace(set.Curve) >= 0)
        {
            target[^2] = PinnedPrimitives.Dot(weights, _moves.AsSpan(2 * set.Curve * _nodeCount, _nodeCount));
            target[^1] = PinnedPrimitives.Dot(weights, _moves.AsSpan((2 * set.Curve + 1) * _nodeCount, _nodeCount));
        }
    }

    /// <summary>Gets a seed from the names (the steps of the FNV-1a hash, by character).</summary>
    private static UInt128 GetSeed(IEnumerable<string> names)
    {
        const ulong Start = 14_695_981_039_346_656_037;
        const ulong Prime = 1_099_511_628_211;
        var hash = Start;
        foreach (var name in names)
        {
            foreach (var character in name)
            {
                hash = unchecked((hash ^ character) * Prime);
            }

            // No character has this value, so it separates the names.
            hash = unchecked((hash ^ 0x10000) * Prime);
        }

        return hash;
    }
}
