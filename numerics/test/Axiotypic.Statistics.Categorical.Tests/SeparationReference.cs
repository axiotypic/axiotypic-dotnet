// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical.Tests;

/// <summary>Decides whether data are separated by trying every possible edge of the set of directions.</summary>
/// <remarks>
/// The directions that lower no observed term form a cone with flat sides. If one of them raises a term, so does an edge of
/// the cone, where all but one of the independent conditions are equalities. This needs a cone without a line in it, which
/// the caller ensures with a design of full rank. The conditions come from the likelihoods, not from the code under test.
/// </remarks>
internal static class SeparationReference
{
    /// <summary>Uses log(P[class] / P[last]) = a + b x for each other class, in the order a, b by class.</summary>
    internal static bool Nominal(int[][] counts, int[] x)
    {
        var k = counts[0].Length;
        return Exists(Differences(counts, (row, c) =>
        {
            var logit = new long[2 * (k - 1)];
            if (c < k - 1)
                (logit[2 * c], logit[2 * c + 1]) = (1, x[row]);
            return logit;
        }), []);
    }

    /// <summary>Uses log(P[class] / P[class + 1]) = a + b x, with one b.</summary>
    internal static bool Adjacent(int[][] counts, int[] x)
    {
        var k = counts[0].Length;
        return Exists(Differences(counts, (row, c) =>
        {
            var logit = new long[k];
            for (var pair = c; pair < k - 1; pair++)
            {
                logit[pair]++;
                logit[k - 1] += x[row];
            }

            return logit;
        }), []);
    }

    /// <summary>Uses log(P[≤ cut] / P[> cut]) = a + b x. With a domain, each cut has its own b and the cuts stay in order.</summary>
    internal static bool Cumulative(int[][] counts, int[] x, int[]? domain = null)
    {
        var cuts = counts[0].Length - 1;
        var terms = new List<long[]>();
        for (var i = 0; i < counts.Length; i++)
            for (var c = 0; c <= cuts; c++)
            {
                if (counts[i][c] == 0)
                    continue;
                if (c < cuts)
                    terms.Add(Cut(x[i], c));
                if (c > 0)
                    terms.Add([.. Cut(x[i], c - 1).Select(value => -value)]);
            }

        var gaps = domain is null ? [] : x.Concat(domain).SelectMany(value => Enumerable.Range(1, cuts - 1)
            .Select(c => Subtract(Cut(value, c), Cut(value, c - 1)))).ToList();
        return Exists(terms, gaps);

        long[] Cut(int value, int c)
        {
            var logit = new long[domain is null ? cuts + 1 : 2 * cuts];
            logit[c] = 1;
            logit[domain is null ? cuts : cuts + c] = value;
            return logit;
        }
    }

    private static long[] Subtract(long[] left, long[] right) => [.. left.Zip(right, (a, b) => a - b)];

    // An observed class can keep its probability only if its logit does not fall below another.
    private static List<long[]> Differences(int[][] counts, Func<int, int, long[]> logit)
    {
        var differences = new List<long[]>();
        for (var i = 0; i < counts.Length; i++)
            for (var c = 0; c < counts[i].Length; c++)
                for (var other = 0; other < counts[i].Length; other++)
                    if (counts[i][c] > 0 && other != c)
                        differences.Add(Subtract(logit(i, c), logit(i, other)));
        return differences;
    }

    private static bool Exists(List<long[]> terms, List<long[]> gaps)
    {
        var all = terms.Concat(gaps).ToArray();
        // Opposite conditions give the same equality.
        var planes = all.Select(row => row.First(value => value != 0) > 0 ? row : [.. row.Select(value => -value)])
            .DistinctBy(row => string.Join(',', row)).ToArray();
        var width = planes[0].Length;
        return Choose(0, []);

        bool Choose(int next, List<long[]> chosen)
        {
            if (chosen.Count == width - 1)
            {
                // The cofactors of an extra row are orthogonal to the others. They are all zero if those are dependent.
                var edge = Enumerable.Range(0, width).Select(j => (j % 2 == 0 ? 1 : -1)
                    * Determinant([.. chosen.Select(row => row.Where((_, column) => column != j).ToArray())])).ToArray();
                return Increases(edge) || Increases([.. edge.Select(value => -value)]);
            }

            for (var i = next; i < planes.Length; i++)
                if (Choose(i + 1, [.. chosen, planes[i]]))
                    return true;
            return false;
        }

        bool Increases(long[] direction) => all.All(row => Dot(row, direction) >= 0) && terms.Any(row => Dot(row, direction) > 0);
    }

    private static long Dot(long[] left, long[] right) => left.Zip(right, (a, b) => a * b).Sum();

    private static long Determinant(long[][] matrix) => matrix.Length == 0 ? 1 : Enumerable.Range(0, matrix.Length)
        .Where(j => matrix[0][j] != 0)
        .Sum(j => (j % 2 == 0 ? 1 : -1) * matrix[0][j]
            * Determinant([.. matrix.Skip(1).Select(row => row.Where((_, column) => column != j).ToArray())]));
}
