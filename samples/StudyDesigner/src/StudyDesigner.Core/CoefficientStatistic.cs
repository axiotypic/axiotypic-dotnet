// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Integration;
using Axiotypic.Statistics.Distributions;

namespace StudyDesigner.Core;

/// <summary>
/// The t statistic of a regression coefficient in many studies of one size. Each study has other people, so the cause varies more in
/// some studies than in others, and the standard error is not the same in all of them. If it were, the statistic would have a
/// noncentral t distribution. This is the average of those distributions.
/// </summary>
/// <remarks>
/// <para>
/// The variables have normal distributions. What the other variables leave of the cause, and what the regression leaves of the
/// outcome, are then two independent sums of squares with chi-squared distributions.
/// </para>
/// <para>
/// Take their square roots as the sides of a right triangle. Its longest side and its angle are independent. For one angle, the
/// statistic has a central t distribution that is moved and stretched, so only the average over the angle needs an integral.
/// </para>
/// </remarks>
internal sealed class CoefficientStatistic
{
    // These points give ten digits for a study of usual size, and six for the smallest one.
    private static readonly GaussLegendreRule s_rule = GaussLegendreRule.Create(48);

    private readonly StudentTDistribution _distribution;
    private readonly (double Weight, double Stretch, double Move)[] _angles;

    /// <summary>Creates the statistic.</summary>
    /// <param name="size">The number of people. It is at least four more than <paramref name="adjusted"/>.</param>
    /// <param name="adjusted">The number of other variables in the regression, without the intercept.</param>
    public CoefficientStatistic(int size, int adjusted)
    {
        var ofCause = size - adjusted - 1;
        DegreesOfFreedom = ofCause - 1;
        var together = ofCause + DegreesOfFreedom;
        _distribution = new(together);

        // The density of the angle is a power of its cosine times a power of its sine. This far from the top, nothing is left of it.
        var top = double.Atan(double.Sqrt((DegreesOfFreedom - 1.0) / (ofCause - 1)));
        var reach = 3.5 / double.Sqrt(ofCause);
        var (first, last) = (double.Max(0, top - reach), double.Min(double.Pi / 2, top + reach));
        var highest = GetLogDensity(top);
        _angles = new (double, double, double)[s_rule.Nodes.Length];
        var total = 0.0;
        for (var i = 0; i < _angles.Length; i++)
        {
            var angle = double.Lerp(first, last, (1 + s_rule.Nodes[i]) / 2);
            var (sine, cosine) = double.SinCos(angle);
            var weight = s_rule.Weights[i] * double.Exp(GetLogDensity(angle) - highest);
            _angles[i] = (weight, sine * double.Sqrt((double)together / DegreesOfFreedom), cosine * double.Sqrt(together));
            total += weight;
        }

        for (var i = 0; i < _angles.Length; i++)
        {
            _angles[i].Weight /= total;
        }

        double GetLogDensity(double angle) =>
            ((ofCause - 1) * double.Log(double.Cos(angle))) + ((DegreesOfFreedom - 1) * double.Log(double.Sin(angle)));
    }

    /// <summary>The degrees of freedom of the test.</summary>
    public int DegreesOfFreedom { get; }

    /// <summary>The share of the studies with a statistic above a limit.</summary>
    /// <param name="limit">The limit.</param>
    /// <param name="effect">The true effect, divided by the spread of the estimate.</param>
    public double GetShareAbove(double limit, double effect)
    {
        var share = 0.0;
        foreach (var (weight, stretch, move) in _angles)
        {
            share += weight * _distribution.UpperProbability((stretch * limit) - (move * effect));
        }

        return double.Min(share, 1);
    }

    /// <summary>The density of the statistic.</summary>
    /// <param name="statistic">The value.</param>
    /// <param name="effect">The true effect, divided by the spread of the estimate.</param>
    public double GetDensity(double statistic, double effect)
    {
        var density = 0.0;
        foreach (var (weight, stretch, move) in _angles)
        {
            density += weight * stretch * _distribution.Density((stretch * statistic) - (move * effect));
        }

        return density;
    }

    /// <summary>The sum of the estimates with a statistic above a limit, divided by the number of all studies and by the spread.</summary>
    /// <param name="limit">The limit.</param>
    /// <param name="effect">The true effect, divided by the spread of the estimate.</param>
    public double GetMeanAbove(double limit, double effect)
    {
        // The estimate is the effect plus a value of the central distribution, divided by its move. The integral of x f(x) from u up
        // is (v + u^2) f(u) / (v - 1) for the t density f with v degrees of freedom.
        var (mean, degrees) = (0.0, _distribution.DegreesOfFreedom);
        foreach (var (weight, stretch, move) in _angles)
        {
            var from = (stretch * limit) - (move * effect);
            mean += weight * ((effect * _distribution.UpperProbability(from))
                + ((degrees + (from * from)) / (degrees - 1) * _distribution.Density(from) / move));
        }

        return mean;
    }
}
