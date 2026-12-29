// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Small-sample inference for population coefficients in a Gaussian REML fit.</summary>
/// <remarks>
/// <para>
/// The usual covariance treats the fitted variance parameters as known. The adjustment allows for
/// estimating them from the same sample. A test of one coefficient uses the resulting standard error.
/// For several restrictions the adjustment also rescales the F statistic.
/// </para>
/// See appendix A.1 of
/// <see href="https://doi.org/10.18637/jss.v059.i09">Halekoh and Højsgaard (2014)</see>, who describe the method of Kenward and
/// Roger (1997).
/// </remarks>
/// <example>
/// The default Gaussian method is restricted maximum likelihood.
/// <code language="csharp">
/// using Axiotypic.DataFrames;
/// using Axiotypic.Statistics;
/// using Axiotypic.Statistics.Modeling;
/// using Axiotypic.Statistics.Regression;
/// using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;
///
/// var score = Series.Create([0d, 1, 2, 2, 3, 4, 4, 5, 6, 6, 7, 8], name: "score");
/// var school = Series.Create([1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 4], name: "school",
///     categories: new CategorySet&lt;int&gt;([1, 2, 3, 4]));
/// var spec = Gaussian(score).On(Intercept + Varying(Intercept, school));
/// var fit = GeneralizedLinearMixedModel.Fit(spec).GetFitOrThrow();
/// var adjusted = fit.KenwardRoger;
/// var test = adjusted.GetCoefficientTest(0);
/// var limits = test.GetConfidenceInterval(); // 95% interval for the population intercept
/// </code>
/// </example>
public sealed partial class KenwardRogerInference
{
    /// <summary>Gets the adjusted covariance in population schema order, leaving the original fit unchanged.</summary>
    /// <remarks>
    /// This is item 10 in appendix A.1 of
    /// <see href="https://doi.org/10.18637/jss.v059.i09">Halekoh and Højsgaard (2014)</see>.
    /// </remarks>
    public ReadOnlyTensorSpan<double> Covariance => new(_summary.Adjusted.Span, [_fit.Rank, _fit.Rank]);

    /// <summary>Tests one population coefficient against zero.</summary>
    /// <exception cref="InvalidOperationException">The variance of the contrast is not estimable, or its test has fewer than
    /// 0.01 degrees of freedom.</exception>
    public KenwardRogerTTest GetCoefficientTest(int index) =>
        TTest(Contrast.ForColumn(_fit.Schema.Columns[index]).EqualTo());

    /// <summary>Tests one population contrast against a specified value.</summary>
    /// <exception cref="InvalidOperationException">The variance of the contrast is not estimable, or its test has fewer than
    /// 0.01 degrees of freedom.</exception>
    public KenwardRogerTTest TTest(LinearHypothesis hypothesis)
    {
        ArgumentNullException.ThrowIfNull(hypothesis);
        if (hypothesis.Contrast.RowCount != 1)
        {
            throw new ArgumentException("Supply a single restriction.", nameof(hypothesis));
        }

        var (contrast, scales) = _fit.NormalizeRestrictions(hypothesis);
        var estimate = contrast.Evaluate(_fit.Coefficients)[0];
        var error = PinnedPrimitives.Norm<double>(_adjusted.GetRows(contrast));
        if (!(error > 0) || !double.IsFinite(error))
        {
            throw new InvalidOperationException("The contrast variance is not estimable.");
        }

        var (df, _) = Reference(contrast, nameof(hypothesis));
        var t = (estimate - hypothesis.Target[0] / scales[0]) / error;
        return new(estimate * scales[0], error * scales[0], t, df, 2 * new StudentTDistribution(df).UpperProbability(Math.Abs(t)))
        {
            IsFitSingular = _fit.IsSingular,
        };
    }

    /// <summary>Tests linearly independent population restrictions with a scaled F statistic.</summary>
    /// <remarks>
    /// See items 10 to 12 in appendix A.1 of
    /// <see href="https://doi.org/10.18637/jss.v059.i09">Halekoh and Højsgaard (2014)</see>, and equation 12 of
    /// <see href="https://ph02.tci-thaijo.org/index.php/thaistat/article/view/264632">Alnosaier and Birkes (2026)</see>
    /// for the constants.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The variance of the contrast is not estimable, or its test has fewer than
    /// 0.01 degrees of freedom.</exception>
    public KenwardRogerFTest WaldTest(LinearHypothesis hypothesis)
    {
        ArgumentNullException.ThrowIfNull(hypothesis);
        var q = hypothesis.Contrast.RowCount;
        if (q == 1)
        {
            var test = TTest(hypothesis);
            return new(test.Statistic * test.Statistic, 1, test.DegreesOfFreedom, test.PValue, 1) { IsFitSingular = test.IsFitSingular };
        }

        var (contrast, scales) = _fit.NormalizeRestrictions(hypothesis);
        var targets = hypothesis.Target.ToArray();
        PinnedPrimitives.Divide<double>(targets, scales, targets);

        // This refuses dependent restrictions, so it comes before the reference distribution.
        var statistic = _adjusted.WaldStatistic(contrast.EqualTo(targets));
        var (df, scaling) = Reference(contrast, nameof(hypothesis));
        var f = scaling * statistic / q;
        return new(f, q, df, new FDistribution(q, df).UpperProbability(f), scaling) { IsFitSingular = _fit.IsSingular };
    }

    // Moment matching uses the original covariance Phi = B B'. The adjusted covariance
    // enters only the Wald statistic, whose check for dependent rows does not cover the original.
    // With L B = R Q' for orthonormal columns of Q, the matrices
    // U_i = (L Phi L')^-1 L (d Phi / d theta_i) L' are R^-T (Q' M_i Q) R' for the middle matrix M_i
    // of each derivative. Their traces do not depend on R.
    private (double Degrees, double Scaling) Reference(Contrast contrast, string parameter)
    {
        var q = contrast.RowCount;
        var p = _fit.Rank;
        var basis = _fit.CoefficientFactor.GetRowSpace(contrast, parameter);
        var s = _summary.Components + 1;
        var weights = _summary.Weights.Span;
        var products = new double[s][];
        var traces = new double[s];
        var column = new double[p];
        for (var i = 0; i < s; i++)
        {
            products[i] = new double[checked(q * q)];
            for (var c = 0; c < q; c++)
            {
                if (i == _summary.Components)
                {
                    // The last middle matrix is the identity, so the product is too.
                    products[i][c * q + c] = 1;
                    traces[i]++;
                    continue;
                }

                for (var j = 0; j < p; j++)
                {
                    column[j] = PinnedPrimitives.Dot(_summary.Derivatives.Span.Slice((i * p + j) * p, p), basis.AsSpan(c * p, p));
                }

                for (var r = 0; r < q; r++)
                {
                    products[i][r * q + c] = PinnedPrimitives.Dot<double>(basis.AsSpan(r * p, p), column);
                }

                traces[i] += products[i][c * q + c];
            }
        }

        var a1 = 0.0;
        var a2 = 0.0;
        for (var i = 0; i < s; i++)
        {
            for (var j = 0; j < s; j++)
            {
                var weight = weights[i * s + j];
                a1 += weight * traces[i] * traces[j];
                var trace = 0.0;
                for (var r = 0; r < q; r++)
                {
                    for (var c = 0; c < q; c++)
                    {
                        trace += products[i][r * q + c] * products[j][c * q + r];
                    }
                }

                a2 += weight * trace;
            }
        }

        return MatchMoments(q, a1, a2);
    }

    private static (double Degrees, double Scaling) MatchMoments(int q, double a1, double a2)
    {
        // When all component derivatives are proportional to the restriction
        // covariance, a1 = q * a2 and the reference is exactly F(q, 2q / a2).
        // This includes every single restriction. Use the closed form up to
        // roundoff to avoid the indeterminate z / v1 at two denominator df.
        var degrees = 2.0 * q / a2;
        var scaling = 1.0;
        if (q > 1 && Math.Abs(a1 - q * a2) > 1e-10 * q * a2)
        {
            // The modified moments of Kenward and Roger (1997), as in equations 11 and 12 of Alnosaier and Birkes (2026). Use
            // the limiting ratios for coincident zeros and the near-two convention of pbkrtest.
            var b = (a1 + 6 * a2) / (2 * q);
            var g = ((q + 1) * a1 - (q + 4) * a2) / ((q + 2) * a2);
            var h = b / (3 * q + 2 * (1 - g));
            var v0 = 1 + g * h;
            var v1 = 1 - (q - g) * h;
            var v2 = 1 - (q + 2 - g) * h;
            var z = 1 - a2 / q;
            var ratio = Math.Abs(z) < 1e-14 && Math.Abs(v1) < 1e-14 ? 1 : z / v1;
            var numerator = ratio * ratio * (Math.Abs(v0) < 1e-10 ? 0 : v0);
            degrees = 4 + (q + 2) * v2 / (numerator - v2);
            scaling = Math.Abs(degrees - 2) < 0.01 ? 1 : degrees * z / (degrees - 2);
        }

        if (!ContinuousDistribution.AcceptsDegreesOfFreedom(degrees) || !(scaling > 0) || !double.IsFinite(scaling))
        {
            throw new InvalidOperationException("The Kenward-Roger reference distribution is not estimable. " +
                "It needs a positive scaling and from 0.01 to 1e15 degrees of freedom.");
        }

        return (degrees, scaling);
    }
}
