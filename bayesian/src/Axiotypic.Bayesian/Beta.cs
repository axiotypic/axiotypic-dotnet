// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Independent values between 0 and 1.</summary>
/// <remarks>
/// With shapes α and β the mean is α / (α + β) and the variance is α β / ((α + β)² (α + β + 1)). To set a mean m and a
/// concentration k = α + β, pass m k and (1 − m) k. As a prior, the unconstrained coordinate is the log odds.
/// </remarks>
public sealed class Beta : RealDistribution
{
    private readonly Expr _alpha;
    private readonly Expr _beta;

    /// <summary>Specifies two fixed positive shapes.</summary>
    /// <param name="alpha">The first shape α. Raising it raises the values.</param>
    /// <param name="beta">The second shape β. Raising it lowers the values.</param>
    public Beta(double alpha, double beta)
        : this(DistributionInputs.Constant(alpha, nameof(alpha)), DistributionInputs.Constant(beta, nameof(beta)))
    {
    }

    /// <summary>Specifies two positive shapes that can depend on other parameters.</summary>
    /// <param name="alpha">The first shape α. Raising it raises the values.</param>
    /// <param name="beta">The second shape β. Raising it lowers the values.</param>
    public Beta(Expr alpha, Expr beta) : base((nameof(alpha), alpha), (nameof(beta), beta))
    {
        DistributionInputs.CheckPositive(alpha, nameof(alpha));
        DistributionInputs.CheckPositive(beta, nameof(beta));
        _alpha = alpha;
        _beta = beta;
    }

    internal override Support Support => Support.Unit;
    internal override Expr Mean => _alpha / (_alpha + _beta);
    internal override string InputName => "shape";

    internal override Expr LogDensity(Expr coordinates, Expr values) => Functions.Sum(LogitTerms(coordinates));

    // The density of large shapes needs a finite sum too.
    internal override bool Accepts(ReadOnlySpan<double> inputs) =>
        inputs[0] > 0 && inputs[1] > 0 && double.IsFinite(inputs[0] + inputs[1]);

    internal override double Draw(ReadOnlySpan<double> inputs, IRandomSource rng) =>
        rng.NextBetaLogit(inputs[0], inputs[1]);

    // One operation holds the density and the change of variables, because their large parts cancel.
    private Expr LogitTerms(Expr logits)
    {
        var shapes = new Expr(Operation.Concat, checked(_alpha.Length + _beta.Length), _alpha, _beta);
        return new Expr(Operation.BetaLogit, logits.Length, logits, shapes);
    }
}
