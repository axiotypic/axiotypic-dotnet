// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>All outcomes for one pair of items. Supply each unordered pair at most once.</summary>
/// <param name="First">Zero-based position of the first item on the item axis.</param>
/// <param name="Second">Position of its opponent on the same axis.</param>
/// <param name="FirstWins">Number of times the first item won.</param>
/// <param name="SecondWins">Number of times the second item won.</param>
/// <param name="Ties">Number of draws. The binary model rejects a positive count.</param>
public readonly record struct PairedComparison(int First, int Second, int FirstWins, int SecondWins, int Ties = 0)
{
    /// <summary>Fits the log odds that the first item wins as its score minus its opponent's score.</summary>
    /// <param name="items">The axis of all items, including any that never competed. Declare at least two.</param>
    /// <param name="pairs">One or more pairs in observation order. The fit copies the data and omits pairs with no trials.</param>
    /// <param name="coding">By default the first item has score zero. Use <see cref="Coding.Treatment{T}"/> for another
    /// reference key or <see cref="Coding.Sum"/> to make the scores sum to zero.</param>
    /// <param name="cancellationToken">Cancels during preparation and fitting.</param>
    /// <returns>A grouped binomial fit or a regression failure. Disconnected groups give <see cref="RankDeficient"/>.
    /// On a connected graph, a missing directed path of wins gives <see cref="Separated"/> before iteration.</returns>
    /// <remarks>
    /// Fitted values are probabilities of first-item wins. Coefficients follow item order, skipping the reference.
    /// With sum coding the last score is minus the sum of the coefficients.
    /// See <see cref="SplitCategories.PairWinner"/> for the equivalent table model.
    /// </remarks>
    /// <exception cref="ArgumentException">Invalid or repeated pairs, negative counts, a pair total above
    /// <see cref="int.MaxValue"/>, invalid coding or a dense fit requiring more than 256 MiB of estimated workspace.</exception>
    /// <exception cref="NotSupportedException">A pair has ties.</exception>
    public static FitResult<BinomialFit> BradleyTerry(TableAxis items, ReadOnlySpan<PairedComparison> pairs,
        Coding? coding = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);
        cancellationToken.ThrowIfCancellationRequested();
        var reference = coding?.Reference is { } key ? items.IndexOfKey(key) : 0;
        if (reference < 0 || coding?.Kind == CodingKind.Indicators)
            throw new ArgumentException("Choose an item key as the reference or use sum coding.", nameof(coding));
        var scores = new TableCoding(items, coding?.Kind == CodingKind.Sum ? null : reference);
        var rows = ValidateAndCountPlayed(items, pairs, cancellationToken);
        var columns = items.LevelCount - 1;
        if (rows < columns)
            return new RankDeficient();
        if (TableWorkspace.Estimate(rows, rows, columns, 1) is null or > LogLinearOptions.DefaultMaxWorkspaceBytes)
            throw new ArgumentException("The paired fit needs more than 256 MiB of dense workspace.", nameof(pairs));

        // Empty pairs belong to the table, but need no design rows or response entries.
        if (rows < pairs.Length)
        {
            var played = new PairedComparison[rows];
            var row = 0;
            foreach (var pair in pairs)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (pair.FirstWins > 0 || pair.SecondWins > 0)
                    played[row++] = pair;
            }
            pairs = played;
        }

        var wins = new List<int>[items.LevelCount];
        var losses = new List<int>[items.LevelCount];
        var events = new int[pairs.Length];
        var trials = new int[pairs.Length];
        for (var i = 0; i < pairs.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var pair = pairs[i];
            events[i] = pair.FirstWins;
            trials[i] = pair.FirstWins + pair.SecondWins;
            if (pair.FirstWins > 0)
                Win(pair.First, pair.Second);
            if (pair.SecondWins > 0)
                Win(pair.Second, pair.First);
        }

        // With no comparisons across a cut, the relative scores are unidentified. With wins only one way
        // across it, raising the winning group's scores always improves the likelihood (Ford's condition).
        // See Hunter (2004), assumption 1, https://doi.org/10.1214/aos/1079120141.
        if (!ReachesAll(wins, losses, cancellationToken))
            return new RankDeficient();
        if (!ReachesAll(wins, null, cancellationToken) || !ReachesAll(losses, null, cancellationToken))
            return new Separated(0);

        var builder = new DesignMatrixBuilder();
        for (var column = 0; column < columns; column++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var item = scores.LevelIndex(column);
            var differences = new double[pairs.Length];
            for (var i = 0; i < pairs.Length; i++)
                differences[i] = scores.Value(pairs[i].First, item) - scores.Value(pairs[i].Second, item);
            builder.PreparedContinuous(FormattableString.Invariant($"item[{item}]"), differences);
        }
        return BinaryComparison.FitRows(builder.Build(), events, trials, cancellationToken);

        void Win(int winner, int loser)
        {
            (wins[winner] ??= []).Add(loser);
            (losses[loser] ??= []).Add(winner);
        }
    }

    // All ordered pairs have paths if every item can reach item zero and item zero can reach every item.
    private static bool ReachesAll(List<int>[] edges, List<int>[]? reverse, CancellationToken token)
    {
        var seen = new bool[edges.Length];
        var pending = new Stack<int>();
        seen[0] = true;
        pending.Push(0);
        while (pending.TryPop(out var item))
        {
            token.ThrowIfCancellationRequested();
            Visit(edges[item]);
            Visit(reverse?[item]);
        }
        return !seen.AsSpan().Contains(false);

        void Visit(List<int>? neighbors)
        {
            if (neighbors is null)
                return;
            foreach (var next in neighbors)
            {
                if (!seen[next])
                {
                    seen[next] = true;
                    pending.Push(next);
                }
            }
        }
    }

    internal static int ValidateAndCountPlayed(TableAxis items, ReadOnlySpan<PairedComparison> pairs, CancellationToken token)
    {
        if (items.LevelCount < 2)
            throw new ArgumentException("Supply at least two items.", nameof(items));
        if (pairs.IsEmpty)
            throw new ArgumentException("Supply at least one pair.", nameof(pairs));

        var seen = new HashSet<(int, int)>();
        var played = 0;
        for (var i = 0; i < pairs.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var (first, second, firstWins, secondWins, ties) = pairs[i];
            if ((uint)first >= (uint)items.LevelCount || (uint)second >= (uint)items.LevelCount || first == second)
                throw new ArgumentException($"Pair {i} must name two different item positions.", nameof(pairs));
            if (!seen.Add(first < second ? (first, second) : (second, first)))
                throw new ArgumentException($"Pair {i} repeats an earlier pair.", nameof(pairs));
            if (firstWins < 0 || secondWins < 0 || ties < 0 || firstWins > int.MaxValue - secondWins)
                throw new ArgumentException($"Pair {i} needs nonnegative counts with a total that fits Int32.", nameof(pairs));
            if (ties > 0)
                throw new NotSupportedException($"Pair {i} has ties. The binary model accepts only wins and losses.");
            if (firstWins > 0 || secondWins > 0)
                played++;
        }
        return played;
    }
}
