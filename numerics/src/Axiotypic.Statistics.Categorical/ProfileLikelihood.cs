// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Retrospective likelihoods, density ratios and allocations for fixed class sample sizes.</summary>
public sealed class ProfileLikelihood
{
    private readonly long[] _totals;
    private readonly double[] _fractions;

    internal ProfileLikelihood(CategoryFit partial, double[] fractions, CancellationToken token)
    {
        Partial = partial;
        _fractions = fractions;
        var response = partial.Spec.Response;
        _totals = new long[response.CategoryCount];
        var joint = partial.LogLikelihood;
        for (var i = 0; i < response.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var n = response.Trials[i];
            if (n == 0)
                continue;
            joint += AtMean(n);
            for (var c = 0; c < _totals.Length; c++)
                _totals[c] += response.Counts[i * _totals.Length + c];
        }
        ExtendedLogLikelihood = joint - _totals.Sum(AtMean);

        // At larger totals the next Stirling term is below 1e-29.
        static double AtMean(long n) => n <= int.MaxValue
            ? new PoissonDistribution(n).LogProbability((int)n)
            : -0.5 * Math.Log(2 * Math.PI * n) - 1 / (12.0 * n);
    }

    /// <summary>Gets the conditional fit of sample class given profile. Its intercepts include sampling effects.</summary>
    public CategoryFit Partial { get; }

    /// <summary>Gets the class totals in axis order, independent of any external priors.</summary>
    public ReadOnlySpan<long> ClassTotals => _totals;

    /// <summary>Gets the maximized log likelihood of profiles given class, including each class multinomial constant.</summary>
    public double ExtendedLogLikelihood { get; }

    /// <summary>Gets the deviance shared by the two factorizations.</summary>
    public double Deviance => Partial.Deviance;

    /// <summary>Returns fitted profile probabilities given class, by row then class. Each class sums to one.
    /// A row without observations has zero mass.</summary>
    public double[] ProfileProbabilities()
    {
        var spec = Partial.Spec;
        var result = Partial.Predict(spec.Design);
        for (var i = 0; i < spec.Response.Count; i++)
            for (var c = 0; c < _totals.Length; c++)
                result[i * _totals.Length + c] *= (double)spec.Response.Trials[i] / _totals[c];
        return result;
    }

    /// <summary>Estimates log density ratios at training or new rows with covariance conditional on class totals.</summary>
    /// <remarks>The unknown joint profile mass cancels. Subtract the sample log size ratio and the common
    /// Poisson log-total covariance for the two classes.</remarks>
    /// <exception cref="ArgumentException">A class or prediction row is invalid.</exception>
    /// <exception cref="OverflowException">A logit, estimate or variance is outside the numerical range.</exception>
    public TableEstimate PopulationContrast(DesignMatrix rows, int numerator, int denominator)
    {
        var odds = Partial.LogOdds(rows, numerator, denominator);
        if (numerator == denominator)
            return odds;
        var a = _totals[numerator];
        var b = _totals[denominator];
        return odds.ConditionOnTotals(Math.Log((double)a / b), 1.0 / a + 1.0 / b);
    }

    /// <summary>Returns class probabilities for each row under supplied nonnegative prior weights.
    /// Weights need not sum to one. Zero excludes a class.</summary>
    /// <exception cref="ArgumentException">Rows are invalid or weights are not finite, nonnegative and of positive total.</exception>
    public double[] Allocate(DesignMatrix rows, ReadOnlySpan<double> priors)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (priors.Length != _totals.Length)
            throw new ArgumentException("Supply one prior weight per class.", nameof(priors));
        var shifts = new double[priors.Length];
        var any = false;
        for (var i = 0; i < shifts.Length; i++)
        {
            if (priors[i] < 0 || !double.IsFinite(priors[i]))
                throw new ArgumentOutOfRangeException(nameof(priors), "Use finite nonnegative weights.");
            any |= priors[i] > 0;
            shifts[i] = Math.Log(priors[i]) - Math.Log(_totals[i]);
        }
        if (!any)
            throw new ArgumentException("Supply at least one positive prior weight.", nameof(priors));
        return Partial.Predict(rows, shifts);
    }

    /// <summary>Returns the population log odds intercept relative to class zero using known inclusion probabilities.</summary>
    /// <exception cref="ArgumentOutOfRangeException">There is no such class.</exception>
    /// <exception cref="InvalidOperationException">Sampling fractions were not supplied.</exception>
    public double PopulationIntercept(int category)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(category);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(category, _totals.Length);
        if (_fractions.Length == 0)
            throw new InvalidOperationException("Population intercepts require known sampling fractions.");
        if (category == 0)
            return 0;
        return Partial.Coefficients[(category - 1) * Partial.Spec.Design.ColumnCount]
            + Math.Log(_fractions[0]) - Math.Log(_fractions[category]);
    }
}
