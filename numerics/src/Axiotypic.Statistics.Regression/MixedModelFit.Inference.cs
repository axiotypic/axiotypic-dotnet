// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

public sealed partial class MixedModelFit
{
    private readonly Lazy<SmallSampleOutcome<SatterthwaiteSummary>>? _satterthwaite;

    internal SmallSampleOutcome<SatterthwaiteSummary>? Satterthwaite => _satterthwaite?.Value;

    /// <summary>Estimates population contrasts for a nonsingular Gaussian ML or REML fit.</summary>
    /// <remarks>
    /// <para>
    /// Each contrast row specifies a weighted sum of the shared coefficients. Its standard error depends
    /// on estimated variances. The Satterthwaite method uses the uncertainty in those variances to choose
    /// an approximate number of degrees of freedom for each row. These numbers can be fractional.
    /// </para>
    /// <para>The observed information is computed on first use and shared across contrasts.</para>
    /// <para>See appendix A of
    /// <see href="https://doi.org/10.18637/jss.v082.i13">Kuznetsova, Brockhoff and Christensen (2017)</see> for the
    /// degrees of freedom.</para>
    /// </remarks>
    /// <param name="contrast">Weights on the population coefficients, from the fitted schema.</param>
    /// <exception cref="ArgumentException">The contrast belongs to a different schema.</exception>
    /// <exception cref="InvalidOperationException">The fit cannot provide Satterthwaite tests, for example
    /// because the response is a count or the fitted covariance is singular.</exception>
    public MixedContrastEstimate Estimate(Contrast contrast)
    {
        ArgumentNullException.ThrowIfNull(contrast);
        return Estimate(contrast, nameof(contrast));
    }

    private MixedContrastEstimate Estimate(Contrast contrast, string parameter)
    {
        if (contrast.Schema != Schema)
        {
            throw new ArgumentException("Use a contrast from the fitted population schema.", parameter);
        }

        if (_satterthwaite is null)
        {
            throw new InvalidOperationException("Satterthwaite inference requires a Gaussian mixed model.");
        }

        return new(contrast, this, _satterthwaite.Value.GetOrThrow(SatterthwaiteInference.Describe));
    }

    /// <summary>Tests one Gaussian population coefficient against zero.</summary>
    /// <param name="index">Zero-based position of the coefficient in the population schema.</param>
    /// <returns>A two-sided Satterthwaite t test. In a balanced random-intercept model, the number of
    /// independent groups can matter more for precision than the total row count.</returns>
    /// <exception cref="InvalidOperationException">The fit has no Satterthwaite tests, or this one has fewer than 0.01 degrees
    /// of freedom.</exception>
    public SatterthwaiteTTest GetCoefficientTest(int index) => Estimate(Contrast.ForColumn(Schema.Columns[index]))[0];

    /// <summary>Tests a single Gaussian population contrast against its specified value.</summary>
    /// <remarks>
    /// <para>
    /// Subtract the target from the estimated contrast and divide by its standard error. The resulting
    /// t statistic uses the approximate degrees of freedom for this contrast.
    /// </para>
    /// This is the Satterthwaite t test in appendix A of
    /// <see href="https://doi.org/10.18637/jss.v082.i13">Kuznetsova, Brockhoff and Christensen (2017)</see>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The fit has no Satterthwaite tests, or this one has fewer than 0.01 degrees
    /// of freedom.</exception>
    public SatterthwaiteTTest TTest(LinearHypothesis hypothesis)
    {
        ArgumentNullException.ThrowIfNull(hypothesis);
        if (hypothesis.Contrast.RowCount != 1)
        {
            throw new ArgumentException("Supply a single restriction.", nameof(hypothesis));
        }

        return Estimate(hypothesis.Contrast, nameof(hypothesis)).Test(0, hypothesis.Target[0], nameof(hypothesis));
    }

    /// <summary>Tests independent Gaussian population restrictions using a small-sample F reference.</summary>
    /// <remarks>
    /// <para>
    /// The null hypothesis is that all restrictions on the population coefficients hold together.
    /// The numerator degrees of freedom count the restrictions. The denominator degrees of freedom
    /// reflect the uncertainty in the fitted variances.
    /// </para>
    /// This is the Satterthwaite F test in appendix A of
    /// <see href="https://doi.org/10.18637/jss.v082.i13">Kuznetsova, Brockhoff and Christensen (2017)</see>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The fit has no Satterthwaite tests, or this one has fewer than 0.01 degrees
    /// of freedom.</exception>
    public SatterthwaiteFTest WaldTest(LinearHypothesis hypothesis)
    {
        ArgumentNullException.ThrowIfNull(hypothesis);
        if (hypothesis.Contrast.RowCount > Schema.ColumnCount)
        {
            throw new ArgumentException("There are more restrictions than coefficients.", nameof(hypothesis));
        }

        if (hypothesis.Contrast.RowCount == 1)
        {
            return Estimate(hypothesis.Contrast, nameof(hypothesis)).Joint(hypothesis.Target, nameof(hypothesis));
        }

        // Normalize the coefficients before the decomposition of L V Lᵀ. This keeps the eigenspaces
        // and their denominator degrees of freedom invariant to the units of each row.
        // Unit coordinate restrictions retain the usual lmerTest decomposition.
        var (contrast, scales) = NormalizeRestrictions(hypothesis);
        var targets = hypothesis.Target.ToArray();
        PinnedPrimitives.Divide<double>(targets, scales, targets);
        return Estimate(contrast, nameof(hypothesis)).Joint(targets, nameof(hypothesis));
    }

    internal (Contrast Contrast, double[] Scales) NormalizeRestrictions(LinearHypothesis hypothesis)
    {
        var contrast = hypothesis.Contrast;
        if (contrast.Schema != Schema || contrast.RowCount > Schema.ColumnCount)
        {
            throw new ArgumentException("Supply independent restrictions on the fitted population schema.", nameof(hypothesis));
        }

        var rows = new Contrast[contrast.RowCount];
        var scales = new double[rows.Length];
        for (var i = 0; i < rows.Length; i++)
        {
            var weights = contrast.RowSpan(i).ToArray();
            scales[i] = Math.Abs(TensorPrimitives.MaxMagnitude<double>(weights));
            if (!(scales[i] > 0))
            {
                throw new ArgumentException("Each restriction needs a nonzero coefficient.", nameof(hypothesis));
            }

            PinnedPrimitives.Divide<double>(weights, scales[i], weights);
            rows[i] = Contrast.Linear(contrast.Schema, weights, contrast.Labels[i]);
        }

        return (Contrast.Stack(rows), scales);
    }

    internal static (double Lower, double Upper) ConfidenceInterval(double estimate, double error, double degrees, double level)
    {
        StudentTInference.ValidateLevel(level);

        var critical = StudentTInference.GetCentralQuantile(new StudentTDistribution(degrees), level);
        return StudentTInference.GetCentralInterval(estimate, error, critical);
    }
}
