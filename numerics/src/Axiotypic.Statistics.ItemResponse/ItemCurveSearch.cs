// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Finds the curve that describes the answers to one item best, and leaves everything else as the fit has it.</summary>
/// <remarks>
/// <para>
/// The log odds of a yes are <c>intercept + slope · ability + square · ability²</c>. The model says that <c>square</c> is 0.
/// Each pass goes over the people who answered the item. It weighs the abilities of each person by their other answers, and
/// asks how likely this one answer then is.
/// </para>
/// <para>
/// The search takes Fisher's scoring steps. A step divides the derivatives by their variances and covariances, which come
/// from the expected square of each person's part over the two answers that they could have given.
/// </para>
/// <para>Each thread needs an object of its own.</para>
/// </remarks>
/// <param name="answers">The answers, weighed at the values of the fit.</param>
/// <param name="largestEnd">
/// Go over every node if an end of a person's range holds more than this share of the odds against their answer.
/// </param>
internal sealed class ItemCurveSearch(FittedAnswers answers, double largestEnd = 1e-10)
{
    /// <summary>The number of functions of ability in the log odds: 1, ability and ability².</summary>
    internal const int Functions = 3;

    /// <summary>
    /// A pivot below this share of the information about a value means that the answers say nothing more about it.
    /// </summary>
    internal const double Rounding = 1e-10;

    // Stop when a step would move the values by less than 1e-7 standard errors.
    private const double SmallestStep = 1e-14;

    // A few answers can fit a curve better without end as it gets steeper. Its distance from the curve of the model then
    // hardly changes any more.
    private const int MostSteps = 100;

    private const int MostHalvings = 20;

    private readonly int _nodeCount = answers.Likelihood.NodeCount;
    private readonly double[] _yesCounts = new double[answers.Likelihood.NodeCount];
    private readonly double[] _noCounts = new double[answers.Likelihood.NodeCount];
    private readonly double[] _modelChances = new double[answers.Likelihood.NodeCount];
    private readonly double[] _yesChances = new double[answers.Likelihood.NodeCount];
    private readonly double[] _noChances = new double[answers.Likelihood.NodeCount];
    private readonly double[] _all = new double[answers.Likelihood.NodeCount];
    private readonly Side _yes = new(answers.Likelihood.NodeCount);
    private readonly Side _no = new(answers.Likelihood.NodeCount);
    private int _item;
    private bool[] _needsEveryNode = [];

    /// <summary>Gets the chance of a yes at each node under the model.</summary>
    internal ReadOnlySpan<double> ModelChances => _modelChances;

    /// <summary>Gets the chance of a yes at each node on the curve of the last pass.</summary>
    internal ReadOnlySpan<double> YesChances => _yesChances;

    /// <summary>Gets the curve of the last pass.</summary>
    internal Curve Best { get; private set; }

    /// <summary>Gets the expected number of people at each node who said yes, after <see cref="CountPeople"/>.</summary>
    internal ReadOnlySpan<double> YesCounts => _yesCounts;

    /// <summary>Gets the expected number of people at each node who said no, after <see cref="CountPeople"/>.</summary>
    internal ReadOnlySpan<double> NoCounts => _noCounts;

    /// <summary>Starts with an item, on the curve that the model gives it.</summary>
    internal Pass Start(int item)
    {
        _item = item;
        _needsEveryNode = new bool[answers.Data.ItemStarts[item + 1] - answers.Data.ItemStarts[item]];
        var curve = new Curve(answers.Values.Intercepts[item], answers.Values.Slopes[item], 0);
        var abilities = answers.Likelihood.Abilities;
        for (var node = 0; node < _nodeCount; node++)
        {
            _modelChances[node] = 1 / (1 + Math.Exp(-curve.GetLogOdds(abilities[node])));
        }

        return Go(curve, isFirst: true);
    }

    /// <summary>Goes from the curve of the model to the best one.</summary>
    /// <returns>Whether the answers settle all three values.</returns>
    internal bool Improve(Pass best)
    {
        var change = new double[Functions];
        for (var step = 0; step < MostSteps; step++)
        {
            if (!TrySolve(best, change, out var size))
            {
                // Later on, the values have gone so far that all the chances are close to 0 or 1.
                return step > 0;
            }

            if (size <= SmallestStep)
            {
                return true;
            }

            var share = 1.0;
            var next = Go(best.Curve.Move(change, share));
            for (var halving = 0; halving < MostHalvings && IsWorse(next, best); halving++)
            {
                share /= 2;
                next = Go(best.Curve.Move(change, share));
            }

            if (IsWorse(next, best))
            {
                Go(best.Curve);
                return true;
            }

            best = next;
        }

        return true;

        // Close to the best curve, the likelihood changes by less than its rounding, and only the derivatives can guide the
        // search. Each person adds a rounded logarithm. The rounding of the sum also grows with its size, which can be close to 0.
        bool IsWorse(Pass next, Pass best) => !(next.LogLikelihood >=
            best.LogLikelihood - 1e-15 * _needsEveryNode.Length * (1 + Math.Abs(best.LogLikelihood)));
    }

    /// <summary>Counts the expected people at each node on the curve of the last pass.</summary>
    internal void CountPeople()
    {
        var (data, likelihood) = (answers.Data, answers.Likelihood);
        Array.Clear(_yesCounts);
        Array.Clear(_noCounts);
        var start = data.ItemStarts[_item];
        for (var i = start; i < data.ItemStarts[_item + 1]; i++)
        {
            var (person, answer) = (data.ItemPeople[i], data.ItemAnswers[i]);
            var counts = answer ? _yesCounts : _noCounts;
            if (_needsEveryNode[i - start])
            {
                likelihood.WriteWeightsWithout(person, _item, answer, _all);
                PinnedPrimitives.Multiply(_all, answer ? _yesChances : _noChances, _all);
                PinnedPrimitives.MultiplyAdd(_all, 1 / PinnedPrimitives.Sum(_all), counts, counts);
                continue;
            }

            var weights = likelihood.GetWeights(person);
            var from = likelihood.GetFirstNode(person);
            var ratios = (answer ? _yes : _no).Ratios.AsSpan(from, weights.Length);
            var room = _all.AsSpan(0, weights.Length);
            PinnedPrimitives.Multiply(weights, ratios, room);
            var some = counts.AsSpan(from, weights.Length);
            PinnedPrimitives.MultiplyAdd(room, 1 / PinnedPrimitives.Sum(room), some, some);
        }
    }

    /// <summary>Solves for a scoring step.</summary>
    /// <param name="pass">The derivatives and their variances.</param>
    /// <param name="change">Receives the change of each value.</param>
    /// <param name="size">The square of the size of the step in standard errors.</param>
    private static bool TrySolve(Pass pass, double[] change, out double size)
    {
        var left = (double[])pass.Information.Clone();
        pass.Derivatives.CopyTo(change, 0);
        for (var function = 0; function < Functions; function++)
        {
            if (!TryTakeOut(left, function, pass.Information[function * Functions + function], change))
            {
                size = double.NaN;
                return false;
            }
        }

        size = 0;
        for (var function = Functions - 1; function >= 0; function--)
        {
            size += change[function] * change[function] / left[function * Functions + function];
            for (var later = function + 1; later < Functions; later++)
            {
                change[function] -= left[function * Functions + later] * change[later];
            }

            change[function] /= left[function * Functions + function];
        }

        return true;
    }

    /// <summary>Takes what one function explains out of the information and the derivatives of those after it.</summary>
    /// <returns>Whether the answers say anything about that function.</returns>
    internal static bool TryTakeOut(double[] information, int function, double before, double[] derivatives)
    {
        var pivot = information[function * Functions + function];
        if (!(pivot > Rounding * before))
        {
            return false;
        }

        for (var row = function + 1; row < Functions; row++)
        {
            var factor = information[function * Functions + row] / pivot;
            derivatives[row] -= factor * derivatives[function];
            for (var column = function + 1; column < Functions; column++)
            {
                information[row * Functions + column] -= factor * information[function * Functions + column];
            }
        }

        return true;
    }

    private Pass Go(Curve curve, bool isFirst = false)
    {
        var (data, likelihood) = (answers.Data, answers.Likelihood);
        var abilities = likelihood.Abilities;
        for (var node = 0; node < _nodeCount; node++)
        {
            var logOdds = curve.GetLogOdds(abilities[node]);
            _yesChances[node] = 1 / (1 + Math.Exp(-logOdds));
            _noChances[node] = 1 / (1 + Math.Exp(logOdds));
            var modelLogOdds = answers.Values.Slopes[_item] * abilities[node] + answers.Values.Intercepts[_item];
            _yes.Set(node, abilities[node], (_yesChances[node], _noChances[node]), modelLogOdds);
            _no.Set(node, abilities[node], (_noChances[node], _yesChances[node]), -modelLogOdds);
        }

        Best = curve;
        var pass = new Pass(curve);
        var (information, derivatives) = (pass.Information, pass.Derivatives);
        var start = data.ItemStarts[_item];
        for (var i = start; i < data.ItemStarts[_item + 1]; i++)
        {
            var (person, answer) = (data.ItemPeople[i], data.ItemAnswers[i]);
            var sums = _needsEveryNode[i - start] ? AddEveryNode(person, answer) : AddNodes(person, answer);
            if (isFirst && !sums.IsComplete)
            {
                _needsEveryNode[i - start] = true;
                sums = AddEveryNode(person, answer);
            }

            // The derivatives of the log odds of the answer that the person gave.
            var side = answer ? 1 / sums.Given : -1 / sums.Given;
            var (part0, part1, part2) = (side * sums.Part0, side * sums.Part1, side * sums.Part2);
            pass.LogLikelihood += Math.Log(sums.Given);
            derivatives[0] += part0;
            derivatives[1] += part1;
            derivatives[2] += part2;

            // Everyone gives this answer at every node, up to rounding.
            if (sums.Other == 0)
            {
                continue;
            }

            var odds = sums.Other / sums.Given;
            if (isFirst && !JointInformation.IsShort(data, person))
            {
                pass.AddLong(part0, part1, part2, odds);
            }

            information[0] += part0 * part0 / odds;
            information[1] += part0 * part1 / odds;
            information[2] += part0 * part2 / odds;
            information[4] += part1 * part1 / odds;
            information[5] += part1 * part2 / odds;
            information[8] += part2 * part2 / odds;
        }

        information[3] = information[1];
        information[6] = information[2];
        information[7] = information[5];
        return pass;
    }

    /// <summary>Adds over the nodes that matter given all the answers of a person.</summary>
    private Sums AddNodes(int person, bool answer)
    {
        var side = answer ? _yes : _no;
        var weights = answers.Likelihood.GetWeights(person);
        var from = answers.Likelihood.GetFirstNode(person);
        var others = side.Others.AsSpan(from, weights.Length);
        var other = PinnedPrimitives.Dot(weights, others);
        var low = from > 0 ? weights[0] * others[0] : 0;
        var high = from + weights.Length < _nodeCount ? weights[^1] * others[^1] : 0;
        return new Sums(PinnedPrimitives.Dot(weights, side.Ratios.AsSpan(from, weights.Length)), other,
            PinnedPrimitives.Dot(weights, side.Parts[0].AsSpan(from, weights.Length)),
            PinnedPrimitives.Dot(weights, side.Parts[1].AsSpan(from, weights.Length)),
            PinnedPrimitives.Dot(weights, side.Parts[2].AsSpan(from, weights.Length)),
            Math.Max(low, high) <= largestEnd * other);
    }

    /// <summary>
    /// Adds over every node, with the weights that a person has without this answer. Some nodes that hardly matter given all
    /// the answers can matter given all but one.
    /// </summary>
    private Sums AddEveryNode(int person, bool answer)
    {
        answers.Likelihood.WriteWeightsWithout(person, _item, answer, _all);
        var (given, other) = answer ? (_yesChances, _noChances) : (_noChances, _yesChances);
        var abilities = answers.Likelihood.Abilities;
        var (sumOfGiven, sumOfOther, part0, part1, part2) = (0.0, 0.0, 0.0, 0.0, 0.0);
        for (var node = 0; node < _nodeCount; node++)
        {
            var part = _all[node] * given[node];
            sumOfGiven += part;
            sumOfOther += _all[node] * other[node];
            part *= other[node];
            part0 += part;
            part1 += part * abilities[node];
            part2 += part * abilities[node] * abilities[node];
        }

        return new Sums(sumOfGiven, sumOfOther, part0, part1, part2, true);
    }

    internal readonly record struct Curve(double Intercept, double Slope, double Square)
    {
        internal double GetLogOdds(double ability) => Intercept + ability * (Slope + ability * Square);

        /// <summary>Gets the slope of a curve of the model that needs nodes as close together as this curve does.</summary>
        /// <remarks>
        /// The chance of a yes has a pole at each complex ability where the log odds are an odd multiple of <c>πi</c>. The nearest
        /// one decides how well a sum over evenly spaced nodes follows an integral. In the model it is <c>π / slope</c> away from
        /// the real line. Here it is a root of a quadratic equation.
        /// </remarks>
        /// <param name="largestAbility">Leave out a pole above or below every ability up to this one.</param>
        internal double GetSteepness(double largestAbility)
        {
            var end = new Complex(Intercept, -Math.PI);
            var root = Complex.Sqrt(Slope * Slope - 4 * Square * end);

            // Add numbers of the same sign, so that a small square loses no digits.
            var sum = -(Slope + (Slope * root.Real < 0 ? -root : root)) / 2;
            return Math.Max(GetPart(sum / Square), GetPart(end / sum));

            double GetPart(Complex pole) => Math.Abs(pole.Real) <= largestAbility ? Math.PI / Math.Abs(pole.Imaginary) : 0;
        }

        internal Curve Move(double[] change, double share) =>
            new(Intercept + share * change[0], Slope + share * change[1], Square + share * change[2]);
    }

    /// <summary>What one pass over the people finds.</summary>
    internal sealed class Pass(Curve curve)
    {
        internal Curve Curve => curve;

        /// <summary>Gets or sets the logarithm of the likelihood of the answers to the item, up to a constant.</summary>
        internal double LogLikelihood { get; set; }

        internal double[] Derivatives { get; } = new double[Functions];

        /// <summary>Gets the variances and covariances of the derivatives, in rows.</summary>
        internal double[] Information { get; } = new double[Functions * Functions];

        /// <summary>
        /// Gets the part of <see cref="Information"/> that comes from people with more than
        /// <see cref="JointInformation.MostItems"/> answers. Only the first pass of an item fills it.
        /// </summary>
        internal double[] LongInformation { get; } = new double[Functions * Functions];

        internal void AddLong(double part0, double part1, double part2, double odds)
        {
            ReadOnlySpan<double> parts = [part0, part1, part2];
            for (var row = 0; row < Functions; row++)
            {
                for (var column = 0; column < Functions; column++)
                {
                    LongInformation[row * Functions + column] += parts[row] * parts[column] / odds;
                }
            }
        }
    }

    /// <summary>The sums over the abilities of a person, all up to the same factor.</summary>
    /// <param name="Given">The chance of the answer that the person gave.</param>
    /// <param name="Other">The chance of the other answer.</param>
    /// <param name="Part0">The product of the two chances at each node.</param>
    /// <param name="Part1">That product times ability.</param>
    /// <param name="Part2">That product times ability².</param>
    /// <param name="IsComplete">Whether the nodes left out hold too little to matter.</param>
    private readonly record struct Sums(double Given, double Other, double Part0, double Part1, double Part2, bool IsComplete);

    /// <summary>
    /// What a pass needs at each node for people who gave one of the two answers. The weights of these people include the chance
    /// of that answer under the model, so everything here is divided by it.
    /// </summary>
    private sealed class Side(int nodeCount)
    {
        /// <summary>The chance of the answer.</summary>
        internal double[] Ratios { get; } = new double[nodeCount];

        /// <summary>The chance of the other answer.</summary>
        internal double[] Others { get; } = new double[nodeCount];

        /// <summary>The product of the two chances, times each function of ability.</summary>
        internal double[][] Parts { get; } = [new double[nodeCount], new double[nodeCount], new double[nodeCount]];

        internal void Set(int node, double ability, (double Given, double Other) chances, double modelLogOdds)
        {
            var scale = 1 + Math.Exp(-modelLogOdds);
            Ratios[node] = chances.Given * scale;
            Others[node] = chances.Other * scale;
            Parts[0][node] = Ratios[node] * chances.Other;
            Parts[1][node] = Parts[0][node] * ability;
            Parts[2][node] = Parts[1][node] * ability;
        }
    }
}
