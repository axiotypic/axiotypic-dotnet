// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>A fit that gives the estimable contrasts of a design whose columns can be combinations of each other.</summary>
/// <remarks>
/// <para>
/// A contrast is estimable if every choice of coefficients giving the same fitted linear predictors
/// also gives the same contrast. With an intercept and indicators for every group, the group means
/// can be compared even though individual coefficients are ambiguous.
/// </para>
/// <para>
/// It has no coefficient vector, because some coefficients can have no unique estimate. To read one, estimate
/// <see cref="Contrast.ForColumn"/>, which is refused if the data cannot estimate that coefficient.
/// </para>
/// <para>
/// See <see href="https://support.sas.com/documentation/onlinedoc/stat/141/introglmest.pdf">SAS Institute (2015)</see>, "Estimability".
/// </para>
/// </remarks>
/// <example>
/// In F#, use a span of weights in design order. The two group columns add up to the intercept.
/// Their separate coefficients are ambiguous, but the difference between the group means is 5 − 2.
/// <code language="fsharp">
/// open System
/// open Axiotypic.Statistics.Modeling
/// open Axiotypic.Statistics.Regression
///
/// let design =
///     DesignMatrixBuilder()
///         .Intercept()
///         .Continuous("A", ReadOnlySpan [| 1.; 1.; 0.; 0. |])
///         .Continuous("B", ReadOnlySpan [| 0.; 0.; 1.; 1. |])
///         .Build()
///
/// let scores = Response.Gaussian(ReadOnlySpan [| 1.; 3.; 4.; 6. |])
/// let spec = RegressionSpec(design, scores, Link.Identity)
/// let fit = GeneralizedLinearModel.FitEstimable(spec).GetFitOrThrow()
/// let gap = Contrast.Linear(design.Schema, ReadOnlySpan [| 0.; -1.; 1. |], "B - A")
/// let estimate = fit.Estimate(gap)[0]
/// let difference = estimate.Estimate // 3
/// </code>
/// </example>
public sealed class EstimableFit : IContentSource
{
    // This fit uses only the independent columns. Its coefficients depend on which columns were kept, so never return them.
    private readonly RegressionFit _fit;

    internal EstimableFit(RegressionSpec spec, DesignRank rank, RegressionFit fit) =>
        (Specification, DesignRank, _fit) = (spec, rank, fit);

    /// <summary>Gets the specification supplied to the fit, with every column.</summary>
    public RegressionSpec Specification { get; }
    /// <summary>Gets the rank, the columns that are combinations of others, and the tolerance used.</summary>
    /// <remarks>
    /// Its <see cref="DesignRank.IsEstimable(Contrast)"/> says which contrasts the data can estimate. In a Gaussian fit,
    /// <see cref="Estimate"/> and <see cref="WaldTest"/> also need more rows than <see cref="DesignRank.Rank"/>.
    /// </remarks>
    public DesignRank DesignRank { get; }
    /// <summary>Gets the number of observations less the rank.</summary>
    public int DegreesOfFreedom => _fit.DegreesOfFreedom;

    /// <summary>Estimates linear functions with their full covariance and marginal tests, excluding fixed offsets.</summary>
    /// <exception cref="ArgumentException">The contrast belongs to another schema, or a row is not estimable. The message
    /// names the row.</exception>
    /// <exception cref="InvalidOperationException">A Gaussian fit has no residual degrees of freedom, or rounding could change
    /// its tests.</exception>
    /// <exception cref="OverflowException">An estimate is outside the range of a double.</exception>
    public ContrastEstimate Estimate(Contrast contrast)
    {
        ArgumentNullException.ThrowIfNull(contrast);
        var (reduced, exponents) = DesignRank.Reduce(contrast, _fit.Schema);
        return new ContrastEstimate(contrast, _fit, _fit.CheckContrast(reduced, nameof(contrast)), exponents);
    }

    /// <summary>Tests independent linear restrictions with an F or chi-squared reference distribution.</summary>
    /// <exception cref="ArgumentException">The hypothesis belongs to another schema, its rows are dependent, or a row is zero
    /// or not estimable. The message names a row that is not estimable.</exception>
    /// <exception cref="InvalidOperationException">A Gaussian fit has no residual variance, or rounding could change its
    /// tests.</exception>
    public WaldTestResult WaldTest(LinearHypothesis hypothesis)
    {
        ArgumentNullException.ThrowIfNull(hypothesis);
        var target = hypothesis.Target.ToArray();
        var (reduced, exponents) = DesignRank.Reduce(hypothesis.Contrast, _fit.Schema, nameof(hypothesis), target);
        for (var i = 0; i < target.Length; i++)
        {
            target[i] = Math.ScaleB(target[i], -exponents[i]);
        }

        return _fit.WaldTest(reduced.EqualTo(target));
    }

    /// <summary>Describes this fit by the rank of its design and a table with a row for each column.</summary>
    /// <remarks>
    /// <para>
    /// If the data give a coefficient a single value, its row has the numbers that <see cref="Estimate"/> gives for
    /// <see cref="Contrast.ForColumn"/>, with a 95% interval. If not, the row says that it is not estimable. That can also be
    /// so for a column that is not one of <see cref="DesignRank.AliasedColumns"/>. For another contrast, such as a difference
    /// between two groups, call <see cref="Estimate"/>.
    /// </para>
    /// <para>
    /// <see cref="Estimate"/> can also refuse a coefficient that has a single value, for example in a Gaussian fit without
    /// residual degrees of freedom. Its row then says that it is estimable, and a warning gives the reason why there are no
    /// numbers.
    /// </para>
    /// </remarks>
    /// <param name="options">The culture and the number of digits. The table shows every column of the design, whatever
    /// <see cref="ContentOptions.MaxRows"/> says.</param>
    public RichContent ToContent(ContentOptions options) => FitContent.Describe(this, _fit, options);

    /// <summary>Writes the content from <see cref="ToContent"/> as text, in the invariant culture.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
