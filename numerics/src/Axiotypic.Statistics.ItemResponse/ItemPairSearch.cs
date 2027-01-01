// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>
/// Finds the curves of two items, and the likeness of their answers, that describe the answers best. Everything else stays as
/// the fit has it.
/// </summary>
/// <remarks>
/// <para>
/// The curves of two items that are alike get too steep in a two-parameter fit, because a steep curve also makes answers go
/// together. In a short test that hides much of the likeness. This search lets the curves and the likeness move together. It
/// costs far more than the sums behind the p-value, so only the pairs that need it get it.
/// </para>
/// <para>
/// The likeness is the logarithm of the odds ratio of the two answers, which is the same at every ability. For given chances
/// <c>a</c> and <c>b</c> of a yes, the chance <c>p</c> of two yes answers then solves
/// <c>p · (1 − a − b + p) = ratio · (a − p) · (b − p)</c> (<see href="https://doi.org/10.1080/01621459.1965.10480807">Plackett,
/// 1965</see>). The search takes Fisher's scoring steps.
/// </para>
/// <para>Each thread needs an object of its own.</para>
/// </remarks>
/// <param name="answers">The answers, weighed at the values of the fit.</param>
/// <param name="isShared">Whether the items share a slope, which then does not move.</param>
internal sealed class ItemPairSearch(FittedAnswers answers, bool isShared)
{
    private const int Values = 5;

    // Stop when a step would move the values by less than 1e-7 standard errors.
    private const double SmallestStep = 1e-14;

    // If one item always repeats the other, the odds ratio grows without end. The correlation then hardly changes any more.
    private const int MostSteps = 100;
    private const int MostHalvings = 20;

    private readonly int _nodeCount = answers.Likelihood.NodeCount;
    private readonly int[] _moving = isShared ? [0, 1, 3] : [0, 1, 2, 3, 4];

    // For each person with an answer to either item, the weights of the abilities without the answers to both.
    private readonly List<Person> _people = [];
    private double[] _weights = [];

    // The chances of two yes answers, of a yes to only the first or only the second item, and of two no answers.
    private readonly double[][] _cells = MakeRows(4, answers.Likelihood.NodeCount);

    // How the chance of two yes answers moves with each value.
    private readonly double[][] _both = MakeRows(Values, answers.Likelihood.NodeCount);

    // For each item, the chance of a yes and of a no, and how the first moves with the intercept and the slope.
    private readonly double[][] _sides = MakeRows(8, answers.Likelihood.NodeCount);

    /// <summary>Finds the correlation of the two answers at equal ability on the best curves.</summary>
    /// <returns>The correlation, or NaN if the answers do not settle it.</returns>
    internal double FindCorrelation(int first, int second)
    {
        ReadPeople(first, second);
        var best = Go(
        [
            0, answers.Values.Intercepts[first], answers.Values.Slopes[first],
            answers.Values.Intercepts[second], answers.Values.Slopes[second],
        ]);
        for (var step = 0; step < MostSteps; step++)
        {
            if (!TrySolve(best, out var change))
            {
                if (step == 0)
                {
                    return double.NaN;
                }

                break;
            }

            if (PinnedPrimitives.Dot<double>(change, best.Derivatives) <= SmallestStep)
            {
                break;
            }

            var share = 1.0;
            var next = Go(Move(best.At, change, share));
            for (var halving = 0; halving < MostHalvings && IsWorse(next, best); halving++)
            {
                share /= 2;
                next = Go(Move(best.At, change, share));
            }

            if (IsWorse(next, best))
            {
                break;
            }

            best = next;
        }

        return answers.Likelihood.IsTooCoarseFor(Math.Max(Math.Abs(best.At[2]), Math.Abs(best.At[4]))) ? double.NaN : Measure(best.At);

        // Close to the best values, the likelihood changes by less than its rounding, and only the derivatives can guide the
        // search.
        bool IsWorse(Pass next, Pass best) => !(next.LogLikelihood >=
            best.LogLikelihood - 1e-15 * _people.Count * (1 + Math.Abs(best.LogLikelihood)));
    }

    private static double[][] MakeRows(int count, int length) => [.. Enumerable.Range(0, count).Select(_ => new double[length])];

    private void ReadPeople(int first, int second)
    {
        var data = answers.Data;
        _people.Clear();
        var (one, other) = (data.ItemStarts[first], data.ItemStarts[second]);
        while (one < data.ItemStarts[first + 1] || other < data.ItemStarts[second + 1])
        {
            var firstPerson = one < data.ItemStarts[first + 1] ? data.ItemPeople[one] : int.MaxValue;
            var secondPerson = other < data.ItemStarts[second + 1] ? data.ItemPeople[other] : int.MaxValue;
            var person = Math.Min(firstPerson, secondPerson);
            _people.Add(new Person(person, firstPerson == person ? data.ItemAnswers[one++] : null,
                secondPerson == person ? data.ItemAnswers[other++] : null));
        }

        var length = checked(_people.Count * _nodeCount);
        if (_weights.Length < length)
        {
            _weights = new double[length];
        }

        for (var i = 0; i < _people.Count; i++)
        {
            answers.Likelihood.WriteWeightsWithout(_people[i].Row, first, second, _weights.AsSpan(i * _nodeCount, _nodeCount));
        }
    }

    private double[] Move(double[] from, double[] change, double share)
    {
        var to = (double[])from.Clone();
        for (var i = 0; i < _moving.Length; i++)
        {
            to[_moving[i]] += share * change[i];
        }

        return to;
    }

    private Pass Go(double[] at)
    {
        Tabulate(at);
        var logLikelihood = 0.0;
        var derivatives = new double[Values];
        var information = new double[Values * Values];
        Span<double> chances = stackalloc double[4];
        Span<double> moves = stackalloc double[4 * Values];
        for (var i = 0; i < _people.Count; i++)
        {
            var person = _people[i];
            var weights = _weights.AsSpan(i * _nodeCount, _nodeCount);
            var cells = 4;
            var given = 0;
            if (person is { First: { } first, Second: { } second })
            {
                WriteBoth(weights, chances, moves);
                given = first ? second ? 0 : 1 : second ? 2 : 3;
            }
            else
            {
                cells = 2;
                WriteOne(weights, person.First is null ? 1 : 0, chances, moves);
                given = person.First ?? person.Second!.Value ? 0 : 1;
            }

            logLikelihood += Math.Log(chances[given]);
            for (var cell = 0; cell < cells; cell++)
            {
                // A chance of 0 has moves of 0.
                if (!(chances[cell] > 0))
                {
                    continue;
                }

                var part = moves.Slice(cell * Values, Values);
                for (var value = 0; value < Values; value++)
                {
                    var share = part[value] / chances[cell];
                    derivatives[value] += cell == given ? share : 0;
                    for (var other = 0; other < Values; other++)
                    {
                        information[value * Values + other] += share * part[other];
                    }
                }
            }
        }

        return new Pass(at, logLikelihood, [.. _moving.Select(value => derivatives[value])],
            [.. from row in _moving from column in _moving select information[row * Values + column]]);
    }

    /// <summary>Works out the chances of the four combinations for one person, and how they move.</summary>
    private void WriteBoth(ReadOnlySpan<double> weights, Span<double> chances, Span<double> moves)
    {
        for (var cell = 0; cell < 4; cell++)
        {
            chances[cell] = PinnedPrimitives.Dot<double>(weights, _cells[cell]);
        }

        for (var value = 0; value < Values; value++)
        {
            var both = PinnedPrimitives.Dot<double>(weights, _both[value]);
            var first = value is 1 or 2 ? PinnedPrimitives.Dot<double>(weights, _sides[1 + value]) : 0;
            var second = value is 3 or 4 ? PinnedPrimitives.Dot<double>(weights, _sides[3 + value]) : 0;
            moves[value] = both;
            moves[Values + value] = first - both;
            moves[2 * Values + value] = second - both;
            moves[3 * Values + value] = both - first - second;
        }
    }

    /// <summary>Works out the two chances for a person who answered one of the items, and how they move.</summary>
    private void WriteOne(ReadOnlySpan<double> weights, int side, Span<double> chances, Span<double> moves)
    {
        moves[..(2 * Values)].Clear();
        for (var row = 0; row < 2; row++)
        {
            chances[row] = PinnedPrimitives.Dot<double>(weights, _sides[4 * side + row]);
            var value = 1 + 2 * side + row;
            moves[value] = PinnedPrimitives.Dot<double>(weights, _sides[4 * side + 2 + row]);
            moves[Values + value] = -moves[value];
        }
    }

    private void Tabulate(double[] at)
    {
        var abilities = answers.Likelihood.Abilities;
        for (var node = 0; node < _nodeCount; node++)
        {
            var (yes, no) = GetChances(at[1] + at[2] * abilities[node]);
            var (otherYes, otherNo) = GetChances(at[3] + at[4] * abilities[node]);
            var (both, onlyFirst) = (Join(yes, otherYes, at[0]), Join(yes, otherNo, -at[0]));
            var (onlySecond, neither) = (Join(no, otherYes, -at[0]), Join(no, otherNo, at[0]));
            (_cells[0][node], _cells[1][node], _cells[2][node], _cells[3][node]) = (both, onlyFirst, onlySecond, neither);
            WriteSide(0, node, yes, no, abilities[node]);
            WriteSide(4, node, otherYes, otherNo, abilities[node]);

            // Differentiate the logarithm of the equation in the remarks. The smallest chance scales the inverses.
            var smallest = Math.Min(Math.Min(both, onlyFirst), Math.Min(onlySecond, neither));
            if (!(smallest > 0))
            {
                for (var value = 0; value < Values; value++)
                {
                    _both[value][node] = 0;
                }

                continue;
            }

            var sum = smallest / both + smallest / onlyFirst + smallest / onlySecond + smallest / neither;
            var first = (smallest / neither + smallest / onlyFirst) / sum;
            var second = (smallest / neither + smallest / onlySecond) / sum;
            _both[0][node] = smallest / sum;
            _both[1][node] = first * _sides[2][node];
            _both[2][node] = first * _sides[3][node];
            _both[3][node] = second * _sides[6][node];
            _both[4][node] = second * _sides[7][node];
        }

        static (double Yes, double No) GetChances(double logOdds) => (1 / (1 + Math.Exp(-logOdds)), 1 / (1 + Math.Exp(logOdds)));
    }

    private void WriteSide(int from, int node, double yes, double no, double ability)
    {
        _sides[from][node] = yes;
        _sides[from + 1][node] = no;
        _sides[from + 2][node] = yes * no;
        _sides[from + 3][node] = yes * no * ability;
    }

    /// <summary>Gets the chance of two events from the chance of each and the logarithm of their odds ratio.</summary>
    /// <remarks>
    /// This root of the quadratic equation, and the square inside it, each have two forms. Use the one that does not subtract two
    /// numbers that are nearly equal.
    /// </remarks>
    internal static double Join(double one, double other, double logRatio)
    {
        // The sum of the excess and 1 loses a small ratio, so keep the ratio.
        var ratio = Math.Exp(logRatio);
        var excess = ratio - 1;
        var middle = 1 + (one + other) * excess;
        var square = excess > 0
            ? 1 + 2 * excess * (one + other - 2 * one * other) + (one - other) * (one - other) * excess * excess
            : middle * middle - 4 * ratio * excess * one * other;
        var root = Math.Sqrt(square);
        return middle < 0 ? (middle - root) / (2 * excess) : 2 * ratio * one * other / (middle + root);
    }

    /// <summary>Gets the correlation from the average covariance and variances of the people who answered both items.</summary>
    private double Measure(double[] at)
    {
        Tabulate(at);
        var people = new double[_nodeCount];
        for (var i = 0; i < _people.Count; i++)
        {
            if (_people[i] is { First: not null, Second: not null })
            {
                PinnedPrimitives.Add(people, _weights.AsSpan(i * _nodeCount, _nodeCount), people);
            }
        }

        var (covariance, first, second) = (0.0, 0.0, 0.0);
        for (var node = 0; node < _nodeCount; node++)
        {
            covariance += people[node] * (_cells[0][node] * _cells[3][node] - _cells[1][node] * _cells[2][node]);
            first += people[node] * _sides[2][node];
            second += people[node] * _sides[6][node];
        }

        return covariance / Math.Sqrt(first * second);
    }

    private bool TrySolve(Pass pass, out double[] change)
    {
        change = [];
        var size = _moving.Length;
        if (!CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(pass.Information, [size, size], []), Triangle.Lower,
            out var factor))
        {
            return false;
        }

        change = factor.Solve(pass.Derivatives);
        return change.All(double.IsFinite);
    }

    private readonly record struct Person(int Row, bool? First, bool? Second);

    /// <param name="At">The logarithm of the odds ratio, and then the intercept and the slope of each item.</param>
    /// <param name="LogLikelihood">The logarithm of the chance of the answers to both items, given all the others.</param>
    /// <param name="Derivatives">Its derivatives for the values that move.</param>
    /// <param name="Information">Their variances and covariances.</param>
    private sealed record Pass(double[] At, double LogLikelihood, double[] Derivatives, double[] Information);
}
