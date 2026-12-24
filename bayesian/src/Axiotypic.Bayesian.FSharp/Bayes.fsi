// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian.FSharp

open System
open System.Numerics
open Axiotypic.Modeling
open Axiotypic.Bayesian

/// A reusable declaration evaluated in a model scope when the program is built.
[<Sealed>]
type Step<'T>

/// Adapters for model components shared with C#.
[<RequireQualifiedAccess>]
module Step =
    /// Delay a component until the surrounding program runs.
    val ofFunc: componentFn: Func<ModelScope, 'T> -> Step<'T>
    /// Expose a component which a caller can invoke in its own scope.
    val toFunc: step: Step<'T> -> Func<ModelScope, 'T>

/// Sequential construction of a graph. Each bind evaluates its declaration once.
[<Sealed>]
type BayesBuilder =
    member Bind: Step<'T> * ('T -> Step<'U>) -> Step<'U>
    member Return: 'T -> Step<'T>
    member ReturnFrom: Step<'T> -> Step<'T>
    member Zero: unit -> Step<unit>
    member Delay: (unit -> Step<'T>) -> Step<'T>
    member Combine: Step<unit> * Step<'T> -> Step<'T>

/// Construct Bayesian models on the shared graph.
[<AutoOpen>]
module ModelProgram =
    /// A computation expression for a model or a reusable component.
    val bayes: BayesBuilder
    /// Construct a fresh graph and run a complete program at its root.
    val build: program: Step<unit> -> Model
    /// Qualify a component's declarations with one name segment.
    val scope: name: string -> program: Step<'T> -> Step<'T>

    /// A scalar Gaussian parameter.
    val parameter: name: string -> prior: Normal -> Step<Expr>
    /// Independent Gaussian parameters on a named dimension.
    val parameterOn: name: string -> dimension: Dimension -> prior: Normal -> Step<Expr>
    /// A parameter per fitted group, in key order.
    val parameterBy: name: string -> groups: GroupIndex -> prior: Normal -> Step<Expr>
    /// A positive scalar with a half-normal prior and the core log transform.
    val halfNormal: name: string -> scale: float -> Step<Expr>
    /// A positive scalar whose half-normal scale can depend on other parameters.
    val halfNormalExpr: name: string -> scale: Expr -> Step<Expr>
    /// Independent positive values on a named dimension, with a common or elementwise half-normal scale.
    val halfNormalOn: name: string -> dimension: Dimension -> scale: Expr -> Step<Expr>
    /// A positive value whose logarithm has a Gaussian prior with a fixed mean and standard deviation.
    val logNormal: name: string -> logMean: float -> logSd: float -> Step<Expr>
    /// A positive value with a log-normal prior whose inputs can depend on other parameters.
    val logNormalExpr: name: string -> logMean: Expr -> logSd: Expr -> Step<Expr>
    /// Independent positive values on a named dimension, with common or elementwise log-normal inputs.
    val logNormalOn: name: string -> dimension: Dimension -> logMean: Expr -> logSd: Expr -> Step<Expr>
    /// A value between 0 and 1 with a beta prior and fixed shapes.
    val beta: name: string -> alpha: float -> beta: float -> Step<Expr>
    /// A value between 0 and 1 with a beta prior whose shapes can depend on other parameters.
    val betaExpr: name: string -> alpha: Expr -> beta: Expr -> Step<Expr>
    /// Independent values between 0 and 1 on a named dimension, with common or elementwise shapes.
    val betaOn: name: string -> dimension: Dimension -> alpha: Expr -> beta: Expr -> Step<Expr>
    /// Record a derived expression on each draw and return it.
    val deterministic: name: string -> value: Expr -> Step<Expr>
    /// Register a Gaussian likelihood for a snapshot of an array.
    val observeValues: name: string -> likelihood: Normal -> observed: float array -> Step<unit>

    /// Register a Gaussian likelihood for a snapshot of an array of any number type.
    /// The values become floats, which can round, for example a large int64 or a decimal.
    val observeNumeric:
        name: string -> likelihood: Normal -> observed: 'T array -> Step<unit>
            when 'T: struct and 'T: (new: unit -> 'T) and 'T :> ValueType and 'T :> INumberBase<'T>

    /// Register a beta-binomial likelihood for counts of successes and trials.
    val observeBetaBinomial: name: string -> likelihood: BetaBinomial -> counts: BinomialResponse -> Step<unit>

    /// Register a binomial likelihood whose logit or probability is any expression.
    val observeBinomial: name: string -> likelihood: BinomialLikelihood -> counts: BinomialResponse -> Step<unit>

    /// Population coefficients in schema order.
    val coefficients: name: string -> schema: DesignSchema -> prior: Normal -> Step<CoefficientExpr>
    /// A constant expression for an encoded design column.
    val designColumn: design: DesignMatrix -> column: DesignColumn -> Expr
    /// Gather fitted group effects into observation order.
    val byRow: groups: GroupIndex -> effect: Expr -> Expr
    /// A correlation matrix with a joint LKJ prior.
    val correlationMatrix: name: string -> order: int -> prior: CorrelationPrior -> Step<CorrelationExpr>
    /// Declare the effects of one varying block.
    val groupEffects: name: string -> block: VaryingBlock -> prior: GaussianGroupPrior -> Step<GroupEffect>
    /// Register a binomial or Poisson likelihood.
    val observe: name: string -> spec: RegressionSpec -> beta: CoefficientExpr -> Step<unit>
    /// Add a hand-built deviation to the count model's linear predictor.
    val observeWithEffects: name: string -> spec: RegressionSpec -> beta: CoefficientExpr -> delta: Expr -> Step<unit>
    /// Register a Gaussian likelihood with a residual standard deviation.
    val observeGaussian: name: string -> spec: RegressionSpec -> beta: CoefficientExpr -> sd: Expr -> Step<unit>
    /// Add a hand-built deviation to the Gaussian mean.
    val observeGaussianWithEffects:
        name: string -> spec: RegressionSpec -> beta: CoefficientExpr -> sd: Expr -> delta: Expr -> Step<unit>
    /// Register a count likelihood with contributions in varying block order.
    val observeMixed:
        name: string -> spec: RegressionSpec -> beta: CoefficientExpr -> varying: GroupEffect array -> Step<unit>
    /// Register a Gaussian likelihood with contributions in varying block order.
    val observeGaussianMixed:
        name: string ->
        spec: RegressionSpec ->
        beta: CoefficientExpr ->
        sd: Expr ->
        varying: GroupEffect array ->
            Step<unit>
