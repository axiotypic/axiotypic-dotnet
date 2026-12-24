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

    /// Register a Gaussian likelihood for a design matrix, without a regression specification.
    val observeDesign:
        name: string -> design: DesignMatrix -> beta: CoefficientExpr -> sd: Expr -> observed: float array -> Step<unit>

    /// An exact latent curve, with one input per row. Jitter is a variance. Use 0 for none.
    /// The variance is not a standard deviation.
    val gaussianProcess:
        name: string ->
        inputs: float array ->
        kernel: GaussianProcessKernel ->
        jitter: float ->
        lengthScale: Expr ->
        variance: Expr ->
            Step<GaussianProcess>
    /// Register observations of a curve that the model integrates out. The mean has one value, or one per observation.
    /// The variances are not standard deviations.
    val observeGaussianProcess:
        name: string ->
        inputs: float array ->
        observed: float array ->
        kernel: GaussianProcessKernel ->
        jitter: float ->
        mean: Expr ->
        lengthScale: Expr ->
        variance: Expr ->
        noiseVariance: Expr ->
            Step<unit>
