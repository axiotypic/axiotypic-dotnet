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

    /// One value with any continuous prior, such as HalfNormal 1.0. The inputs of the prior can depend on other parameters.
    val parameter: name: string -> prior: RealDistribution -> Step<Expr>
    /// Independent values on a named dimension. Each input of the prior has one value for all of them or one for each.
    val parameterOn: name: string -> dimension: Dimension -> prior: RealDistribution -> Step<Expr>
    /// A value per fitted group, in key order.
    val parameterBy: name: string -> groups: GroupIndex -> prior: RealDistribution -> Step<Expr>
    /// Record a derived expression on each draw and return it.
    val deterministic: name: string -> value: Expr -> Step<Expr>
    /// Register a likelihood with any continuous distribution for a snapshot of an array.
    val observeValues: name: string -> likelihood: RealDistribution -> observed: float array -> Step<unit>

    /// Register a likelihood with any continuous distribution for a snapshot of an array of any number type.
    /// The values become floats, which can round, for example a large int64 or a decimal.
    val observeNumeric:
        name: string -> likelihood: RealDistribution -> observed: 'T array -> Step<unit>
            when 'T: struct and 'T: (new: unit -> 'T) and 'T :> ValueType and 'T :> INumberBase<'T>

    /// Register a beta-binomial likelihood for counts of successes and trials.
    val observeBetaBinomial: name: string -> likelihood: BetaBinomial -> counts: BinomialResponse -> Step<unit>

    /// Register a binomial likelihood whose logit or probability is any expression.
    val observeBinomial: name: string -> likelihood: BinomialLikelihood -> counts: BinomialResponse -> Step<unit>

    /// Register a negative binomial likelihood for counts of events that vary more than a Poisson allows.
    val observeNegativeBinomial: name: string -> likelihood: NegativeBinomial -> counts: PoissonResponse -> Step<unit>
    /// Declare new rows with a negative binomial distribution, without adding evidence.
    val outcomeNegativeBinomial: name: string -> distribution: NegativeBinomial -> count: int -> Step<unit>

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
