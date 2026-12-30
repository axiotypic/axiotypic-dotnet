// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Weighs tables in proportion to exp(∑ oᵢnᵢ) / ∏ nᵢ!, for offsets oᵢ and counts nᵢ.</summary>
/// <remarks>
/// Multiplying every weight by the same number changes no probability. Without an offset, multiplying by ∏ uᵢ!, where uᵢ is
/// the largest count of cell i, makes every weight a whole number, so nothing is rounded. With an offset, or if those
/// numbers would be too long to work with, the logs of the weights are rounded instead.
/// </remarks>
internal sealed class TableWeights
{
    /// <summary>The longest whole-number weight, in binary digits. Arithmetic on one takes a few microseconds.</summary>
    internal const long MaxExactBits = 1 << 18;

    private readonly long[] _lowest;
    private readonly double[]? _offset;

    // For whole numbers, the previous table and its weight. Going from one table to the next changes few factors.
    private readonly long[] _last;
    private BigInteger _weight = BigInteger.One;

    // For logs, ln(k!/l!) for each cell and each count k from its lowest count l.
    private readonly DoubleDouble[][] _logFactorials = [];

    private TableWeights(ReadOnlySpan<long> lowest, ReadOnlySpan<long> highest, double[]? offset, bool isExact, long bytes,
        CancellationToken cancellationToken)
    {
        WeightBytes = bytes;
        _lowest = lowest.ToArray();
        _last = highest.ToArray();
        _offset = offset;
        if (isExact)
            return;

        // Each log has an error of at most one unit in its last place, and so has each offset, which is often a log itself.
        double size = 4;
        _logFactorials = new DoubleDouble[_last.Length][];
        for (var cell = 0; cell < _logFactorials.Length; cell++)
        {
            var values = new DoubleDouble[checked((int)(highest[cell] - lowest[cell] + 1))];
            for (var i = 1; i < values.Length; i++)
            {
                if (i % 4096 == 1)
                    cancellationToken.ThrowIfCancellationRequested();
                values[i] = values[i - 1] + Math.Log(lowest[cell] + i);
            }

            _logFactorials[cell] = values;
            size += values[^1].High;
            if (offset is not null)
                size += Math.Abs(offset[cell]) * (highest[cell] - lowest[cell]);
        }

        RelativeError = Math.ScaleB(size, -52);
        // This also refuses an offset that makes the log of a weight infinite.
        if (!(RelativeError < 1e-6))
            throw new OverflowException("The offsets or counts are too large to weigh the tables accurately.");
    }

    /// <summary>Gets a bound on the relative error of a weight. Zero if the weights are whole numbers.</summary>
    internal double RelativeError { get; }

    /// <summary>Gets the estimated bytes of one weight.</summary>
    internal long WeightBytes { get; }

    /// <summary>Prepares the weights for a search that has started.</summary>
    /// <param name="problem">The problem, for its offset.</param>
    /// <param name="search">The search, for the limits of each cell and the storage budget.</param>
    /// <param name="cancellationToken">A token that can stop the preparation.</param>
    /// <returns>The weights, or null if the search stopped because they need too much storage.</returns>
    /// <exception cref="OverflowException">The offsets or counts are too large to weigh the tables accurately.</exception>
    internal static TableWeights? Create(ConditionalProblem problem, TableSearch search, CancellationToken cancellationToken)
    {
        var offset = problem.CellOffset();
        // The number of digits of ∏ uᵢ!/lᵢ! is at most this, and the logs need one number for each count in a cell.
        var lowest = search.Lowest;
        var highest = search.Highest;
        double bits = 0;
        Int128 counts = 0;
        for (var cell = 0; cell < lowest.Length; cell++)
        {
            bits += (highest[cell] - lowest[cell]) * Math.Log2(Math.Max(1, highest[cell]));
            counts += highest[cell] - lowest[cell] + 3;
        }

        var isExact = offset is null && bits <= MaxExactBits;
        if (!search.Reserve((long)Int128.Min(16 * (lowest.Length + (isExact ? 0 : counts)), long.MaxValue)))
            return null;
        return new TableWeights(lowest, highest, offset, isExact, 80 + (isExact ? (long)bits / 8 : 0),
            cancellationToken);
    }

    /// <summary>Weighs a table whose counts are all within the limits.</summary>
    internal Mass Weigh(ReadOnlySpan<long> counts)
    {
        if (RelativeError == 0)
        {
            Move(counts);
            return Mass.FromWhole(_weight);
        }

        DoubleDouble log = 0;
        for (var cell = 0; cell < counts.Length; cell++)
        {
            var rise = counts[cell] - _lowest[cell];
            log -= _logFactorials[cell][rise];
            if (_offset is not null)
                log += DoubleDouble.FromInt64(rise) * _offset[cell];
        }

        return Mass.Exp(log);
    }

    // Multiply by old!/new!. Multiplying first keeps every division exact.
    private void Move(ReadOnlySpan<long> counts)
    {
        ulong product = 1;
        for (var cell = 0; cell < _last.Length; cell++)
        {
            for (var k = counts[cell] + 1; k <= _last[cell]; k++)
            {
                if (Math.BigMul(product, (ulong)k, out var next) != 0)
                {
                    _weight *= product;
                    next = (ulong)k;
                }

                product = next;
            }
        }

        _weight *= product;
        product = 1;
        for (var cell = 0; cell < _last.Length; cell++)
        {
            for (var k = _last[cell] + 1; k <= counts[cell]; k++)
            {
                if (Math.BigMul(product, (ulong)k, out var next) != 0)
                {
                    _weight /= product;
                    next = (ulong)k;
                }

                product = next;
            }
        }

        _weight /= product;
        counts.CopyTo(_last);
    }
}
