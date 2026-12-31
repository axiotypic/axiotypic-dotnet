// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Works out what each pair of answers of a person adds to the test of its items.</summary>
/// <remarks>
/// <para>
/// Given the other answers, a pair has four combinations of answers with a chance each. The derivatives of a chance for the
/// likeness of the pair and for the values of the two items are integrals over ability. Thirteen sums over the nodes give all of
/// them, and every term of a sum is positive or has the sign of ability.
/// </para>
/// <para>Each thread needs an object of its own.</para>
/// </remarks>
internal sealed class PairKernel
{
    /// <summary>The rows from here on are the ten products of the derivatives for the values of the items.</summary>
    internal const int Information = 5;
    internal const int Score = 15;

    /// <summary>The four rows from here on are the chances of the combinations.</summary>
    internal const int Cells = 16;

    /// <summary>
    /// How far the chance of two yes answers is above that of the model, as one person's answers show it. If it is above by
    /// <c>d</c>, the four chances differ by <c>d</c>, <c>−d</c>, <c>−d</c> and <c>d</c>. Then the average over them is <c>d</c>. It
    /// is 0 for a right model, even if only the people with one of the answers to an item got the other item.
    /// </summary>
    internal const int Excess = 20;
    internal const int FirstSpread = 21;
    internal const int SecondSpread = 22;
    internal const int FirstOwn = 23;
    internal const int SecondOwn = 26;
    internal const int People = 29;

    /// <summary>The number of people who said yes to the first item, and to the second.</summary>
    internal const int FirstYes = 30;
    internal const int SecondYes = 31;
    internal const int Rows = 32;

    /// <summary>The first rows are the products of the derivative for the likeness with itself and with the four others.</summary>
    internal const int CrossRows = 5;

    /// <summary>The number of sums over the nodes.</summary>
    internal const int NodeSums = 13;

    private const int Derivatives = 5;
    private const double SmallestNormal = 2.2250738585072014e-308;

    private readonly double[] _results;
    private readonly int _stride;

    internal PairKernel(int mostAnswers)
    {
        var lanes = Vector<double>.Count;
        _stride = (mostAnswers + lanes - 1) / lanes * lanes;
        _results = new double[Rows * _stride];
    }

    /// <summary>Gets a row of the results of the last call, by the place of the second answer.</summary>
    internal ReadOnlySpan<double> GetRow(int row) => _results.AsSpan(row * _stride, _stride);

    /// <summary>Works out the pairs of one answer with all the answers after it.</summary>
    internal void Run(PairTable table, int place)
    {
        var lanes = Vector<double>.Count;
        for (var panel = (place + 1) / lanes; panel < table.PanelCount; panel++)
        {
            AddPanel(table, place, panel);
        }

        var after = place + 1;
        var count = table.Count - after;
        for (var row = 0; row < PairTable.OwnRows; row++)
        {
            _results.AsSpan((FirstOwn + row) * _stride + after, count).Fill(table.GetOwn(row)[place]);
            table.GetOwn(row)[after..].CopyTo(_results.AsSpan((SecondOwn + row) * _stride + after));
        }

        _results.AsSpan(People * _stride + after, count).Fill(1);
        _results.AsSpan(FirstYes * _stride + after, count).Fill(table.GetIsYes(place) ? 1 : 0);
    }

    private void AddPanel(PairTable table, int place, int panel)
    {
        var lanes = Vector<double>.Count;
        Span<Vector<double>> sums = stackalloc Vector<double>[NodeSums];
        var values = table.GetPanel(panel);
        var owns = table.GetPanel(place / lanes);
        if (Vector.IsHardwareAccelerated)
        {
            AddNodes(values, owns, place % lanes, sums);
        }
        else
        {
            AddNodesOneByOne(values, owns, place % lanes, sums);
        }

        var (yy, yn, yb, yt) = (sums[0], sums[1], sums[2], sums[3]);
        var (ny, nn, nb, nt) = (sums[4], sums[5], sums[6], sums[7]);
        var (by, bn, bb, ty, tn) = (sums[8], sums[9], sums[10], sums[11], sums[12]);

        // The four chances add up to 1.
        var scale = Vector<double>.One / (yy + yn + ny + nn);
        (yy, yn, ny, nn) = (yy * scale, yn * scale, ny * scale, nn * scale);
        (by, bn, ty, tn) = (by * scale, bn * scale, ty * scale, tn * scale);
        (yb, nb, yt, nt, bb) = (yb * scale, nb * scale, yt * scale, nt * scale, bb * scale);

        // How each chance moves with the likeness, and with the intercept and the slope of the first and the second item.
        ReadOnlySpan<Vector<double>> moves =
        [
            bb, by, ty, yb, yt,
            -bb, bn, tn, -yb, -yt,
            -bb, -by, -ty, nb, nt,
            bb, -bn, -tn, -nb, -nt,
        ];

        // A chance of 0 has moves of 0, and then the smallest number keeps the quotient at 0.
        var smallest = new Vector<double>(SmallestNormal);
        ReadOnlySpan<Vector<double>> inverses =
        [
            Vector<double>.One / Vector.Max(yy, smallest), Vector<double>.One / Vector.Max(yn, smallest),
            Vector<double>.One / Vector.Max(ny, smallest), Vector<double>.One / Vector.Max(nn, smallest),
        ];
        var at = panel * lanes;
        var row = 0;
        for (var one = 0; one < Derivatives; one++)
        {
            var parts = (moves[one] * inverses[0], moves[Derivatives + one] * inverses[1], moves[2 * Derivatives + one] * inverses[2],
                moves[3 * Derivatives + one] * inverses[3]);
            for (var other = one; other < Derivatives; other++)
            {
                Set(row++, parts.Item1 * moves[other] + parts.Item2 * moves[Derivatives + other] +
                    parts.Item3 * moves[2 * Derivatives + other] + parts.Item4 * moves[3 * Derivatives + other]);
            }
        }

        var isYes = table.GetPanelAnswers(panel);
        var isBoth = Vector.Equals(isYes, Vector<double>.One);
        var saidYes = table.GetIsYes(place);
        Set(Score, saidYes
            ? Vector.ConditionalSelect(isBoth, bb * inverses[0], -bb * inverses[1])
            : Vector.ConditionalSelect(isBoth, -bb * inverses[2], bb * inverses[3]));
        Set(Cells, yy);
        Set(Cells + 1, yn);
        Set(Cells + 2, ny);
        Set(Cells + 3, nn);

        Set(SecondYes, isYes);

        // The inverse of the chance of the answers over the sum of the four inverses, with a minus if the answers differ. The
        // smallest chance scales the inverses.
        var least = Vector.Max(Vector.Min(Vector.Min(yy, yn), Vector.Min(ny, nn)), smallest);
        var all = least * inverses[0] + least * inverses[1] + least * inverses[2] + least * inverses[3];
        Set(Excess, least / all * (saidYes
            ? Vector.ConditionalSelect(isBoth, inverses[0], -inverses[1])
            : Vector.ConditionalSelect(isBoth, -inverses[2], inverses[3])));
        Set(FirstSpread, by + bn);
        Set(SecondSpread, yb + nb);

        void Set(int target, Vector<double> value) => value.CopyTo(_results, target * _stride + at);
    }

    /// <summary>Adds up over the nodes for one answer and a vector of others.</summary>
    /// <param name="values">The values of the others.</param>
    /// <param name="owns">The values of the vector with the one answer.</param>
    /// <param name="lane">The place of the answer in that vector.</param>
    /// <param name="sums">Receives the sums.</param>
    internal static void AddNodes(ReadOnlySpan<double> values, ReadOnlySpan<double> owns, int lane, Span<Vector<double>> sums)
    {
        // Y, N, B and T are the values times the chance of a yes, that of a no, both, and both and ability.
        Vector<double> yy = default, yn = default, yb = default, yt = default;
        Vector<double> ny = default, nn = default, nb = default, nt = default;
        Vector<double> by = default, bn = default, bb = default;
        Vector<double> ty = default, tn = default;
        var lanes = Vector<double>.Count;
        for (var start = 0; start < values.Length; start += PairTable.Rows * lanes)
        {
            var part = values.Slice(start, PairTable.Rows * lanes);
            var own = owns.Slice(start, PairTable.Rows * lanes);
            var yes = new Vector<double>(part);
            var no = new Vector<double>(part[lanes..]);
            var both = new Vector<double>(part[(2 * lanes)..]);
            var times = new Vector<double>(part[(3 * lanes)..]);
            var ownYes = new Vector<double>(own[lane]);
            yy = Vector.MultiplyAddEstimate(ownYes, yes, yy);
            yn = Vector.MultiplyAddEstimate(ownYes, no, yn);
            yb = Vector.MultiplyAddEstimate(ownYes, both, yb);
            yt = Vector.MultiplyAddEstimate(ownYes, times, yt);
            var ownNo = new Vector<double>(own[lanes + lane]);
            ny = Vector.MultiplyAddEstimate(ownNo, yes, ny);
            nn = Vector.MultiplyAddEstimate(ownNo, no, nn);
            nb = Vector.MultiplyAddEstimate(ownNo, both, nb);
            nt = Vector.MultiplyAddEstimate(ownNo, times, nt);
            var ownBoth = new Vector<double>(own[2 * lanes + lane]);
            by = Vector.MultiplyAddEstimate(ownBoth, yes, by);
            bn = Vector.MultiplyAddEstimate(ownBoth, no, bn);
            bb = Vector.MultiplyAddEstimate(ownBoth, both, bb);
            var ownTimes = new Vector<double>(own[3 * lanes + lane]);
            ty = Vector.MultiplyAddEstimate(ownTimes, yes, ty);
            tn = Vector.MultiplyAddEstimate(ownTimes, no, tn);
        }

        (sums[0], sums[1], sums[2], sums[3]) = (yy, yn, yb, yt);
        (sums[4], sums[5], sums[6], sums[7]) = (ny, nn, nb, nt);
        (sums[8], sums[9], sums[10], sums[11], sums[12]) = (by, bn, bb, ty, tn);
    }

    /// <summary>Does the same without vector instructions, which take many times as long if the processor has none.</summary>
    internal static void AddNodesOneByOne(ReadOnlySpan<double> values, ReadOnlySpan<double> owns, int lane,
        Span<Vector<double>> sums)
    {
        var lanes = Vector<double>.Count;
        Span<double> results = stackalloc double[NodeSums * lanes];
        for (var other = 0; other < lanes; other++)
        {
            double yy = 0, yn = 0, yb = 0, yt = 0, ny = 0, nn = 0, nb = 0, nt = 0, by = 0, bn = 0, bb = 0, ty = 0, tn = 0;
            for (var start = 0; start < values.Length; start += PairTable.Rows * lanes)
            {
                var part = values.Slice(start + other, 3 * lanes + 1);
                var own = owns.Slice(start + lane, 3 * lanes + 1);
                var (yes, no, both, times) = (part[0], part[lanes], part[2 * lanes], part[3 * lanes]);
                var (ownYes, ownNo, ownBoth, ownTimes) = (own[0], own[lanes], own[2 * lanes], own[3 * lanes]);
                yy += ownYes * yes;
                yn += ownYes * no;
                yb += ownYes * both;
                yt += ownYes * times;
                ny += ownNo * yes;
                nn += ownNo * no;
                nb += ownNo * both;
                nt += ownNo * times;
                by += ownBoth * yes;
                bn += ownBoth * no;
                bb += ownBoth * both;
                ty += ownTimes * yes;
                tn += ownTimes * no;
            }

            ReadOnlySpan<double> all = [yy, yn, yb, yt, ny, nn, nb, nt, by, bn, bb, ty, tn];
            for (var row = 0; row < all.Length; row++)
            {
                results[row * lanes + other] = all[row];
            }
        }

        for (var row = 0; row < sums.Length; row++)
        {
            sums[row] = new Vector<double>(results[(row * lanes)..]);
        }
    }
}
