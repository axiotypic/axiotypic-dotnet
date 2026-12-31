// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Checks the shape of the curve of each item.</summary>
/// <remarks>
/// <para>
/// This is a score test. Add <c>s · ability²</c> to the log odds of a yes, where the model says that <c>s</c> is 0. The first
/// derivative of the log likelihood for <c>s</c> then shows whether another value would fit better, without fitting it. A
/// Rasch fit has one discrimination for all the items, so there the test adds <c>r · ability</c> too.
/// </para>
/// <para>
/// The usual ways to find the variance of that derivative gave too many or too few false alarms in a trial. The derivative
/// for a value of one item is also the derivative of the chance of the answers to that item, given all the other answers of
/// each person. So take the expected square of each person's part over the two answers that they could have given, with the
/// other answers fixed. With <c>o</c> as the odds against the answer that a person gave, and <c>e</c> as their part of the
/// derivative, that is <c>e² / o</c>.
/// </para>
/// <para>
/// The values of the item come from the same answers. A part of the derivative that they explain has no variance left, so take
/// it out. The values of the other items have little effect, and the test leaves them out.
/// </para>
/// </remarks>
internal static class ItemCurveCheck
{
    // The functions of ability in the log odds: 1, ability and ability².
    private const int Functions = 3;

    // Take this as nothing left, as a share of what was there before.
    private const double Rounding = 1e-10;

    // Add over every node if an end of a person's range holds more than this share of the odds.
    private const double LargestEnd = 1e-10;

    // Fewer expected people than this in a range of ability are the rounding of the sum over the range.
    private const double FewestPeople = 1e-6;

    internal static ItemChecks Run(ItemFit fit, FittedAnswers answers, int workers, CancellationToken cancellationToken)
    {
        var itemCount = answers.Data.ItemCount;
        var sums = new ItemSum[itemCount];
        var ranges = new AbilityRanges(answers);
        ReplicateLoop.Run(itemCount, workers, () => new Buffers(answers.Likelihood.NodeCount),
            (item, buffers) => sums[item] = AddUp(answers, ranges, item, buffers), finish: null, progress: null, cancellationToken);

        // The items share the derivative for the common discrimination, which the fit brought to 0.
        var shared = sums.Sum(sum => sum.Information[4]);
        var checks = new ItemCheck[itemCount];
        for (var item = 0; item < itemCount; item++)
        {
            var place = answers.Places[item];
            var fitted = fit.Items[place];
            var pValue = fit.Model == ItemModel.Rasch
                ? TestShared(sums[item], shared)
                : TestEach(sums[item]);
            checks[place] = new ItemCheck(fitted.Name, fitted.AnswerCount, sums[item].Gap, pValue, sums[item].Levels);
        }

        return new ItemChecks(ImmutableCollectionsMarshal.AsImmutableArray(checks));
    }

    private static double TestEach(ItemSum sum)
    {
        var before = sum.Information[8];
        return TakeOut(sum.Information, 1) && sum.Information[8] > Rounding * before
            ? new ChiSquaredDistribution(1).UpperProbability(sum.Second * sum.Second / sum.Information[8])
            : double.NaN;
    }

    private static double TestShared(ItemSum sum, double shared)
    {
        // The information about the two extra values, after the intercept and the shared discrimination.
        var (first, cross, second) = (sum.Information[4], sum.Information[5], sum.Information[8]);
        var (slope, both, square) = (first - first * first / shared, cross - first * cross / shared, second - cross * cross / shared);
        var determinant = slope * square - both * both;
        if (!(slope > Rounding * first && determinant > Rounding * slope * square))
        {
            return double.NaN;
        }

        var statistic = (sum.First * sum.First * square - 2 * sum.First * sum.Second * both + sum.Second * sum.Second * slope) /
            determinant;
        return new ChiSquaredDistribution(2).UpperProbability(statistic);
    }

    /// <summary>Takes what one function explains out of the information about those after it.</summary>
    /// <returns>Whether the answers say anything about that function.</returns>
    private static bool TakeOut(double[] information, int function)
    {
        var pivot = information[function * Functions + function];
        if (!(pivot > 0))
        {
            return false;
        }

        for (var row = function + 1; row < Functions; row++)
        {
            var factor = information[row * Functions + function] / pivot;
            for (var column = function + 1; column < Functions; column++)
            {
                information[row * Functions + column] -= factor * information[function * Functions + column];
            }
        }

        return true;
    }

    private static ItemSum AddUp(FittedAnswers answers, AbilityRanges ranges, int item, Buffers buffers)
    {
        var (data, likelihood) = (answers.Data, answers.Likelihood);
        buffers.Tabulate(answers.Values.Slopes[item], answers.Values.Intercepts[item], likelihood.Abilities);
        var information = new double[Functions * Functions];
        var (first, second) = (0.0, 0.0);
        for (var i = data.ItemStarts[item]; i < data.ItemStarts[item + 1]; i++)
        {
            var (person, answer) = (data.ItemPeople[i], data.ItemAnswers[i]);
            var weights = likelihood.GetWeights(person);
            var from = likelihood.GetFirstNode(person);
            var side = answer ? buffers.Yes : buffers.No;
            var part0 = TensorPrimitives.Dot(weights, side.Parts[0].AsSpan(from, weights.Length));
            var part1 = TensorPrimitives.Dot(weights, side.Parts[1].AsSpan(from, weights.Length));
            var part2 = TensorPrimitives.Dot(weights, side.Parts[2].AsSpan(from, weights.Length));
            var against = side.OddsAgainst.AsSpan(from, weights.Length);
            var odds = TensorPrimitives.Dot(weights, against);
            var low = from > 0 ? weights[0] * against[0] : 0;
            var high = from + weights.Length < likelihood.NodeCount ? weights[^1] * against[^1] : 0;
            if (!(Math.Max(low, high) <= LargestEnd * odds))
            {
                odds = likelihood.GetOddsAgainst(person, item, answer, buffers.Log);
            }

            if (answer)
            {
                first += part1;
                second += part2;
                var yes = buffers.YesCounts.AsSpan(from, weights.Length);
                TensorPrimitives.Add(yes, weights, yes);
            }
            else
            {
                first -= part1;
                second -= part2;
            }

            // Everyone gives this answer at every node, up to rounding.
            if (odds == 0)
            {
                continue;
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
        if (!TakeOut(information, 0))
        {
            Array.Fill(information, double.NaN);
        }

        var counts = likelihood.ExpectedCounts.AsSpan(item * likelihood.NodeCount, likelihood.NodeCount);
        return new ItemSum(first, second, information,
            GetGap(counts, buffers, data.ItemStarts[item + 1] - data.ItemStarts[item]), GetLevels(ranges, counts, buffers));
    }

    private static double GetGap(ReadOnlySpan<double> counts, Buffers buffers, int people)
    {
        var squares = 0.0;
        for (var node = 0; node < counts.Length; node++)
        {
            if (counts[node] > 0)
            {
                var distance = buffers.YesCounts[node] - counts[node] * buffers.YesChances[node];
                squares += distance * distance / counts[node];
            }
        }

        return Math.Sqrt(squares / people);
    }

    private static ImmutableArray<ItemCheckLevel> GetLevels(AbilityRanges ranges, ReadOnlySpan<double> counts, Buffers buffers)
    {
        TensorPrimitives.Multiply(counts, buffers.YesChances, buffers.Expected);
        var levels = ImmutableArray.CreateBuilder<ItemCheckLevel>(AbilityRanges.Count);
        for (var range = 0; range < AbilityRanges.Count; range++)
        {
            var (lower, upper) = AbilityRanges.GetBounds(range);
            var weights = ranges.GetWeights(range);
            var people = TensorPrimitives.Dot(weights, counts);
            var (yes, expected) = (double.NaN, double.NaN);
            if (people >= FewestPeople)
            {
                yes = Math.Clamp(TensorPrimitives.Dot(weights, buffers.YesCounts) / people, 0, 1);
                expected = Math.Clamp(TensorPrimitives.Dot(weights, buffers.Expected) / people, 0, 1);
            }

            levels.Add(new ItemCheckLevel(lower, upper, people >= FewestPeople ? people : 0, yes, expected));
        }

        return levels.MoveToImmutable();
    }

    /// <param name="First">The derivative for a discrimination of the item's own.</param>
    /// <param name="Second">The derivative for the square of ability.</param>
    /// <param name="Information">
    /// The variances and covariances of the derivatives, after the part that the intercept explains.
    /// </param>
    /// <param name="Gap">The typical distance between the observed and the expected shares.</param>
    /// <param name="Levels">The shares by range of ability.</param>
    private sealed record ItemSum(double First, double Second, double[] Information, double Gap,
        ImmutableArray<ItemCheckLevel> Levels);

    /// <summary>What the check needs at each node for one of the two answers.</summary>
    private sealed class Side(int nodeCount)
    {
        /// <summary>The chance of the other answer, times each function of ability.</summary>
        internal double[][] Parts { get; } = [new double[nodeCount], new double[nodeCount], new double[nodeCount]];

        internal double[] OddsAgainst { get; } = new double[nodeCount];

        internal void Set(int node, double ability, double logOddsAgainst)
        {
            var other = 1 / (1 + Math.Exp(-logOddsAgainst));
            Parts[0][node] = other;
            Parts[1][node] = other * ability;
            Parts[2][node] = other * ability * ability;
            OddsAgainst[node] = Math.Exp(logOddsAgainst);
        }
    }

    private sealed class Buffers(int nodeCount)
    {
        internal Side Yes { get; } = new(nodeCount);

        internal Side No { get; } = new(nodeCount);

        /// <summary>The chance of a yes at each node.</summary>
        internal double[] YesChances => No.Parts[0];

        /// <summary>The expected number of people at each node who said yes.</summary>
        internal double[] YesCounts { get; } = new double[nodeCount];

        /// <summary>The number that the model expects.</summary>
        internal double[] Expected { get; } = new double[nodeCount];

        internal double[] Log { get; } = new double[nodeCount];

        internal void Tabulate(double slope, double intercept, ReadOnlySpan<double> abilities)
        {
            Array.Clear(YesCounts);
            for (var node = 0; node < abilities.Length; node++)
            {
                var logOdds = slope * abilities[node] + intercept;
                Yes.Set(node, abilities[node], -logOdds);
                No.Set(node, abilities[node], logOdds);
            }
        }
    }
}
