// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.FSharp

open Axiotypic.Statistics.Bayesian

/// Distributions whose inputs are floats, expressions or calculations in any mix, such as normal (a + b * x) 1.
/// A bad input raises the same error as in the constructor. After a parameter called beta hides the function of that
/// name, write ModelDistributions.beta.
[<AutoOpen>]
module ModelDistributions =
    /// A normal distribution with a mean and a standard deviation.
    val inline normal:
        mean: ^Mean -> standardDeviation: ^Scale -> Normal
            when (^Mean or DistributionInput): (static member op_Implicit: ^Mean -> DistributionInput)
            and (^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput)

    /// The absolute value of a normal draw with mean zero. The scale is the standard deviation before the sign is dropped.
    val inline halfNormal:
        scale: ^Scale -> HalfNormal
            when (^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput)

    /// Positive values whose logarithms are normal, with the mean and standard deviation of the logarithm.
    val inline logNormal:
        logMean: ^Mean -> logStandardDeviation: ^Scale -> LogNormal
            when (^Mean or DistributionInput): (static member op_Implicit: ^Mean -> DistributionInput)
            and (^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput)

    /// A Student t distribution around a location. The scale is not the standard deviation.
    val inline studentT:
        degreesOfFreedom: ^Degrees -> location: ^Location -> scale: ^Scale -> StudentT
            when (^Degrees or DistributionInput): (static member op_Implicit: ^Degrees -> DistributionInput)
            and (^Location or DistributionInput): (static member op_Implicit: ^Location -> DistributionInput)
            and (^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput)

    /// The absolute value of a Student t draw with location zero. The scale is not the standard deviation.
    val inline halfStudentT:
        degreesOfFreedom: ^Degrees -> scale: ^Scale -> HalfStudentT
            when (^Degrees or DistributionInput): (static member op_Implicit: ^Degrees -> DistributionInput)
            and (^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput)

    /// A gamma distribution with a shape and a rate. Its mean is shape / rate.
    val inline gamma:
        shape: ^Shape -> rate: ^Rate -> Gamma
            when (^Shape or DistributionInput): (static member op_Implicit: ^Shape -> DistributionInput)
            and (^Rate or DistributionInput): (static member op_Implicit: ^Rate -> DistributionInput)

    /// An exponential distribution with a rate. Its mean is 1 / rate.
    val inline exponential:
        rate: ^Rate -> Exponential
            when (^Rate or DistributionInput): (static member op_Implicit: ^Rate -> DistributionInput)

    /// A beta distribution with two shapes. Its mean is alpha / (alpha + beta).
    val inline beta:
        alpha: ^Alpha -> beta: ^Beta -> Beta
            when (^Alpha or DistributionInput): (static member op_Implicit: ^Alpha -> DistributionInput)
            and (^Beta or DistributionInput): (static member op_Implicit: ^Beta -> DistributionInput)

    /// Successes in known numbers of trials, with the probability of a success.
    val inline binomial:
        probability: ^Probability -> Binomial
            when (^Probability or DistributionInput): (static member op_Implicit: ^Probability -> DistributionInput)

    /// Successes in known numbers of trials. The probability of a row comes from a beta distribution with two shapes.
    val inline betaBinomial:
        alpha: ^Alpha -> beta: ^Beta -> BetaBinomial
            when (^Alpha or DistributionInput): (static member op_Implicit: ^Alpha -> DistributionInput)
            and (^Beta or DistributionInput): (static member op_Implicit: ^Beta -> DistributionInput)

    /// Counts with no known upper limit. The rate is the expected count.
    val inline poisson:
        rate: ^Rate -> Poisson
            when (^Rate or DistributionInput): (static member op_Implicit: ^Rate -> DistributionInput)

    /// Counts that vary more than a Poisson distribution with the same mean. The variance is mean + mean² / precision.
    val inline negativeBinomial:
        mean: ^Mean -> precision: ^Precision -> NegativeBinomial
            when (^Mean or DistributionInput): (static member op_Implicit: ^Mean -> DistributionInput)
            and (^Precision or DistributionInput): (static member op_Implicit: ^Precision -> DistributionInput)
