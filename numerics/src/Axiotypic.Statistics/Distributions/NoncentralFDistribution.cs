// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// The noncentral F distribution, which the statistic of an F-test follows when the hypothesis that it tests is false. It
/// gives the power of the test, which is the probability that it finds an effect of a given size.
/// </summary>
/// <remarks>
/// <para>
/// The noncentrality says how far the truth is from the hypothesis. For a test that compares two regressions, fit the
/// smaller one to the true means. The noncentrality is the sum of the squared residuals, divided by the variance of the
/// noise. With a noncentrality of zero this is <see cref="FDistribution"/>.
/// </para>
/// <para>
/// Add up the squares of d₁ independent normal values with variance one, whose squared means add up to λ. V has a
/// chi-squared distribution with d₂ degrees of freedom and is independent of them. The sum over d₁, divided by V over d₂,
/// has a noncentral F distribution with noncentrality λ. With one degree of freedom in the numerator it is the square of a
/// value from <see cref="NoncentralStudentTDistribution"/> whose noncentrality is √λ.
/// </para>
/// <para>
/// Each probability is an average of those of beta distributions, with weights from a Poisson distribution of mean λ / 2.
/// With a large noncentrality the terms change slowly from one count to the next, so the sum takes a few at equal steps.
/// Such sums converge faster than any power of the step. See Trefethen and Weideman,
/// <see href="https://doi.org/10.1137/130932132">The exponentially convergent trapezoidal rule</see> (2014).
/// </para>
/// </remarks>
/// <example>
/// The power of an F-test at the 5% level that compares four groups of 45 people. The means of two groups are a quarter of
/// a standard deviation below the average, and those of the other two are as far above it.
/// <code>
/// using Axiotypic.Statistics.Distributions;
///
/// double critical = new FDistribution(3, 176).UpperQuantile(0.05);
/// var statistic = new NoncentralFDistribution(3, 176, noncentrality: 180 * 0.25 * 0.25);
/// double power = statistic.UpperProbability(critical); // 0.804
/// </code>
/// </example>
public sealed class NoncentralFDistribution : ContinuousDistribution
{
    // Below this count the first terms can matter, so the sum takes every one. From it up, the term at zero is less than
    // 1e-20 of the largest.
    private const double SmallestSpacedCount = 100.0;

    private readonly double _a;
    private readonly double _b;
    private readonly double _errorOfB;
    private readonly double _unit;

    /// <summary>
    /// Initializes a noncentral F distribution. The degrees of freedom can be fractions.
    /// </summary>
    /// <param name="numeratorDegreesOfFreedom">The degrees of freedom of the numerator.</param>
    /// <param name="denominatorDegreesOfFreedom">The degrees of freedom of the denominator.</param>
    /// <param name="noncentrality">
    /// The sum of the squared differences between the true means and those that the hypothesis allows, divided by the variance.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">The degrees of freedom are outside 0.01 to 1e15, or the noncentrality
    /// is outside 0 to 1e15.</exception>
    public NoncentralFDistribution(
        double numeratorDegreesOfFreedom, double denominatorDegreesOfFreedom, double noncentrality)
    {
        NumeratorDegreesOfFreedom =
            ValidateDegreesOfFreedom(numeratorDegreesOfFreedom, nameof(numeratorDegreesOfFreedom));
        DenominatorDegreesOfFreedom =
            ValidateDegreesOfFreedom(denominatorDegreesOfFreedom, nameof(denominatorDegreesOfFreedom));

        if (noncentrality is not (>= 0.0 and <= 1e15))
        {
            throw new ArgumentOutOfRangeException(
                nameof(noncentrality), noncentrality, "The value must be between 0 and 1e15.");
        }

        Noncentrality = noncentrality;
        _a = 0.5 * numeratorDegreesOfFreedom;
        _b = 0.5 * denominatorDegreesOfFreedom;
        _errorOfB = GammaFunctions.StirlingError(_b);
        _unit = numeratorDegreesOfFreedom / denominatorDegreesOfFreedom;
    }

    /// <summary>A term of a sum over counts from zero.</summary>
    private interface ITerm
    {
        double GetValue(double count);
    }

    /// <summary>Gets the degrees of freedom of the numerator.</summary>
    public double NumeratorDegreesOfFreedom { get; }

    /// <summary>Gets the degrees of freedom of the denominator.</summary>
    public double DenominatorDegreesOfFreedom { get; }

    /// <summary>Gets how far the truth is from the hypothesis tested.</summary>
    public double Noncentrality { get; }

    /// <summary>Gets the mean, or NaN for two degrees of freedom or fewer in the denominator.</summary>
    public override double Mean => DenominatorDegreesOfFreedom > 2.0
        ? (1.0 + (Noncentrality / NumeratorDegreesOfFreedom))
            * (DenominatorDegreesOfFreedom / (DenominatorDegreesOfFreedom - 2.0))
        : double.NaN;

    /// <summary>
    /// Gets the variance, which is infinite for four degrees of freedom or fewer in the denominator, and NaN for two
    /// or fewer.
    /// </summary>
    public override double Variance
    {
        get
        {
            if (DenominatorDegreesOfFreedom <= 4.0)
            {
                return DenominatorDegreesOfFreedom > 2.0 ? double.PositiveInfinity : double.NaN;
            }

            var rest = DenominatorDegreesOfFreedom - 2.0;
            var ratio = DenominatorDegreesOfFreedom / rest;
            var share = Noncentrality / NumeratorDegreesOfFreedom;
            var squares = ((1.0 + share) * (1.0 + share)) + (rest * ((1.0 + (2.0 * share)) / NumeratorDegreesOfFreedom));
            return 2.0 * ratio * ratio * (squares / (DenominatorDegreesOfFreedom - 4.0));
        }
    }

    /// <inheritdoc/>
    public override double Minimum => 0.0;

    /// <inheritdoc/>
    public override double Maximum => double.PositiveInfinity;

    private protected override double GetDensity(double x)
    {
        if (x <= 0.0)
        {
            return x < 0.0 || NumeratorDegreesOfFreedom > 2.0 ? 0.0
                : NumeratorDegreesOfFreedom == 2.0 ? Math.Exp(-0.5 * Noncentrality)
                : double.PositiveInfinity;
        }

        return double.IsInfinity(x) ? 0.0 : GetFront(x, 1.0, x);
    }

    private protected override double GetLogDensity(double x)
    {
        if (x <= 0.0 || double.IsInfinity(x))
        {
            return x == 0.0 && NumeratorDegreesOfFreedom == 2.0 ? -0.5 * Noncentrality : Math.Log(GetDensity(x));
        }

        var (exponent, sum) = GetFront(x);
        return exponent + Math.Log(sum) - Math.Log(x);
    }

    private protected override double GetScaledDensity(double x, double whole)
    {
        return GetFront(x, whole, 1.0);
    }

    private protected override (double Lower, double Upper) GetTails(double x, double whole)
    {
        if (x <= 0.0)
        {
            return (0.0, whole);
        }

        if (double.IsInfinity(x))
        {
            return (whole, 0.0);
        }

        // Add up the smaller tail, because subtracting the larger one from the whole can lose all its digits. The first
        // choice is wrong only when neither is small, or with few degrees of freedom.
        var point = new Point(this, x);
        var isUpper = x - 1.0 >= Noncentrality / NumeratorDegreesOfFreedom;
        var tail = GetTail(point, isUpper, whole);
        if (tail > 0.6 * whole)
        {
            isUpper = !isUpper;
            tail = GetTail(point, isUpper, whole);
        }

        return isUpper ? (whole - tail, tail) : (tail, whole - tail);
    }

    private protected override double GetQuantile(double probability, bool upper)
    {
        // Start from a central distribution whose numerator has the same mean and variance. With many degrees of freedom,
        // the logarithm of its value is approximately normal with mean q - p and variance 2(p + q).
        var scale = 1.0 + (Noncentrality / NumeratorDegreesOfFreedom);
        var p = (1.0 + (2.0 * Noncentrality / NumeratorDegreesOfFreedom)) / scale / scale / NumeratorDegreesOfFreedom;
        var q = 1.0 / DenominatorDegreesOfFreedom;
        var z = NormalFunctions.UpperQuantile(probability);
        var start = Math.Log(scale) + q - p + ((upper ? z : -z) * Math.Sqrt(2.0 * (p + q)));
        return SolvePositive(probability, upper, start);
    }

    /// <summary>
    /// Adds the terms for every count. If they change slowly, it adds a few at equal steps and multiplies by the step.
    /// </summary>
    /// <param name="term">Terms that rise to one peak and then fall.</param>
    /// <param name="start">A count close to the peak.</param>
    private double Sum<T>(T term, double start)
        where T : struct, ITerm
    {
        const double Negligible = 1e-18;

        var step = GetStep(start);
        var sum = term.GetValue(start);
        Extend(step);
        Extend(-step);
        return step * sum;

        // Adds terms in one direction until they fall below the last digit of the sum.
        void Extend(double signedStep)
        {
            var last = 0.0;
            for (var count = start + signedStep; count >= 0.0; count += signedStep)
            {
                var value = term.GetValue(count);
                sum += value;
                if (value <= last && value <= Negligible * sum)
                {
                    return;
                }

                last = value;
            }
        }
    }

    /// <summary>
    /// Gets a step that is at most half of the spread of the terms. The relative error is then about exp(-8π²), which is far
    /// below the last digit.
    /// </summary>
    private double GetStep(double peak)
    {
        if (peak < SmallestSpacedCount)
        {
            return 1.0;
        }

        // The second derivative of the logarithm of a term, with 1 / n for the trigamma function of n.
        var curvature = (1.0 / peak) + (_b / (_a + peak) / (_a + _b + peak));
        return Math.Max(1.0, Math.Floor(0.5 / Math.Sqrt(curvature)));
    }

    private double GetTail(Point point, bool upper, double whole)
    {
        // The sum can be in range when its terms are not. A weight or a beta tail is at most one, so in a term that matters
        // neither is much smaller than the smallest double. This brings both into range, and leaves their product there.
        const double Scale = 1.6069380442589903E+60; // 2²⁰⁰

        // The share of a beta distribution above a point rises with the count, so the peak is above that of the weights. It is
        // also above that of the density, because the values beyond the point rise faster with the count than the one at it.
        // Neither is far away. The lower tail is the reverse.
        var half = Math.Round(0.5 * Noncentrality);
        var start = upper ? Math.Max(half, point.Peak) : Math.Min(half, point.Peak);
        return Sum(new TailTerm(this, point, upper, Scale), start) * (whole / Scale) / Scale;
    }

    /// <summary>Gets the density times its argument and a factor, over a divisor.</summary>
    private double GetFront(double x, double factor, double divisor)
    {
        var (exponent, sum) = GetFront(x);
        return GammaFunctions.ScaledExp(exponent, sum * factor, divisor);
    }

    /// <summary>Gets the density times its argument, as a sum and the logarithm of what multiplies it.</summary>
    private (double Exponent, double Sum) GetFront(double x)
    {
        var point = new Point(this, x);
        var peak = GetLogFront(point, point.Peak);
        return (peak, Sum(new FrontTerm(this, point, peak), point.Peak));
    }

    /// <summary>Gets the logarithm of one term of the density times its argument.</summary>
    private double GetLogFront(Point point, double count)
    {
        var beta = CreateBeta(count);
        return GetLogWeight(count) + beta.LogScale + (point.IsAtEnd
            ? beta.FrontExponentAtEnd(point.LogOfSmallerShare, point.IsLow)
            : beta.FrontExponent(point.Share, point.Rest, point.GetExcess(count)));
    }

    private BetaFunction CreateBeta(double count)
    {
        var shape = _a + count;
        return new BetaFunction(
            shape, _b, GammaFunctions.StirlingError(shape), _errorOfB, GammaFunctions.StirlingError(shape + _b));
    }

    /// <summary>Gets the Poisson probability of a count, which can be a fraction from one up, times a factor.</summary>
    private double GetWeight(double count, double factor)
    {
        return count == 0.0 ? GammaFunctions.ScaledExp(-0.5 * Noncentrality, factor, 1.0)
            : Noncentrality == 0.0 ? 0.0
            : GammaFunctions.FrontWithExcess(
                2.0 * count, Noncentrality, Noncentrality - (2.0 * count), GammaFunctions.StirlingError(count), factor);
    }

    private double GetLogWeight(double count)
    {
        return count == 0.0 ? -0.5 * Noncentrality
            : Noncentrality == 0.0 ? double.NegativeInfinity
            : -GammaFunctions.HalfScaledDeviance(Noncentrality, 2.0 * count)
                - GammaFunctions.StirlingError(count)
                - (0.5 * Math.Log(count))
                - NormalFunctions.LogSqrtTwoPi;
    }

    /// <summary>A value of the distribution, as the argument of the beta distributions.</summary>
    private readonly struct Point
    {
        private readonly double _excess;

        public Point(NoncentralFDistribution distribution, double x)
        {
            var ratio = distribution._unit * x;

            // The argument is then so near 0 or 1 that the ratio, or its inverse, could be out of range.
            IsAtEnd = ratio is < 1e-290 or > 1e290;
            IsLow = ratio < 1.0;
            var log = Math.Log(distribution._unit) + Math.Log(x);
            LogOfSmallerShare = IsLow ? log : -log;
            Rest = 1.0 / (1.0 + ratio);
            Share = IsAtEnd ? (IsLow ? ratio : 1.0) : ratio / (1.0 + ratio);
            _excess = distribution._a * (x - 1.0);

            // The next term of the density is as large as this one where (n + 1) (a + n) = (a + b + n) λ x / 2.
            var (a, b) = (distribution._a, distribution._b);
            var product = 0.5 * distribution.Noncentrality * Share;
            var linear = product - a - 1.0;
            var root = Math.Sqrt((linear * linear) + (4.0 * Math.Max(0.0, (product * (a + b)) - a)));
            Peak = Math.Round(Math.Max(0.0, 0.5 * (linear + root)));
        }

        public bool IsAtEnd { get; }

        public bool IsLow { get; }

        public double LogOfSmallerShare { get; }

        public double Share { get; }

        /// <summary>Gets one minus the share.</summary>
        public double Rest { get; }

        /// <summary>Gets a count close to the one with the largest term of the density.</summary>
        public double Peak { get; }

        /// <summary>
        /// Gets how far the share is above the mean of the beta distribution for a count, times both its shapes together.
        /// </summary>
        public double GetExcess(double count) => Rest * (_excess - count);
    }

    /// <summary>The weight of a count times a tail of its beta distribution, with each of the two times a scale.</summary>
    private readonly struct TailTerm(NoncentralFDistribution distribution, Point point, bool upper, double scale) : ITerm
    {
        public double GetValue(double count)
        {
            var weight = distribution.GetWeight(count, scale);
            if (weight == 0.0)
            {
                return 0.0;
            }

            var beta = distribution.CreateBeta(count);
            var tails = point.IsAtEnd
                ? beta.TailsAtEnd(point.LogOfSmallerShare, point.IsLow, scale)
                : beta.Tails(point.Share, point.Rest, point.GetExcess(count), scale);
            return weight * (upper ? tails.Upper : tails.Lower);
        }
    }

    /// <summary>A term of the density over the one at the peak, whose logarithm is given.</summary>
    private readonly struct FrontTerm(NoncentralFDistribution distribution, Point point, double peak) : ITerm
    {
        public double GetValue(double count) => Math.Exp(distribution.GetLogFront(point, count) - peak);
    }
}
