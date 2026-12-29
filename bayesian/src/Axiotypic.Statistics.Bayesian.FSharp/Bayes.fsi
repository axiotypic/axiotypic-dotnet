// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.FSharp

open System
open System.Numerics
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Bayesian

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
    /// Declare a component for each item, in order, and return the results in that order. Copies the items.
    val traverse: declare: ('T -> Step<'U>) -> items: 'T seq -> Step<'U array>

/// Sequential construction of a graph. Each bind evaluates its declaration once.
[<Sealed>]
type BayesBuilder =
    member Bind: Step<'T> * ('T -> Step<'U>) -> Step<'U>
    member Return: 'T -> Step<'T>
    member ReturnFrom: Step<'T> -> Step<'T>
    member Zero: unit -> Step<unit>
    member Delay: (unit -> Step<'T>) -> Step<'T>
    member Combine: Step<unit> * Step<'T> -> Step<'T>
    /// Run the body for each item, in order. Use Step.traverse to keep the results.
    member For: items: 'T seq * body: ('T -> Step<unit>) -> Step<unit>

/// Options for the likelihood of a regression. The observation step copies the array when created.
[<NoEquality; NoComparison>]
type ObservationOptions =
    {
        /// The standard deviation of a Gaussian response. Counts have none.
        StandardDeviation: Expr option
        /// Deviations of your own to add to the linear predictor, one for all rows or one for each.
        AdditionalPredictor: Expr option
        /// One group effect for each varying block of the specification, in the same order.
        Varying: GroupEffect array
    }

    /// No Gaussian scale, extra predictor or group effects.
    static member Default: ObservationOptions

/// Options for one set of regression prediction rows. The outcome step copies the arrays when created.
[<NoEquality; NoComparison>]
type OutcomeOptions =
    {
        Offset: Offset option
        Trials: int array
        StandardDeviation: Expr option
        AdditionalPredictor: Expr option
        Varying: GroupEffect array
    }

    /// No offset, trials, Gaussian scale, extra predictor or group effects.
    static member Default: OutcomeOptions

/// Construct Bayesian models on the shared graph.
[<AutoOpen>]
module ModelProgram =
    /// A computation expression for a model or a reusable component.
    val bayes: BayesBuilder
    /// Construct a fresh graph and run a complete program at its root.
    val build: program: Step<unit> -> Model
    /// Construct a fresh graph and return it with the result of the program, such as expressions for a later prediction.
    val buildWith: program: Step<'T> -> struct (Model * 'T)
    /// Qualify a component's declarations with one name segment.
    val scope: name: string -> program: Step<'T> -> Step<'T>

    /// A scalar with a flat prior. The model cannot draw from the prior.
    val freeParameter: name: string -> Step<Expr>
    /// A vector with a flat prior. The model cannot draw from the prior.
    val freeParameterOn: name: string -> dimension: Dimension -> Step<Expr>
    /// Add a scalar log factor to the shared target. This prevents prior sampling.
    val addLogDensity: factor: Expr -> Step<unit>

    /// One value with any continuous prior, such as HalfNormal 1.0. The inputs of the prior can depend on other parameters.
    val parameter: name: string -> prior: RealDistribution -> Step<Expr>
    /// Independent values on a named dimension. Each input of the prior has one value for all of them or one for each.
    val parameterOn: name: string -> dimension: Dimension -> prior: RealDistribution -> Step<Expr>
    /// A value per fitted group, in key order.
    val parameterBy: name: string -> groups: GroupIndex -> prior: RealDistribution -> Step<Expr>
    /// Record a derived expression on each draw and return it.
    val deterministic: name: string -> value: Expr -> Step<Expr>
    /// Register a likelihood with any continuous distribution for a snapshot of an array.
    val observeValues: name: string -> distribution: RealDistribution -> observed: float array -> Step<unit>

    /// Register one log probability or log density per row, including all constants. Copies the observations.
    /// This supports scoring and prior sampling. Simulation and expected responses need a distribution.
    val observeLogLikelihoods:
        name: string -> terms: Expr -> kind: LikelihoodKind -> observed: float array -> Step<unit>

    /// Copy a matrix and give each row one joint normal likelihood. NaN marks a missing measurement.
    val observeMultivariateNormal: name: string -> distribution: MultivariateNormal -> observed: float[,] -> Step<unit>

    /// Register a likelihood with any continuous distribution for a snapshot of an array of any number type.
    /// The values become floats, which can round, for example a large int64 or a decimal.
    val observeNumeric:
        name: string -> distribution: RealDistribution -> observed: 'T array -> Step<unit>
            when 'T: struct and 'T: (new: unit -> 'T) and 'T :> ValueType and 'T :> INumberBase<'T>

    /// Register counts of successes in known numbers of trials. The distribution is a BetaBinomial, or a Binomial whose
    /// probability is any expression.
    val observeSuccesses: name: string -> distribution: SuccessDistribution -> counts: BinomialResponse -> Step<unit>

    /// Copy one positive shape expression per category, in the order of the counts.
    val dirichletMultinomial: shapes: Expr array -> DirichletMultinomial

    /// Register one observation for each row of category counts, including rows with no trials.
    val observeCategories:
        name: string -> distribution: DirichletMultinomial -> counts: MultinomialResponse -> Step<unit>

    /// Register counts with no known upper limit. Use Poisson or NegativeBinomial.
    val observeCounts: name: string -> distribution: CountDistribution -> counts: PoissonResponse -> Step<unit>

    /// Copy exact counts and inclusive ranges for Poisson or NegativeBinomial. Each row contributes one log probability.
    /// Simulate returns full counts.
    val observeCountRanges: name: string -> distribution: CountDistribution -> counts: CountRange array -> Step<unit>

    /// One coefficient for each column of a design, with any continuous prior.
    val coefficients: name: string -> schema: DesignSchema -> prior: RealDistribution -> Step<CoefficientExpr>
    /// Assign scalar priors to columns from this schema in any order. Copies the assignments. A column can occur once.
    /// Supply a default for all omitted columns or use None to require a prior for every column.
    val coefficientsByColumn:
        name: string ->
        schema: DesignSchema ->
        priors: (DesignColumn * RealDistribution) array ->
        defaultPrior: RealDistribution option ->
            Step<CoefficientExpr>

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

    /// Register the likelihood of a regression with any of the options together. A Gaussian response needs a standard
    /// deviation, and a specification with varying blocks needs its group effects.
    val observeWith:
        name: string -> spec: RegressionSpec -> beta: CoefficientExpr -> options: ObservationOptions -> Step<unit>

    /// Predict continuous values without adding observations.
    val outcomeValues: name: string -> distribution: RealDistribution -> count: int -> Step<unit>

    /// Predict complete normal rows without adding observations. Predictions list the values in row order.
    val outcomeMultivariateNormal: name: string -> distribution: MultivariateNormal -> count: int -> Step<unit>

    /// Predict counts of successes. The step copies the trial counts at creation.
    val outcomeSuccesses: name: string -> distribution: SuccessDistribution -> trials: int array -> Step<unit>

    /// Predict category counts in row order. The step copies the trial totals at creation.
    val outcomeCategories: name: string -> distribution: DirichletMultinomial -> trials: int array -> Step<unit>

    /// Predict counts with no known upper limit.
    val outcomeCounts: name: string -> distribution: CountDistribution -> count: int -> Step<unit>

    /// Predict on rows encoded with the training schema. Supply trials for binomial rows, a standard deviation
    /// for Gaussian rows, and fresh offsets and mapped group effects when the specification uses them.
    val outcome:
        name: string ->
        spec: RegressionSpec ->
        rows: DesignMatrix ->
        beta: CoefficientExpr ->
        options: OutcomeOptions ->
            Step<unit>
