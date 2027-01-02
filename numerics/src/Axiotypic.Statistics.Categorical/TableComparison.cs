// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Compares two fits of the same table.</summary>
public static class TableComparison
{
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
    /// <see cref="LogLinearSpec.Reduce"/>. Either fit can be from <see cref="LogLinear.FitRestricted"/>. The
    /// method does not fit a model again.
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
    /// explains, or the score columns cannot be distinguished at the scale given.</exception>
    public static ChiSquaredTestResult Nested(TableFit reduced, TableFit full, NestedStatistic statistic)
    {
        ArgumentNullException.ThrowIfNull(reduced);
        ArgumentNullException.ThrowIfNull(full);
        if (!Enum.IsDefined(statistic))
            throw new ArgumentOutOfRangeException(nameof(statistic), statistic, "Expected a defined statistic.");

        CheckExperiment(reduced, full, nameof(reduced));
        if (reduced.Rank >= full.Rank)
            throw new ArgumentException("The first fit does not have fewer parameters than the second.", nameof(reduced));
        if (!Contains(full, reduced))
            throw new ArgumentException("The second model does not contain the first.", nameof(reduced));

        var df = full.Rank - reduced.Rank;
        var value = statistic switch
        {
            NestedStatistic.LikelihoodRatio => LikelihoodRatio(reduced, full),
            NestedStatistic.Pearson => Pearson(reduced, full),
            _ => Score(reduced, full)
        };
        if (value > 0 && AddsUniformMainEffect(reduced, full))
            value = 0;

        return new ChiSquaredTestResult
        {
            Statistic = value,
            DegreesOfFreedom = df,
            PValue = new ChiSquaredDistribution(df).UpperProbability(value),
            SmallestExpectedCount = TensorPrimitives.Min(reduced.Poisson.FittedValues)
        };
    }

    // Without offsets or exclusions, a missing axis has equal fitted totals at every level.
    // If the observed totals agree, the reduced fit already satisfies the added margin exactly.
    // Check the integer totals because two numerical fits can differ even when the gain is zero.
    private static bool AddsUniformMainEffect(TableFit reduced, TableFit full)
    {
        var small = reduced.Spec;
        var large = full.Spec;
        if (large.Terms.Count != small.Terms.Count + 1 || large.Offset is not null
            || large.Sample.ActiveCells.Length != large.Table.Counts.Length
            || reduced.Restriction is not null || full.Restriction is not null
            || reduced.Basis.HasScores || full.Basis.HasScores
            || reduced.Rank != small.CandidateColumnCount || full.Rank != large.CandidateColumnCount)
            return false;

        // The nested hierarchies list main effects first, in table order after the intercept.
        for (var i = 1; i < large.Terms.Count && large.Terms[i].Axes is [var axis]; i++)
        {
            if (i < small.Terms.Count && small.Terms[i].Axes is [var other] && other == axis)
                continue;
            var totals = large.Table.Margin(axis);
            return !totals.AsSpan().ContainsAnyExcept(totals[0]);
        }

        return false;
    }

    /// <summary>Refuses two fits of different experiments.</summary>
    /// <param name="fit">The fit that the caller of the public member gave as <paramref name="parameter"/>.</param>
    /// <param name="other">The other fit.</param>
    /// <param name="parameter">The name of the parameter to blame.</param>
    internal static void CheckExperiment(TableFit fit, TableFit other, string parameter) =>
        CheckExperiment(fit.Spec, other.Spec, parameter);

    /// <summary>Refuses two models of different experiments.</summary>
    /// <param name="first">The model that the caller of the public member gave as <paramref name="parameter"/>.</param>
    /// <param name="second">The other model.</param>
    /// <param name="parameter">The name of the parameter to blame.</param>
    /// <param name="kind">What the message calls the two.</param>
    internal static void CheckExperiment(LogLinearSpec first, LogLinearSpec second, string parameter, string kind = "fits")
    {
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

        ArgumentException Different(string part) => new($"The two {kind} do not have the same {part}.", parameter);
    }

    // Both designs have one row for each active cell, in the same order. The smaller model is inside the larger one if each of
    // its columns is a combination of the larger model's columns. A restriction can also add a fixed part to the log means.
    // The two fixed parts can then differ only by such a combination. A model contains itself.
    internal static bool Contains(TableFit full, TableFit reduced)
    {
        if (full == reduced)
            return true;
        if (reduced.Rank > full.Rank)
            return false;

        // Compare directions of unit length. A raw score can have a large common part with the other columns.
        var basis = ColumnSpace.Orthonormal(full);
        var directions = ColumnSpace.Orthonormal(reduced);
        var vector = new double[basis.RowCount];
        for (var j = 0; j < reduced.Rank; j++)
        {
            for (var row = 0; row < vector.Length; row++)
                vector[row] = directions[row, j];

            if (!Inside(vector, 1))
                return false;
        }

        if (reduced.FixedPart.IsEmpty && full.FixedPart.IsEmpty)
            return true;

        reduced.FixedPart.CopyTo(vector);
        if (reduced.FixedPart.IsEmpty)
            Array.Clear(vector);
        var size = PinnedPrimitives.Norm<double>(vector);
        if (!full.FixedPart.IsEmpty)
        {
            size = Math.Max(size, PinnedPrimitives.Norm(full.FixedPart));
            PinnedPrimitives.Subtract(vector, full.FixedPart, vector);
        }

        return Inside(vector, size);

        bool Inside(double[] values, double size) =>
            ColumnSpace.PartOutside(basis, values) <= ColumnSpace.LargestPartOutside * size;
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
        var basis = ColumnSpace.Orthonormal(full, reduced.Poisson.FittedValues);
        var projection = new double[full.Rank];
        for (var row = 0; row < basis.RowCount; row++)
            PinnedPrimitives.MultiplyAdd(basis.RowSpan(row), reduced.Poisson.PearsonResiduals[row], projection, projection);

        return PinnedPrimitives.SumOfSquares(projection);
    }
}
