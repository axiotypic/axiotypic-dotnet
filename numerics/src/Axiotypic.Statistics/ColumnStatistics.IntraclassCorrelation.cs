// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class ColumnStatistics
{
    /// <summary>
    /// Gets the intraclass correlation of a table of ratings, which measures how well raters, or repeated measurements,
    /// agree.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is an estimate of the share of the variation in the scores that comes from the subjects, and not from the
    /// raters or from chance. It is 1 if the raters agree fully. It is low if the subjects are much alike, even if the
    /// raters differ little.
    /// </para>
    /// <para>
    /// The estimate can fall below zero, if the scores of one subject differ more than chance would explain. The
    /// average forms have no lower limit. <see cref="IntraclassCorrelationForm.OneWayAverage"/> and
    /// <see cref="IntraclassCorrelationForm.ConsistencyAverage"/> are negative infinity if every row has the same mean.
    /// For only two subjects and two raters, <see cref="IntraclassCorrelationForm.AgreementSingle"/> has no lower limit
    /// either. It is negative infinity if the rows have the same mean and the raters do too.
    /// </para>
    /// <para>
    /// For <see cref="IntraclassCorrelationForm.AgreementAverage"/> the estimated variation of the mean score can
    /// itself be zero or less. At zero the result is negative infinity. Below zero the formula would give a positive
    /// number for raters who disagree, so the result is NaN.
    /// </para>
    /// <para>
    /// Every result uses every value, so a missing or infinite one makes it NaN. It is also NaN if every score is the
    /// same. For the consistency forms it is NaN too if the scores of each rater are all the same. Only the consistency
    /// forms can ignore an offset between raters too large for a <see cref="double"/>.
    /// </para>
    /// <para>
    /// The sums are exact, and only the result is rounded. But a number that a <see cref="double"/> cannot hold
    /// exactly, such as a <see cref="decimal"/> of 0.1, can round when it is read. Rows of such numbers with the same
    /// mean can then differ in their last digits, and the result can be a very large negative number in place of
    /// negative infinity.
    /// </para>
    /// <para>
    /// The differences between the scores of one rater can be too small for a <see cref="double"/>, as those of a
    /// <see cref="Decimal128"/> can. They keep their digits if the differences within every rater's scores are small.
    /// Beside a rater with much larger ones they can lose digits or count as none.
    /// </para>
    /// </remarks>
    /// <param name="ratings">The table, with one subject in each row and one rater in each column. It needs at least
    /// two of each.</param>
    /// <param name="form">The kind of intraclass correlation. The kinds can differ widely, so report which one you
    /// used.</param>
    /// <exception cref="NumericsArgumentException">The tensor does not have rank two, or it has fewer than two rows
    /// or two columns.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="form"/> is not a named one.</exception>
    public static IntraclassCorrelationResult IntraclassCorrelation<T>(
        in ReadOnlyTensorSpan<T> ratings, IntraclassCorrelationForm form)
        where T : struct, INumber<T>
    {
        ValidateForm(form);
        var (rows, columns) = TensorViews.Dimensions(ratings);

        if (rows < 2 || columns < 2)
        {
            throw new NumericsArgumentException("Expected at least two rows and two columns.", nameof(ratings));
        }

        using var values = new PooledBuffer<T>(checked(rows * columns));
        ratings.FlattenTo(values.Values);
        return GetIntraclassCorrelation<T>(values.Values, rows, columns, form);
    }

    /// <summary>
    /// Gets the intraclass correlation of the ratings of several raters, which measures how well they agree.
    /// </summary>
    /// <remarks>
    /// The result is the same as that of
    /// <see cref="IntraclassCorrelation{T}(in ReadOnlyTensorSpan{T}, IntraclassCorrelationForm)"/> for a table with
    /// these columns.
    /// </remarks>
    /// <param name="raters">The scores of each of at least two raters. All must score the same subjects, at least two,
    /// in the same order.</param>
    /// <param name="form">The kind of intraclass correlation. The kinds can differ widely, so report which one you
    /// used.</param>
    /// <exception cref="ArgumentNullException"><paramref name="raters"/> or one of them is
    /// <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException">There are fewer than two raters, they differ in length, or they have
    /// fewer than two scores.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="form"/> is not a named one.</exception>
    public static IntraclassCorrelationResult IntraclassCorrelation<T>(
        IReadOnlyList<IReadOnlySeries<T>> raters, IntraclassCorrelationForm form)
        where T : struct, INumber<T>
    {
        ValidateForm(form);
        var rows = GetRowCount(raters);
        var columns = raters.Count;

        if (columns < 2)
        {
            throw new NumericsArgumentException("Expected at least two raters.", nameof(raters));
        }

        using var buffer = new PooledBuffer<T>(checked(rows * columns));
        var values = buffer.Values;

        for (var j = 0; j < columns; j++)
        {
            var scores = raters[j].AsReadOnlySpan();

            for (var i = 0; i < rows; i++)
            {
                values[(i * columns) + j] = scores[i];
            }
        }

        return GetIntraclassCorrelation<T>(values, rows, columns, form);
    }

    private static void ValidateForm(IntraclassCorrelationForm form)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(
            (uint)form, (uint)IntraclassCorrelationForm.ConsistencyAverage, nameof(form));
    }

    private static IntraclassCorrelationResult GetIntraclassCorrelation<T>(
        ReadOnlySpan<T> ratings, int rows, int columns, IntraclassCorrelationForm form)
        where T : struct, INumber<T>
    {
        // Raters can be so far apart that a double cannot hold the small differences between the scores of one. Those
        // differences decide how the rows vary and what is left, and adding a number to a column changes neither. So
        // measure them from an origin for each column. Only the differences between the raters need a common one.
        var compareRaters = form is not (IntraclassCorrelationForm.ConsistencySingle
            or IntraclassCorrelationForm.ConsistencyAverage);
        var origin = compareRaters ? ExactOffsets.GetOrigin(ratings) : T.Zero;
        using var buffer = new PooledBuffer<double>(ratings.Length);
        var values = buffer.Values;
        var (withinPower, betweenPower) = (0, 0);
        var isFinite = TryReadRaters(
            ratings, columns, origin, compareRaters, 0, 0, values, out var sums, out var hasSmallDistances);

        if (NumericsNumberHelper.HasValuesBelowDouble<T>() && isFinite && hasSmallDistances)
        {
            // These distances may have lost digits or become zero. Find the powers of ten that prevent it.
            (withinPower, betweenPower) = GetDecimalExponents(ratings, columns, origin, compareRaters);

            if (withinPower != 0 || betweenPower != 0)
            {
                _ = TryReadRaters(
                    ratings, columns, origin, compareRaters, withinPower, betweenPower, values, out sums, out _);
            }
        }

        // The sum of squares between the raters, times the number of values.
        var betweenColumns = Subtract(Multiply(sums.RaterSquares, columns), Multiply(sums.RaterTotal, sums.RaterTotal));

        return new IntraclassCorrelationResult
        {
            Value = isFinite
                ? GetIntraclassCorrelation(
                    values, rows, columns, betweenColumns, sums.ColumnSquares, withinPower, betweenPower, form)
                : double.NaN,
            Form = form,
        };
    }

    /// <summary>
    /// Reads the scores of each rater as distances from an origin for that rater, and adds them up. Each is multiplied
    /// by ten to the power of <paramref name="withinPower"/>. If <paramref name="compareRaters"/> is true, adds them up
    /// from <paramref name="origin"/> too, multiplied by ten to the power of <paramref name="betweenPower"/>.
    /// <paramref name="hasSmallDistances"/> says whether the distances from either kind of origin are all so small that
    /// they may need scaling.
    /// </summary>
    /// <returns><see langword="false"/> if a distance is not finite.</returns>
    private static bool TryReadRaters<T>(
        ReadOnlySpan<T> ratings,
        int columns,
        T origin,
        bool compareRaters,
        int withinPower,
        int betweenPower,
        Span<double> values,
        out (ExactProductSum ColumnSquares, ExactProductSum RaterSquares, ExactProductSum RaterTotal) sums,
        out bool hasSmallDistances)
        where T : struct, INumber<T>
    {
        var rows = ratings.Length / columns;
        using var columnBuffer = new PooledBuffer<T>(rows);
        using var scoreBuffer = new PooledBuffer<double>(rows);
        var column = columnBuffer.Values;
        var scores = scoreBuffer.Values;
        var (largestWithin, largestBetween) = (0.0, 0.0);
        sums = default;
        hasSmallDistances = false;

        for (var j = 0; j < columns; j++)
        {
            CopyColumn(ratings, columns, j, column);
            var columnOrigin = ExactOffsets.GetOrigin<T>(column);

            if (!TryReadScores(column, columnOrigin, withinPower, scores, ref largestWithin))
            {
                return false;
            }

            for (var i = 0; i < rows; i++)
            {
                values[(i * columns) + j] = scores[i];
            }

            var sum = ExactDotProduct.Sum(scores, CancellationToken.None);
            var square = Multiply(sum, sum);
            sums.ColumnSquares.Add(square);
            if (!compareRaters)
            {
                continue;
            }

            // For doubles and small integers both origins are zero, so the same sum serves both purposes.
            if (origin != columnOrigin || withinPower != betweenPower)
            {
                if (!TryReadScores(column, origin, betweenPower, scores, ref largestBetween))
                {
                    return false;
                }

                sum = ExactDotProduct.Sum(scores, CancellationToken.None);
                square = Multiply(sum, sum);
            }
            else
            {
                largestBetween = Math.Max(largestBetween, largestWithin);
            }

            sums.RaterTotal.Add(sum);
            sums.RaterSquares.Add(square);
        }

        hasSmallDistances = largestWithin < DoubleConstants.SmallestPreciseScale
            || (compareRaters && largestBetween < DoubleConstants.SmallestPreciseScale);
        return true;
    }

    /// <summary>
    /// Reads scores as distances from an origin, multiplied by a power of ten if it is not zero. Raises
    /// <paramref name="largest"/> to the largest distance, for a type that may need scaling.
    /// </summary>
    private static bool TryReadScores<T>(
        ReadOnlySpan<T> scores, T origin, int decimalExponent, Span<double> distances, ref double largest)
        where T : struct, INumber<T>
    {
        if (decimalExponent != 0)
        {
            ExactOffsets.ReadScaled(scores, origin, decimalExponent, distances);
            return true;
        }

        if (!ExactOffsets.TryRead(scores, origin, distances))
        {
            return false;
        }

        if (NumericsNumberHelper.HasValuesBelowDouble<T>())
        {
            largest = Math.Max(largest, Math.Abs(TensorPrimitives.MaxMagnitude<double>(distances)));
        }

        return true;
    }

    /// <summary>
    /// Gets the powers of ten to multiply tiny distances by: one for those of each rater's scores from an origin for
    /// that rater, and one for those of all scores from a common origin. Either is zero if those need no scaling.
    /// </summary>
    private static (int Within, int Between) GetDecimalExponents<T>(
        ReadOnlySpan<T> ratings, int columns, T origin, bool compareRaters)
        where T : struct, INumber<T>
    {
        using var columnBuffer = new PooledBuffer<T>(ratings.Length / columns);
        var column = columnBuffer.Values;
        var largest = Decimal128.Zero;

        for (var j = 0; j < columns; j++)
        {
            CopyColumn(ratings, columns, j, column);
            largest = Decimal128.Max(
                largest, ExactOffsets.GetLargestDistance(column, ExactOffsets.GetOrigin<T>(column)));
        }

        return (
            ExactOffsets.GetDecimalExponent(largest),
            compareRaters ? ExactOffsets.GetDecimalExponent(ExactOffsets.GetLargestDistance(ratings, origin)) : 0);
    }

    private static void CopyColumn<T>(ReadOnlySpan<T> ratings, int columns, int index, Span<T> column)
    {
        for (var i = 0; i < column.Length; i++)
        {
            column[i] = ratings[(i * columns) + index];
        }
    }

    private static double GetIntraclassCorrelation(
        ReadOnlySpan<double> values,
        int rows,
        int columns,
        ExactProductSum betweenColumns,
        ExactProductSum columnSquares,
        int withinPower,
        int betweenPower,
        IntraclassCorrelationForm form)
    {
        // Three ways to split the same total: every value alone, a sum for each row, and a sum for each column.
        var squares = ExactDotProduct.Compute(values, values);
        var rowSquares = new ExactProductSum();
        var total = new ExactProductSum();

        for (var i = 0; i < rows; i++)
        {
            var sum = ExactDotProduct.Sum(values.Slice(i * columns, columns), CancellationToken.None);
            total.Add(sum);
            rowSquares.Add(Multiply(sum, sum));
        }

        // The other sums of squares of an analysis of variance, each times the number of values. No division is needed.
        var scaledRowSquares = Multiply(rowSquares, rows);
        var totalSquare = Multiply(total, total);
        var betweenRows = Subtract(scaledRowSquares, totalSquare);
        var residual = Subtract(
            Subtract(Multiply(Multiply(squares, rows), columns), scaledRowSquares),
            Subtract(Multiply(columnSquares, columns), totalSquare));

        // Each of these is a sum of squares, so it has its power of ten twice. Give all three the larger power. The
        // result does not depend on it.
        if (withinPower != betweenPower)
        {
            var power = Math.Max(withinPower, betweenPower);
            var scale = ExactProductSum.FromFixedPoint(ExactUnits.PowerOfTen(2 * (power - withinPower)), 0);
            betweenRows.Multiply(scale);
            residual.Multiply(scale);
            betweenColumns.Multiply(
                ExactProductSum.FromFixedPoint(ExactUnits.PowerOfTen(2 * (power - betweenPower)), 0));
        }

        var withinRows = residual;
        withinRows.Add(betweenColumns);

        // The mean squares, all times the same number, which cancels. Between is the mean square of the rows, and noise
        // is that of the rows' own differences. Shift is what differences between the raters add to the mean of a row.
        var between = Multiply(Multiply(betweenRows, rows), columns - 1);
        var noise = form is IntraclassCorrelationForm.OneWaySingle or IntraclassCorrelationForm.OneWayAverage
            ? Multiply(withinRows, rows - 1)
            : Multiply(residual, rows);
        var shift = form is IntraclassCorrelationForm.AgreementSingle or IntraclassCorrelationForm.AgreementAverage
            ? Subtract(Multiply(betweenColumns, rows - 1), residual)
            : default;

        var numerator = Subtract(between, noise);
        var denominator = between;
        denominator.Add(shift);

        if (form <= IntraclassCorrelationForm.ConsistencySingle)
        {
            // One rater has k times the noise and shift of the mean of k raters. This is k times the average form's
            // denominator less k - 1 times the numerator.
            denominator = Multiply(shift, columns);
            denominator.Add(between);
            denominator.Add(Multiply(noise, columns - 1));
        }

        return denominator.Sign switch
        {
            > 0 => numerator.GetSum(in denominator),
            0 when numerator.Sign < 0 => double.NegativeInfinity,
            _ => double.NaN,
        };
    }

    private static ExactProductSum Multiply(ExactProductSum left, in ExactProductSum right)
    {
        left.Multiply(in right);
        return left;
    }

    private static ExactProductSum Multiply(ExactProductSum sum, int factor)
    {
        sum.Multiply(factor);
        return sum;
    }

    private static ExactProductSum Subtract(ExactProductSum left, ExactProductSum right)
    {
        right.Multiply(-1.0);
        left.Add(right);
        return left;
    }
}
