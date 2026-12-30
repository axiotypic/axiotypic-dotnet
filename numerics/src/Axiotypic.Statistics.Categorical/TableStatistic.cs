// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Orders tables with the same margins by their Pearson statistic or their deviance.</summary>
/// <remarks>
/// The fitted counts mᵢ of a decomposable model are products and quotients of margins, so they are fractions and every table
/// has the same ones. The Pearson statistic is then a constant plus ∑ nᵢ²/mᵢ. In the deviance, the part with the logs of the
/// fitted counts depends only on the margins, so its order is that of ∑ nᵢ ln nᵢ. Doubles settle most comparisons. If two
/// values are too close, whole numbers settle the rest.
/// </remarks>
internal sealed class TableStatistic
{
    private readonly bool _isPearson;
    private readonly long[] _observed;
    private readonly double[] _fitted;
    private readonly double _value;
    // 1/mᵢ as a double, and as a whole number after multiplying by a common denominator. Both are zero if mᵢ is.
    private readonly double[] _inverse;
    private readonly BigInteger[] _scaledInverse = [];
    private readonly BigInteger _exact;

    /// <param name="spec">A decomposable model without an offset, whose cells are all possible.</param>
    /// <param name="graph">Its graph.</param>
    /// <param name="isPearson">Whether to use the Pearson statistic instead of the deviance.</param>
    internal TableStatistic(LogLinearSpec spec, ModelGraph graph, bool isPearson)
    {
        var table = spec.Table;
        var cells = spec.Sample.ActiveCells;
        _isPearson = isPearson;
        _observed = new long[cells.Length];
        _fitted = new double[cells.Length];
        _inverse = new double[cells.Length];
        var numerators = new BigInteger[cells.Length];
        var denominators = new BigInteger[cells.Length];
        Array.Fill(numerators, 1);
        Array.Fill(denominators, 1);
        foreach (var clique in graph.MaximalCliques)
            Multiply(numerators, clique.Axes, 1);
        foreach (var (axes, times) in graph.Separators)
            Multiply(denominators, axes, times);

        var common = BigInteger.One;
        for (var i = 0; i < cells.Length; i++)
        {
            _observed[i] = table.Counts[cells[i]];
            if (numerators[i].IsZero)
                continue;
            var divisor = BigInteger.GreatestCommonDivisor(numerators[i], denominators[i]);
            numerators[i] /= divisor;
            denominators[i] /= divisor;
            _fitted[i] = (double)numerators[i] / (double)denominators[i];
            _inverse[i] = (double)denominators[i] / (double)numerators[i];
            if (isPearson)
                common *= numerators[i] / BigInteger.GreatestCommonDivisor(common, numerators[i]);
        }

        if (isPearson)
        {
            _scaledInverse = new BigInteger[cells.Length];
            for (var i = 0; i < cells.Length; i++)
                _scaledInverse[i] = numerators[i].IsZero ? 0 : denominators[i] * (common / numerators[i]);
            _exact = ScaledSquares(_observed);
        }

        _value = Approximate(_observed);

        void Multiply(BigInteger[] products, IReadOnlyList<TableAxis> axes, int times)
        {
            // No axes leave one total, that of the whole table.
            long[] totals = axes.Count == 0 ? [table.Total] : table.Margin([.. axes]);
            var positions = axes.Select(axis => table.Axes.Index().First(pair => pair.Item == axis).Index).ToArray();
            for (var i = 0; i < products.Length; i++)
            {
                var levels = table.GetCoordinates(spec.Sample.ActiveCells[i]);
                var total = positions.Aggregate(0, (index, axis) => (index * table.Axes[axis].LevelCount) + levels[axis]);
                products[i] *= BigInteger.Pow(totals[total], times);
            }
        }
    }

    /// <summary>Computes the statistic of the observed table.</summary>
    internal double Observed()
    {
        double sum = 0;
        for (var i = 0; i < _observed.Length; i++)
        {
            double count = _observed[i], mean = _fitted[i];
            if (mean == 0)
                continue;
            // Each term is zero or more, so adding them cancels nothing.
            sum += _isPearson ? (count - mean) / mean * (count - mean)
                : 2 * ((count == 0 ? 0 : count * Math.Log(count / mean)) - (count - mean));
        }

        return Math.Max(sum, 0);
    }

    /// <summary>Compares a table with the observed one.</summary>
    /// <returns>A positive number if the table has the larger statistic, or null if that would take too long to settle.</returns>
    internal int? Compare(ReadOnlySpan<long> counts)
    {
        // Each term has a relative error of a few units in the last place, and no term is negative.
        var value = Approximate(counts);
        var error = Math.ScaleB(counts.Length + 8, -53);
        if (Math.Abs(value - _value) > error * (value + _value))
            return Math.Sign(value - _value);
        if (_isPearson)
            return ScaledSquares(counts).CompareTo(_exact);
        return ComparePowers(counts, _observed);
    }

    private double Approximate(ReadOnlySpan<long> counts)
    {
        double sum = 0;
        for (var i = 0; i < counts.Length; i++)
        {
            double count = counts[i];
            if (count > 0)
                sum += count * (_isPearson ? count * _inverse[i] : Math.Log(count));
        }

        return sum;
    }

    private BigInteger ScaledSquares(ReadOnlySpan<long> counts)
    {
        var sum = BigInteger.Zero;
        for (var i = 0; i < counts.Length; i++)
            sum += (BigInteger)counts[i] * counts[i] * _scaledInverse[i];
        return sum;
    }

    // Compare the products of nⁿ, whose logs are ∑ n ln n. Equal factors on the two sides cancel.
    private static int? ComparePowers(ReadOnlySpan<long> left, ReadOnlySpan<long> right)
    {
        var times = new Dictionary<long, int>();
        for (var i = 0; i < left.Length; i++)
        {
            if (left[i] == right[i])
                continue;
            times[left[i]] = times.GetValueOrDefault(left[i]) + 1;
            times[right[i]] = times.GetValueOrDefault(right[i]) - 1;
        }

        double bits = 0;
        foreach (var (count, number) in times)
            bits += count > 1 ? Math.Abs(number) * count * Math.Log2(count) : 0;
        if (bits > TableWeights.MaxExactBits)
            return null;

        BigInteger first = 1, second = 1;
        foreach (var (count, number) in times)
        {
            if (count < 2 || number == 0)
                continue;
            var power = BigInteger.Pow(count, (int)count * Math.Abs(number));
            if (number > 0)
                first *= power;
            else
                second *= power;
        }

        return first.CompareTo(second);
    }
}
