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
    /// Scores and their differences can be too small for a <see cref="double"/>, as those of a <see cref="Decimal128"/>
    /// can. They keep their digits if every score in the table is below 1e-200 in size. Beside larger scores they can
    /// lose digits or count as zero.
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
        if (NumericsNumberHelper.HasValuesBelowDouble<T>() && TryGetSmallScale(ratings, out var decimalExponent))
        {
            // Scaling up by a power of ten does not round. Every score gets the same one, so the result stays the same.
            using var scaledBuffer = new PooledBuffer<Decimal128>(ratings.Length);
            var scaled = scaledBuffer.Values;

            for (var i = 0; i < scaled.Length; i++)
            {
                scaled[i] = Decimal128.ScaleB(NumericsNumberHelper.ConvertToDecimal128(ratings[i]), decimalExponent);
            }

            return GetIntraclassCorrelation<Decimal128>(scaled, rows, columns, form);
        }

        // Raters can be so far apart that a double cannot hold the small differences between the scores of one. Those
        // differences decide how the rows vary and what is left, and adding a number to a column changes neither. So
        // measure them from an origin for each column. Only the differences between the raters need a common one.
        var compareRaters = form is not (IntraclassCorrelationForm.ConsistencySingle
            or IntraclassCorrelationForm.ConsistencyAverage);
        var origin = compareRaters ? ExactOffsets.GetOrigin(ratings) : T.Zero;
        using var buffer = new PooledBuffer<double>(ratings.Length);
        using var columnBuffer = new PooledBuffer<T>(rows);
        using var scoreBuffer = new PooledBuffer<double>(rows);
        var values = buffer.Values;
        var column = columnBuffer.Values;
        var scores = scoreBuffer.Values;
        var isFinite = true;
        var raterSquares = new ExactProductSum();
        var raterTotal = new ExactProductSum();
        var columnSquares = new ExactProductSum();

        for (var j = 0; j < columns; j++)
        {
            for (var i = 0; i < rows; i++)
            {
                column[i] = ratings[(i * columns) + j];
            }

            var columnOrigin = ExactOffsets.GetOrigin<T>(column);
            if (!ExactOffsets.TryRead(column, columnOrigin, scores))
            {
                isFinite = false;
                break;
            }

            for (var i = 0; i < rows; i++)
            {
                values[(i * columns) + j] = scores[i];
            }

            var sum = ExactDotProduct.Sum(scores, CancellationToken.None);
            var square = Multiply(sum, sum);
            columnSquares.Add(square);
            if (!compareRaters)
            {
                continue;
            }

            // For doubles and small integers both origins are zero, so the same sum serves both purposes.
            if (origin != columnOrigin)
            {
                if (!ExactOffsets.TryRead(column, origin, scores))
                {
                    isFinite = false;
                    break;
                }

                sum = ExactDotProduct.Sum(scores, CancellationToken.None);
                square = Multiply(sum, sum);
            }

            raterTotal.Add(sum);
            raterSquares.Add(square);
        }

        // The sum of squares between the raters, times the number of values.
        var betweenColumns = Subtract(Multiply(raterSquares, columns), Multiply(raterTotal, raterTotal));

        return new IntraclassCorrelationResult
        {
            Value = isFinite
                ? GetIntraclassCorrelation(values, rows, columns, betweenColumns, columnSquares, form)
                : double.NaN,
            Form = form,
        };
    }

    /// <summary>
    /// Gets the power of ten to multiply decimal scores by if all are so small that differences between them may not fit
    /// in a <see cref="double"/>.
    /// </summary>
    /// <returns><see langword="false"/> if a score is larger or missing, or if every score is zero.</returns>
    private static bool TryGetSmallScale<T>(ReadOnlySpan<T> ratings, out int decimalExponent)
        where T : struct, INumber<T>
    {
        // A Decimal128 has 34 digits. So if a score is at least this large, its difference from another is zero or at
        // least 1e-234, which a double holds with all its digits.
        var limit = T.CreateChecked(1e-200);
        var largest = T.Zero;
        decimalExponent = 0;

        foreach (var score in ratings)
        {
            var size = T.Abs(score);

            // This stops at the first score of an ordinary table that is not zero. NaN stops it too.
            if (!(size < limit))
            {
                return false;
            }

            largest = T.Max(largest, size);
        }

        if (T.IsZero(largest))
        {
            return false;
        }

        decimalExponent = ExactOffsets.GetDecimalExponent(NumericsNumberHelper.ConvertToDecimal128(largest));
        return true;
    }

    private static double GetIntraclassCorrelation(
        ReadOnlySpan<double> values,
        int rows,
        int columns,
        ExactProductSum betweenColumns,
        ExactProductSum columnSquares,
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
