// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.FSharp

open Axiotypic.Statistics.Bayesian

/// <summary>Functions that make a distribution from floats, expressions or calculations, in any mix.</summary>
/// <remarks>
/// <para>
/// Use the lowercase functions when an input is a calculation, such as <c>normal (a + b * x) 1.</c>.
/// They let F# infer the type of each argument before converting it to a distribution input. Write numeric
/// constants as floats, for example <c>0.</c>. A constructor such as <c>Normal</c> can also take a named
/// expression, so you can bind <c>let mu = a + b * x</c> and write <c>Normal(mu, 1.)</c>.
/// </para>
/// <para>
/// A distribution describes a rule for drawing values. Use <c>let</c> to name the rule. Use <c>let!</c> with
/// <c>parameter</c> to declare an unknown with a continuous prior, or <c>do!</c> with an observation step
/// to use the rule as a likelihood. A fixed input must be finite and in the stated range. An invalid numeric
/// constant raises <c>ArgumentOutOfRangeException</c> when the distribution is created.
/// </para>
/// <para>
/// A local name such as <c>beta</c> can hide a function. Write <c>ModelDistributions.beta</c> to reach it.
/// Use <c>let inline spread scale = halfNormal scale</c> for a helper that accepts both floats and expressions.
/// </para>
/// </remarks>
/// <example>
/// Fit a line to four readings. The mean is a calculation from two parameters and the data.
/// <code lang="fsharp">
/// open Axiotypic.Statistics.Bayesian
/// open Axiotypic.Statistics.Bayesian.FSharp
///
/// let model =
///     bayes {
///         let! a = parameter "a" (normal 0. 1.)
///         let! b = parameter "b" (normal 0. 1.)
///         let! sd = parameter "sd" (halfNormal 1.)
///         do! observeValues "y" (normal (a + b * [| 0.; 1.; 2.; 3. |]) sd) [| 0.1; 0.9; 2.2; 2.8 |]
///     }
///     |> build
/// </code>
/// </example>
[<AutoOpen>]
module ModelDistributions =
    /// <summary>A normal distribution with a mean and a standard deviation.</summary>
    /// <remarks>
    /// The standard deviation must be positive and has the same units as the observations. For example,
    /// <c>normal 10. 2.</c> has variance 4. About 95% of its draws are between 6 and 14.
    /// </remarks>
    val inline normal:
        mean: ^Mean -> standardDeviation: ^Scale -> Normal
            when (^Mean or DistributionInput): (static member op_Implicit: ^Mean -> DistributionInput)
            and (^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput)

    /// <summary>The absolute value of a normal draw with mean zero.</summary>
    /// <remarks>
    /// The positive scale is the standard deviation before taking the absolute value. This is a useful prior
    /// for a standard deviation when small values are plausible. For example, about 95% of draws from
    /// <c>halfNormal 2.</c> lie between 0 and 4. An observation can be zero.
    /// </remarks>
    val inline halfNormal:
        scale: ^Scale -> HalfNormal
            when (^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput)

    /// <summary>Positive values whose natural logarithms are normally distributed.</summary>
    /// <remarks>
    /// If ln(X) has mean m and positive standard deviation s, the median of X is exp(m) and its mean is
    /// exp(m + s² / 2). For example, <c>logNormal 0. 1.</c> has median 1 and mean about 1.65.
    /// Observed values must be strictly positive.
    /// </remarks>
    val inline logNormal:
        logMean: ^Mean -> logStandardDeviation: ^Scale -> LogNormal
            when (^Mean or DistributionInput): (static member op_Implicit: ^Mean -> DistributionInput)
            and (^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput)

    /// <summary>A Student t distribution with the given median and scale.</summary>
    /// <remarks>
    /// Both the degrees of freedom ν and scale s must be positive. Smaller ν gives heavier tails, so
    /// unusual observations can have less influence on a fitted location. For ν &gt; 1 the mean is the
    /// location. For ν &gt; 2 the variance is s² ν / (ν − 2). With one degree of freedom this is the Cauchy
    /// distribution. You can simulate it, but asking for its expected response raises <c>ArithmeticException</c>.
    /// </remarks>
    val inline studentT:
        degreesOfFreedom: ^Degrees -> location: ^Location -> scale: ^Scale -> StudentT
            when (^Degrees or DistributionInput): (static member op_Implicit: ^Degrees -> DistributionInput)
            and (^Location or DistributionInput): (static member op_Implicit: ^Location -> DistributionInput)
            and (^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput)

    /// <summary>The absolute value of a Student t draw with location zero.</summary>
    /// <remarks>
    /// Both the degrees of freedom and scale must be positive. The scale belongs to the original t draw.
    /// This prior allows larger standard deviations more readily than a half-normal prior of the same scale.
    /// One degree of freedom gives a half-Cauchy. For one degree of freedom or less, simulation is possible
    /// but the mean is undefined. An observation can be zero.
    /// </remarks>
    val inline halfStudentT:
        degreesOfFreedom: ^Degrees -> scale: ^Scale -> HalfStudentT
            when (^Degrees or DistributionInput): (static member op_Implicit: ^Degrees -> DistributionInput)
            and (^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput)

    /// <summary>A gamma distribution with positive shape and rate.</summary>
    /// <remarks>
    /// The mean is shape / rate and the variance is shape / rate². For example, <c>gamma 6. 2.</c> has mean 3
    /// and variance 1.5. The rate is the reciprocal of the scale. If you have a scale, use
    /// <c>Gamma.FromShapeAndScale</c>. Shape 1 gives an exponential distribution. Use strictly positive observations.
    /// </remarks>
    val inline gamma:
        shape: ^Shape -> rate: ^Rate -> Gamma
            when (^Shape or DistributionInput): (static member op_Implicit: ^Shape -> DistributionInput)
            and (^Rate or DistributionInput): (static member op_Implicit: ^Rate -> DistributionInput)

    /// <summary>Positive values whose reciprocals have a gamma distribution, often used as a prior for a length scale.</summary>
    /// <remarks>
    /// The density at x is proportional to x^(−shape − 1) exp(−scale / x), so values near zero are very unlikely. The mean
    /// is scale / (shape − 1) for a shape above 1, and the variance is scale² / ((shape − 1)² (shape − 2)) for a shape
    /// above 2. For example, <c>inverseGamma 3. 1.</c> has mean 0.5 and variance 0.25. With a smaller shape that moment
    /// does not exist. You can simulate, but asking for an expected response without a mean raises
    /// <c>ArithmeticException</c>. Use strictly positive observations.
    /// </remarks>
    val inline inverseGamma:
        shape: ^Shape -> scale: ^Scale -> InverseGamma
            when (^Shape or DistributionInput): (static member op_Implicit: ^Shape -> DistributionInput)
            and (^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput)

    /// <summary>An exponential distribution with a positive rate.</summary>
    /// <remarks>
    /// For events arriving at a constant rate independently of previous events, this models the waiting time.
    /// The mean and standard deviation both equal 1 / rate. At four events per hour the mean wait is 0.25 hours,
    /// or 15 minutes. An observation can be zero.
    /// </remarks>
    val inline exponential:
        rate: ^Rate -> Exponential
            when (^Rate or DistributionInput): (static member op_Implicit: ^Rate -> DistributionInput)

    /// <summary>Positive lifetimes with positive shape and scale. Shape one gives an exponential with rate 1 / scale.</summary>
    val inline weibull:
        shape: ^Shape -> scale: ^Scale -> Weibull
            when (^Shape or DistributionInput): (static member op_Implicit: ^Shape -> DistributionInput)
            and (^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput)

    /// <summary>A beta distribution with two positive shapes, often used as a prior for a probability.</summary>
    /// <remarks>
    /// The mean is alpha / (alpha + beta). At a fixed mean, increasing the sum of the shapes concentrates
    /// draws closer to the mean. For example, <c>beta 2. 6.</c> and <c>beta 20. 60.</c> both have mean 0.25.
    /// The second gives less uncertainty about the probability. A beta observation must lie strictly between 0 and 1.
    /// </remarks>
    val inline beta:
        alpha: ^Alpha -> beta: ^Beta -> Beta
            when (^Alpha or DistributionInput): (static member op_Implicit: ^Alpha -> DistributionInput)
            and (^Beta or DistributionInput): (static member op_Implicit: ^Beta -> DistributionInput)

    /// <summary>A count of successes in a known number of trials.</summary>
    /// <remarks>
    /// Supply a probability p from 0 to 1, inclusive. The response passed to <c>observeSuccesses</c> or
    /// the trial counts passed to <c>outcomeSuccesses</c> supply n. Given p, the n trials are independent.
    /// The count has mean n p and variance n p (1 − p). For n = 1 this gives a single success or failure.
    /// </remarks>
    val inline binomial:
        probability: ^Probability -> Binomial
            when (^Probability or DistributionInput): (static member op_Implicit: ^Probability -> DistributionInput)

    /// <summary>A count of successes with a separate underlying probability for each row.</summary>
    /// <remarks>
    /// For each row, draw p from a beta distribution with the two positive shapes, then draw the successes
    /// from a binomial distribution with probability p. Trials in one row share p. With n trials and shapes
    /// a and b, the expected count is n a / (a + b). For n greater than one, the count varies more than a
    /// binomial count with the same mean.
    /// </remarks>
    val inline betaBinomial:
        alpha: ^Alpha -> beta: ^Beta -> BetaBinomial
            when (^Alpha or DistributionInput): (static member op_Implicit: ^Alpha -> DistributionInput)
            and (^Beta or DistributionInput): (static member op_Implicit: ^Beta -> DistributionInput)

    /// <summary>A count with a nonnegative expected number of events.</summary>
    /// <remarks>
    /// The rate is the mean count for the whole row and also its variance. Multiply a rate per unit of time
    /// by the duration. At two events per hour over three hours, use <c>poisson 6.</c>. A zero rate gives
    /// only zero counts. Use <c>observeExactCounts</c> for exact counts or <c>observeCountRanges</c> for intervals.
    /// </remarks>
    val inline poisson:
        rate: ^Rate -> Poisson
            when (^Rate or DistributionInput): (static member op_Implicit: ^Rate -> DistributionInput)

    /// <summary>Counts with a nonnegative mean and a positive precision.</summary>
    /// <remarks>
    /// The variance is mean + mean² / precision. For example, <c>negativeBinomial 6. 3.</c> has variance
    /// 18, compared with 6 for a Poisson count of the same mean. Increasing the precision brings the variance
    /// closer to the mean. A zero mean gives only zero counts.
    /// </remarks>
    val inline negativeBinomial:
        mean: ^Mean -> precision: ^Precision -> NegativeBinomial
            when (^Mean or DistributionInput): (static member op_Implicit: ^Mean -> DistributionInput)
            and (^Precision or DistributionInput): (static member op_Implicit: ^Precision -> DistributionInput)
