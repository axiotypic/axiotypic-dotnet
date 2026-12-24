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
    public Beta(Expr alpha, Expr beta) : base(alpha, beta)
    {
        DistributionInputs.CheckPositive(alpha, nameof(alpha));
        DistributionInputs.CheckPositive(beta, nameof(beta));
        _alpha = alpha;
        _beta = beta;
    }

    internal override string Name => "Beta";
    internal override Support Support => Support.Unit;
    internal override string Range => "more than 0 and less than 1";
    internal override Expr Mean => _alpha / (_alpha + _beta);
    internal override string InputName => "shape";

    internal override Expr LogDensity(Expr coordinates, Expr values) => Functions.Sum(LogitTerms(coordinates));

    internal override bool Contains(double value) => value is > 0 and < 1;

    internal override Expr ObservedTerms(Expr observed)
    {
        // The density of x is that of its log odds divided by dx / du = x (1 - x).
        if (observed.Operation != Operation.Constant)
        {
            var known = BinomialLikelihood.LogOdds(observed);
            var (success, failure) = known is null
                ? (Functions.Log(observed), Functions.Log(1 - observed))
                : (Functions.LogLogistic(known), Functions.Log1mLogistic(known));
            return LogitTerms(known ?? success - failure) - (success + failure);
        }

        var values = observed.Data!;
        return LogitTerms(Expr.Constant(Array.ConvertAll(values, Logit)))
            - Expr.Constant(Array.ConvertAll(values, x => Math.Log(x) + Math.Log(1 - x)));
    }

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

    // Near 1/2 the two logarithms cancel. There, 2 x - 1 is exact and the odds are 1 + (2 x - 1) / (1 - x). Near 0 the
    // rounding of 1 - x is far smaller than that of ln x.
    internal static double Logit(double x) => x is >= 0.25 and <= 0.75
        ? CompiledModel.LogOnePlus(((2 * x) - 1) / (1 - x))
        : Math.Log(x) - Math.Log(1 - x);
}
