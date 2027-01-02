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
    private readonly CategoryDesign _model;
    private readonly CancellationToken _token;
    private readonly (int Row, bool[] Observed)[] _profiles;
    private readonly int[] _shifts;
    private readonly BigInteger[] _row;
    private readonly BigInteger[] _origins;
    private readonly BigInteger[] _basis;
    private readonly List<(int Equation, BigInteger Coefficient)[]> _differences = [];
    private long _budget;

    private SeparationSearch(CategoryDesign model, long budget, CancellationToken token)
    {
        _model = model;
        _budget = budget;
        _token = token;
        _profiles = MergeProfiles(model, token);
        _shifts = new int[model.Spec.Design.ColumnCount];
        _row = new BigInteger[_shifts.Length];
        _origins = new BigInteger[model.Rank];
        _basis = new BigInteger[model.Classes * model.Rank];
    }

    /// <summary>Searches with a limit of about a second, and longer if the data are large.</summary>
    /// <remarks>
    /// The fit has passed over the data for each of its steps. The second part of the limit allows a few more passes, which
    /// cost more here because of the exact arithmetic. The limit counts work and not time, so the result is always the same.
    /// </remarks>
    internal static bool? Find(CategoryDesign model, CancellationToken token) =>
        Find(model, 50_000_000 + 25L * model.Spec.Design.RowCount * model.Classes * model.Rank, token);

    /// <summary>Gets whether a direction exists, or null if the search reached its limit first.</summary>
    /// <param name="model">The model and its data.</param>
    /// <param name="budget">The limit, in units of roughly 10 to 50 nanoseconds.</param>
    /// <param name="token">A token that can stop the search.</param>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    internal static bool? Find(CategoryDesign model, long budget, CancellationToken token) =>
        new SeparationSearch(model, budget, token).Find();

    private bool? Find()
    {
        if (!FindShifts())
            return null;

        // Start with the sum of the differences. It is the direction of steepest ascent if each has the same weight.
        var direction = new BigInteger[_model.Rank];
        foreach (var (row, observed) in _profiles)
        {
            if (_budget <= 0)
                return null;
            Fill(_model.Spec.Design, row);
            foreach (var (plus, minus) in Differences(observed))
            {
                _budget -= direction.Length;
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

    // Keep one row for each distinct profile, with the classes that occur in any of its copies. The counts do not matter.
    private static (int, bool[])[] MergeProfiles(CategoryDesign model, CancellationToken token)
    {
        var design = model.Spec.Design;
        var response = model.Spec.Response;
        var rows = new List<int>();
        for (var i = 0; i < design.RowCount; i++)
            if (response.Trials[i] > 0)
                rows.Add(i);
        rows.Sort((a, b) => design.RowSpan(a).SequenceCompareTo(design.RowSpan(b)));

        var profiles = new List<(int Row, bool[] Observed)>();
        foreach (var i in rows)
        {
            token.ThrowIfCancellationRequested();
            if (profiles.Count == 0 || !design.RowSpan(i).SequenceEqual(design.RowSpan(profiles[^1].Row)))
                profiles.Add((i, new bool[model.Classes]));
            var observed = profiles[^1].Observed;
            for (var c = 0; c < observed.Length; c++)
                observed[c] |= response.Counts[i * observed.Length + c] > 0;
        }

        return [.. profiles];
    }

    // Multiply each column by the power of two that makes all its values whole. This changes the length of a direction
    // along the column but not its sign.
    private bool FindShifts()
    {
        Array.Fill(_shifts, int.MaxValue);
        foreach (var (row, _) in _profiles)
            if (!Include(_model.Spec.Design.RowSpan(row)))
                return false;
        foreach (var (design, row) in OrderedRows())
            if (!Include(design.RowSpan(row)))
                return false;
        return true;

        bool Include(ReadOnlySpan<double> row)
        {
            _token.ThrowIfCancellationRequested();
            for (var j = 0; j < row.Length; j++)
            {
                if (!double.IsFinite(row[j]))
                    return false;
                if (row[j] != 0)
                    _shifts[j] = Math.Min(_shifts[j], Split(row[j]).Exponent);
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

    private void Fill(DesignMatrix design, int row)
    {
        _token.ThrowIfCancellationRequested();
        var values = design.RowSpan(row);
        for (var j = 0; j < values.Length; j++)
        {
            var (significand, exponent) = Split(values[j]);
            _row[j] = significand == 0 ? 0 : (BigInteger)significand << (exponent - _shifts[j]);
        }

        _model.Fill<BigInteger>(_row, _origins, _basis);
        _budget -= _basis.Length;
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
        var worst = new PriorityQueue<(DesignMatrix Design, int Row, int Plus, int Minus), (long, int)>();
        var changes = new BigInteger[_model.Classes];
        var sizes = new BigInteger[_model.Classes];
        var digits = Digits(direction);
        var order = 0;
        foreach (var (row, observed) in _profiles)
        {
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
        while (worst.TryDequeue(out var item, out _))
        {
            Fill(item.Design, item.Row);
            var coefficients = new List<(int, BigInteger)>();
            for (var j = 0; j < direction.Length; j++)
            {
                var value = Entry(item.Plus, j) - Entry(item.Minus, j);
                if (!value.IsZero)
                    coefficients.Add((j, value));
            }

            _differences.Add([.. coefficients]);
        }

        return true;

        bool Evaluate(DesignMatrix design, int row)
        {
            Fill(design, row);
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
                    _budget -= 8 + digits;
                }
            }

            return _budget > 0;
        }

        void Consider(DesignMatrix design, int row, int plus, int minus)
        {
            var change = (plus < 0 ? 0 : changes[plus]) - (minus < 0 ? 0 : changes[minus]);
            if (change.Sign >= 0)
                return;
            var size = (plus < 0 ? 0 : sizes[plus]) + (minus < 0 ? 0 : sizes[minus]);
            // The number of bits is a good enough measure, and does not depend on the platform.
            var rank = change.GetBitLength() - size.GetBitLength();
            worst.Enqueue((design, row, plus, minus), (rank, -order++));
            if (worst.Count > direction.Length)
                worst.Dequeue();
        }
    }

    private static long Digits(BigInteger[] values)
    {
        var bits = 0L;
        foreach (var value in values)
            bits = Math.Max(bits, value.GetBitLength());
        return 1 + bits / 64;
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
