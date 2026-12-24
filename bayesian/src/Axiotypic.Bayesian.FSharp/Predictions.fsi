// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian.FSharp

open Axiotypic.Modeling
open Axiotypic.Numerics.GaussianProcesses
open Axiotypic.Bayesian

/// The rows of a regression prediction. They use the schema of the training design.
[<Sealed>]
type PredictionRows =
    /// Copy the trial counts. Supply them only for binomial data.
    /// Supply an offset if the training data have one, such as a new exposure.
    new: design: DesignMatrix * ?trials: int array * ?offset: Offset -> PredictionRows

/// The Gaussian process prior of a curve. Name the arguments, because the first three all have the type Expr.
[<Sealed>]
type CurvePrior =
    /// The length scale has the unit of the inputs. The variance is not a standard deviation.
    /// The mean has one value, or one per observation, and is zero if omitted.
    /// The kernel is the squared exponential if omitted. Jitter is a variance, and is zero if omitted.
    new:
        lengthScale: Expr * variance: Expr * ?mean: Expr * ?kernel: GaussianProcessKernel * ?jitter: float -> CurvePrior

/// Declare predictions, custom densities and Gaussian processes in a model program.
[<AutoOpen>]
module PredictionProgram =
    /// One real value without a prior. Supply its log density with addLogDensity.
    val freeParameter: name: string -> Step<Expr>
    /// Real values without a prior on a named dimension.
    val freeParameterOn: name: string -> dimension: Dimension -> Step<Expr>
    /// Add one scalar log factor to the density. It has no name.
    /// A model with such a factor cannot draw from its prior.
    val addLogDensity: factor: Expr -> Step<unit>

    /// Predict a number of new values with any continuous distribution.
    val outcomeValues: name: string -> distribution: RealDistribution -> count: int -> Step<unit>
    /// Predict binomial counts, with the trials of each new row.
    val outcomeBinomial: name: string -> distribution: BinomialLikelihood -> trials: int array -> Step<unit>
    /// Predict beta-binomial counts, with the trials of each new row.
    val outcomeBetaBinomial: name: string -> distribution: BetaBinomial -> trials: int array -> Step<unit>

    /// Predict new rows of a binomial or Poisson regression.
    val outcome: name: string -> spec: RegressionSpec -> rows: PredictionRows -> beta: CoefficientExpr -> Step<unit>
    /// Predict new rows of a Gaussian regression with a residual standard deviation.
    val outcomeGaussian:
        name: string -> spec: RegressionSpec -> rows: PredictionRows -> beta: CoefficientExpr -> sd: Expr -> Step<unit>
    /// Predict new binomial or Poisson rows for fitted groups. Map each effect to the rows with ForRows first.
    val outcomeMixed:
        name: string ->
        spec: RegressionSpec ->
        rows: PredictionRows ->
        beta: CoefficientExpr ->
        varying: GroupEffect array ->
            Step<unit>
    /// Predict new Gaussian rows for fitted groups. Map each effect to the rows with ForRows first.
    val outcomeGaussianMixed:
        name: string ->
        spec: RegressionSpec ->
        rows: PredictionRows ->
        beta: CoefficientExpr ->
        sd: Expr ->
        varying: GroupEffect array ->
            Step<unit>

    /// Predict binomial or Poisson rows for fitted and new groups. Map each effect to the rows with ForPrediction first.
    /// Each new group gets one deviation per draw. Simulate, or call PredictWithNewGroups on the model for the means.
    val outcomeWithNewGroups:
        name: string ->
        spec: RegressionSpec ->
        rows: PredictionRows ->
        beta: CoefficientExpr ->
        varying: PredictiveGroup array ->
            Step<unit>
    /// Predict Gaussian rows for fitted and new groups. Map each effect to the rows with ForPrediction first.
    val outcomeGaussianWithNewGroups:
        name: string ->
        spec: RegressionSpec ->
        rows: PredictionRows ->
        beta: CoefficientExpr ->
        sd: Expr ->
        varying: PredictiveGroup array ->
            Step<unit>

    /// Register a Gaussian likelihood for a design matrix, without a regression specification.
    val observeDesign:
        name: string -> design: DesignMatrix -> beta: CoefficientExpr -> sd: Expr -> observed: float array -> Step<unit>

    /// An exact latent curve, with one input per row. Its mean is zero, so a prior with a mean is refused.
    /// Add a mean to the values of the curve.
    val gaussianProcess: name: string -> inputs: float array -> prior: CurvePrior -> Step<GaussianProcess>
    /// Register observations of a curve that the model integrates out. The noise is a variance, not a standard deviation.
    val observeGaussianProcess:
        name: string ->
        inputs: float array ->
        observed: float array ->
        prior: CurvePrior ->
        noiseVariance: Expr ->
            Step<unit>
