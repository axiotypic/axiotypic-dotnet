// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian.FSharp

open Axiotypic.Modeling
open Axiotypic.Bayesian

/// The new rows of a regression prediction. The design uses the schema of the training design.
[<Sealed>]
type PredictionRows =
    /// Supply trials only for binomial data, and a standard deviation only for Gaussian data.
    /// Supply an offset if the training data have one, such as a new exposure.
    /// The additional predictor is a deviation of your own, with one value or one per row.
    /// Varying holds one fitted group effect for each varying block. Map each to the new rows with ForRows first.
    /// The arrays are copied.
    new:
        design: DesignMatrix *
        ?trials: int array *
        ?offset: Offset *
        ?standardDeviation: Expr *
        ?additionalPredictor: Expr *
        ?varying: GroupEffect array ->
            PredictionRows

/// Declare predictions and custom densities in a model program.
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
    /// Predict successes, with the known number of trials in each new row.
    val outcomeSuccesses: name: string -> distribution: SuccessDistribution -> trials: int array -> Step<unit>
    /// Predict a number of new counts with no known upper limit.
    val outcomeCounts: name: string -> distribution: CountDistribution -> count: int -> Step<unit>

    /// Predict new rows of a regression.
    val outcome: name: string -> spec: RegressionSpec -> rows: PredictionRows -> beta: CoefficientExpr -> Step<unit>
    /// Predict new rows of a regression for fitted and new groups. Map each effect to the rows with ForPrediction first.
    /// Each new group gets one deviation per draw. Simulate, or call PredictExpectedWithNewGroups on the model for the
    /// means. The rows cannot hold an additional predictor or fitted group effects.
    val outcomeWithNewGroups:
        name: string ->
        spec: RegressionSpec ->
        rows: PredictionRows ->
        beta: CoefficientExpr ->
        groups: PredictiveGroup array ->
            Step<unit>
