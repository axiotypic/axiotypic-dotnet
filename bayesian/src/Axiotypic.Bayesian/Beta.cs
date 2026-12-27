// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Independent values between 0 and 1.</summary>
/// <remarks>
/// With shapes α and β the mean is α / (α + β) and the variance is α β / ((α + β)² (α + β + 1)). To set a mean m and a
/// concentration k = α + β, pass m k and (1 − m) k. As a prior, the unconstrained coordinate is the log odds. An
/// observed value cannot be exactly 0 or 1. The density there can be 0, finite or infinite, which depends on the shapes.
/// </remarks>
public sealed class Beta : RealDistribution
{
    private readonly Expr _alpha;
    private readonly Expr _beta;

    /// <summary>Specifies two positive shapes.</summary>
    /// <param name="alpha">The first shape α. Raising it raises the values.</param>
    /// <param name="beta">The second shape β. Raising it lowers the values.</param>
    /// <exception cref="ArgumentNullException">An input is a null expression.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A number is not finite or a constant shape is not positive.
    /// </exception>
    public Beta(DistributionInput alpha, DistributionInput beta)
        : base(alpha.Named(nameof(alpha)), beta.Named(nameof(beta)))
    {
        _alpha = Inputs[0];
        _beta = Inputs[1];
        DistributionInputs.CheckPositive(_alpha, nameof(alpha));
        DistributionInputs.CheckPositive(_beta, nameof(beta));
    }

    internal override string Name => "Beta";
    internal override Support Support => Support.Unit;
    internal override string Range => "more than 0 and less than 1";
    internal override Expr Mean => _alpha / (_alpha + _beta);
    internal override string InputName => "shape";

    internal override (Expr Target, Expr Density) PriorTerms(Expr coordinates, Expr values)
    {
        // One operation holds the density and the change of variables, because their large parts cancel.
        var shapes = new Expr(Operation.Concat, checked(_alpha.Length + _beta.Length), _alpha, _beta);
        var terms = new Expr(Operation.BetaLogit, coordinates.Length, coordinates, shapes);
        // A uniform prior must give exactly equal weights, even in the far tails.
        if (_alpha is { Operation: Operation.Constant, Data: [1] } &&
            _beta is { Operation: Operation.Constant, Data: [1] })
        {
            return (Functions.Sum(terms), Expr.Constant(0));
        }

        // Recover log(p (1 - p)) from the log odds even if p rounded to an endpoint.
        var jacobian = Functions.LogLogistic(coordinates) + Functions.Log1mLogistic(coordinates);
        return (Functions.Sum(terms), Functions.Sum(terms - jacobian));
    }

    internal override bool Contains(double value) => value is > 0 and < 1;

    internal override Expr ObservedTerms(Expr observed)
    {
        // Each value, then the part of its log density that depends on neither shape. The log odds of a value would lose
        // digits that the derivatives of large shapes need.
        var values = observed.Data!;
        return new Expr(Operation.BetaData, values.Length, _alpha, _beta,
            data: [.. values, .. Array.ConvertAll(values, BetaKernels.ValueTerm)]);
    }

    // The density of large shapes needs a finite sum too.
    internal override bool Accepts(ReadOnlySpan<double> inputs) =>
        inputs[0] > 0 && inputs[1] > 0 && double.IsFinite(inputs[0] + inputs[1]);

    internal override double Draw(ReadOnlySpan<double> inputs, IRandomSource rng) =>
        rng.NextBetaLogit(inputs[0], inputs[1]);
}
