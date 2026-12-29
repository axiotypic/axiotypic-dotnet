// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>
/// An F-test of one term of a Gaussian regression that has not been run yet. It gives the chance that the test finds the
/// effect that you assume, and the size that a study needs.
/// </summary>
/// <remarks>
/// <para>
/// The plan is a specification whose response holds the mean that you expect in each row. It says who will be in the study,
/// so groups can have different sizes and predictors can overlap. A size is a number of copies of these rows. For an outcome
/// with the same standard deviation in two equal groups, this gives the same power as <see cref="PlannedTTest"/>.
/// </para>
/// <para>
/// Get the expected means from other evidence or from what would matter in practice. Do not use the estimates of a study to
/// get the power of the same study. That number only restates the p-value. See Hoenig and Heisey,
/// <see href="https://doi.org/10.1198/000313001300339897">The abuse of power</see> (2001).
/// </para>
/// <para>
/// The calculation fits the model without the term to the expected means. The sum of the squared residuals, divided by the
/// variance of the noise, is the noncentrality of a <see cref="NoncentralFDistribution"/>. The result is exact for
/// independent normal errors with one standard deviation, and for predictors with the planned values. If the values that you
/// find differ, so does the power.
/// </para>
/// </remarks>
/// <example>
/// One pupil in three will get a new lesson. Each pupil has an earlier score, and 10 more points in it go with 6 more now. A
/// gain of 5 points would matter. Among pupils with the same earlier score and lesson, scores have a standard deviation of 8.
/// <code>
/// using Axiotypic.DataFrames;
/// using Axiotypic.Statistics.Modeling;
/// using Axiotypic.Statistics.Regression;
/// using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;
///
/// // One copy of the plan has nine pupils.
/// double[] scores = [40, 50, 60, 40, 50, 60, 40, 50, 60];
/// double[] lessons = [1, 1, 1, 0, 0, 0, 0, 0, 0];
/// double[] means = [.. scores.Zip(lessons, (score, lesson) => 20 + (0.6 * score) + (5 * lesson))];
///
/// var earlier = Series.Create(scores, name: "earlier");
/// var lesson = Series.Create(lessons, name: "lesson");
/// var plan = Gaussian(Series.Create(means, name: "score")).On(Intercept + earlier + lesson);
///
/// var test = PlannedTermTest.Create(plan, plan.Design.Schema.Term("lesson"), standardDeviation: 8);
/// double power = test.GetPower(size: 5);              // 0.489 with 45 pupils
/// int? copies = test.FindSize(target: 0.8).Size;      // 11, which is 99 pupils
/// </code>
/// In F#:
/// <code language="fsharp">
/// open Axiotypic.DataFrames
/// open Axiotypic.Statistics.Modeling
/// open Axiotypic.Statistics.Regression
/// open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula
///
/// // One copy of the plan has nine pupils.
/// let scores = [| 40.; 50.; 60.; 40.; 50.; 60.; 40.; 50.; 60. |]
/// let lessons = [| 1.; 1.; 1.; 0.; 0.; 0.; 0.; 0.; 0. |]
/// let means = Array.map2 (fun score lesson -> 20. + 0.6 * score + 5. * lesson) scores lessons
///
/// let earlier = Series.Create(scores, name = "earlier")
/// let lesson = Series.Create(lessons, name = "lesson")
/// let plan = Gaussian(Series.Create(means, name = "score")).On(Intercept + Effect earlier + Effect lesson)
///
/// let test = PlannedTermTest.Create(plan, plan.Design.Schema.Term "lesson", standardDeviation = 8.0)
/// let power = test.GetPower 5            // 0.489 with 45 pupils
/// let copies = test.FindSize(0.8).Size   // 11, which is 99 pupils
/// </code>
/// </example>
public sealed class PlannedTermTest
{
    // The most that the distributions accept.
    private const double LargestDegreesOfFreedom = 1e15;
    private const double LargestNoncentrality = 1e15;

    // The largest part of the standard deviation that the expected means can add because the model misses them. It raises the
    // variance of the noise by at most one part in 1e8.
    private const double LargestMiss = 1e-4;

    // Means from coefficients are rounded, so a term that does nothing can seem to make a difference. This part of the length of
    // the means and offsets is four roundings, which is more than nearly all such differences.
    private const double Rounding = 4.0 * RegressionRounding.UnitRoundoff;

    private readonly int _rows;
    private readonly int _rank;
    private readonly int _restrictions;

    // The distance of the expected means from those that the smaller model can give, in standard deviations.
    private readonly double _distance;

    private PlannedTermTest(
        Term term, GaussianFit full, GaussianFit reduced, Scaled means, double standardDeviation, double level)
    {
        (Term, StandardDeviation, Level) = (term, standardDeviation, level);
        (_rows, _rank, _restrictions) = (full.ObservationCount, full.Rank, full.Rank - reduced.Rank);

        var residuals = reduced.Solution.ScaledResidualNorm;
        if (residuals.Value == 0.0)
        {
            return;
        }

        // The difference between the residuals of the two models leaves out what both miss.
        var difference = reduced.Solution.RelativeResidualDifference(full.Solution);
        _distance = difference * residuals.Ratio(means) <= Rounding ? 0.0
            : difference * residuals.Ratio(new Scaled(standardDeviation, 0));
    }

    /// <summary>Gets the term that the test is about.</summary>
    public Term Term { get; }

    /// <summary>Gets the standard deviation that the plan assumes for the outcome around its mean in each row.</summary>
    public double StandardDeviation { get; }

    /// <summary>Gets the p-value at or below which the result counts as significant.</summary>
    public double Level { get; }

    // Copies add rows but no coefficients. If there are as many coefficients as rows, one copy leaves nothing to estimate the
    // noise from.
    private int SmallestSize => _rows > _rank ? 1 : 2;

    // This stays the same for any number of copies.
    private double ExplainedShare
    {
        get
        {
            var ratio = _distance / Math.Sqrt(_rows);
            return ratio > 1.0 ? 1.0 / (1.0 + (1.0 / ratio / ratio)) : ratio * ratio / (1.0 + (ratio * ratio));
        }
    }

    /// <summary>
    /// Plans <see cref="GaussianFit.CompareNested"/> for the model with and without a term. <see cref="GaussianFit.WaldTest"/>
    /// for all the coefficients of the term is the same test, and so is the two-sided t-test of a term with one coefficient.
    /// </summary>
    /// <param name="plan">
    /// The planned rows and the model that you will fit to them, with the expected means as its response. To get the means
    /// from coefficients, use <see cref="RegressionSpec.PredictMean(CoefficientVector)"/>.
    /// </param>
    /// <param name="term">A term from the design of the plan. The model must have another term.</param>
    /// <param name="standardDeviation">
    /// The standard deviation of the outcome around its mean in each row. It is smaller than that of all the outcomes together,
    /// because the predictors explain some of the differences between rows.
    /// </param>
    /// <param name="level">The significance level. A p-value at or below it counts as significant.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// The plan is not a Gaussian regression with fixed effects, or its model cannot be fitted to its rows. The model cannot
    /// give the expected means. The term is not from this plan, is its only term, or is part of an interaction in it.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The standard deviation is not positive and finite, or the level is
    /// below 1e-12 or not below 0.5.</exception>
    /// <example>
    /// Give the coefficients instead of the means.
    /// <code>
    /// // These numbers are only a placeholder with one value for each pupil.
    /// var rows = Gaussian(Series.Create(new double[9], name: "score")).On(Intercept + earlier + lesson);
    /// var coefficients = rows.Design.Schema.BindCoefficients([20, 0.6, 5]);
    /// var plan = rows.WithResponse(Response.Gaussian(rows.PredictMean(coefficients)));
    /// </code>
    /// In F#:
    /// <code language="fsharp">
    /// let blank = Series.Create(Array.zeroCreate&lt;float&gt; 9, name = "score")
    /// let rows = Gaussian(blank).On(Intercept + Effect earlier + Effect lesson)
    /// let coefficients = rows.Design.Schema.BindCoefficients(ReadOnlySpan [| 20.; 0.6; 5. |])
    /// let plan = rows.WithResponse(Response.Gaussian(ReadOnlySpan(rows.PredictMean coefficients)))
    /// </code>
    /// </example>
    public static PlannedTermTest Create(RegressionSpec plan, Term term, double standardDeviation, double level = 0.05)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(term);
        PlannedStudy.ValidatePositive(standardDeviation, nameof(standardDeviation));
        PlannedStudy.ValidateLevel(level);

        if (plan.Response is not GaussianResponse || plan.Varying.Count != 0)
        {
            throw new ArgumentException(
                "Supply a specification with a Gaussian response and without coefficients that vary by group.", nameof(plan));
        }

        var means = Measure(plan);
        if (plan.Without(term).Design.Schema.Terms[0].Kind == TermKind.Intercept)
        {
            plan = Center(plan);
        }

        var reduced = plan.Without(term);
        var full = Fit(plan);
        if (DescribeMiss(full, standardDeviation) is { } miss)
        {
            throw new ArgumentException(miss, nameof(plan));
        }

        return new PlannedTermTest(term, full, Fit(reduced), means, standardDeviation, level);
    }

    /// <summary>Gets the chance that the test is significant if the plan is right.</summary>
    /// <remarks>If the term makes no difference to the expected means, the result is the level.</remarks>
    /// <param name="size">The number of copies of the planned rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">The size is less than one, or it is one and the rows leave no degrees of
    /// freedom to estimate the noise.</exception>
    public double GetPower(int size = 1)
    {
        ValidateSize(size, nameof(size));
        return GetPowerUnchecked(size);
    }

    /// <summary>
    /// Gets the power, with everything that it was calculated from. For a term with one coefficient, it also gives the chance
    /// that a significant estimate has the wrong sign and how much a significant estimate exaggerates on average.
    /// </summary>
    /// <param name="size">The number of copies of the planned rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">The size is less than one, or it is one and the rows leave no degrees of
    /// freedom to estimate the noise.</exception>
    public PlannedTermTestResult GetResult(int size = 1)
    {
        ValidateSize(size, nameof(size));
        var (wrongSign, exaggeration) = (double.NaN, double.NaN);
        if (_restrictions == 1 && _distance > 0.0)
        {
            // The square of the t statistic is the F statistic. Its effect in standard errors is the root of the noncentrality.
            var estimate = PlannedTTest.FromStandardError(
                Math.Min(_distance * Math.Sqrt(size), LargestNoncentrality), 1.0, GetDegreesOfFreedom(size), level: Level);
            (wrongSign, exaggeration) = (estimate.WrongSignRate, estimate.Exaggeration);
        }

        return new PlannedTermTestResult
        {
            Test = ToString(),
            Size = size,
            RowCount = (long)size * _rows,
            NumeratorDegreesOfFreedom = _restrictions,
            DenominatorDegreesOfFreedom = ((long)size * _rows) - _rank,
            Level = Level,
            StandardDeviation = StandardDeviation,
            Noncentrality = GetNoncentrality(size),
            ExplainedShare = ExplainedShare,
            Power = GetPowerUnchecked(size),
            WrongSignRate = wrongSign,
            Exaggeration = exaggeration,
        };
    }

    /// <summary>Finds the fewest copies of the planned rows with which the test finds the effect with the given chance.</summary>
    /// <remarks>
    /// The study grows by all the rows of the plan at a time. For a finer answer, plan with fewer rows. For example, two groups
    /// of the same size need only two rows, one for each group.
    /// </remarks>
    /// <param name="target">The chance of a significant result, such as 0.8.</param>
    /// <param name="largestSize">The largest number of copies to consider.</param>
    /// <returns>The number of copies and the power. If there is no such number, <see cref="PlannedSize.Status"/> says why.
    /// Either the largest one is too small, or the target is out of reach because the term makes no difference to the expected
    /// means.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The target is not between the level and one, or the largest size is less
    /// than one. It must be at least two if one copy leaves no degrees of freedom to estimate the noise.</exception>
    public PlannedSize FindSize(double target, int largestSize = PlannedStudy.DefaultLargestSize)
    {
        PlannedStudy.ValidateTarget(target, Level);
        ValidateSize(largestSize, nameof(largestSize));

        // Power rises with the number of copies, for two reasons. First, it rises with the noncentrality. Second, for a given
        // noncentrality it does not fall with the degrees of freedom of the noise. Of the tests whose power depends only on
        // the noncentrality, the F-test is the most powerful. An F-test that ignores some of those degrees of freedom is
        // another such test, so it has no more power.
        var isReachable = _distance > 0.0;
        var (size, probability) = PlannedStudy.Search(target, isReachable, GetPowerUnchecked, SmallestSize, largestSize);
        return new PlannedSize
        {
            Test = ToString(),
            Target = target,
            Status = PlannedStudy.GetStatus(size, isReachable),
            Size = size,
            Probability = probability,
            Ceiling = isReachable ? 1.0 : Level,
            LargestSize = largestSize,
        };
    }

    /// <summary>
    /// Describes the test, its level, the standard deviation, the number of rows in one copy and the share of the variation that
    /// the term explains. The power depends on nothing else.
    /// </summary>
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"F-test of the term '{MessageText.Describe(Term.Name)}' with {_restrictions} of {_rank} coefficients, level {Level}, standard deviation {StandardDeviation}, explained share {ExplainedShare} in copies of {_rows} rows");
    }

    /// <summary>Gets the length of the expected means and the offsets, which limits the rounding in both.</summary>
    private static Scaled Measure(RegressionSpec plan)
    {
        var norm = new ScaledNorm();
        norm.Add(ScaledNorm.Measure(((GaussianResponse)plan.Response).Values));
        if (plan.Offset is { } offset)
        {
            norm.Add(ScaledNorm.Measure(offset.Values));
        }

        return norm.Length;
    }

    /// <summary>
    /// Subtracts the offsets from the expected means, and then the same number from each if they are close together. With an
    /// intercept in both models the test stays the same, and the fits do not round to the size of the original means.
    /// </summary>
    private static RegressionSpec Center(RegressionSpec plan)
    {
        if (plan.Missing.Count != 0)
        {
            return plan;
        }

        var values = ((GaussianResponse)plan.Response).Values.ToArray();
        var removed = new double[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            (values[i], removed[i]) = GeneralizedLinearModel.SubtractOffset(values[i], plan.OffsetAt(i));
            if (!double.IsFinite(values[i]))
            {
                // The fit reports this.
                return plan;
            }
        }

        // The subtraction of this origin is exact.
        var origin = new SampleCenter<double, double>(values).Origin;
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = values[i] - origin + removed[i];
        }

        return plan.WithResponse(Response.Gaussian(values), offset: null);
    }

    private static GaussianFit Fit(RegressionSpec plan)
    {
        var result = GeneralizedLinearModel.FitGaussian(plan);
        return result.Value as GaussianFit ?? throw new ArgumentException(result.FailureReason, nameof(plan));
    }

    /// <summary>
    /// Says how the expected means differ from those that the model can give, or returns null if they do not. The test would
    /// count the difference as noise.
    /// </summary>
    private static string? DescribeMiss(GaussianFit full, double standardDeviation)
    {
        // Compare the lengths before they are rounded to units in which both can be close to zero. Without degrees of freedom
        // the model can give any means.
        var degreesOfFreedom = full.ObservationCount - full.Rank;
        var miss = full.Solution.ScaledResidualNorm.Ratio(new Scaled(standardDeviation, 0));
        if (degreesOfFreedom == 0 || !(miss > LargestMiss * Math.Sqrt(degreesOfFreedom)))
        {
            return null;
        }

        var row = 0;
        for (var i = 1; i < full.Residuals.Length; i++)
        {
            if (Math.Abs(full.Residuals[i]) > Math.Abs(full.Residuals[row]))
            {
                row = i;
            }
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"The model of the plan cannot give the expected means. The largest difference is {Math.Abs(full.Residuals[row]):G3}, at row {row}. Add the term that is missing, or get the means from coefficients with PredictMean. If the means are far from zero for their differences, subtract the same number from each.");
    }

    private void ValidateSize(int size, string name)
    {
        if (size < SmallestSize)
        {
            throw new ArgumentOutOfRangeException(name, size, SmallestSize == 1 ? "The size must be at least one."
                : "The size must be at least two, because one copy has as many coefficients as rows and shows no noise.");
        }
    }

    // With more, the power is the same to the last digit.
    private double GetDegreesOfFreedom(int size) => Math.Min(LargestDegreesOfFreedom, ((double)size * _rows) - _rank);

    private double GetNoncentrality(int size) => size * _distance * _distance;

    private double GetPowerUnchecked(int size)
    {
        var degreesOfFreedom = GetDegreesOfFreedom(size);
        var critical = new FDistribution(_restrictions, degreesOfFreedom).UpperQuantile(Level);
        var noncentrality = GetNoncentrality(size);
        if (noncentrality <= LargestNoncentrality)
        {
            return new NoncentralFDistribution(_restrictions, degreesOfFreedom, noncentrality).UpperProbability(critical);
        }

        // The standard deviation of the numerator of F is now less than one part in ten million of its mean, so the mean can
        // stand for it. The test is then significant if the noise estimate in the denominator is small enough. With few
        // degrees of freedom and a very small level, even so large an effect can be missed.
        var mean = 1.0 + (noncentrality / _restrictions);
        return new ChiSquaredDistribution(degreesOfFreedom).CumulativeProbability(mean / critical * degreesOfFreedom);
    }
}
