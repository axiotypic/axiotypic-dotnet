// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Orders tables with the same margins by their Pearson statistic or their deviance.</summary>
/// <remarks>
/// The fitted counts mᵢ of a decomposable model are products and quotients of margins, so they are fractions and every table
/// has the same ones. The Pearson statistic is then a constant plus ∑ nᵢ²/mᵢ. In the deviance, the part with the logs of the
/// fitted counts depends only on the margins, so its order is that of ∑ nᵢ ln nᵢ. Doubles settle most comparisons, and whole
/// numbers settle the rest. So the order of two tables is never in doubt.
/// </remarks>
internal sealed class TableStatistic
{
    private readonly bool _isPearson;
    private readonly TableSearch _search;
    private readonly CancellationToken _cancellationToken;
    private readonly long[] _observed;

    // The fitted counts as fractions in lowest terms, and rounded.
    private readonly BigInteger[] _numerators;
    private readonly BigInteger[] _denominators;
    private readonly double[] _fitted;

    // 1/mᵢ times the least common multiple of the numerators, or zero if mᵢ is. Null until a comparison needs them.
    private BigInteger[]? _scaledInverse;

    private TableStatistic(LogLinearSpec spec, ModelGraph graph, bool isPearson, TableSearch search,
        CancellationToken cancellationToken)
    {
        var table = spec.Table;
        var cells = spec.Sample.ActiveCells.ToArray();
        _isPearson = isPearson;
        _search = search;
        _cancellationToken = cancellationToken;
        _observed = Array.ConvertAll(cells, cell => table.Counts[cell]);
        _fitted = new double[cells.Length];
        _numerators = new BigInteger[cells.Length];
        _denominators = new BigInteger[cells.Length];
        Array.Fill(_numerators, 1);
        Array.Fill(_denominators, 1);
        foreach (var clique in graph.MaximalCliques)
            Multiply(_numerators, clique.Axes, 1);
        foreach (var (axes, times) in graph.Separators)
            Multiply(_denominators, axes, times);

        for (var i = 0; i < cells.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_numerators[i].IsZero)
                continue;
            var divisor = BigInteger.GreatestCommonDivisor(_numerators[i], _denominators[i]);
            _numerators[i] /= divisor;
            _denominators[i] /= divisor;
            _fitted[i] = Divide(_numerators[i], _denominators[i]);
        }

        void Multiply(BigInteger[] products, IReadOnlyList<TableAxis> axes, int times)
        {
            // No axes leave one total, that of the whole table.
            long[] totals = axes.Count == 0 ? [table.Total] : table.Margin([.. axes]);
            var positions = axes.Select(axis => table.Axes.Index().First(pair => pair.Item == axis).Index).ToArray();
            for (var i = 0; i < products.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var levels = table.GetCoordinates(cells[i]);
                var total = positions.Aggregate(0, (index, axis) => (index * table.Axes[axis].LevelCount) + levels[axis]);
                products[i] *= BigInteger.Pow(totals[total], times);
            }
        }
    }

    /// <summary>Computes the fitted counts.</summary>
    /// <param name="spec">A decomposable model without an offset, whose cells are all possible.</param>
    /// <param name="graph">Its graph.</param>
    /// <param name="isPearson">Whether to use the Pearson statistic instead of the deviance.</param>
    /// <param name="search">The search, whose storage budget this shares.</param>
    /// <param name="cancellationToken">A token that can stop this and every later comparison.</param>
    /// <returns>The statistic, or null if the search stopped because this needs too much storage.</returns>
    internal static TableStatistic? Create(LogLinearSpec spec, ModelGraph graph, bool isPearson, TableSearch search,
        CancellationToken cancellationToken)
    {
        // Each factor of a fraction takes 8 bytes. An object takes 40, and there are two numbers for each cell besides.
        long factors = graph.MaximalCliques.Count + graph.Separators.Sum(separator => separator.Multiplicity);
        return search.Reserve(spec.Sample.ActiveCells.Length * (96 + (sizeof(long) * factors)))
            ? new TableStatistic(spec, graph, isPearson, search, cancellationToken) : null;
    }

    /// <summary>Computes the statistic of the observed table.</summary>
    internal double Observed()
    {
        double sum = 0;
        for (var i = 0; i < _observed.Length; i++)
        {
            if (_numerators[i].IsZero)
                continue;
            // A large count can be so close to its mean that rounding the mean first would lose the difference.
            double count = _observed[i], mean = _fitted[i];
            var difference = Divide((_observed[i] * _denominators[i]) - _numerators[i], _denominators[i]);
            // Each term is zero or more, so adding them cancels nothing.
            sum += _isPearson ? difference / mean * difference
                : 2 * (count == 0 ? mean : count * GammaFunctions.Deviance(-difference / count, mean / count));
        }

        return sum;
    }

    /// <summary>Compares a table with the observed one.</summary>
    /// <returns>A positive number if the table has the larger statistic, or null if the search stopped because this needs too
    /// much storage.</returns>
    internal int? Compare(ReadOnlySpan<long> counts)
    {
        // Add up the changes in the cells, because the statistics themselves can be much larger than their difference.
        double sum = 0, size = 0;
        for (var i = 0; i < counts.Length; i++)
        {
            if (counts[i] == _observed[i])
                continue;
            double count = counts[i], observed = _observed[i], change = counts[i] - _observed[i];
            double first, second = 0;
            if (_isPearson)
            {
                first = change * (count + observed) / _fitted[i];
            }
            else
            {
                // With d = n - o, n ln n - o ln o = d ln o + n ln(n/o).
                first = observed == 0 ? count * Math.Log(count) : change * Math.Log(observed);
                if (count > 0 && observed > 0)
                {
                    second = count * (Math.Abs(change) > observed / 2 ? Math.Log(count / observed)
                        : GammaFunctions.LogOnePlus(change / observed));
                }
            }

            sum += first + second;
            size += Math.Abs(first) + Math.Abs(second) + Math.Abs(change);
        }

        // Each term has an error of a few units in the last place of its size, and each addition one more.
        if (Math.Abs(sum) > Math.ScaleB(counts.Length + 32, -53) * size)
            return Math.Sign(sum);
        return _isPearson ? CompareSquares(counts) : LogSums.Compare(counts, _observed, _cancellationToken);
    }

    // The sign of ∑ (n² - o²)/m in whole numbers.
    private int? CompareSquares(ReadOnlySpan<long> counts)
    {
        if (_scaledInverse is null && !ScaleInverses())
            return null;
        var sum = BigInteger.Zero;
        for (var i = 0; i < counts.Length; i++)
        {
            if (counts[i] != _observed[i])
                sum += (BigInteger)(counts[i] - _observed[i]) * ((BigInteger)counts[i] + _observed[i]) * _scaledInverse![i];
        }

        return sum.Sign;
    }

    // Any of the whole numbers can be as long as the common multiple, which can have digits from every cell. So reserve the
    // bytes for all of them each time that it grows.
    private bool ScaleInverses()
    {
        var common = BigInteger.One;
        long length = 0;
        foreach (var numerator in _numerators)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (numerator.IsZero)
                continue;
            common *= numerator / BigInteger.GreatestCommonDivisor(common, numerator);
            var longer = common.GetByteCount();
            if (!_search.Reserve((longer - length) * _numerators.Length))
                return false;
            length = longer;
        }

        // The other factor of each number is a denominator, which is no longer than the one that is stored already.
        var other = _denominators.Max(denominator => (long)denominator.GetByteCount());
        if (!_search.Reserve((40 + other) * _numerators.Length))
            return false;
        _scaledInverse = new BigInteger[_numerators.Length];
        for (var i = 0; i < _scaledInverse.Length; i++)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            _scaledInverse[i] = _numerators[i].IsZero ? 0 : _denominators[i] * (common / _numerators[i]);
        }

        return true;
    }

    // Rounds a fraction once. Its two parts can be too large for a double.
    private static double Divide(BigInteger numerator, BigInteger denominator) =>
        numerator.Sign * Mass.FromWhole(BigInteger.Abs(numerator)).Over(Mass.FromWhole(denominator));
}
