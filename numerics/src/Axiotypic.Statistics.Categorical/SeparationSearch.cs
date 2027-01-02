// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Decides in whole numbers whether a likelihood can keep increasing along some direction.</summary>
/// <remarks>
/// <para>
/// A direction d gives each observation some differences v·d. For a nominal model, they compare the logit of its class
/// with that of each other class. For a cumulative model, they say how far d widens the interval of its class at each end.
/// The likelihood has no finite maximum exactly if some d makes every difference at least zero and one of them positive.
/// Albert and Anderson (1984) give this result for nominal models. https://doi.org/10.1093/biomet/71.1.1
/// </para>
/// <para>
/// Otherwise, positive numbers w exist with Σ w v = 0 (Stiemke's lemma). Any multiple of w will do, so write w = 1 + u and
/// look for u ≥ 0 with Σ u v = −Σ v. Either there is a solution, or the proof that there is none is a direction d.
/// </para>
/// <para>
/// Most differences do not affect the answer. The search starts with none of them, and adds those that the latest
/// direction makes negative. A solution for a few differences is one for all, since the other u can be zero. A direction
/// counts only after a check of every difference. Each double is a whole number times a power of two, so nothing is rounded.
/// </para>
/// </remarks>
internal sealed class SeparationSearch
{
    private const int SortedBlock = 4096;

    private readonly CategoryDesign _model;
    private readonly CancellationToken _token;
    private readonly int[] _shifts;
    private readonly BigInteger[] _row;
    private readonly BigInteger[] _origins;
    private readonly List<(int Equation, BigInteger Coefficient)[]> _differences = [];

    // The rows with trials in the order of their values, and where each distinct profile starts.
    private int[] _rows = [];
    private int[] _starts = [];
    private BigInteger[] _basis = [];
    private long _budget;
    private long _bytes;
    private int _bits;

    private SeparationSearch(CategoryDesign model, long budget, CancellationToken token)
    {
        _model = model;
        _budget = budget;
        _bytes = LogLinearOptions.DefaultMaxWorkspaceBytes;
        _token = token;
        _shifts = new int[model.Spec.Design.ColumnCount];
        _row = new BigInteger[_shifts.Length];
        _origins = new BigInteger[model.Rank];
    }

    /// <summary>Searches with a limit of about a second, and longer if the data are large.</summary>
    /// <remarks>
    /// The fit has passed over the data for each of its steps. The second part of the limit allows a few more passes, which
    /// cost more here because of the exact arithmetic. The limit counts work and not time, so the result is always the same.
    /// The search also stops before its numbers need more than the 256 MiB that the fit allows.
    /// </remarks>
    internal static bool? Find(CategoryDesign model, CancellationToken token)
    {
        var budget = 50_000_000 + 25L * model.Spec.Design.RowCount * model.Classes * model.Rank;
        return Find(model, ref budget, token);
    }

    /// <summary>Gets whether a direction exists, or null if the search reached its limit first.</summary>
    /// <param name="model">The model and its data.</param>
    /// <param name="budget">The limit, in units of roughly 10 to 50 nanoseconds, and then what is left of it. One pivot can
    /// take it below zero.</param>
    /// <param name="token">A token that can stop the search.</param>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    internal static bool? Find(CategoryDesign model, ref long budget, CancellationToken token)
    {
        var search = new SeparationSearch(model, budget, token);
        var answer = search.Find();
        budget = search._budget;
        return answer;
    }

    private bool? Find()
    {
        _token.ThrowIfCancellationRequested();
        // The sorted rows, room to merge them and the starts.
        if (!Reserve(3L * sizeof(int) * _model.Spec.Design.RowCount))
            return null;
        MergeProfiles();
        if (!FindShifts() || !Reserve(BasisBytes(_model.Classes, _model.Rank, _bits)))
            return null;
        _basis = new BigInteger[_model.Classes * _model.Rank];

        // Start with the sum of the differences. It is the direction of steepest ascent if each has the same weight.
        var direction = new BigInteger[_model.Rank];
        var observed = new bool[_model.Classes];
        for (var profile = 0; profile < _starts.Length; profile++)
        {
            if (!TryFill(_model.Spec.Design, ReadProfile(profile, observed)))
                return null;
            foreach (var (plus, minus) in Differences(observed))
            {
                if (!Spend(direction.Length))
                    return null;
                for (var j = 0; j < direction.Length; j++)
                    direction[j] += Entry(plus, j) - Entry(minus, j);
            }
        }

        var targets = Array.ConvertAll(direction, sum => -sum);
        if (Array.TrueForAll(targets, target => target.IsZero))
            return false;
        while (true)
        {
            if (!AddOpposed(direction, out var opposed))
                return null;
            if (!opposed)
                return true;
            // Each solution starts again, so only the largest tableau counts.
            if (TableauBytes(_differences.Count, direction.Length, MaxBits(targets), _bits, _budget) > _bytes)
                return null;
            var problem = new FeasibilityProblem<BigInteger>([.. _differences], targets);
            var answer = IntegerSimplex.FindContradiction(problem, ref _budget, _token);
            if (answer is null)
                return false;
            // A direction that fails its own equations would add the same differences for ever.
            if (answer.Weights is not { } weights || !(FeasibilityProof.Sign(problem, weights) < 0))
                return null;
            direction = weights;
        }
    }

    /// <summary>Estimates the bytes of one row of whole numbers for each logit.</summary>
    /// <param name="classes">The number of logits.</param>
    /// <param name="rank">The number of coefficients.</param>
    /// <param name="bits">The length of the longest number.</param>
    internal static long BasisBytes(int classes, int rank, int bits) => (long)classes * rank * NumberBytes(bits);

    // Every number in a tableau is a determinant of the coefficients and the targets, with at most one row for each pivot.
    // Hadamard's inequality bounds its length. A pivot costs at least nine units for each number, which bounds the rows.
    private static long TableauBytes(int differences, int rank, long targetBits, int bits, long budget)
    {
        long equations = Math.Min(differences, rank);
        var width = differences + equations + 1;
        var rows = Math.Min(equations, 2 + (long)Math.Sqrt(2.0 * budget / (9 * width)));
        var longest = targetBits + rows * (bits + 1 + BitOperations.Log2((uint)rows) / 2);
        return (rows + 1) * width * NumberBytes(longest);
    }

    // A BigInteger of up to 31 bits holds its value. A longer one refers to an array of 32-bit digits.
    private static long NumberBytes(long bits) => bits < 32 ? 16 : 40 + 4 * (bits / 32 + 1);

    private bool Reserve(long bytes) => (_bytes -= bytes) >= 0;

    private bool Spend(long work)
    {
        if (work > _budget)
            return false;
        _budget -= work;
        return true;
    }

    // Put equal rows together. The counts do not matter, only which classes occur in any of them.
    private void MergeProfiles()
    {
        var design = _model.Spec.Design;
        var rows = new List<int>();
        for (var i = 0; i < design.RowCount; i++)
            if (_model.Spec.Response.Trials[i] > 0)
                rows.Add(i);
        _rows = SortRows(design, [.. rows], _token);

        var starts = new List<int>();
        for (var i = 0; i < _rows.Length; i++)
        {
            if (i % SortedBlock == 0)
                _token.ThrowIfCancellationRequested();
            if (i == 0 || !design.RowSpan(_rows[i]).SequenceEqual(design.RowSpan(_rows[i - 1])))
                starts.Add(i);
        }

        _starts = [.. starts];
    }

    /// <summary>Sorts rows by their values, and can stop between blocks. Uses the given array as workspace.</summary>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    internal static int[] SortRows(DesignMatrix design, int[] rows, CancellationToken token)
    {
        int Compare(int a, int b) => design.RowSpan(a).SequenceCompareTo(design.RowSpan(b));

        for (var start = 0; start < rows.Length; start += SortedBlock)
        {
            token.ThrowIfCancellationRequested();
            rows.AsSpan(start, Math.Min(SortedBlock, rows.Length - start)).Sort(Compare);
        }

        var merged = new int[rows.Length];
        for (long size = SortedBlock; size < rows.Length; size *= 2)
        {
            for (long start = 0; start < rows.Length; start += 2 * size)
            {
                var middle = (int)Math.Min(start + size, rows.Length);
                var end = (int)Math.Min(start + 2 * size, rows.Length);
                var (left, right) = ((int)start, middle);
                for (var i = left; i < end; i++)
                {
                    if (i % SortedBlock == 0)
                        token.ThrowIfCancellationRequested();
                    merged[i] = right == end || (left < middle && Compare(rows[left], rows[right]) <= 0)
                        ? rows[left++]
                        : rows[right++];
                }
            }

            (rows, merged) = (merged, rows);
        }

        return rows;
    }

    // Get a row of the profile, and mark the classes that occur in any of its rows.
    private int ReadProfile(int profile, bool[] observed)
    {
        Array.Clear(observed);
        var end = profile + 1 < _starts.Length ? _starts[profile + 1] : _rows.Length;
        for (var i = _starts[profile]; i < end; i++)
        {
            _token.ThrowIfCancellationRequested();
            var counts = _model.Spec.Response.Counts.Slice(_rows[i] * observed.Length, observed.Length);
            for (var c = 0; c < observed.Length; c++)
                observed[c] |= counts[c] > 0;
        }

        return _rows[_starts[profile]];
    }

    // Multiply each column by the power of two that makes all its values whole. This changes the length of a direction
    // along the column but not its sign.
    private bool FindShifts()
    {
        var ends = new int[_shifts.Length];
        Array.Fill(_shifts, int.MaxValue);
        Array.Fill(ends, int.MinValue);
        foreach (var start in _starts)
            if (!Include(_model.Spec.Design.RowSpan(_rows[start])))
                return false;
        foreach (var (design, row) in OrderedRows())
            if (!Include(design.RowSpan(row)))
                return false;
        for (var j = 0; j < ends.Length; j++)
            if (ends[j] > _shifts[j])
                _bits = Math.Max(_bits, ends[j] - _shifts[j]);
        // A logit can add up one value for each class, and a difference doubles the largest.
        _bits += BitOperations.Log2((uint)_model.Classes) + 2;
        return true;

        bool Include(ReadOnlySpan<double> row)
        {
            _token.ThrowIfCancellationRequested();
            for (var j = 0; j < row.Length; j++)
            {
                if (!double.IsFinite(row[j]))
                    return false;
                if (row[j] == 0)
                    continue;
                _shifts[j] = Math.Min(_shifts[j], Split(row[j]).Exponent);
                ends[j] = Math.Max(ends[j], Math.ILogB(row[j]) + 1);
            }

            return true;
        }
    }

    // With separate slopes, the cuts must stay in order on every training row, empty or not, and on the domain.
    // Otherwise the gaps between cuts are constant, and the observations already keep them positive.
    private IEnumerable<(DesignMatrix Design, int Row)> OrderedRows()
    {
        if (_model.Constraints?.Domain is not { } domain)
            yield break;
        for (var i = 0; i < _model.Spec.Design.RowCount; i++)
            yield return (_model.Spec.Design, i);
        for (var i = 0; i < domain.RowCount; i++)
            yield return (domain, i);
    }

    private bool TryFill(DesignMatrix design, int row)
    {
        _token.ThrowIfCancellationRequested();
        if (!Spend(_basis.Length))
            return false;
        var values = design.RowSpan(row);
        for (var j = 0; j < values.Length; j++)
        {
            var (significand, exponent) = Split(values[j]);
            _row[j] = significand == 0 ? 0 : (BigInteger)significand << (exponent - _shifts[j]);
        }

        _model.Fill<BigInteger>(_row, _origins, _basis);
        return true;
    }

    // The pairs of logits whose differences a direction must not reduce. The position −1 stands for a logit of zero.
    private IEnumerable<(int Plus, int Minus)> Differences(bool[] observed)
    {
        for (var c = 0; c < observed.Length; c++)
        {
            if (!observed[c])
                continue;
            if (_model.Cumulative)
            {
                if (c < observed.Length - 1)
                    yield return (c, -1);
                if (c > 0)
                    yield return (-1, c - 1);
            }
            else
            {
                // One observed class against all the others is enough, if each other observed class is at least equal to it.
                var first = Array.IndexOf(observed, true);
                if (c != first)
                    yield return (c, first);
                else
                    for (var other = 0; other < observed.Length; other++)
                        if (other != c)
                            yield return (c, other);
            }
        }
    }

    private BigInteger Entry(int logit, int coefficient) =>
        logit < 0 ? BigInteger.Zero : _basis[logit * _model.Rank + coefficient];

    // Add the differences that the direction reduces most for their size, at most one for each equation.
    private bool AddOpposed(BigInteger[] direction, out bool opposed)
    {
        opposed = false;
        var worst = new PriorityQueue<(DesignMatrix Design, int Row, int Plus, int Minus, int Order), (long, int)>();
        var changes = new BigInteger[_model.Classes];
        var sizes = new BigInteger[_model.Classes];
        var digits = 1 + MaxBits(direction) / 64;
        var order = 0;
        var observed = new bool[_model.Classes];
        for (var profile = 0; profile < _starts.Length; profile++)
        {
            var row = ReadProfile(profile, observed);
            if (!Evaluate(_model.Spec.Design, row))
                return false;
            foreach (var (plus, minus) in Differences(observed))
                Consider(_model.Spec.Design, row, plus, minus);
        }

        foreach (var (design, row) in OrderedRows())
        {
            if (!Evaluate(design, row))
                return false;
            for (var c = 1; c < _model.Classes - 1; c++)
                Consider(design, row, c, c - 1);
        }

        opposed = worst.Count > 0;
        // Most of the differences can come from a few rows. Map each row only once.
        var items = worst.UnorderedItems.Select(item => item.Element).ToArray();
        Array.Sort(items, (a, b) => a.Order.CompareTo(b.Order));
        for (var i = 0; i < items.Length; i++)
        {
            var (design, row, plus, minus, _) = items[i];
            if ((i == 0 || design != items[i - 1].Design || row != items[i - 1].Row) && !TryFill(design, row))
                return false;
            if (!Spend(direction.Length))
                return false;
            var coefficients = new List<(int, BigInteger)>();
            for (var j = 0; j < direction.Length; j++)
            {
                var value = Entry(plus, j) - Entry(minus, j);
                if (!value.IsZero)
                    coefficients.Add((j, value));
            }

            // An entry has its equation too. The solver keeps another list of them, with spare room.
            if (!Reserve(4L * coefficients.Count * (8 + NumberBytes(_bits))))
                return false;
            _differences.Add([.. coefficients]);
        }

        return true;

        bool Evaluate(DesignMatrix design, int row)
        {
            if (!TryFill(design, row))
                return false;
            for (var c = 0; c < changes.Length; c++)
            {
                changes[c] = sizes[c] = 0;
                for (var j = 0; j < direction.Length; j++)
                {
                    var entry = Entry(c, j);
                    if (entry.IsZero || direction[j].IsZero)
                        continue;
                    var change = entry * direction[j];
                    changes[c] += change;
                    sizes[c] += BigInteger.Abs(change);
                    if (!Spend(8 + digits))
                        return false;
                }
            }

            return true;
        }

        void Consider(DesignMatrix design, int row, int plus, int minus)
        {
            var change = (plus < 0 ? 0 : changes[plus]) - (minus < 0 ? 0 : changes[minus]);
            if (change.Sign >= 0)
                return;
            var size = (plus < 0 ? 0 : sizes[plus]) + (minus < 0 ? 0 : sizes[minus]);
            // The number of bits is a good enough measure, and does not depend on the platform.
            var rank = change.GetBitLength() - size.GetBitLength();
            worst.Enqueue((design, row, plus, minus, order), (rank, -order));
            order++;
            if (worst.Count > direction.Length)
                worst.Dequeue();
        }
    }

    private static long MaxBits(BigInteger[] values)
    {
        var bits = 0L;
        foreach (var value in values)
            bits = Math.Max(bits, value.GetBitLength());
        return bits;
    }

    // A finite double as an odd number times a power of two.
    private static (long Significand, int Exponent) Split(double value)
    {
        if (value == 0)
            return (0, 0);
        var bits = BitConverter.DoubleToInt64Bits(value);
        var exponent = (int)(bits >> 52 & 0x7FF);
        var significand = bits & ((1L << 52) - 1);
        // A subnormal number has the exponent of the smallest normal one, but no leading bit.
        if (exponent == 0)
            exponent = 1;
        else
            significand |= 1L << 52;
        var zeros = BitOperations.TrailingZeroCount(significand);
        significand >>= zeros;
        return (double.IsNegative(value) ? -significand : significand, exponent - 1075 + zeros);
    }
}
