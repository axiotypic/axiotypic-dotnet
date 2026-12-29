// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Compares two fits of the same table.</summary>
public static class TableComparison
{
    // The longest part of a unit column of the smaller model that can lie outside the larger model. In tables of up to 540
    // cells, it was below 1e-13 for nested models and above 0.3 for others.
    private const double LargestPartOutside = 1e-10;

    /// <summary>Tests a model against a larger one that contains it.</summary>
    /// <param name="reduced">The fit of the smaller model, which is the null hypothesis.</param>
    /// <param name="full">The fit of the larger model.</param>
    /// <param name="statistic">The statistic to use.</param>
    /// <returns>
    /// The statistic with its chi-squared probability. The degrees of freedom are the difference between the ranks. The
    /// smallest expected count is that of the smaller model.
    /// </returns>
    /// <remarks>
    /// <para>
    /// Both fits must have the same axis objects in the same order, and the same counts, support, sampling plan and offsets.
    /// The method compares the two sets of fitted columns, so the models can have different codings and need not come from
    /// <see cref="Modeling.Tables.LogLinearSpec.Reduce"/>. It does not fit a model again.
    /// </para>
    /// <para>
    /// The probability is for large samples. It can be poor if the expected counts are small. It is not valid if the data
    /// suggested the comparison, because the search for a model also makes some statistics large.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The fits do not describe the same experiment, or the larger model does not contain
    /// the smaller one and at least one more parameter.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The statistic is not defined.</exception>
    /// <exception cref="InvalidOperationException">The larger model fits worse than the smaller one by more than rounding
    /// explains. A fit with a large tolerance can cause that.</exception>
    public static ChiSquaredTestResult Nested(TableFit reduced, TableFit full, NestedStatistic statistic)
    {
        ArgumentNullException.ThrowIfNull(reduced);
        ArgumentNullException.ThrowIfNull(full);
        if (!Enum.IsDefined(statistic))
            throw new ArgumentOutOfRangeException(nameof(statistic), statistic, "Expected a defined statistic.");

        CheckExperiment(reduced, full);
        CheckNesting(reduced.Basis.Matrix, full.Basis.Matrix);
        var df = full.Rank - reduced.Rank;
        var value = statistic switch
        {
            NestedStatistic.LikelihoodRatio => LikelihoodRatio(reduced, full),
            NestedStatistic.Pearson => Pearson(reduced, full),
            _ => Score(reduced, full)
        };

        return new ChiSquaredTestResult
        {
            Statistic = value,
            DegreesOfFreedom = df,
            PValue = new ChiSquaredDistribution(df).UpperProbability(value),
            SmallestExpectedCount = TensorPrimitives.Min(reduced.Poisson.FittedValues)
        };
    }

    private static void CheckExperiment(TableFit reduced, TableFit full)
    {
        var (first, second) = (reduced.Spec, full.Spec);
        if (!first.Table.Axes.SequenceEqual(second.Table.Axes))
            throw Different("axes");
        if (!first.Table.Counts.SequenceEqual(second.Table.Counts))
            throw Different("counts");
        for (var cell = 0; cell < first.Table.Counts.Length; cell++)
        {
            if (first.Table.Support[cell] != second.Table.Support[cell])
                throw Different("support");
            if ((first.Offset?.Values[cell] ?? 0) != (second.Offset?.Values[cell] ?? 0))
                throw Different("offsets");
        }

        if (first.Sample.Kind != second.Sample.Kind || !first.Sample.FixedAxes.SequenceEqual(second.Sample.FixedAxes))
            throw Different("sampling plan");

        static ArgumentException Different(string part) =>
            new($"The two fits do not have the same {part}.", nameof(reduced));
    }

    // Both designs have one row for each active cell, in the same order. The smaller model is inside the larger one if each of
    // its columns is a combination of the larger model's columns.
    private static void CheckNesting(DesignMatrix reduced, DesignMatrix full)
    {
        if (reduced.ColumnCount >= full.ColumnCount)
            throw new ArgumentException("The first fit does not have fewer parameters than the second.", nameof(reduced));

        var (rows, columns) = (full.RowCount, full.ColumnCount);
        var basis = Orthonormal(full, null);
        var column = new double[rows];
        var inside = new double[columns];
        for (var j = 0; j < reduced.ColumnCount; j++)
        {
            for (var row = 0; row < rows; row++)
                column[row] = reduced[row, j];

            TensorPrimitives.Divide(column, TensorPrimitives.Norm(column), column);
            Array.Clear(inside);
            for (var row = 0; row < rows; row++)
                TensorPrimitives.MultiplyAdd(basis.RowSpan(row), column[row], inside, inside);
            for (var row = 0; row < rows; row++)
                column[row] -= TensorPrimitives.Dot(basis.RowSpan(row), inside);

            if (!(TensorPrimitives.Norm(column) <= LargestPartOutside))
                throw new ArgumentException("The second model does not contain the first.", nameof(reduced));
        }
    }

    // This has the rounding allowance of Regression's LikelihoodRatioTest. That test needs one response object for both fits.
    internal static double LikelihoodRatio(TableFit reduced, TableFit full)
    {
        var difference = reduced.Deviance - full.Deviance;
        var allowance = (1e-12 * Math.Max(1, reduced.Deviance)) + Rounding(reduced) + Rounding(full);
        if (difference < -allowance)
            throw new InvalidOperationException("The larger model has a worse fit. Check the numerical convergence.");

        return Math.Max(0, difference);

        // An error of e in a log mean changes the deviance by 2e times the difference between the count and the mean.
        static double Rounding(TableFit fit)
        {
            var sum = 0.0;
            foreach (var cell in fit.Basis.Design.RowToCell)
                sum += Math.Abs(fit.Spec.Table.Counts[cell] - fit.FittedCounts[cell]);

            return 1e-13 * sum;
        }
    }

    private static double Pearson(TableFit reduced, TableFit full)
    {
        var sum = 0.0;
        for (var row = 0; row < reduced.Poisson.FittedValues.Length; row++)
        {
            var small = reduced.Poisson.FittedValues[row];
            var difference = full.Poisson.FittedValues[row] - small;
            sum += difference / small * difference;
        }

        return sum;
    }

    // With W the smaller model's fitted counts, let Q be an orthonormal basis of √W X for the larger model. The score statistic
    // is the squared length of Qᵀ r, where r has the smaller model's Pearson residuals. The part of r inside the smaller model
    // is zero at its maximum, and the fixed totals are in that part, so the sampling plan does not change the statistic.
    private static double Score(TableFit reduced, TableFit full)
    {
        var basis = Orthonormal(full.Basis.Matrix, reduced.Poisson.FittedValues);
        var projection = new double[full.Rank];
        for (var row = 0; row < basis.RowCount; row++)
            TensorPrimitives.MultiplyAdd(basis.RowSpan(row), reduced.Poisson.PearsonResiduals[row], projection, projection);

        return TensorPrimitives.SumOfSquares(projection);
    }

    private static NumericMatrix<double> Orthonormal(DesignMatrix design, ReadOnlySpan<double> weights)
    {
        var (rows, columns) = (design.RowCount, design.ColumnCount);
        var values = new double[checked(rows * columns)];
        for (var row = 0; row < rows; row++)
        {
            var target = values.AsSpan(row * columns, columns);
            if (weights.IsEmpty)
                design.RowSpan(row).CopyTo(target);
            else
                TensorPrimitives.Multiply(design.RowSpan(row), Math.Sqrt(weights[row]), target);
        }

        return QrFactorization.Create(new ReadOnlyTensorSpan<double>(values, [rows, columns])).GetQ();
    }
}
