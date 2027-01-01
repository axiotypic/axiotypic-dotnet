// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>What the pairs of items need from one person.</summary>
/// <remarks>
/// <para>
/// A pair needs the weights of the abilities of a person given all their other answers. That is the weight given every answer,
/// divided by the chances of the two answers. Give each answer the square root of the weight over its own chance. The product for
/// two answers is then the weight without both.
/// </para>
/// <para>
/// For each answer and node, the table has that value times the chance of a yes, that of a no, the product of the two chances, and
/// the product times ability. The values of as many answers as a vector holds are next to each other.
/// </para>
/// </remarks>
internal sealed class PairTable(FittedAnswers answers)
{
    internal const int Rows = 4;

    /// <summary>The information about an item on its own: for the intercept, for both of its values, and for the slope.</summary>
    internal const int OwnRows = 3;

    private readonly double[] _logs = new double[answers.Likelihood.NodeCount];
    private readonly double[] _lowest = new double[answers.Likelihood.NodeCount];
    private readonly double[] _second = new double[answers.Likelihood.NodeCount];

    // For one answer, its value times the chance of that answer, times the chance of the other answer, and times both.
    private readonly double[] _agreed = new double[answers.Likelihood.NodeCount];
    private readonly double[] _other = new double[answers.Likelihood.NodeCount];
    private readonly double[] _both = new double[answers.Likelihood.NodeCount];
    private double[] _values = [];
    private double[] _isYes = [];
    private double[] _own = [];

    internal int Person { get; private set; }

    /// <summary>The number of answers.</summary>
    internal int Count { get; private set; }

    internal int NodeCount { get; private set; }

    internal bool IsShort { get; private set; }

    /// <summary>The number of vectors that hold a value for each answer.</summary>
    internal int PanelCount => (Count + Vector<double>.Count - 1) / Vector<double>.Count;

    /// <summary>The number of values of the answers in one vector.</summary>
    private int PanelLength => NodeCount * Rows * Vector<double>.Count;

    /// <summary>Gets the values of the answers in one vector: a vector for each row of each node.</summary>
    internal ReadOnlySpan<double> GetPanel(int panel) => _values.AsSpan(panel * PanelLength, PanelLength);

    /// <summary>Gets 1 for each yes and 0 for each no.</summary>
    internal Vector<double> GetPanelAnswers(int panel) => new(_isYes.AsSpan(panel * Vector<double>.Count));

    internal bool GetIsYes(int place) => _isYes[place] == 1;

    /// <summary>Gets one row of the information of each answer about its item, given all the other answers.</summary>
    internal ReadOnlySpan<double> GetOwn(int row) => _own.AsSpan(row * Count, Count);

    internal void Fill(int person)
    {
        var (data, likelihood) = (answers.Data, answers.Likelihood);
        var start = data.PersonStarts[person];
        Person = person;
        Count = data.PersonStarts[person + 1] - start;
        IsShort = JointInformation.IsShort(data, person);
        var (from, to) = likelihood.WriteLogsWithoutPairs(person, _logs, _lowest, _second);
        NodeCount = to - from;
        Grow(ref _values, PanelCount * PanelLength);
        Grow(ref _isYes, PanelCount * Vector<double>.Count);
        Grow(ref _own, OwnRows * Count);

        // The last vector can have places without an answer.
        _values.AsSpan((PanelCount - 1) * PanelLength, PanelLength).Clear();
        _isYes.AsSpan((PanelCount - 1) * Vector<double>.Count, Vector<double>.Count).Clear();

        var halves = _logs.AsSpan(from, NodeCount);
        PinnedPrimitives.Multiply(halves, 0.5, halves);
        PinnedPrimitives.Exp(halves, _agreed.AsSpan(0, NodeCount));
        for (var place = 0; place < Count; place++)
        {
            FillAnswer(place, data.PersonItems[start + place], data.PersonAnswers[start + place], halves,
                likelihood.Abilities.Slice(from, NodeCount), from);
        }
    }

    private void FillAnswer(int place, int item, bool isYes, ReadOnlySpan<double> halves, ReadOnlySpan<double> abilities, int from)
    {
        var likelihood = answers.Likelihood;
        var given = likelihood.GetLogChances(item, isYes).Slice(from, NodeCount);
        var against = likelihood.GetLogChances(item, !isYes).Slice(from, NodeCount);
        var agreed = _agreed.AsSpan(0, NodeCount);
        var other = _other.AsSpan(0, NodeCount);
        var both = _both.AsSpan(0, NodeCount);
        PinnedPrimitives.Add(halves, against, both);
        PinnedPrimitives.Subtract(both, given, other);
        PinnedPrimitives.Exp(both, both);
        PinnedPrimitives.Exp(other, other);

        var at = place / Vector<double>.Count * PanelLength + place % Vector<double>.Count;
        var (sameSum, otherSum, first, second) = (0.0, 0.0, 0.0, 0.0);
        for (var node = 0; node < NodeCount; node++)
        {
            var (yes, no) = isYes ? (agreed[node], other[node]) : (other[node], agreed[node]);
            var product = both[node] * abilities[node];
            _values[at] = yes;
            _values[at + Vector<double>.Count] = no;
            _values[at + 2 * Vector<double>.Count] = both[node];
            _values[at + 3 * Vector<double>.Count] = product;
            at += Rows * Vector<double>.Count;

            sameSum += agreed[node] * agreed[node];
            otherSum += agreed[node] * other[node];
            first += agreed[node] * both[node];
            second += agreed[node] * product;
        }

        // The sums have the weight without this answer times the two chances, so their product takes the scale out.
        var spread = sameSum * otherSum;
        _isYes[place] = isYes ? 1 : 0;
        _own[place] = first * first / spread;
        _own[Count + place] = first * second / spread;
        _own[2 * Count + place] = second * second / spread;
    }

    private static void Grow(ref double[] values, int length)
    {
        if (values.Length < length)
        {
            values = new double[length];
        }
    }
}
