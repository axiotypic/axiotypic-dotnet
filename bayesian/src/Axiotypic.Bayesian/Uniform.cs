// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Bayesian;

/// <summary>Independent values with constant density between two fixed finite bounds.</summary>
/// <remarks>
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

/// <summary>A fixed interval for the scaled logit, shared by the graph and the projection of draws.</summary>
internal readonly record struct Interval(double Lower, double Upper)
{
    internal static Interval Create(double lower, double upper)
    {
        if (!double.IsFinite(lower))
        {
            throw new ArgumentOutOfRangeException(nameof(lower));
        }

        if (!double.IsFinite(upper) || upper <= lower)
        {
            throw new ArgumentOutOfRangeException(nameof(upper), "Supply a finite upper bound greater than the lower bound.");
        }

        return new Interval(lower, upper);
    }

    internal Support Support => this is { Lower: 0, Upper: 1 }
        ? Support.Unit : new Support(ParameterTransform.ScaledLogit, this);

    // The distance between two finite endpoints can overflow. Halving first is safe only in that case.
    private double HalfWidth => (0.5 * Upper) - (0.5 * Lower);

    internal double LogWidth => double.IsFinite(Upper - Lower)
        ? Math.Log(Upper - Lower) : Math.Log(HalfWidth) + Math.Log(2);

    internal double FromCoordinate(double z)
    {
        if (z == 0)
        {
            var sum = Lower + Upper;
            return double.IsFinite(sum) ? sum / 2 : (Lower / 2) + (Upper / 2);
        }

        // Measure from the nearer endpoint so the small tail survives even when the other rounds to one.
        var (scale, fraction, _) = Tail(z);
        return z > 0 ? Math.FusedMultiplyAdd(-scale, fraction, Upper) : Math.FusedMultiplyAdd(scale, fraction, Lower);
    }

    internal double Derivative(double z)
    {
        var (scale, fraction, complement) = Tail(z);
        return scale * fraction * complement;
    }

    // With r = exp(−|z|/2), the distance from the nearer bound is width × r × r/(1 + r²).
    // Multiply by the width before squaring, since r² can underflow even when the distance is appreciable.
    private (double Scale, double Fraction, double Complement) Tail(double z)
    {
        var r = Math.Exp(-0.5 * Math.Abs(z));
        var denominator = 1 + (r * r);
        var width = Upper - Lower;
        return double.IsFinite(width)
            ? (width * r, r / denominator, 1 / denominator)
            : (HalfWidth * r, 2 * r / denominator, 1 / denominator);
    }
}
