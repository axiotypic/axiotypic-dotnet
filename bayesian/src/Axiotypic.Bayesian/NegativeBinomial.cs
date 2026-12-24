// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Independent counts of events that vary more than Poisson counts with the same mean.</summary>
/// <remarks>
/// With mean m and overdispersion k the variance is m + k m². A k of 0 gives a Poisson distribution, whose variance is m.
/// This is also a Poisson count whose rate varies between rows with a gamma distribution, and the square root of k is the
/// standard deviation of that rate divided by its mean. Many programs use the shape 1 / k instead of k.
/// </remarks>
public sealed class NegativeBinomial : CountDistribution
{
    private readonly Expr _logMean;

    /// <summary>Specifies a fixed mean and overdispersion.</summary>
    /// <param name="mean">The positive mean m.</param>
    /// <param name="overdispersion">The overdispersion k, which is 0 or more. Raising it raises the variance.</param>
    public NegativeBinomial(double mean, double overdispersion)
        : this(DistributionInputs.Constant(mean, nameof(mean)),
            DistributionInputs.Constant(overdispersion, nameof(overdispersion)))
    {
    }

    /// <summary>Specifies a mean and overdispersion, each common to all rows or with one value per row.</summary>
    /// <remarks>
    /// If the mean is <see cref="Functions.Exp"/> of an expression, such as the mean of a Poisson regression, this uses the
    /// expression itself. A mean too small or too large for a double then keeps its logarithm.
    /// </remarks>
    /// <param name="mean">The positive mean m.</param>
    /// <param name="overdispersion">The overdispersion k, which is 0 or more. Raising it raises the variance.</param>
    public NegativeBinomial(Expr mean, Expr overdispersion)
    {
        DistributionInputs.CheckPositive(mean, nameof(mean));
        ArgumentNullException.ThrowIfNull(overdispersion);
        if (overdispersion.Operation == Operation.Constant && Array.Exists(overdispersion.Data!, k => k < 0))
        {
            throw new ArgumentOutOfRangeException(nameof(overdispersion));
        }

        Mean = mean;
        Overdispersion = overdispersion;
        _logMean = BinomialLikelihood.Logarithm(mean) ?? Functions.Log(mean);
    }

    internal override string Name => "NegativeBinomial";
    internal Expr Mean { get; }
    internal Expr Overdispersion { get; }

    internal void Validate(object owner, int count, string parameter) =>
        DistributionInputs.Validate(owner, count, null, parameter, Mean, Overdispersion);

    internal Expr LogTerms(PoissonResponse counts) =>
        NegativeBinomialProbability.Of(counts.Counts, _logMean, Overdispersion);

    /// <summary>Draws the rate of one row. The count is a Poisson count with this mean.</summary>
    internal static double NextRate(IRandomSource rng, double mean, double overdispersion)
    {
        var shape = 1 / overdispersion;
        if (double.IsInfinity(shape))
        {
            return mean;
        }

        var (center, deviation) = rng.NextLogGamma(shape);
        return mean * Math.Exp(BetaDensity.LogRatio(shape, center - shape, center) + deviation);
    }
}

public sealed partial class Model
{
    /// <summary>Copies counts and adds their independent negative binomial log likelihoods, with every constant.</summary>
    /// <remarks>
    /// A <see cref="PoissonResponse"/> holds the counts and says which are missing. It does not make this a Poisson model.
    /// The same <paramref name="counts"/> in a Poisson regression give a model that <see cref="ModelComparison"/> can
    /// compare with this one.
    /// </remarks>
    public void Observe(string name, NegativeBinomial likelihood, PoissonResponse counts)
    {
        ArgumentNullException.ThrowIfNull(likelihood);
        ArgumentNullException.ThrowIfNull(counts);
        likelihood.Validate(_owner, counts.Count, nameof(likelihood));
        var missing = counts.Missing.IndexOf(true);
        if (missing >= 0)
        {
            throw new ArgumentException($"Missing count at row {missing}.", nameof(counts));
        }

        var terms = likelihood.LogTerms(counts);
        Reserve(name);
        _outcomes.Add(OutcomeSpec.Counts(name, likelihood, counts.Count));
        double[] data = Array.ConvertAll(counts.Counts.ToArray(), y => (double)y);
        _observations.Add(new(name, likelihood.Name, LikelihoodKind.Probability, terms, data, null));
        AddFactor(Functions.Sum(terms));
    }

    /// <summary>Declares negative binomial prediction rows without adding evidence to the model.</summary>
    /// <param name="name">The name of the outcome.</param>
    /// <param name="distribution">The mean and overdispersion, each common to all rows or with one value per row.</param>
    /// <param name="count">The positive number of rows.</param>
    public void Outcome(string name, NegativeBinomial distribution, int count)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        distribution.Validate(_owner, count, nameof(distribution));
        Reserve(name);
        _outcomes.Add(OutcomeSpec.Counts(name, distribution, count));
    }
}

public sealed partial class UpdateModel
{
    /// <summary>Adds new negative binomial counts.</summary>
    public void Observe(string name, NegativeBinomial likelihood, PoissonResponse counts) =>
        _graph.Observe(name, likelihood, counts);

    /// <summary>Declares future negative binomial counts without adding evidence.</summary>
    public void Outcome(string name, NegativeBinomial distribution, int count) => _graph.Outcome(name, distribution, count);
}
