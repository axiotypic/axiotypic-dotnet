// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.FSharp

open Axiotypic.Statistics.Bayesian

/// <summary>Functions that make a distribution from floats, expressions or calculations, in any mix.</summary>
/// <remarks>
/// <para>
/// For example, <c>normal (a + b * x) 1.</c> takes a calculation and a float. The constructor <c>Normal</c> takes a
/// float or an expression, but F# does not compile a calculation there. Write a whole number as a float, <c>0.</c> and
/// not <c>0</c>. An invalid input raises the exception of the constructor and names the same argument.
/// </para>
/// <para>
/// A parameter called <c>beta</c> hides the function of that name. Write <c>ModelDistributions.beta</c> to reach it. A
/// helper such as <c>let inline spread scale = halfNormal scale</c> accepts both kinds of input. Without <c>inline</c>
/// it accepts only the kind that its first call uses.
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
    val inline normal:
        mean: ^Mean -> standardDeviation: ^Scale -> Normal
            when (^Mean or DistributionInput): (static member op_Implicit: ^Mean -> DistributionInput)
            and (^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput)

    /// <summary>The absolute value of a normal draw with mean zero.</summary>
    /// <remarks>The scale is the standard deviation before the sign is dropped.</remarks>
    val inline halfNormal:
        scale: ^Scale -> HalfNormal
            when (^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput)

    /// <summary>Positive values whose logarithms are normal.</summary>
    /// <remarks>The inputs are the mean and the standard deviation of the logarithm.</remarks>
    val inline logNormal:
        logMean: ^Mean -> logStandardDeviation: ^Scale -> LogNormal
            when (^Mean or DistributionInput): (static member op_Implicit: ^Mean -> DistributionInput)
            and (^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput)

    /// <summary>A Student t distribution around a location.</summary>
    /// <remarks>The scale is not the standard deviation.</remarks>
    val inline studentT:
        degreesOfFreedom: ^Degrees -> location: ^Location -> scale: ^Scale -> StudentT
            when (^Degrees or DistributionInput): (static member op_Implicit: ^Degrees -> DistributionInput)
            and (^Location or DistributionInput): (static member op_Implicit: ^Location -> DistributionInput)
            and (^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput)

    /// <summary>The absolute value of a Student t draw with location zero.</summary>
    /// <remarks>The scale is not the standard deviation.</remarks>
    val inline halfStudentT:
        degreesOfFreedom: ^Degrees -> scale: ^Scale -> HalfStudentT
            when (^Degrees or DistributionInput): (static member op_Implicit: ^Degrees -> DistributionInput)
            and (^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput)

    /// <summary>A gamma distribution with a shape and a rate.</summary>
    /// <remarks>Its mean is shape / rate.</remarks>
    val inline gamma:
        shape: ^Shape -> rate: ^Rate -> Gamma
            when (^Shape or DistributionInput): (static member op_Implicit: ^Shape -> DistributionInput)
            and (^Rate or DistributionInput): (static member op_Implicit: ^Rate -> DistributionInput)

    /// <summary>An exponential distribution with a rate.</summary>
    /// <remarks>Its mean is 1 / rate.</remarks>
    val inline exponential:
        rate: ^Rate -> Exponential
            when (^Rate or DistributionInput): (static member op_Implicit: ^Rate -> DistributionInput)

    /// <summary>A beta distribution with two shapes.</summary>
    /// <remarks>Its mean is alpha / (alpha + beta).</remarks>
    val inline beta:
        alpha: ^Alpha -> beta: ^Beta -> Beta
            when (^Alpha or DistributionInput): (static member op_Implicit: ^Alpha -> DistributionInput)
            and (^Beta or DistributionInput): (static member op_Implicit: ^Beta -> DistributionInput)

    /// <summary>Successes in known numbers of trials, with the probability of a success.</summary>
    val inline binomial:
        probability: ^Probability -> Binomial
            when (^Probability or DistributionInput): (static member op_Implicit: ^Probability -> DistributionInput)

    /// <summary>Successes in known numbers of trials.</summary>
    /// <remarks>The probability of a row comes from a beta distribution with two shapes.</remarks>
    val inline betaBinomial:
        alpha: ^Alpha -> beta: ^Beta -> BetaBinomial
            when (^Alpha or DistributionInput): (static member op_Implicit: ^Alpha -> DistributionInput)
            and (^Beta or DistributionInput): (static member op_Implicit: ^Beta -> DistributionInput)

    /// <summary>Counts with no known upper limit.</summary>
    /// <remarks>The rate is the expected count.</remarks>
    val inline poisson:
        rate: ^Rate -> Poisson
            when (^Rate or DistributionInput): (static member op_Implicit: ^Rate -> DistributionInput)

    /// <summary>Counts that vary more than a Poisson distribution with the same mean.</summary>
    /// <remarks>The variance is mean + mean² / precision.</remarks>
    val inline negativeBinomial:
        mean: ^Mean -> precision: ^Precision -> NegativeBinomial
            when (^Mean or DistributionInput): (static member op_Implicit: ^Mean -> DistributionInput)
            and (^Precision or DistributionInput): (static member op_Implicit: ^Precision -> DistributionInput)
