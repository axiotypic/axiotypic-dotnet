// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Regression;

/// <summary>A test of nested binomial or Poisson models using the asymptotic chi-squared distribution.</summary>
/// <remarks>
/// <para>
/// The reduced model omits one or more terms. If those terms have no effect, allowing them can improve
/// the fit just by chance. The test asks how unusual the observed improvement would be under that null
/// hypothesis. Both fits must use the same data.
/// </para>
/// The statistic is the difference between the two deviances. See section 3.2.3 of
/// <see href="https://grodri.github.io/glms/notes/c3.pdf">Rodríguez (2007)</see>.
/// </remarks>
/// <param name="Statistic">Twice the increase in maximized log likelihood, bounded below by zero.</param>
/// <param name="DegreesOfFreedom">Full rank minus reduced rank.</param>
/// <param name="PValue">Approximate upper-tail probability under the reduced model.</param>
public readonly record struct LikelihoodRatioTest(double Statistic, int DegreesOfFreedom, double PValue)
{
    /// <summary>Compares a strict reduction against a full fit on the same observations and offsets.</summary>
    /// <param name="reduced">The smaller fit. Build its specification by removing terms from the full one.</param>
    /// <param name="full">The larger fit to the same response and offset objects.</param>
    /// <exception cref="ArgumentException">The fits are not from the same count family, or the first is not a reduction
    /// of the second on the same observations.</exception>
    /// <exception cref="InvalidOperationException">A fit was loaded from a file, or the larger model has a larger
    /// deviance by more than rounding explains. A fit with a large tolerance can cause that.</exception>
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
    /// var term = spec.Design.Schema.Term("group");
    /// var small = GeneralizedLinearModel.FitPoisson(spec.Without(term)).GetFitOrThrow();
    /// var large = GeneralizedLinearModel.FitPoisson(spec).GetFitOrThrow();
    /// var test = LikelihoodRatioTest.Compare(small, large);
    /// double improvement = test.Statistic; // About 1.36 on one degree of freedom
    /// </code>
    /// </example>
    public static LikelihoodRatioTest Compare(RegressionFit reduced, RegressionFit full)
    {
        ArgumentNullException.ThrowIfNull(reduced);
        ArgumentNullException.ThrowIfNull(full);
        if (reduced is not CountFit small || full is not CountFit large)
        {
            throw new ArgumentException("Supply two fits from the same count family. Use CompareNested for the Gaussian F test.");
        }

        var df = full.CheckNested(reduced);
        var difference = reduced.Deviance - full.Deviance;
        var allowance = 1e-12 * Math.Max(1, reduced.Deviance) + CountRow.GetDevianceRounding(small.Rows)
            + CountRow.GetDevianceRounding(large.Rows);
        if (difference < -allowance)
        {
            throw new InvalidOperationException("The larger model has a worse fit. Check the numerical convergence.");
        }

        var statistic = Math.Max(0, difference);
        return new(statistic, df, new ChiSquaredDistribution(df).UpperProbability(statistic));
    }
}
