// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>How the variance of an observation depends on its mean, before any dispersion or precision.</summary>
/// <remarks>
/// The variance of one observation is the dispersion times the value of this law, divided by the precision of the row.
/// Compare laws with ==, which compares references.
/// </remarks>
public sealed class VarianceLaw
{
    private readonly LawKind _kind;
    private readonly Func<double, double>? _variance;
    private readonly Func<double, double, double>? _unitDeviance;

    private VarianceLaw(string name, LawKind kind, double lowestMean, double highestMean)
    {
        Name = name;
        _kind = kind;
        LowestMean = lowestMean;
        HighestMean = highestMean;
    }

    private VarianceLaw(string name, double lowestMean, double highestMean, Func<double, double> variance,
        Func<double, double, double>? unitDeviance) : this(name, LawKind.Custom, lowestMean, highestMean) =>
        (_variance, _unitDeviance) = (variance, unitDeviance);

    internal enum LawKind { Constant, Binomial, Poisson, Gamma, Custom }

    /// <summary>Gets the law of Gaussian data, for which the variance is the same at every mean.</summary>
    public static VarianceLaw Constant { get; } =
        new("constant", LawKind.Constant, double.NegativeInfinity, double.PositiveInfinity);

    /// <summary>Gets the law of a proportion from n trials with probability p, which is <c>p (1 - p) / n</c>.</summary>
    /// <remarks>The numbers of trials come from the response. A response without trials counts as one trial per row.</remarks>
    public static VarianceLaw Binomial { get; } = new("binomial", LawKind.Binomial, 0, 1);

    /// <summary>Gets the law of Poisson counts, for which the variance is the mean.</summary>
    public static VarianceLaw Poisson { get; } = new("poisson", LawKind.Poisson, 0, double.PositiveInfinity);

    /// <summary>Gets the law of gamma data, for which the variance is the square of the mean.</summary>
    /// <remarks>
    /// The standard deviation is then a fixed part of the mean, and that part is the square root of the dispersion. For gamma
    /// data the dispersion is one divided by the shape. Exponential data have a shape of one.
    /// </remarks>
    public static VarianceLaw Gamma { get; } = new("gamma", LawKind.Gamma, 0, double.PositiveInfinity);

    /// <summary>Creates a law from functions, for use with <see cref="GlmSpec.Quasi"/>.</summary>
    /// <remarks>
    /// <para>
    /// The unit deviance measures the distance of an observation y from a mean μ. It is twice the integral of
    /// <c>(y - t) / V(t)</c> for t from μ to y, where V is <paramref name="variance"/>. Without it, the fit has the same
    /// estimates, but no deviance. See <see cref="HasUnitDeviance"/>.
    /// </para>
    /// <para>
    /// <see cref="GlmSpec.Quasi"/> compares the two functions with each other at a few means from the data, and throws if they
    /// do not agree. It cannot check them everywhere. The functions must return the same value each time. An exception stops
    /// the fit and reaches the caller. The functions stay in memory, so no file can hold a model that uses them.
    /// </para>
    /// </remarks>
    /// <param name="name">A name for messages.</param>
    /// <param name="variance">Gets the variance at a mean, which must be positive and finite between the two limits.</param>
    /// <param name="unitDeviance">Gets the unit deviance of an observation, the first argument, from a mean, the second. Null
    /// if you do not have it.</param>
    /// <param name="lowestMean">A number that every mean must exceed.</param>
    /// <param name="highestMean">A number that every mean must stay below.</param>
    /// <exception cref="ArgumentException">The name is empty or only white space.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="highestMean"/> is not above
    /// <paramref name="lowestMean"/>, or one of them is NaN.</exception>
    /// <example>
    /// Counts with extra variation can have the variance μ + μ² / 4, as in a negative binomial distribution with a size of 4.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Regression;
    ///
    /// var law = VarianceLaw.Custom("negative binomial", mean => mean + mean * mean / 4, lowestMean: 0);
    /// double variance = law.GetVariance(8); // 24
    /// </code>
    /// </example>
    public static VarianceLaw Custom(string name, Func<double, double> variance,
        Func<double, double, double>? unitDeviance = null, double lowestMean = double.NegativeInfinity,
        double highestMean = double.PositiveInfinity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(variance);
        ArgumentOutOfRangeException.ThrowIfEqual(lowestMean, double.NaN);
        if (!(highestMean > lowestMean))
        {
            throw new ArgumentOutOfRangeException(nameof(highestMean), highestMean, "The highest mean must exceed the lowest one.");
        }

        return new VarianceLaw(name, lowestMean, highestMean, variance, unitDeviance);
    }

    /// <summary>Gets the name used in messages.</summary>
    public string Name { get; }

    /// <summary>Whether <see cref="Custom"/> created this law.</summary>
    public bool IsCustom => _kind == LawKind.Custom;

    /// <summary>Whether a fit with this law has a deviance. It is false only for a custom law without one.</summary>
    /// <remarks>
    /// Without it, <see cref="ExtendedGlmFit.Deviance"/> is NaN. The fit still estimates the dispersion from the squared
    /// residuals, so it has standard errors.
    /// </remarks>
    public bool HasUnitDeviance => _kind != LawKind.Custom || _unitDeviance is not null;

    /// <summary>Gets the number that every mean exceeds, which can be negative infinity.</summary>
    public double LowestMean { get; }

    /// <summary>Gets the number that every mean stays below, which can be infinity.</summary>
    public double HighestMean { get; }

    /// <summary>Gets the variance of one observation at a mean, for a dispersion and a precision of one.</summary>
    /// <remarks>For <see cref="Binomial"/> this is the variance of one trial.</remarks>
    /// <param name="mean">A mean between <see cref="LowestMean"/> and <see cref="HighestMean"/>. NaN gives NaN.</param>
    /// <exception cref="ArgumentOutOfRangeException">The mean is not between the limits, or the law has no positive, finite
    /// variance there.</exception>
    public double GetVariance(double mean)
    {
        if (double.IsNaN(mean))
        {
            return double.NaN;
        }

        var variance = mean > LowestMean && mean < HighestMean ? Evaluate(mean) : double.NaN;
        return variance > 0 && double.IsFinite(variance) ? variance
            : throw new ArgumentOutOfRangeException(nameof(mean), mean, $"The {this} law has no variance for this mean.");
    }

    /// <summary>Returns the name.</summary>
    public override string ToString() => Name;

    internal LawKind Kind => _kind;

    internal double Evaluate(double mean) => _kind switch
    {
        LawKind.Constant => 1,
        LawKind.Binomial => mean * (1 - mean),
        LawKind.Poisson => mean,
        LawKind.Gamma => mean * mean,
        _ => _variance!(mean),
    };

    /// <summary>Gets the unit deviance of a custom law that has one.</summary>
    internal double EvaluateUnitDeviance(double response, double mean) => _unitDeviance!(response, mean);
}
