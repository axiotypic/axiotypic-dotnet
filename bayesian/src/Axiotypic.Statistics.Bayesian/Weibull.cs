// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Positive lifetimes with survival probability exp(−(time / scale)^shape).</summary>
/// <remarks>
/// For shape one this is exponential with rate 1 / scale. Among those still at risk, the event rate
/// rises over time for shape greater than one and falls for shape less than one. Both inputs can vary
/// by row. For example, use an exponential of a linear predictor for the scale.
/// Observations must be strictly positive. A prior uses the logarithm as its coordinate.
/// </remarks>
public sealed class Weibull : RealDistribution
{
    /// <summary>Specifies the positive shape and scale. The scale has the same units as the lifetime.</summary>
    /// <exception cref="ArgumentNullException">An input is a null expression.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A number is not finite or a constant input is not positive.</exception>
    public Weibull(DistributionInput shape, DistributionInput scale)
        : base(shape.Named(nameof(shape)), scale.Named(nameof(scale)))
    {
        DistributionInputs.CheckPositive(Inputs[0], nameof(shape));
        DistributionInputs.CheckPositive(Inputs[1], nameof(scale));
    }

    internal override string Name => "Weibull";
    internal override Support Support => Support.Positive;
    internal override string Range => "more than 0";
    internal override string InputName => "shape or scale";
    internal override Expr Mean => Functions.Exp(Functions.Log(Inputs[1]) + Functions.LogGamma(1 + (1 / Inputs[0])));
    internal override bool Contains(double value) => value > 0;
    internal override bool Accepts(ReadOnlySpan<double> inputs) => inputs[0] > 0 && inputs[1] > 0;

    // H(x) = (x/scale)^shape is the cumulative hazard. The density on the log scale is shape * H * exp(-H).
    private Expr LogTimeTerms(Expr logTime)
    {
        var logHazard = Inputs[0] * (logTime - Functions.Log(Inputs[1]));
        return Functions.Log(Inputs[0]) + logHazard - Functions.Exp(logHazard);
    }

    internal override (Expr Target, Expr Density) PriorTerms(Expr coordinates, Expr values)
    {
        var terms = LogTimeTerms(coordinates);
        return (Functions.Sum(terms), Functions.Sum(terms - coordinates));
    }

    internal override Expr ObservedTerms(Expr observed)
    {
        var logTime = Functions.Log(observed);
        return LogTimeTerms(logTime) - logTime;
    }

    internal override double Draw(ReadOnlySpan<double> inputs, IRandomSource rng)
    {
        var probability = rng.NextOpenDouble();
        var time = new WeibullDistribution(inputs[0], inputs[1]).Quantile(probability);
        // Keep the same draw on the log scale if the time overflows or loses precision near zero.
        return double.IsNormal(time) ? Math.Log(time)
            : Math.Log(inputs[1]) + (Math.Log(-VectorFunctions.LogOnePlus(-probability)) / inputs[0]);
    }

    // H(b) - H(a) = H(b) (1 - exp(-shape log(b/a))). Keep its log even when both hazards underflow.
    private static (double Log, double ShapeSlope) Increment(Interval row, double shape, double scale)
    {
        var (a, b) = row;
        var end = LogRatio(b, scale);
        if (a == 0)
        {
            return (shape * end, end);
        }

        var width = LogRatio(b, a);
        var t = shape * width;
        var log = t == 0 ? Math.Log(shape) + Math.Log(width) : BinomialKernels.LogOneMinusExp(-t);
        return ((shape * end) + log, end + (t == 0 ? 1 / shape : width / BinomialKernels.ExpMinusOne(t)));
    }

    private static double LogRatio(double x, double y) => Math.Abs(x - y) < 0.5 * y
        ? VectorFunctions.LogOnePlus((x - y) / y) : Math.Log(x) - Math.Log(y);

    internal static (double, double, double) Report(Interval row, double shape, double scale)
    {
        if (!(shape > 0 && scale > 0))
        {
            return (double.NaN, 0, 0);
        }

        var (a, b) = row;
        var start = a == 0 ? 0 : LogRatio(a, scale);
        var hazard = a == 0 ? 0 : Math.Exp(shape * start);
        if (a == b)
        {
            var log = Math.Log(shape) + (shape * start) - hazard - Math.Log(a);
            return (log, (1 / shape) + ((1 - hazard) * start), (hazard - 1) * shape / scale);
        }

        if (double.IsPositiveInfinity(b))
        {
            return (-hazard, -hazard * start, hazard * shape / scale);
        }

        var (logDelta, slope) = Increment(row, shape, scale);
        var delta = Math.Exp(logDelta);
        var mass = delta == 0 ? logDelta : BinomialKernels.LogOneMinusExp(-delta);
        var weight = delta == 0 ? 1 : double.IsInfinity(delta) ? 0 : delta / BinomialKernels.ExpMinusOne(delta);
        return (mass - hazard, (weight * slope) - (hazard * start), (hazard - weight) * shape / scale);
    }

    internal static double ConditionalDraw(Interval row, double shape, double scale, IRandomSource rng)
    {
        // H(X) has an exponential distribution with rate one. Given survival to a, its excess over H(a)
        // has the same law, restricted to the available increment when there is an upper limit.
        var logWidth = double.IsPositiveInfinity(row.Upper) ? double.PositiveInfinity : Increment(row, shape, scale).Log;
        var u = rng.NextOpenDouble();
        var logExcess = logWidth < -36 ? logWidth + Math.Log(u)
            : Math.Log(-VectorFunctions.LogOnePlus(u * BinomialKernels.ExpMinusOne(-Math.Exp(logWidth))));
        var start = shape * LogRatio(row.Lower, scale);
        var logHazard = Math.Max(start, logExcess) + VectorFunctions.LogOnePlus(Math.Exp(-Math.Abs(start - logExcess)));
        return Math.Exp(Math.Log(scale) + (logHazard / shape));
    }
}
