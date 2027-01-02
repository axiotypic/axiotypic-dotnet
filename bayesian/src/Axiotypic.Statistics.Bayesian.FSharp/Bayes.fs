// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.FSharp

open System
open System.Numerics
open System.Numerics.Tensors
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Bayesian

[<Sealed>]
type Step<'T> internal (run: ModelScope -> 'T) =
    member internal _.Run(context) = run context

[<RequireQualifiedAccess>]
module Step =
    let ofFunc (componentFn: Func<ModelScope, 'T>) =
        ArgumentNullException.ThrowIfNull(componentFn)
        Step componentFn.Invoke

    let toFunc (step: Step<'T>) = Func<ModelScope, 'T>(step.Run)

    let traverse (declare: 'T -> Step<'U>) (items: 'T seq) =
        let data = Arguments.required "items" items |> Seq.toArray
        Step(fun context -> data |> Array.map (fun item -> (declare item).Run(context)))

[<Sealed>]
type BayesBuilder internal () =
    member _.Bind(first: Step<'T>, next: 'T -> Step<'U>) =
        Step(fun context ->
            let value = first.Run(context)
            (next value).Run(context))

    member _.Return(value) = Step(fun _ -> value)
    member _.ReturnFrom(step: Step<'T>) = step
    member _.Zero() = Step(ignore)
    member _.Delay(body: unit -> Step<'T>) = Step(fun context -> (body ()).Run(context))

    member _.Combine(first: Step<unit>, second: Step<'T>) =
        Step(fun context ->
            first.Run(context)
            second.Run(context))

    member _.For(items: 'T seq, body: 'T -> Step<unit>) =
        let data = Arguments.required "items" items
        Step(fun context ->
            for item in data do
                (body item).Run(context))

[<NoEquality; NoComparison>]
type ObservationOptions =
    {
        StandardDeviation: Expr option
        AdditionalPredictor: Expr option
        Varying: GroupEffect array
    }

    static member Default = { StandardDeviation = None; AdditionalPredictor = None; Varying = [||] }

[<NoEquality; NoComparison>]
type OutcomeOptions =
    {
        Offset: Offset option
        Trials: int array
        StandardDeviation: Expr option
        AdditionalPredictor: Expr option
        Varying: GroupEffect array
    }

    static member Default =
        { Offset = None; Trials = [||]; StandardDeviation = None; AdditionalPredictor = None; Varying = [||] }

[<AutoOpen>]
module ModelProgram =
    let bayes = BayesBuilder()

    let buildWith (program: Step<'T>) =
        let model = Model()
        let result = program.Run(model.Root)
        struct (model, result)

    let build (program: Step<unit>) =
        let struct (model, ()) = buildWith program
        model

    let scope name (program: Step<'T>) = Step(fun context -> program.Run(context.Scope(name)))

    let freeParameter name = Step(fun context -> context.FreeParameter(name))
    let freeParameterOn name dimension = Step(fun context -> context.FreeParameter(name, dimension))
    let addLogDensity factor = Step(fun context -> context.AddLogDensity(factor))

    let parameter name prior = Step(fun context -> context.Parameter(name, prior))
    let parameterOn name dimension prior = Step(fun context -> context.Parameter(name, prior, dimension))
    let parameterBy name groups prior = Step(fun context -> context.Parameter(name, prior, Dimension.ForGroups(groups)))

    let parameterWith name prior (coordinates: ParameterCoordinates) =
        Step(fun context -> context.Parameter(name, prior, null, coordinates))

    let parameterOnWith name dimension prior (coordinates: ParameterCoordinates) =
        Step(fun context -> context.Parameter(name, prior, dimension, coordinates))

    let parameterByWith name groups prior (coordinates: ParameterCoordinates) =
        Step(fun context -> context.ParameterBy(name, prior, groups, coordinates))

    let deterministic name value = Step(fun context -> context.Deterministic(name, value))

    let observeValues name (distribution: RealDistribution) (observed: float array) =
        let data = Arguments.copy "observed" observed
        Step(fun context -> context.Observe(name, distribution, ReadOnlySpan<float>(data)))

    let observeLogLikelihoods name terms kind (observed: float array) =
        let data = Arguments.copy "observed" observed
        Step(fun context -> context.ObserveLogLikelihoods(name, terms, kind, ReadOnlySpan data))

    let observeLogLikelihoodsWithTrials name terms kind (observed: float array) (trials: int array) =
        let data = Arguments.copy "observed" observed
        let totals = Arguments.copy "trials" trials
        Step(fun context ->
            // The core reads an empty span as no trial counts, so it would drop them without an error.
            if Array.isEmpty totals then
                raise (ArgumentException("Supply one trial count per row, for at least one row.", "trials"))
            context.ObserveLogLikelihoods(name, terms, kind, ReadOnlySpan data, ReadOnlySpan totals))

    let observeMultivariateNormal name (distribution: MultivariateNormal) (observed: float[,]) =
        let data = Array2D.copy (Arguments.required "observed" observed)
        Step(fun context -> context.Observe(name, distribution, ReadOnlyTensorSpan<float>(data)))

    let observeNumeric name (distribution: RealDistribution) (observed: 'T array) =
        let data = Arguments.copy "observed" observed
        Step(fun context -> context.Observe<'T>(name, distribution, ReadOnlySpan<'T>(data)))

    let observeSuccesses name (distribution: SuccessDistribution) (counts: BinomialResponse) =
        Step(fun context -> context.Observe(name, distribution, counts))

    let dirichlet shapes = Dirichlet(Arguments.required "shapes" shapes |> Array.map DistributionInput.FromExpr)

    let proportions name dimension prior = Step(fun context -> context.Proportions(name, prior, dimension))

    let proportionsBy name groups dimension prior =
        Step(fun context -> context.ProportionsBy(name, prior, groups, dimension))

    let observeMultinomial name (distribution: Multinomial) (counts: MultinomialResponse) =
        Step(fun context -> context.Observe(name, distribution, counts))

    let outcomeMultinomial name (distribution: Multinomial) (trials: int array) =
        let data = Arguments.copy "trials" trials
        Step(fun context -> context.Outcome(name, distribution, ReadOnlySpan<int>(data)))

    let categorical predictors =
        Categorical(Arguments.required "predictors" predictors |> Array.map DistributionInput.FromExpr)

    let observeAnswers name (distribution: Categorical) (answers: UnorderedAnswers) =
        Step(fun context -> context.Observe(name, distribution, answers))

    let observeAnswerCounts name (distribution: Categorical) (labels: string array) (counts: MultinomialResponse) =
        let names = Arguments.copy "labels" labels
        Step(fun context -> context.Observe(name, distribution, names, counts))

    let dirichletMultinomial shapes =
        DirichletMultinomial(Arguments.required "shapes" shapes |> Array.map DistributionInput.FromExpr)

    let observeCategories name (distribution: DirichletMultinomial) (counts: MultinomialResponse) =
        Step(fun context -> context.Observe(name, distribution, counts))

    let observeCounts name (distribution: CountDistribution) (counts: PoissonResponse) =
        Step(fun context -> context.Observe(name, distribution, counts))

    let observeExactCounts name (distribution: CountDistribution) (counts: int array) =
        let data = Arguments.copy "counts" counts
        Step(fun context -> context.ObserveCounts(name, distribution, ReadOnlySpan<int>(data)))

    let observeValueRanges name (distribution: RealDistribution) (observed: ValueRange array) =
        let data = Arguments.copy "observed" observed
        Step(fun context -> context.Observe(name, distribution, ReadOnlySpan<ValueRange>(data)))

    let observeCountRanges name (distribution: CountDistribution) (counts: CountRange array) =
        let data = Arguments.copy "counts" counts
        Step(fun context -> context.Observe(name, distribution, ReadOnlySpan<CountRange>(data)))

    let coefficients name schema prior = Step(fun context -> context.Coefficients(name, schema, prior))

    let coefficientsWith name schema prior (coordinates: ParameterCoordinates) =
        Step(fun context -> context.Coefficients(name, schema, prior, coordinates))

    let coefficientsFromProbabilities name (prior: InducedPrior) =
        Step(fun context -> context.Coefficients(name, prior))

    let coefficientsByColumn
        name
        schema
        (priors: (DesignColumn * RealDistribution) array)
        (defaultPrior: RealDistribution option)
        =
        let assignments =
            Arguments.required "priors" priors |> Array.map (fun (column, prior) -> struct (column, prior))
        Step(fun context ->
            context.CoefficientsByColumn(name, schema, ReadOnlySpan assignments, Option.toObj defaultPrior))

    let designColumn design column = Functions.DesignColumn(design, column)
    let byRow groups effect = Functions.ByRow(groups, effect)
    let correlationMatrix name order prior = Step(fun context -> context.CorrelationMatrix(name, order, prior))
    let groupEffects name block prior = Step(fun context -> context.GroupEffects(name, block, prior))

    let groupEffectsWith name block prior (coefficients: CoefficientExpr) (coordinates: GroupCoordinates) =
        Step(fun context -> context.GroupEffects(name, block, prior, coefficients, coordinates))

    // The compiler copies these four into the caller, which cannot see the constructor of Step.
    let inline zeroSumEffects name dimension (scale: ^Scale) =
        let input = ((^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput) scale)
        Step.ofFunc (Func<ModelScope, Expr>(fun context -> context.ZeroSumEffects(name, input, dimension)))

    let inline zeroSumEffectsWith name dimension (scale: ^Scale) (coordinates: ZeroSumCoordinates) =
        let input = ((^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput) scale)
        Step.ofFunc (Func<ModelScope, Expr>(fun context -> context.ZeroSumEffects(name, input, dimension, coordinates)))

    let inline zeroSumTable name rows columns (scale: ^Scale) =
        let input = ((^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput) scale)
        Step.ofFunc (
            Func<ModelScope, ZeroSumEffectTable>(fun context -> context.ZeroSumTable(name, input, rows, columns))
        )

    let inline zeroSumTableWith name rows columns (scale: ^Scale) (coordinates: ZeroSumCoordinates) =
        let input = ((^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput) scale)
        Step.ofFunc (
            Func<ModelScope, ZeroSumEffectTable>(fun context ->
                context.ZeroSumTable(name, input, rows, columns, coordinates))
        )

    let observe name (spec: RegressionSpec) beta = Step(fun context -> context.Observe(name, spec, beta))

    let observeWithEffects name spec beta delta =
        Step(fun context -> context.Observe(name, spec, beta, additionalPredictor = delta))

    let observeGaussian name spec beta sd =
        Step(fun context -> context.Observe(name, spec, beta, standardDeviation = sd))

    let observeGaussianWithEffects name spec beta sd delta =
        Step(fun context -> context.Observe(name, spec, beta, standardDeviation = sd, additionalPredictor = delta))

    let observeMixed name spec beta (varying: GroupEffect array) =
        let effects = Arguments.copy "varying" varying
        Step(fun context -> context.Observe(name, spec, beta, varying = effects))

    let observeGaussianMixed name spec beta sd (varying: GroupEffect array) =
        let effects = Arguments.copy "varying" varying
        Step(fun context -> context.Observe(name, spec, beta, varying = effects, standardDeviation = sd))

    let observeWith name spec beta (options: ObservationOptions) =
        let effects = Arguments.copy "options.Varying" options.Varying
        Step(fun context ->
            context.Observe(
                name,
                spec,
                beta,
                ?standardDeviation = options.StandardDeviation,
                ?additionalPredictor = options.AdditionalPredictor,
                varying = effects
            ))

    let outcomeValues name (distribution: RealDistribution) count =
        Step(fun context -> context.Outcome(name, distribution, count))

    let outcomeMultivariateNormal name (distribution: MultivariateNormal) count =
        Step(fun context -> context.Outcome(name, distribution, count))

    let outcomeSuccesses name (distribution: SuccessDistribution) (trials: int array) =
        let totals = Arguments.copy "trials" trials
        Step(fun context -> context.Outcome(name, distribution, ReadOnlySpan<int>(totals)))

    let outcomeAnswers name (distribution: Categorical) (labels: string array) (count: int) =
        let names = Arguments.copy "labels" labels
        Step(fun context -> context.Outcome(name, distribution, names, count))

    let outcomeAnswerCounts name (distribution: Categorical) (labels: string array) (trials: int array) =
        let names = Arguments.copy "labels" labels
        let totals = Arguments.copy "trials" trials
        Step(fun context -> context.Outcome(name, distribution, names, ReadOnlySpan<int>(totals)))

    let outcomeCategories name (distribution: DirichletMultinomial) (trials: int array) =
        let totals = Arguments.copy "trials" trials
        Step(fun context -> context.Outcome(name, distribution, ReadOnlySpan<int>(totals)))

    let outcomeCounts name (distribution: CountDistribution) count =
        Step(fun context -> context.Outcome(name, distribution, count))

    let outcome name spec rows beta (options: OutcomeOptions) =
        let trials = Arguments.copy "options.Trials" options.Trials
        let effects = Arguments.copy "options.Varying" options.Varying
        Step(fun context ->
            context.Outcome(
                name,
                spec,
                rows,
                beta,
                ?offset = options.Offset,
                trials = ReadOnlySpan<int>(trials),
                ?standardDeviation = options.StandardDeviation,
                ?additionalPredictor = options.AdditionalPredictor,
                varying = effects
            ))
