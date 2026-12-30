// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.FSharp

open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.GaussianProcesses

/// <summary>Steps for modeling a smooth relationship between a numeric input and a response.</summary>
/// <remarks>
/// <para>
/// A Gaussian process is a prior over curves. At any finite set of inputs the curve values have a joint normal
/// distribution. The kernel gives the covariance between pairs of values. Nearby inputs tend to have similar values,
/// and a longer length scale makes the influence extend farther.
/// </para>
/// <para>
/// Use <c>let!</c> to bind a curve and choose your own observation distribution. For normal measurement errors you can
/// instead use <c>do! observeGaussianProcess</c> to average over the possible curves. Each step copies its data arrays
/// when created, which happens at build time inside <c>bayes</c>. Each input array must contain at least one finite
/// point and no missing or infinite values. Use scalar expressions for the length scale and variances.
/// </para>
/// <para>
/// For example, a temperature curve varies smoothly with time. Two thermometer readings at the same
/// time share the underlying temperature. If each has independent noise with standard deviation 0.2,
/// their difference has variance 0.2² + 0.2² = 0.08, regardless of the uncertainty in the temperature.
/// </para>
/// </remarks>
[<AutoOpen>]
module CurveProgram =
    /// <summary>
    /// Declares a zero-mean Gaussian process with a choice of covariance kernel and diagonal adjustment.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Supply a positive <c>lengthScale</c> in input units and a positive <c>variance</c> in squared units of the
    /// curve. The squared exponential kernel gives smoother curves than the Matérn kernels. Of the latter,
    /// <c>Matern52</c> gives smoother curves than <c>Matern32</c>.
    /// </para>
    /// <para>
    /// The model adds nonnegative <c>jitter</c> to the diagonal of the covariance matrix once per distinct input. A
    /// small amount can help when nearby points make the matrix nearly singular, meaning that small rounding errors can
    /// affect the result. Repeated inputs still share one curve value. Model independent measurement errors separately.
    /// </para>
    /// <para>
    /// A zero prior mean describes the average over possible curves before any observations. A fitted
    /// curve can have a nonzero mean at each input. Add a baseline to <c>Values</c> if the prior should
    /// describe departures from a known level.
    /// </para>
    /// </remarks>
    /// <exception cref="T:System.ArgumentOutOfRangeException">
    /// The kernel is unknown, jitter is negative or nonfinite, or a fixed length scale or variance is not positive.
    /// </exception>
    val gaussianProcessWith:
        name: string ->
        inputs: float array ->
        lengthScale: Expr ->
        variance: Expr ->
        kernel: GaussianProcessKernel ->
        jitter: float ->
            Step<GaussianProcess>

    /// <summary>Declares a zero-mean Gaussian process with a squared exponential kernel and zero jitter.</summary>
    /// <remarks>
    /// <para>
    /// Given the length scale and variance, two points a distance d apart have prior correlation exp(−d² / (2ℓ²)),
    /// where ℓ is the positive length scale. At distance ℓ this is about 0.61. The positive variance sets the spread at
    /// a single point. Square a standard deviation to get this variance.
    /// </para>
    /// <para>
    /// The model uses one standard normal parameter per distinct input. It saves the curve values under the supplied
    /// name and the independent parameters under that name plus <c>.z</c>. <c>Values</c> follows the original row
    /// order, including repeats. <c>At</c> selects only inputs declared in advance.
    /// </para>
    /// </remarks>
    /// <example>
    /// Measure the curve at times 0 and 2. Include time 1 when declaring the curve so you can predict a noisy reading
    /// there. The measurement standard deviation is 0.2.
    /// <code lang="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    ///
    /// let model =
    ///     bayes {
    ///         let one = Expr.FromDouble 1.
    ///         let! trend = gaussianProcess "trend" [| 0.; 1.; 2. |] one one
    ///         let ends = trend.At [| 0.; 2. |]
    ///         do! observeValues "y" (Normal(ends, 0.2)) [| 0.3; 0.7 |]
    ///         let middle = trend.At [| 1. |]
    ///         do! outcomeValues "next" (Normal(middle, 0.2)) 1
    ///     }
    ///     |> build
    /// </code>
    /// </example>
    val gaussianProcess:
        name: string -> inputs: float array -> lengthScale: Expr -> variance: Expr -> Step<GaussianProcess>

    /// <summary>Adds one joint normal likelihood for the measurements by averaging over a Gaussian process.</summary>
    /// <remarks>
    /// <para>
    /// Pair each input with the observation at the same position. Use <c>None</c> for a zero mean or <c>Some</c> with a
    /// shared mean or one per row. The kernel uses a positive length scale and curve variance. Independent errors add
    /// <c>noiseVariance</c> to each diagonal entry of the covariance matrix. This variance must be nonnegative.
    /// </para>
    /// <para>
    /// Nonnegative <c>jitter</c> adjusts only the training diagonal. Repeated inputs need positive noise variance or
    /// jitter. Since the observations share a curve, <c>LogLikelihood</c> reports one score for the entire vector. Use
    /// <c>Model.PredictGaussianProcess</c> to predict at new inputs given the observations.
    /// </para>
    /// <para>
    /// When predicting, <c>latentVariance</c> describes uncertainty in the curve at a given parameter draw.
    /// <c>observationVariance</c> adds the independent measurement noise. The adjustment <c>jitter</c>
    /// is used for the training calculation only.
    /// </para>
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">
    /// The arrays have different lengths, the mean does not fit the rows, or repeated inputs have both zero jitter and
    /// a fixed zero noise variance.
    /// </exception>
    /// <exception cref="T:System.ArgumentOutOfRangeException">
    /// The kernel is unknown, jitter is negative or nonfinite, a fixed length scale or curve variance is not positive,
    /// or a fixed noise variance is negative.
    /// </exception>
    val observeGaussianProcessWith:
        name: string ->
        inputs: float array ->
        observed: float array ->
        lengthScale: Expr ->
        variance: Expr ->
        noiseVariance: Expr ->
        mean: Expr option ->
        kernel: GaussianProcessKernel ->
        jitter: float ->
            Step<unit>

    /// <summary>
    /// Adds a joint Gaussian process likelihood with zero mean, a squared exponential kernel and zero jitter.
    /// </summary>
    /// <remarks>
    /// Use one measurement per input. The positive length scale is in input units. Both the positive curve variance and
    /// the nonnegative noise variance are in squared measurement units. Only the noise varies independently between
    /// readings at the same input. The model fits the parameters without sampling a separate curve value at each input.
    /// For repeated inputs, use a positive noise variance.
    /// </remarks>
    /// <example>
    /// Estimate the length scale with curve variance 1 and measurement standard deviation 0.2. The two readings at time
    /// 1 share the same underlying curve value. At time 1.5 the variance of a new reading exceeds that
    /// of the underlying curve by the measurement variance at every draw.
    /// <code lang="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    ///
    /// let times = [| 0.; 1.; 1.; 2. |]
    /// let readings = [| 0.3; 0.4; 0.6; 0.7 |]
    /// let model =
    ///     bayes {
    ///         let! length = parameter "length" (LogNormal(0., 0.5))
    ///         let variance = Expr.FromDouble 1.
    ///         let noise = Expr.FromDouble 0.2
    ///         do! observeGaussianProcess "y" times readings length variance (noise * noise)
    ///     }
    ///     |> build
    ///
    /// let fit = model.Sample(NutsOptions 42UL)
    /// let prediction = model.PredictGaussianProcess("y", fit, System.ReadOnlySpan [| 1.5 |])
    /// let latent = prediction["latentVariance"].Draws()
    /// let reading = prediction["observationVariance"].Draws()
    /// let extra = reading[0] - latent[0]  // 0.04
    /// </code>
    /// </example>
    val observeGaussianProcess:
        name: string ->
        inputs: float array ->
        observed: float array ->
        lengthScale: Expr ->
        variance: Expr ->
        noiseVariance: Expr ->
            Step<unit>

    /// <summary>
    /// Approximates a zero-mean Gaussian process with a squared exponential kernel using a sum of sine waves.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The basis sets an interval and a number of waves. The curve is zero at the endpoints, so leave a margin around
    /// all observed and future inputs. More waves let the curve represent shorter length scales. Supply a positive
    /// length scale in input units and a positive variance in squared curve units.
    /// </para>
    /// <para>
    /// <c>Values</c> gives one value per input in row order. <c>At</c> evaluates the same curve anywhere in the
    /// interval. For a curve called <c>trend</c>, the model saves the coefficients as <c>trend.coefficients</c>. Use
    /// <c>deterministic</c> to save particular curve values or <c>PredictCurve</c> on the draws to evaluate them later.
    /// </para>
    /// <para>
    /// For example, a center of 1 and a half-width of 4 give endpoints −3 and 5. Check the approximation
    /// by increasing the number of waves and comparing the fitted curves and predictions. A wider interval
    /// may need more waves to represent the same short length scales.
    /// </para>
    /// </remarks>
    /// <example>
    /// Save the value at time 1 between two measurement times. The two readings at time 0 share the same curve value.
    /// <code lang="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    /// open Axiotypic.Statistics.GaussianProcesses
    ///
    /// let basis = HilbertSpaceBasis(center = 1., halfWidth = 4., count = 9)
    /// let model =
    ///     bayes {
    ///         let! sd = parameter "sd" (HalfNormal 1.)
    ///         let length = Expr.FromDouble 1.5
    ///         let! trend = approximateGaussianProcess "trend" [| 0.; 2.; 0. |] basis length (sd * sd)
    ///         let! _ = deterministic "midpoint" (trend.At [| 1. |])
    ///         do! observeValues "y" (Normal(trend.Values, 0.2)) [| 0.3; 0.7; 0.1 |]
    ///     }
    ///     |> build
    /// </code>
    /// </example>
    /// <exception cref="T:System.ArgumentOutOfRangeException">
    /// An input is outside the interval or a fixed length scale or variance is not positive.
    /// </exception>
    val approximateGaussianProcess:
        name: string ->
        inputs: float array ->
        basis: HilbertSpaceBasis ->
        lengthScale: Expr ->
        variance: Expr ->
            Step<ApproximateGaussianProcess>
