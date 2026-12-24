// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

/// <summary>The values that a continuous distribution can give.</summary>
/// <remarks>
/// A model chooses the coordinate of a parameter from this, and adds the change of variables to the density. The
/// coordinate is the value itself for any real number, the logarithm for a positive number, and the log odds for a number
/// between 0 and 1.
/// </remarks>
public sealed class Support
{
    private readonly Func<double, bool> _contains;

    private Support(ParameterTransform transform, string range, Func<double, bool> contains) =>
        (Transform, Range, _contains) = (transform, range, contains);

    /// <summary>Gets the support of a distribution that can give any real number.</summary>
    public static Support Real { get; } = new(ParameterTransform.Identity, "finite", _ => true);

    /// <summary>Gets the support of a distribution of numbers above 0. It refuses an observed 0.</summary>
    public static Support Positive { get; } = new(ParameterTransform.Log, "more than 0", x => x > 0);

    /// <summary>Gets the support of a distribution of positive numbers that also accepts an observed 0.</summary>
    /// <remarks>Use this only if the density at 0 is finite and not zero. A parameter is still always above 0.</remarks>
    public static Support NonNegative { get; } = new(ParameterTransform.Log, "0 or more", x => x >= 0);

    /// <summary>Gets the support of a distribution of numbers between 0 and 1. It refuses an observed 0 or 1.</summary>
    public static Support Unit { get; } =
        new(ParameterTransform.Logit, "more than 0 and less than 1", x => x is > 0 and < 1);

    internal ParameterTransform Transform { get; }

    /// <summary>Gets which values <see cref="Contains"/> accepts, to complete "The value must be".</summary>
    internal string Range { get; }

    /// <summary>Returns whether a finite value is one that the distribution can give.</summary>
    internal bool Contains(double value) => _contains(value);

    /// <summary>Returns the values that unconstrained coordinates stand for.</summary>
    internal Expr Values(Expr coordinates) => Transform switch
    {
        ParameterTransform.Log => Functions.Exp(coordinates),
        ParameterTransform.Logit => Functions.Logistic(coordinates),
        _ => coordinates,
    };

    /// <summary>Returns the coordinate of one value. It is infinite at a limit and NaN outside the support.</summary>
    internal double Coordinate(double value) => Transform switch
    {
        ParameterTransform.Log => Math.Log(value),
        ParameterTransform.Logit => Beta.Logit(value),
        _ => value,
    };

    /// <summary>Returns the logarithm of the change of variables for each coordinate, or null if there is none.</summary>
    internal Expr? LogJacobian(Expr coordinates) => Transform switch
    {
        // d exp(u) / du = exp(u), and the inverse logit p of u has dp / du = p (1 - p).
        ParameterTransform.Log => coordinates,
        ParameterTransform.Logit => Functions.LogLogistic(coordinates) + Functions.Log1mLogistic(coordinates),
        _ => null,
    };

    /// <summary>Returns zeros, or NaN where a value that is not fixed leaves the support. Null if that cannot happen.</summary>
    internal Expr? Guard(Expr values) => Transform switch
    {
        ParameterTransform.Log when BinomialLikelihood.Logarithm(values) is null => 0 * Functions.Log(values),
        ParameterTransform.Logit when BinomialLikelihood.LogOdds(values) is null =>
            0 * (Functions.Log(values) + Functions.Log(1 - values)),
        _ => null,
    };
}
