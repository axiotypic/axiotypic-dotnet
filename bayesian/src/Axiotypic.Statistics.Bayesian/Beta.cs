// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A continuous distribution between zero and one, often used as a prior for a probability.</summary>
/// <remarks>
/// <c>new Beta(1, 1)</c> is uniform. With a Beta(α, β) prior on a fixed success probability, observing s successes
/// and f failures in independent trials gives a Beta(α + s, β + f) posterior.
/// With shapes α and β the mean is α / (α + β) and the variance is α β / ((α + β)² (α + β + 1)). To set the mean and
/// the sum of the shapes, use <see cref="FromMeanAndConcentration"/>. As a prior, the unconstrained coordinate is the
/// log odds. An observed value cannot be exactly 0 or 1. The density there can be 0, finite or infinite, depending on
/// the shapes.
/// </remarks>
public sealed class Beta : RealDistribution
{
    private readonly Expr _alpha;
    private readonly Expr _beta;

    /// <summary>Specifies two positive shapes.</summary>
    /// <param name="alpha">The first shape α. Increasing it alone raises the mean.</param>
    /// <param name="beta">The second shape β. Increasing it alone lowers the mean.</param>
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

    /// <summary>Specifies the mean and the sum of the two shapes.</summary>
    /// <param name="mean">The mean m, strictly between 0 and 1.</param>
    /// <param name="concentration">The positive concentration k. Larger values reduce the variance.</param>
    /// <returns>A beta distribution with shapes m k and (1 − m) k.</returns>
    /// <remarks>
    /// Each input can be a scalar or a vector. For a beta parameter or a <see cref="Functions.Logistic"/> expression,
    /// both shapes use the log odds, even through a complement or <see cref="Functions.Gather"/>. For a
    /// <see cref="Functions.Phi"/> or <see cref="Functions.InverseCloglog"/> expression, both use its argument in the
    /// same way. A fit rejects a position where a shape rounds to zero or the sum of the shapes overflows.
    /// </remarks>
    /// <exception cref="ArgumentNullException">An input is a null expression.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A number is not finite, a constant is outside its range, or the constant inputs give a shape of zero.
    /// </exception>
    /// <exception cref="ArgumentException">The inputs cannot pair by length, model or group dimension.</exception>
    public static Beta FromMeanAndConcentration(DistributionInput mean, DistributionInput concentration) =>
        new(mean.Named(nameof(mean)), concentration.Named(nameof(concentration)));

    private Beta((string Name, Expr Value) mean, (string Name, Expr Value) concentration)
        : base(BetaShapes.FromMeanAndConcentration(mean.Value, concentration.Value), mean, concentration)
    {
        _alpha = Inputs[0];
        _beta = Inputs[1];
    }

    internal override string Name => "Beta";
    internal override Support Support => Support.Unit;
    internal override string Range => "more than 0 and less than 1";
    internal override Expr Mean => _alpha / (_alpha + _beta);
    internal override string InputName => "shape";

    internal override (Expr Target, Expr Density) PriorTerms(Expr coordinates, Expr values)
    {
        var terms = LogOddsTerms(coordinates, _alpha, _beta);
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

    /// <summary>Gets the log density of each log odds, including the change of variables from the probability.</summary>
    internal static Expr LogOddsTerms(Expr logOdds, Expr alpha, Expr beta)
    {
        // One operation holds the density and the change of variables, because their large parts cancel.
        var shapes = new Expr(Operation.Concat, checked(alpha.Length + beta.Length), alpha, beta);
        return new Expr(Operation.BetaLogit, logOdds.Length, logOdds, shapes);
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
