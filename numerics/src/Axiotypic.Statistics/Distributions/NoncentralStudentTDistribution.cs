// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// The noncentral t distribution, which the statistic of a t-test follows when the value tested is not the true one.
/// It gives the power of the test, which is the probability that it finds an effect of a given size.
/// </summary>
/// <remarks>
/// <para>
/// The noncentrality is the true difference from the value tested, in standard errors. To get the standard error, use the
/// standard deviation of the population and not that of a sample. With a noncentrality of zero this is
/// <see cref="StudentTDistribution"/>.
/// </para>
/// <para>
/// Z has a standard normal distribution, V has a chi-squared distribution with ν degrees of freedom, and the two are
/// independent. Then (Z + δ) / √(V / ν) has a noncentral t distribution with noncentrality δ. It leans away from zero, so
/// for a positive δ its mean is above its median, and both are above δ.
/// </para>
/// <para>
/// Each probability is an integral over one of the two variables. The integrand has a single peak and falls quickly on
/// both sides of it, so sums at equal steps converge faster than any power of the step. See Trefethen and Weideman,
/// <see href="https://doi.org/10.1137/130932132">The exponentially convergent trapezoidal rule</see> (2014). For
/// probabilities down to 1e-290, the largest relative error found is 8e-13 with a noncentrality up to 30 and 2e-11 with one
/// of 1,000. It grows with the noncentrality, because each term subtracts δ from a rounded number close to it.
/// </para>
/// </remarks>
/// <example>
/// The power of a two-sided test at the 5% level with 64 people in each of two groups, when the true difference is half
/// a standard deviation:
/// <code>
/// using Axiotypic.Statistics.Distributions;
///
/// double critical = new StudentTDistribution(126).UpperQuantile(0.025);
/// var statistic = new NoncentralStudentTDistribution(126, 0.5 * Math.Sqrt(64 / 2.0));
/// double power = statistic.UpperProbability(critical) + statistic.CumulativeProbability(-critical); // 0.8015
/// </code>
/// </example>
public sealed class NoncentralStudentTDistribution : ContinuousDistribution
{
    // From these degrees of freedom up, the series for the variance is within 1e-14. Below them, the difference of two terms
    // is within 5e-14.
    private const double SmallestExpandedDegreesOfFreedom = 60.0;

    // Terms of ν / (ν - 2) - b² in powers of 1 / ν from the first, where b is the ratio of the mean to the noncentrality.
    // They come from the expansion of the logarithm of the gamma function for many degrees of freedom.
    private static readonly double[] s_excessVariance =
    [
        1.0 / 2, 15.0 / 8, 83.0 / 16, 1_605.0 / 128, 7_163.0 / 256, 60_795.0 / 1_024, 250_819.0 / 2_048,
        8_183_085.0 / 32_768, 33_204_863.0 / 65_536, 267_051_345.0 / 262_144,
    ];

    private readonly double _stirlingError;

    // The density of ln(S) at zero, where S = √(V / ν).
    private readonly double _center;

    private NoncentralStudentTDistribution? _mirror;

    /// <summary>Initializes a noncentral t distribution.</summary>
    /// <param name="degreesOfFreedom">The degrees of freedom, which can be a fraction.</param>
    /// <param name="noncentrality">
    /// The true difference from the value tested, in standard errors. It can be negative.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">The degrees of freedom are outside 0.01 to 1e15, or the noncentrality
    /// is outside -1e15 to 1e15.</exception>
    public NoncentralStudentTDistribution(double degreesOfFreedom, double noncentrality)
    {
        DegreesOfFreedom = ValidateDegreesOfFreedom(degreesOfFreedom, nameof(degreesOfFreedom));

        if (noncentrality is not (>= -1e15 and <= 1e15))
        {
            throw new ArgumentOutOfRangeException(
                nameof(noncentrality), noncentrality, "The value must be between -1e15 and 1e15.");
        }

        Noncentrality = noncentrality;
        _stirlingError = GammaFunctions.StirlingError(0.5 * degreesOfFreedom);
        _center = Math.Sqrt(degreesOfFreedom / Math.PI) * Math.Exp(-_stirlingError);
    }

    /// <summary>A function of the distance from the middle of an integral.</summary>
    private interface IIntegrand
    {
        double GetValue(double distance);
    }

    /// <summary>Gets the degrees of freedom.</summary>
    public double DegreesOfFreedom { get; }

    /// <summary>Gets the true difference from the value tested, in standard errors.</summary>
    public double Noncentrality { get; }

    /// <summary>Gets the mean, or NaN for one degree of freedom or fewer. It is further from zero than the noncentrality.</summary>
    public override double Mean => DegreesOfFreedom > 1.0 ? Noncentrality * GetMeanRatio(DegreesOfFreedom, _stirlingError) : double.NaN;

    /// <summary>
    /// Gets the variance, which is infinite for two degrees of freedom or fewer, and NaN for one or fewer.
    /// </summary>
    public override double Variance
    {
        get
        {
            if (DegreesOfFreedom <= 2.0)
            {
                return DegreesOfFreedom > 1.0 ? double.PositiveInfinity : double.NaN;
            }

            var ratio = DegreesOfFreedom / (DegreesOfFreedom - 2.0);
            var excess = GetVarianceOfReciprocal(DegreesOfFreedom, _stirlingError);
            return ratio + (Noncentrality * Noncentrality * excess);
        }
    }

    /// <inheritdoc/>
    public override double Minimum => double.NegativeInfinity;

    /// <inheritdoc/>
    public override double Maximum => double.PositiveInfinity;

    private NoncentralStudentTDistribution Mirror =>
        _mirror ??= new NoncentralStudentTDistribution(DegreesOfFreedom, -Noncentrality) { _mirror = this };

    /// <summary>
    /// Gets the mean of Z + δ over the values of T above <paramref name="x"/>, which is not negative, and zero elsewhere.
    /// This is the mean of a significant estimate in standard errors, times the probability that it is significant.
    /// </summary>
    /// <remarks>It needs at least one degree of freedom. With fewer, the integral can lose its long lower end.</remarks>
    internal double GetPartialMean(double x)
    {
        var peak = new Peak(this, x, 0);
        return (Noncentrality * GetTails(x, 1.0).Upper) + peak.GetIntegral(1.0, 1.0);
    }

    /// <summary>
    /// Gets the mean of Z + δ given that T is above <paramref name="x"/>, which is positive. The noncentrality is not
    /// positive. The result keeps its digits where the probability of such a value rounds to zero.
    /// </summary>
    internal double GetMeanAbove(double x)
    {
        // Both integrals leave out the same factor, which holds everything that can be too small for a double.
        var peak = new Peak(this, x, 0);
        return peak.GetSum(new TailMeanIntegrand(peak, this, isMean: true))
            / peak.GetSum(new TailMeanIntegrand(peak, this, isMean: false));
    }

    /// <summary>
    /// Gets the mean of 1 / S for more than one degree of freedom, where S = √(V / ν). It is the ratio of the mean to the
    /// noncentrality.
    /// </summary>
    /// <param name="degreesOfFreedom">The degrees of freedom ν.</param>
    /// <param name="stirlingError">The <see cref="GammaFunctions.StirlingError"/> of ν / 2.</param>
    internal static double GetMeanRatio(double degreesOfFreedom, double stirlingError)
    {
        // √(ν / 2) Γ((ν - 1) / 2) / Γ(ν / 2), by Stirling's formula.
        var half = 0.5 * degreesOfFreedom;

        // Near one degree of freedom the ratio is close to zero, and the subtraction is exact.
        var logRatio = half < 1.0 ? Math.Log((half - 0.5) / half) : GammaFunctions.LogOnePlus(-0.5 / half);
        return Math.Exp(
            ((half - 1.0) * logRatio)
            + 0.5
            + GammaFunctions.StirlingError(half - 0.5)
            - stirlingError);
    }

    /// <summary>Gets the variance of 1 / S for more than two degrees of freedom, where S = √(V / ν).</summary>
    /// <inheritdoc cref="GetMeanRatio"/>
    internal static double GetVarianceOfReciprocal(double degreesOfFreedom, double stirlingError)
    {
        if (degreesOfFreedom < SmallestExpandedDegreesOfFreedom)
        {
            var mean = GetMeanRatio(degreesOfFreedom, stirlingError);
            return (degreesOfFreedom / (degreesOfFreedom - 2.0)) - (mean * mean);
        }

        // The two terms above nearly cancel.
        var excess = 0.0;
        for (var i = s_excessVariance.Length - 1; i >= 0; i--)
        {
            excess = (excess + s_excessVariance[i]) / degreesOfFreedom;
        }

        return excess;
    }

    private protected override double GetDensity(double x)
    {
        return double.IsInfinity(x) ? 0.0
            : x < 0.0 ? Mirror.GetDensity(-x)
            : GetFront(x, 1.0, scaled: false);
    }

    private protected override double GetLogDensity(double x)
    {
        return double.IsInfinity(x) ? double.NegativeInfinity
            : x < 0.0 ? Mirror.GetLogDensity(-x)
            : new Peak(this, x, 1).GetLogIntegral();
    }

    private protected override double GetScaledDensity(double x, double whole)
    {
        return GetFront(x, whole, scaled: true);
    }

    private protected override (double Lower, double Upper) GetTails(double x, double whole)
    {
        if (double.IsInfinity(x))
        {
            return x > 0.0 ? (whole, 0.0) : (0.0, whole);
        }

        if (x < 0.0)
        {
            var (below, above) = Mirror.GetTails(-x, whole);
            return (above, below);
        }

        if (x == 0.0)
        {
            var beyond = NormalFunctions.Tail(Math.Abs(Noncentrality), 0.0, whole);
            return Noncentrality > 0.0 ? (beyond, whole - beyond) : (whole - beyond, beyond);
        }

        // Integrate the smaller tail, because subtracting the larger one from the whole can lose all its digits. The first
        // choice is wrong only when neither is small, or with few degrees of freedom.
        var isUpper = x >= Noncentrality;
        var tail = GetTail(x, isUpper, whole);
        if (tail > 0.6 * whole)
        {
            isUpper = !isUpper;
            tail = GetTail(x, isUpper, whole);
        }

        return isUpper ? (whole - tail, tail) : (tail, whole - tail);
    }

    private protected override double GetQuantile(double probability, bool upper)
    {
        if (!upper)
        {
            return 0.0 - Mirror.GetQuantile(probability, upper: true);
        }

        if (probability == 0.0)
        {
            return double.PositiveInfinity;
        }

        // The probability of a positive value.
        var above = NormalFunctions.UpperQuantile(probability) + Noncentrality;
        if (above == 0.0)
        {
            return 0.0;
        }

        // Start from the central distribution with the same probability, moved by the noncentrality.
        var start = Math.Log(Math.Max(Math.Abs(above), 1e-3));
        return above > 0.0
            ? SolvePositive(probability, upper: true, start)
            : -Mirror.SolvePositive(probability, upper: false, start);
    }

    private double GetFront(double x, double factor, bool scaled)
    {
        var peak = new Peak(this, x, 1);
        return peak.GetIntegral(factor, scaled ? peak.Product : peak.Scale);
    }

    /// <summary>Integrates one tail at a positive value.</summary>
    private double GetTail(double x, bool upper, double whole)
    {
        var peak = new Peak(this, x, 1);

        // Average over the variable whose distribution is narrower, so that the other factor changes slowly. Few degrees of
        // freedom also give S a long tail near zero, which Z cuts off.
        if (DegreesOfFreedom >= 4.0 && x * x < 2.0 * DegreesOfFreedom)
        {
            var center = new ScaleIntegrand(this, x, 1.0, 0.0, upper, whole);
            var shifted = new ScaleIntegrand(this, x, peak.Scale, peak.Excess, upper, whole);
            var start = shifted.GetValue(0.0) > center.GetValue(0.0) ? shifted : center;
            return Sum(start, 1.0 / Math.Sqrt(2.0 * DegreesOfFreedom));
        }

        // Z + δ is positive, and its density times itself is highest here.
        var root = Math.Sqrt((Noncentrality * Noncentrality) + 4.0);
        var highest = Noncentrality >= 0.0 ? 0.5 * (Noncentrality + root) : 2.0 / (root - Noncentrality);
        var near = new NormalIntegrand(this, x, highest, upper, whole);
        var far = new NormalIntegrand(this, x, peak.Product, upper, whole);
        var product = far.GetValue(0.0) > near.GetValue(0.0) ? peak.Product : highest;
        var integral = Sum(new NormalIntegrand(this, x, product, upper, whole), 1.0 / Math.Sqrt(1.0 + (product * product)));

        // The lower tail also has every negative value of Z + δ.
        return upper ? integral
            : integral + (Noncentrality > 0.0
                ? NormalFunctions.Tail(Noncentrality, 0.0, whole)
                : whole - NormalFunctions.Tail(-Noncentrality, 0.0, whole));
    }

    /// <summary>
    /// Integrates a function with one peak by sums at equal steps, which halve until they agree. Halving the step squares the
    /// relative error, so the last sum is much closer than the agreement.
    /// </summary>
    /// <remarks>
    /// The error swings between positive and negative as the function moves along the steps, so two sums can agree by
    /// chance. The change before the last one shows this. If the sums do converge, it is no more than about the square root
    /// of the agreement.
    /// </remarks>
    private static double Sum<T>(T integrand, double step)
        where T : struct, IIntegrand
    {
        const double Agreement = 1e-10;
        const double EarlierAgreement = 1e-5;
        const double Negligible = 1e-18;

        var sum = integrand.GetValue(0.0);
        var below = Extend(-step);
        var above = Extend(step);
        var integral = step * sum;
        var change = double.PositiveInfinity;

        // Ten halvings are more than any integrand here needs. With a noncentrality near 1e15, rounding can keep the sums from
        // agreeing.
        for (var level = 0; level < 10; level++)
        {
            var middles = 0.0;
            for (var i = -below; i < above; i++)
            {
                middles += integrand.GetValue((i + 0.5) * step);
            }

            var (previous, earlierChange) = (integral, change);
            integral = 0.5 * (integral + (step * middles));
            step *= 0.5;
            below *= 2;
            above *= 2;

            change = Math.Abs(integral - previous);
            if (change <= Agreement * integral && earlierChange <= EarlierAgreement * integral)
            {
                break;
            }
        }

        return integral;

        // Adds values in one direction until they fall below the last digit of the sum.
        int Extend(double signedStep)
        {
            var last = integrand.GetValue(0.0);
            for (var count = 1; ; count++)
            {
                var value = integrand.GetValue(count * signedStep);
                sum += value;
                if (value <= last && value <= Negligible * sum)
                {
                    return count;
                }

                last = value;
            }
        }
    }

    /// <summary>
    /// The integral over s of sᵐ φ(x s - δ) times the density of S, where φ is the standard normal density. The density of
    /// T is this integral with m = 1.
    /// </summary>
    private readonly struct Peak
    {
        private readonly NoncentralStudentTDistribution _distribution;
        private readonly double _logScale;
        private readonly double _deviance;
        private readonly double _distance;
        private readonly double _power;
        private readonly double _root;

        public Peak(NoncentralStudentTDistribution distribution, double x, int power)
        {
            _distribution = distribution;
            _power = distribution.DegreesOfFreedom + power;

            // With q = s √(x² + ν), the integrand is proportional to qᵏ⁻¹ exp(-(q - a)² / 2), and highest in ln(q) where
            // q (q - a) = k.
            var length = double.Hypot(x, Math.Sqrt(distribution.DegreesOfFreedom));
            var ratio = x / length;
            var a = ratio * distribution.Noncentrality;
            var discriminant = Math.Sqrt((a * a) + (4.0 * _power));
            _root = a >= 0.0 ? 0.5 * (a + discriminant) : 2.0 * _power / (discriminant - a);

            Scale = _root / length;
            Product = ratio * _root;

            // At the peak x s - δ follows from the same condition, and with a value far from δ it keeps more digits than the
            // subtraction.
            var gap = Math.FusedMultiplyAdd(-distribution.Noncentrality, Scale, x) / length;
            Excess = (power / length / length) - (ratio * gap);
            _distance = ((power * ratio) + (distribution.DegreesOfFreedom * gap)) / _root;

            // The scale can be too small for a double.
            var isNear = Math.Abs(Excess) < 0.5;
            _logScale = isNear ? 0.5 * GammaFunctions.LogOnePlus(Excess) : Math.Log(_root) - Math.Log(length);
            _deviance = isNear ? GammaFunctions.Deviance(Excess, 1.0 + Excess) : Excess - (2.0 * _logScale);
        }

        /// <summary>Gets the value of S at the peak.</summary>
        public double Scale { get; }

        /// <summary>Gets x times the value of S at the peak.</summary>
        public double Product { get; }

        /// <summary>Gets the square of the value of S at the peak, less one.</summary>
        public double Excess { get; }

        private double Exponent =>
            -0.5 * ((_distance * _distance) + (_distribution.DegreesOfFreedom * _deviance));

        /// <summary>Gets the integral times two factors, with one of them in place of sᵐ at the peak.</summary>
        public double GetIntegral(double factor, double scale)
        {
            return GammaFunctions.ScaledExp(
                Exponent, factor * _distribution._center * GetArea() / NormalFunctions.SqrtTwoPi * scale, 1.0);
        }

        /// <summary>Gets the logarithm of the integral with m = 1.</summary>
        public double GetLogIntegral()
        {
            return Exponent + _logScale + Math.Log(_distribution._center * GetArea()) - NormalFunctions.LogSqrtTwoPi;
        }

        /// <summary>
        /// Gets the ratio of the integrand to its highest value. The distance is from the logarithm of s at the peak.
        /// </summary>
        public double GetRatio(double distance)
        {
            return new PeakIntegrand(_power, _root * _root).GetValue(distance);
        }

        /// <summary>Integrates a function that changes slowly beside this peak, times <see cref="GetRatio"/>.</summary>
        public double GetSum(TailMeanIntegrand integrand)
        {
            return Sum(integrand, 1.0 / Math.Sqrt(_power + (_root * _root)));
        }

        /// <summary>Integrates over ln(s) after dividing by the value at the peak.</summary>
        private double GetArea()
        {
            return Sum(new PeakIntegrand(_power, _root * _root), 1.0 / Math.Sqrt(_power + (_root * _root)));
        }
    }

    /// <summary>The ratio of the integrand in <see cref="Peak"/> to its highest value.</summary>
    private readonly struct PeakIntegrand(double power, double squaredRoot) : IIntegrand
    {
        public double GetValue(double distance)
        {
            // Both terms are zero at the peak and negative elsewhere, so nothing cancels.
            var growth = GammaFunctions.ExpMinusOne(distance);
            return Math.Exp(
                -(power * GammaFunctions.Deviance(growth, 1.0 + growth)) - (0.5 * squaredRoot * growth * growth));
        }
    }

    /// <summary>
    /// The probability that Z + δ is above x s, or its mean there times that probability, times the density of ln(S) at
    /// ln(s). Both leave out the highest value of φ(x s - δ) times that density.
    /// </summary>
    private readonly struct TailMeanIntegrand(
        Peak peak, NoncentralStudentTDistribution distribution, bool isMean) : IIntegrand
    {
        public double GetValue(double distance)
        {
            var product = peak.Product + (peak.Product * GammaFunctions.ExpMinusOne(distance));
            var normal = product - distribution.Noncentrality;
            var tail = NormalFunctions.SqrtTwoPi * NormalFunctions.ScaledTail(normal);

            // The mean is x s plus the mean distance beyond it, so nothing cancels.
            return peak.GetRatio(distance) * (isMean ? (product * tail) + GetMeanDistance(normal, tail) : tail);
        }

        /// <summary>Gets the integral of (z - y) φ(z) over z above y, divided by φ(y).</summary>
        private static double GetMeanDistance(double y, double tail)
        {
            if (y < 30.0)
            {
                return 1.0 - (y * tail);
            }

            // The two terms above nearly cancel. This is 1 / y² - 3 / y⁴ + 15 / y⁶ - …
            var inverse = 1.0 / y / y;
            var sum = 1.0;
            for (var odd = 21.0; odd >= 3.0; odd -= 2.0)
            {
                sum = 1.0 - (odd * inverse * sum);
            }

            return inverse * sum;
        }
    }

    /// <summary>
    /// The probability that Z + δ is above or below x s, times the density of ln(S) at ln(s). The distance is from the
    /// logarithm of <paramref name="scale"/>, whose square less one is <paramref name="excess"/>.
    /// </summary>
    private readonly struct ScaleIntegrand(
        NoncentralStudentTDistribution distribution, double x, double scale, double excess, bool upper, double whole)
        : IIntegrand
    {
        public double GetValue(double distance)
        {
            var growth = GammaFunctions.ExpMinusOne(distance);
            var mu = excess + ((1.0 + excess) * growth * (2.0 + growth));
            var normal = Math.FusedMultiplyAdd(x, scale * (1.0 + growth), -distribution.Noncentrality);
            var beyond = NormalFunctions.Tail(Math.Abs(normal), 0.0, whole);
            var probability = upper == (normal > 0.0) ? beyond : whole - beyond;
            var degrees = distribution.DegreesOfFreedom;
            var argument = degrees * (1.0 + mu);

            return argument == 0.0 || probability == 0.0
                ? 0.0
                : GammaFunctions.FrontWithExcess(
                    degrees, argument, degrees * mu, distribution._stirlingError, degrees * probability);
        }
    }

    /// <summary>
    /// The probability that S is below or above w / x, times the density of ln(Z + δ) at ln(w). The distance is from the
    /// logarithm of <paramref name="product"/>.
    /// </summary>
    private readonly struct NormalIntegrand(
        NoncentralStudentTDistribution distribution, double x, double product, bool upper, double whole)
        : IIntegrand
    {
        public double GetValue(double distance)
        {
            var w = product + (product * GammaFunctions.ExpMinusOne(distance));
            if (w == 0.0)
            {
                return 0.0;
            }

            var probability = GetProbability(w);
            return NormalFunctions.Density(w - distribution.Noncentrality, 1.0, w * probability);
        }

        private double GetProbability(double w)
        {
            var degrees = distribution.DegreesOfFreedom;
            var ratio = w / x;

            if (ratio > 1e140)
            {
                return upper ? whole : 0.0;
            }

            if (ratio < 1e-140)
            {
                // The square is too small for a double, but with few degrees of freedom the probability is not.
                var lower = GammaFunctions.FrontNearZero(
                    degrees,
                    Math.Log(degrees) + (2.0 * (Math.Log(w) - Math.Log(x))),
                    distribution._stirlingError,
                    whole,
                    1.0);
                return upper ? lower : whole - lower;
            }

            var tails = GammaFunctions.TailsWithExcess(
                degrees,
                degrees * ratio * ratio,
                degrees * (ratio - 1.0) * (ratio + 1.0),
                distribution._stirlingError,
                whole);
            return upper ? tails.Lower : tails.Upper;
        }
    }
}
