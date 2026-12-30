// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Independent values with constant density between two fixed finite bounds.</summary>
/// <remarks>
/// Intervals of the same width inside the bounds have equal probability.
/// For bounds a and b the mean is (a + b) / 2 and the variance is (b − a)² / 12. Observations include both
/// endpoints. As a prior the coordinate is the log odds of (x − a) / (b − a). The value can round to either
/// endpoint even when the coordinate is finite.
/// </remarks>
public sealed class Uniform : RealDistribution
{
    private readonly Interval _interval;

    /// <summary>Specifies the same interval for every element.</summary>
    /// <param name="lower">The lower bound a.</param>
    /// <param name="upper">The upper bound b, greater than <paramref name="lower"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">A bound is not finite or the upper bound is not greater.</exception>
    public Uniform(double lower, double upper) => _interval = Interval.Create(lower, upper);

    internal Interval Bounds => _interval;
    internal override string Name => "Uniform";
    internal override Support Support => _interval.Support;
    internal override string Range => $"between {_interval.Lower} and {_interval.Upper}, inclusive";
    internal override Expr Mean => _interval.FromCoordinate(0);
    internal override string InputName => "bounds";

    // For p = logistic(z), dx/dz = (b − a) p (1 − p). The width cancels the density 1/(b − a).
    internal override (Expr Target, Expr Density) PriorTerms(Expr coordinates, Expr values)
    {
        var target = Functions.Sum(Functions.LogLogistic(coordinates) + Functions.Log1mLogistic(coordinates));
        return (target, -values.Length * _interval.LogWidth);
    }

    internal override bool Contains(double value) => value >= _interval.Lower && value <= _interval.Upper;

    internal override Expr ObservedTerms(Expr observed)
    {
        var terms = new double[observed.Length];
        Array.Fill(terms, -_interval.LogWidth);
        return new Expr(Operation.Constant, terms.Length, data: terms);
    }

    // The bounds are checked once at construction. There are no inputs that depend on a draw.
    internal override bool Accepts(ReadOnlySpan<double> inputs) => true;

    internal override double Draw(ReadOnlySpan<double> inputs, IRandomSource rng)
    {
        var p = rng.NextOpenDouble();
        return Math.Log(p / (1 - p));
    }
}
