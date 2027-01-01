// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Checks whether the answers to each pair of items are more alike than ability explains.</summary>
/// <remarks>
/// <para>
/// This is a score test. Let the log odds ratio of two answers be <c>s</c> at every ability, where the model says that it is 0.
/// The first derivative of the log likelihood for <c>s</c> then shows whether another value would fit better, without fitting it.
/// </para>
/// <para>
/// That derivative is also the derivative of the chance of the two answers, given all the other answers of each person. So take
/// the expected square of each person's part over the four combinations of answers, with the other answers fixed. The values of the
/// two items come from the same answers, so take out the part that they explain. In a short test the other values matter too, and
/// <see cref="PairShares"/> finds their part.
/// </para>
/// </remarks>
internal static class ItemPairTest
{
    // With fewer people expected in one of the four combinations, the p-values were not reliable in a trial.
    private const double FewestPeople = 2;

    // Where one item repeated another in simulations, the average size from the sums was up to 20% too low with less than this
    // share of the evidence left, and within 10% of the truth with more. The search then finds the size.
    private const double SmallestShareForSums = 0.75;

    // The search keeps the values of the other items. If they take up more than the rest of this share, they hide a part of the
    // likeness from it too.
    private const double SmallestShareForSearch = 0.85;

    // Beyond JointInformation.MostItems answers, nothing finds what the other values take up. In a trial with 60 items it was at
    // most 2% if the other answers gave at least this much information about ability, where the spread of ability gives 1.
    private const double LeastInformation = 5;

    internal static ItemPairChecks Run(ItemFit fit, FittedAnswers answers, int workers, CancellationToken cancellationToken)
    {
        var isShared = fit.Model == ItemModel.Rasch;
        var sums = PairSums.Create(answers, workers, cancellationToken);
        var shares = JointInformation.CreatePairShares(answers, isShared, workers, cancellationToken);
        var items = answers.Data.ItemCount;
        var information = Enumerable.Range(0, items).Select(item => GetInformation(answers, sums, item)).ToArray();
        var leastOfLong = FindLeastOfLong(answers.Data, information);
        var checks = new ItemPairCheck[ItemPairChecks.CountPairs(items)];
        ReplicateLoop.Run(items, workers, () => new ItemPairSearch(answers, isShared), (first, search) =>
        {
            var left = shares?.Find(first, (row, second) => sums.GetLong(row, first, second),
                second => CanTell(sums, first, second));
            for (var second = first + 1; second < items; second++)
            {
                // A search can take a second if a million people answered.
                cancellationToken.ThrowIfCancellationRequested();
                var (one, other) = (answers.Places[first], answers.Places[second]);
                var (lower, upper) = (Math.Min(one, other), Math.Max(one, other));
                var share = leastOfLong - information[first] - information[second] < LeastInformation && sums.HasLong(first, second)
                    ? double.NaN
                    : left?[second - first - 1] ?? 1;
                var (size, pValue) = Test(sums, first, second, isShared, share, search);
                checks[ItemPairChecks.GetPlace(lower, upper, items)] = new ItemPairCheck(fit.Items[lower].Name, fit.Items[upper].Name,
                    (int)sums.Get(PairKernel.People, first, second), size, pValue);
            }
        }, finish: null, progress: null, cancellationToken);
        return new ItemPairChecks(ImmutableCollectionsMarshal.AsImmutableArray(checks), [.. fit.Items.Select(item => item.Name)]);
    }

    /// <summary>Gets the average information about ability from an answer to an item.</summary>
    private static double GetInformation(FittedAnswers answers, PairSums sums, int item)
    {
        var (slope, count) = (answers.Values.Slopes[item], answers.Data.ItemStarts[item + 1] - answers.Data.ItemStarts[item]);
        return slope * slope * sums.Own[item * PairTable.OwnRows] / count;
    }

    /// <summary>Finds the least information about ability from all the answers of a person with many answers.</summary>
    private static double FindLeastOfLong(FitData data, double[] information)
    {
        var least = double.PositiveInfinity;
        for (var person = 0; person < data.PersonCount; person++)
        {
            if (JointInformation.IsShort(data, person))
            {
                continue;
            }

            var sum = 0.0;
            foreach (var item in data.PersonItems.AsSpan(data.PersonStarts[person]..data.PersonStarts[person + 1]))
            {
                sum += information[item];
            }

            least = Math.Min(least, sum);
        }

        return least;
    }

    private static (double Size, double PValue) Test(PairSums sums, int first, int second, bool isShared, double share,
        ItemPairSearch search)
    {
        if (!CanTell(sums, first, second))
        {
            return (double.NaN, double.NaN);
        }

        var square = sums.Get(0, first, second);
        var variance = share * GetVariance(sums, first, second, isShared);
        var score = sums.Get(PairKernel.Score, first, second);
        var pValue = variance > 0 ? new ChiSquaredDistribution(1).UpperProbability(score * score / variance) : double.NaN;
        var size = variance >= SmallestShareForSums * square
            ? sums.Get(PairKernel.Excess, first, second) /
                Math.Sqrt(sums.Get(PairKernel.FirstSpread, first, second) * sums.Get(PairKernel.SecondSpread, first, second))
            : share >= SmallestShareForSearch && variance > 0 ? search.FindCorrelation(first, second) : double.NaN;

        // With few people, chance can take the estimate past the largest correlation.
        return (Math.Clamp(size, -1, 1), pValue);
    }

    /// <summary>Whether enough people answered both items, and answered them in different ways.</summary>
    private static bool CanTell(PairSums sums, int first, int second)
    {
        for (var cell = 0; cell < 4; cell++)
        {
            if (sums.Get(PairKernel.Cells + cell, first, second) < FewestPeople)
            {
                return false;
            }
        }

        // If everyone with both items gave the same answer to one of them, they cannot show whether the answers go together. This
        // happens if that answer decided who got the other item.
        return !IsConstant(PairKernel.FirstYes) && !IsConstant(PairKernel.SecondYes);

        bool IsConstant(int row) =>
            sums.Get(row, first, second) is var yes && (yes == 0 || yes == sums.Get(PairKernel.People, first, second));
    }

    /// <summary>Gets the variance of the derivative after the part that the values of the two items explain.</summary>
    private static double GetVariance(PairSums sums, int first, int second, bool isShared)
    {
        const int Size = 5;
        Span<double> matrix = stackalloc double[Size * Size];
        var row = 0;
        for (var i = 0; i < Size; i++)
        {
            for (var j = i; j < Size; j++)
            {
                matrix[i * Size + j] = matrix[j * Size + i] = sums.Get(row++, first, second);
            }
        }

        // The people who answered only one of the items also say something about its values.
        AddOwn(matrix, 1, first, PairKernel.FirstOwn);
        AddOwn(matrix, 3, second, PairKernel.SecondOwn);
        if (!isShared)
        {
            return PairShares.TakeOutOthers(matrix, Size);
        }

        // A Rasch fit has no slopes of its own for an item.
        return PairShares.TakeOutOthers(
        [
            matrix[0], matrix[1], matrix[3],
            matrix[1], matrix[Size + 1], matrix[Size + 3],
            matrix[3], matrix[Size + 3], matrix[3 * Size + 3],
        ], 3);

        void AddOwn(Span<double> values, int at, int item, int own)
        {
            var intercept = Get(0);
            var both = Get(1);
            values[at * Size + at] += intercept;
            values[at * Size + at + 1] += both;
            values[(at + 1) * Size + at] += both;
            values[(at + 1) * Size + at + 1] += Get(2);

            double Get(int which) => sums.Own[item * PairTable.OwnRows + which] - sums.Get(own + which, first, second);
        }
    }
}
