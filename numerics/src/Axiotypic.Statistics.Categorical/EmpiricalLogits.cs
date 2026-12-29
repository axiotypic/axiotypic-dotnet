// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Fits a logistic model to the observed log odds of grouped data by weighted least squares.</summary>
public static class EmpiricalLogits
{
    /// <summary>Fits a linear model to the log odds of success in each row.</summary>
    /// <param name="spec">A binomial specification. Each row is a group of trials with the same predictors.</param>
    /// <param name="added">A number to add to the successes and to the failures of every row, such as 0.5. Zero uses the counts
    /// as they are.</param>
    /// <remarks>
    /// <para>
    /// With y successes in N trials, the response is log(y / (N − y)) and its weight is N p (1 − p) for the observed
    /// proportion p = y / N. With added counts c, the response is log((y + c) / (N − y + c)) and its weight is the reciprocal
    /// of 1 / (y + c) + 1 / (N − y + c).
    /// </para>
    /// <para>
    /// A row in which every trial has the same outcome has no log odds. The caller must then choose what to do, because the
    /// choice affects the result. A positive <paramref name="added"/> gives every row a finite response but moves all of them
    /// toward zero. <see cref="GeneralizedLinearModel.FitBinomial(RegressionSpec, int, double)"/> needs no such change. If each row is one
    /// trial, do not use this method. See <see href="https://doi.org/10.1093/biomet/54.1-2.181">Gart and Zweifel (1967)</see>
    /// for the bias of such responses and of estimates of their variance.
    /// </para>
    /// </remarks>
    /// <returns>The fit, or <see cref="RankDeficient"/> if rounding hides a column of the design after each row is multiplied
    /// by the root of its weight. A column that repeats others does not cause that. <see cref="CategoricalWlsFit.ColumnRank"/>
    /// lists it, and the fit leaves it out.</returns>
    /// <exception cref="ArgumentException">
    /// The response is not binomial, a value is missing, the model has group effects, or a row has no trials. Or nothing is
    /// added, and all trials of a row have the same outcome.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The number to add is negative or not finite.</exception>
    /// <exception cref="OverflowException">The sum of squares is outside the range of a double.</exception>
    public static FitResult<CategoricalWlsFit> Fit(RegressionSpec spec, double added = 0)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (!(added >= 0) || !double.IsFinite(added))
            throw new ArgumentOutOfRangeException(nameof(added), added, "Expected a finite number that is not negative.");
        if (spec.Response is not BinomialResponse counts)
            throw new ArgumentException("Expected a binomial response.", nameof(spec));
        CategoricalWls.CheckRows(spec, nameof(spec));

        var response = new double[counts.Count];
        var weights = new double[counts.Count];
        for (var row = 0; row < response.Length; row++)
        {
            if (counts.Trials[row] == 0)
                throw new ArgumentException($"Row {row} has no trials. Leave out such rows.", nameof(spec));

            var successes = counts.Successes[row] + added;
            var failures = counts.Trials[row] - counts.Successes[row] + added;
            if (successes == 0 || failures == 0)
            {
                throw new ArgumentException($"All trials of row {row} have the same outcome, so it has no log odds. Fit the " +
                    "model by maximum likelihood, or add a number to every count.", nameof(spec));
            }

            // Near equal counts, log(a / b) = 2 atanh((a - b) / (a + b)). Take the difference before adding
            // the common count, and halve both terms so the sum cannot overflow.
            var half = 0.5 * counts.Trials[row];
            var balance = (counts.Successes[row] - half) / (half + added);
            if (Math.Abs(balance) <= 0.5)
            {
                response[row] = 2 * Math.Atanh(balance);
            }
            else
            {
                // Near either endpoint the balance can round to ±1, and the odds can overflow or underflow.
                var ratio = successes / failures;
                response[row] = double.IsNormal(ratio) ? Math.Log(ratio) : Math.Log(successes) - Math.Log(failures);
            }

            var (smaller, larger) = (Math.Min(successes, failures), Math.Max(successes, failures));
            weights[row] = smaller / (1 + (smaller / larger));
        }

        return CategoricalWls.FitRows(spec, response, weights,
            added == 0 ? WlsReference.ObservedCounts : WlsReference.AdjustedCounts, counts, added);
    }
}
