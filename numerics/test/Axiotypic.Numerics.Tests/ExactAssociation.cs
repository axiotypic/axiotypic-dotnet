// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Numerics;

/// <summary>
/// Computes measures of association from their textbook definitions without rounding. Only a square root is rounded,
/// far beyond the digits of a <see cref="double"/>. Each is <see langword="null"/> where it is undefined.
/// </summary>
internal static class ExactAssociation
{
    /// <summary>Gets Kendall's tau-b by comparing every two pairs.</summary>
    public static ExactFraction? KendallCorrelation(double[] x, double[] y)
    {
        var (sum, differX, differY) = (0L, 0L, 0L);

        for (var i = 0; i < x.Length; i++)
        {
            for (var j = 0; j < i; j++)
            {
                var (signX, signY) = (x[i].CompareTo(x[j]), y[i].CompareTo(y[j]));
                sum += signX * signY;
                differX += Math.Abs(signX);
                differY += Math.Abs(signY);
            }
        }

        return Correlation(sum, differX, differY);
    }

    /// <summary>
    /// Gets the square of the distance correlation from the full tables of distances, or its bias-corrected form.
    /// </summary>
    public static ExactFraction? SquaredDistanceCorrelation(double[] x, double[] y, bool isCorrected)
    {
        var a = GetCenteredDistances(x, isCorrected);
        var b = GetCenteredDistances(y, isCorrected);
        return Correlation(SumProducts(a, b), SumProducts(a, a), SumProducts(b, b));
    }

    /// <summary>Gets the square of the correlation ratio.</summary>
    public static ExactFraction? SquaredCorrelationRatio(int[] groups, double[] values)
    {
        var numbers = ToWholeNumbers(values);
        var sum = Sum(numbers);
        ExactFraction total = new((numbers.Length * Sum(numbers.Select(v => v * v))) - (sum * sum), numbers.Length);

        if (total.Numerator.IsZero)
        {
            return null;
        }

        var squaredSums = groups.Zip(numbers)
            .GroupBy(p => p.First, p => p.Second)
            .Select(g => new ExactFraction(BigInteger.Pow(Sum(g), 2), g.Count()))
            .Aggregate((left, right) => left + right);

        return (squaredSums - new ExactFraction(sum * sum, numbers.Length)) / total;
    }

    /// <summary>Gets the sample covariance of every two columns.</summary>
    public static ExactFraction[][] CovarianceMatrix(double[][] columns)
    {
        var rows = columns[0].Length;
        var values = Array.ConvertAll(columns, column => Array.ConvertAll(column, v => Reduce(v)));
        var means = Array.ConvertAll(values, v => Reduce(v.Aggregate((a, b) => a + b) / rows));
        var indexes = Enumerable.Range(0, columns.Length).ToArray();

        return Array.ConvertAll(indexes, i => Array.ConvertAll(indexes, j =>
            Reduce(values[i].Zip(values[j], (x, y) => (x - means[i]) * (y - means[j])).Aggregate((a, b) => a + b)
                / (rows - 1))));
    }

    /// <summary>
    /// Gets the partial correlation of two columns by taking the others out of their covariance one at a time.
    /// </summary>
    public static ExactFraction? PartialCorrelation(double[][] columns, int i, int j)
    {
        var left = CovarianceMatrix(columns);

        for (var k = 0; k < columns.Length; k++)
        {
            // Nothing is left of a column that the earlier ones determine, so it takes nothing out.
            if (k == i || k == j || left[k][k].Numerator.IsZero)
            {
                continue;
            }

            var before = Array.ConvertAll(left, row => row.ToArray());

            for (var a = 0; a < columns.Length; a++)
            {
                for (var b = 0; b < columns.Length; b++)
                {
                    left[a][b] = Reduce(before[a][b] - (before[a][k] * before[k][b] / before[k][k]));
                }
            }
        }

        return left[i][i].Numerator.IsZero || left[j][j].Numerator.IsZero
            ? null
            : left[i][j] / ExactFraction.Sqrt(left[i][i] * left[j][j]);
    }

    /// <summary>Gets Lin's concordance correlation from the means, variances and covariance, with divisor n.</summary>
    public static ExactFraction? ConcordanceCorrelation(ExactFraction[] x, ExactFraction[] y)
    {
        var (meanX, meanY) = (Mean(x), Mean(y));
        var gap = meanX - meanY;
        var denominator = Mean(x.Select(v => (v - meanX) * (v - meanX)))
            + Mean(y.Select(v => (v - meanY) * (v - meanY)))
            + (gap * gap);

        return denominator.Numerator.IsZero
            ? null
            : 2L * Mean(x.Zip(y, (v, w) => (v - meanX) * (w - meanY))) / denominator;
    }

    /// <summary>
    /// Gets an intraclass correlation from the mean squares, as Shrout and Fleiss (1979) define them. The first index
    /// is the subject and the second the rater.
    /// </summary>
    /// <returns>The numerator and the denominator, which can be zero or negative.</returns>
    public static (ExactFraction Numerator, ExactFraction Denominator) IntraclassCorrelation(
        ExactFraction[][] ratings, IntraclassCorrelationForm form)
    {
        long n = ratings.Length;
        long k = ratings[0].Length;
        var rows = Array.ConvertAll(ratings, row => Mean(row));
        var columns = Enumerable.Range(0, (int)k).Select(j => Mean(ratings.Select(row => row[j]))).ToArray();
        var mean = Mean(rows);

        var bms = k * Sum(rows.Select(r => Square(r - mean))) / (n - 1);
        var jms = n * Sum(columns.Select(c => Square(c - mean))) / (k - 1);
        var wms = Sum(ratings.SelectMany((row, i) => row.Select(v => Square(v - rows[i])))) / (n * (k - 1));
        var ems = Sum(ratings.SelectMany((row, i) => row.Select((v, j) => Square(v - rows[i] - columns[j] + mean))))
            / ((n - 1) * (k - 1));

        return form switch
        {
            IntraclassCorrelationForm.OneWaySingle => (bms - wms, bms + ((k - 1) * wms)),
            IntraclassCorrelationForm.AgreementSingle =>
                (bms - ems, bms + ((k - 1) * ems) + (k * (jms - ems) / n)),
            IntraclassCorrelationForm.ConsistencySingle => (bms - ems, bms + ((k - 1) * ems)),
            IntraclassCorrelationForm.OneWayAverage => (bms - wms, bms),
            IntraclassCorrelationForm.AgreementAverage => (bms - ems, bms + ((jms - ems) / n)),
            _ => (bms - ems, bms),
        };
    }

    private static ExactFraction Square(ExactFraction value)
    {
        return value * value;
    }

    private static ExactFraction Sum(IEnumerable<ExactFraction> values)
    {
        return values.Aggregate(ExactFraction.Zero, (sum, value) => Reduce(sum + value));
    }

    private static ExactFraction Mean(IEnumerable<ExactFraction> values)
    {
        var numbers = values.ToArray();
        return Reduce(Sum(numbers) / numbers.LongLength);
    }

    // Without this the numbers would double in length at every step, and a double of zero starts with 324 digits.
    private static ExactFraction Reduce(ExactFraction value)
    {
        var divisor = BigInteger.GreatestCommonDivisor(value.Numerator, value.Denominator);
        return new ExactFraction(value.Numerator / divisor, value.Denominator / divisor);
    }

    /// <summary>
    /// Gets the table of centered distances, row by row, times a whole number that leaves no fractions. The number
    /// cancels in a correlation.
    /// </summary>
    private static BigInteger[] GetCenteredDistances(double[] values, bool isCorrected)
    {
        var numbers = ToWholeNumbers(values);
        var n = numbers.Length;
        var sums = Array.ConvertAll(numbers, v => Sum(numbers.Select(w => BigInteger.Abs(v - w))));
        var total = Sum(sums);

        // Plain centering divides the sum of a row by n and the total by n². The corrected kind divides them by n - 2
        // and (n - 1)(n - 2), and leaves the diagonal at zero.
        BigInteger rowFactor = isCorrected ? n - 1 : n;
        var factor = isCorrected ? rowFactor * (n - 2) : rowFactor * n;
        var centered = new BigInteger[n * n];

        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                if (i != j || !isCorrected)
                {
                    centered[(i * n) + j] = (factor * BigInteger.Abs(numbers[i] - numbers[j]))
                        - (rowFactor * (sums[i] + sums[j])) + total;
                }
            }
        }

        return centered;
    }

    private static BigInteger SumProducts(BigInteger[] a, BigInteger[] b)
    {
        return Sum(a.Zip(b, (left, right) => left * right));
    }

    private static ExactFraction? Correlation(BigInteger products, BigInteger squaresX, BigInteger squaresY)
    {
        return squaresX.IsZero || squaresY.IsZero
            ? null
            : new ExactFraction(products, 1) / ExactFraction.Sqrt(new(squaresX * squaresY, 1));
    }

    /// <summary>Gets the values as whole numbers of a fraction that they all share.</summary>
    private static BigInteger[] ToWholeNumbers(double[] values)
    {
        // Each denominator is a power of two, so the largest is a multiple of the others.
        var fractions = Array.ConvertAll(values, v => (ExactFraction)v);
        var parts = fractions.Max(f => f.Denominator);
        return Array.ConvertAll(fractions, f => f.Numerator * (parts / f.Denominator));
    }

    private static BigInteger Sum(IEnumerable<BigInteger> values)
    {
        return values.Aggregate(BigInteger.Zero, (sum, value) => sum + value);
    }
}
