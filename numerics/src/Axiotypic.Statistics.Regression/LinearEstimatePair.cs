// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The estimated intercept and slope of a line, with their joint uncertainty.</summary>
/// <remarks>
/// The line is the linear predictor of a model as a function of one transformed dose. The two estimates are usually
/// correlated, so an interval for a dose needs their covariance as well as their variances.
/// </remarks>
public sealed class LinearEstimatePair
{
    // Published values are rounded, so a correlation can seem to be a little beyond one.
    private const double CorrelationAllowance = 1e-8;

    /// <summary>Creates a pair from numbers, such as those of a published table.</summary>
    /// <param name="intercept">The estimated value of the line at a transformed dose of zero.</param>
    /// <param name="slope">The estimated change of the line for each unit of the transformed dose.</param>
    /// <param name="interceptVariance">The square of the standard error of the intercept.</param>
    /// <param name="covariance">The covariance of the two estimates.</param>
    /// <param name="slopeVariance">The square of the standard error of the slope.</param>
    /// <param name="degreesOfFreedom">The degrees of freedom of the estimated dispersion, or null for a normal
    /// distribution.</param>
    /// <param name="observed">The lowest and the highest transformed dose in the data, or null if they are not
    /// known.</param>
    /// <exception cref="ArgumentOutOfRangeException">An estimate or the covariance is not finite, a variance is
    /// negative or not finite, or the degrees of freedom are not positive.</exception>
    /// <exception cref="ArgumentException">The covariance is too large for the variances, or the observed doses are not
    /// in order.</exception>
    public LinearEstimatePair(double intercept, double slope, double interceptVariance, double covariance, double slopeVariance,
        int? degreesOfFreedom = null, DoseRange? observed = null)
    {
        Intercept = CheckFinite(intercept, nameof(intercept));
        Slope = CheckFinite(slope, nameof(slope));
        InterceptVariance = CheckFinite(interceptVariance, nameof(interceptVariance));
        Covariance = CheckFinite(covariance, nameof(covariance));
        SlopeVariance = CheckFinite(slopeVariance, nameof(slopeVariance));
        ArgumentOutOfRangeException.ThrowIfNegative(interceptVariance);
        ArgumentOutOfRangeException.ThrowIfNegative(slopeVariance);
        if (degreesOfFreedom is { } df)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(df, nameof(degreesOfFreedom));
        }

        if (observed is { } range && !(range.Lower <= range.Upper))
        {
            throw new ArgumentException("The lowest observed dose must not be above the highest.", nameof(observed));
        }

        var limit = Math.Sqrt(interceptVariance) * Math.Sqrt(slopeVariance);
        if (Math.Abs(covariance) > limit * (1 + CorrelationAllowance))
        {
            throw new ArgumentException("The covariance is too large for the two variances.", nameof(covariance));
        }

        Correlation = limit > 0 ? Math.Clamp(covariance / limit, -1, 1) : 0;
        (DegreesOfFreedom, Observed) = (degreesOfFreedom, observed);
    }

    /// <summary>Gets the estimated value of the line at a transformed dose of zero.</summary>
    public double Intercept { get; }

    /// <summary>Gets the estimated change of the line for each unit of the transformed dose.</summary>
    public double Slope { get; }

    /// <summary>Gets the variance of <see cref="Intercept"/>.</summary>
    public double InterceptVariance { get; }

    /// <summary>Gets the covariance of <see cref="Intercept"/> and <see cref="Slope"/>.</summary>
    public double Covariance { get; }

    /// <summary>Gets the variance of <see cref="Slope"/>.</summary>
    public double SlopeVariance { get; }

    /// <summary>Gets the degrees of freedom of a t distribution, or null for a normal distribution.</summary>
    public int? DegreesOfFreedom { get; }

    /// <summary>Gets the lowest and the highest transformed dose in the data, or null if they are not known.</summary>
    public DoseRange? Observed { get; }

    internal double Correlation { get; }

    /// <summary>Gets the line of a model that has only an intercept and one numeric predictor.</summary>
    /// <remarks>For a model with other predictors, use the overload with two contrasts to say at which values of
    /// them.</remarks>
    /// <param name="inference">A fit with its dispersion.</param>
    /// <exception cref="ArgumentException">The model has other terms, or lacks one of the two.</exception>
    public static LinearEstimatePair From(ScaledInference inference)
    {
        ArgumentNullException.ThrowIfNull(inference);
        var terms = inference.Fit.Schema.Terms;
        var intercept = terms.FirstOrDefault(term => term.Kind == TermKind.Intercept);
        var dose = terms.FirstOrDefault(term => term.Kind == TermKind.Continuous);
        return terms.Count == 2 && intercept is not null && dose is not null
            ? From(inference, Contrast.ForTerm(intercept), Contrast.ForTerm(dose))
            : throw new ArgumentException(
                "The model must have an intercept and one numeric predictor. For another model, supply two contrasts.", nameof(inference));
    }

    /// <summary>Gets the line of a model from two contrasts.</summary>
    /// <remarks>
    /// <para>
    /// The intercept is the linear predictor at a transformed dose of zero and at chosen values of the other
    /// predictors. The slope is the change of the predictor for one unit of the transformed dose, at the same values.
    /// An interaction with the dose belongs to the slope.
    /// </para>
    /// The predictor must be a straight line in the transformed dose, without a square or a spline of it. Subtract any
    /// offset from the target. <see cref="Observed"/> is null unless the slope selects one continuous column.
    /// </remarks>
    /// <param name="inference">A fit with its dispersion.</param>
    /// <param name="intercept">A contrast with one row.</param>
    /// <param name="slope">A contrast with one row.</param>
    /// <exception cref="ArgumentException">A contrast is from another schema or has more than one row.</exception>
    /// <exception cref="OverflowException">An estimate or a variance is too large for a double.</exception>
    /// <example>
    /// The curves of two groups have the same slope. This is the line of the second group.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    ///
    /// var design = new DesignMatrixBuilder().Intercept().Continuous("x", [-2d, -1, 0, 1, -2, -1, 0, 1])
    ///     .Continuous("group", [0d, 0, 0, 0, 1, 1, 1, 1]).Build();
    /// var spec = GlmSpec.Create(design, Response.Binomial([1, 3, 6, 9, 2, 6, 9, 10], 10), MeanLink.Logit, VarianceLaw.Binomial);
    /// var inference = Glm.Fit(spec).GetFitOrThrow().WithDispersion(Dispersion.Fixed(1));
    /// var schema = design.Schema;
    /// var line = LinearEstimatePair.From(inference, Contrast.Linear(schema, [1, 0, 1]), Contrast.ForTerm(schema.Term("x")));
    /// </code>
    /// </example>
    public static LinearEstimatePair From(ScaledInference inference, Contrast intercept, Contrast slope)
    {
        ArgumentNullException.ThrowIfNull(inference);
        CheckContrast(inference, intercept, nameof(intercept));
        CheckContrast(inference, slope, nameof(slope));
        var (first, second) = (new double[inference.Fit.Rank], new double[inference.Fit.Rank]);
        var (a, b) = (inference.EstimateRow(intercept.RowSpan(0), first), inference.EstimateRow(slope.RowSpan(0), second));
        var (variance, slopeVariance) = (PinnedPrimitives.Dot(first, first), PinnedPrimitives.Dot(second, second));
        var covariance = PinnedPrimitives.Dot(first, second);
        return double.IsFinite(variance) && double.IsFinite(slopeVariance)
            ? new(a, b, variance, covariance, slopeVariance, inference.DegreesOfFreedom, FindObserved(inference.Fit, slope))
            : throw new OverflowException("The variance of an estimate is too large for a double.");
    }

    /// <summary>Gets how many standard errors a confidence interval has on each side.</summary>
    /// <remarks>It uses a t distribution if there are <see cref="DegreesOfFreedom"/>, and a normal distribution if
    /// not.</remarks>
    /// <param name="level">The confidence level, between 0 and 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    public double GetCriticalValue(double level = 0.95)
    {
        StudentTInference.ValidateLevel(level);
        var critical = StudentTInference.GetCentralQuantile(MarginalEstimate.Reference(DegreesOfFreedom), level);
        return Math.ScaleB(critical.Value, critical.Exponent);
    }

    private static double CheckFinite(double value, string parameter) => double.IsFinite(value) ? value
        : throw new ArgumentOutOfRangeException(parameter, value, "The value must be finite.");

    private static void CheckContrast(ScaledInference inference, Contrast contrast, string parameter)
    {
        ArgumentNullException.ThrowIfNull(contrast, parameter);
        inference.CheckContrast(contrast, parameter);
        if (contrast.RowCount != 1)
        {
            throw new ArgumentException("Use a contrast with one row.", parameter);
        }
    }

    // If the slope is the coefficient of one numeric column, that column holds the transformed doses.
    private static DoseRange? FindObserved(ExtendedGlmFit fit, Contrast slope)
    {
        var weights = slope.RowSpan(0);
        var column = weights.IndexOfAnyExcept(0);
        if (column < 0 || weights[column] != 1 || weights[(column + 1)..].ContainsAnyExcept(0)
            || fit.Schema.Terms.First(term => term.ColumnIndices.Contains(column)).Kind != TermKind.Continuous)
        {
            return null;
        }

        var design = fit.Specification.Design;
        var (lowest, highest) = (double.PositiveInfinity, double.NegativeInfinity);
        for (var i = 0; i < design.RowCount; i++)
        {
            if (fit.GetRootWeight(i) > 0)
            {
                var dose = design.RowSpan(i)[column];
                (lowest, highest) = (Math.Min(lowest, dose), Math.Max(highest, dose));
            }
        }

        return new(lowest, highest);
    }
}
