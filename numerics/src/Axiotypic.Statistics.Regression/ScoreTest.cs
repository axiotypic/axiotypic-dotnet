// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Rao's efficient score test of additional terms with an asymptotic chi-squared reference.</summary>
/// <remarks>
/// <para>
/// The score is the slope of the log likelihood. At the reduced fit, the slopes for the omitted terms
/// measure whether adding them could improve the fit. The test accounts for uncertainty in the terms
/// already fitted. Only the reduced model needs a finite fit.
/// </para>
/// Rao (1948) introduced the test. See section 2.1 of
/// <see href="https://doi.org/10.48550/arXiv.2406.19956">Bera and Bilias (2024)</see>, and section 2 of
/// <see href="https://doi.org/10.1214/lnms/1215091138">Smyth (2003)</see> for coefficients that the hypothesis leaves free.
/// </remarks>
/// <param name="Statistic">Squared size of the adjusted score in units of its uncertainty.</param>
/// <param name="DegreesOfFreedom">Number of additional independent columns in the full design.</param>
/// <param name="PValue">Approximate upper-tail probability if the reduced model holds.</param>
public readonly record struct ScoreTest(double Statistic, int DegreesOfFreedom, double PValue)
{
    /// <summary>Tests the omitted columns at the reduced maximum without fitting the larger model.</summary>
    /// <param name="reduced">A binomial or Poisson fit with the terms under test removed.</param>
    /// <param name="full">The complete specification before those terms were removed.</param>
    /// <exception cref="ArgumentException">The models are incompatible, the full data are incomplete or the
    /// weighted design lacks full rank.</exception>
    /// <exception cref="InvalidOperationException">The reduced fit was loaded without training rows.</exception>
    /// <example>
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    /// using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;
    ///
    /// var events = Series.Create([1, 3, 3, 5], name: "events");
    /// var group = Series.Create([0d, 0, 1, 1], name: "group");
    /// var spec = Poisson(events).On(Intercept + group);
    /// var reduced = spec.Without(spec.Design.Schema.Term("group"));
    /// var fit = GeneralizedLinearModel.FitPoisson(reduced).GetFitOrThrow();
    /// var test = ScoreTest.Compare(fit, spec);
    /// double statistic = test.Statistic; // 4/3 on one degree of freedom
    /// </code>
    /// </example>
    public static ScoreTest Compare(RegressionFit reduced, RegressionSpec full)
    {
        ArgumentNullException.ThrowIfNull(reduced);
        ArgumentNullException.ThrowIfNull(full);
        if (reduced is not CountFit fit || full.Missing.Count != 0)
        {
            throw new ArgumentException("Use a complete binomial or Poisson specification and its reduced fit.");
        }

        var score = new CountScore(fit, full);
        var statistic = score.Evaluate();
        var df = score.DegreesOfFreedom;
        return new(statistic, df, new ChiSquaredDistribution(df).UpperProbability(statistic));
    }
}
