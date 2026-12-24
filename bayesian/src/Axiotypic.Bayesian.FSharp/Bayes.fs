// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian.FSharp

open System
open System.Numerics
open Axiotypic.Modeling
open Axiotypic.Bayesian

[<Sealed>]
type Step<'T> internal (run: ModelScope -> 'T) =
    member internal _.Run(context) = run context

[<RequireQualifiedAccess>]
module Step =
    let ofFunc (componentFn: Func<ModelScope, 'T>) =
        ArgumentNullException.ThrowIfNull(componentFn)
        Step componentFn.Invoke

    let toFunc (step: Step<'T>) = Func<ModelScope, 'T>(step.Run)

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

[<AutoOpen>]
module ModelProgram =
    let bayes = BayesBuilder()

    let build (program: Step<unit>) =
        let model = Model()
        program.Run(model.Root)
        model

    let scope name (program: Step<'T>) = Step(fun context -> program.Run(context.Scope(name)))

    let parameter name prior = Step(fun context -> context.Parameter(name, prior))
    let parameterOn name dimension prior = Step(fun context -> context.Parameter(name, prior, dimension))
    let parameterBy name groups prior = Step(fun context -> context.Parameter(name, prior, Dimension.ForGroups(groups)))
    let deterministic name value = Step(fun context -> context.Deterministic(name, value))

    let observeValues name (likelihood: RealDistribution) (observed: float array) =
        let data = Array.copy observed
        Step(fun context -> context.Observe(name, likelihood, ReadOnlySpan<float>(data)))

    let observeNumeric name (likelihood: RealDistribution) (observed: 'T array) =
        let data = Array.copy observed
        Step(fun context -> context.Observe<'T>(name, likelihood, ReadOnlySpan<'T>(data)))

    let observeBetaBinomial name (likelihood: BetaBinomial) (counts: BinomialResponse) =
        Step(fun context -> context.Observe(name, likelihood, counts))

    let observeBinomial name (likelihood: BinomialLikelihood) (counts: BinomialResponse) =
        Step(fun context -> context.Observe(name, likelihood, counts))

    let observeNegativeBinomial name (likelihood: NegativeBinomial) (counts: PoissonResponse) =
        Step(fun context -> context.Observe(name, likelihood, counts))

    let outcomeNegativeBinomial name (distribution: NegativeBinomial) count =
        Step(fun context -> context.Outcome(name, distribution, count))

    let coefficients name schema prior = Step(fun context -> context.Coefficients(name, schema, prior))
    let designColumn design column = Functions.DesignColumn(design, column)
    let byRow groups effect = Functions.ByRow(groups, effect)
    let correlationMatrix name order prior = Step(fun context -> context.CorrelationMatrix(name, order, prior))
    let groupEffects name block prior = Step(fun context -> context.GroupEffects(name, block, prior))

    let observe name (spec: RegressionSpec) beta = Step(fun context -> context.Observe(name, spec, beta))

    let observeWithEffects name spec beta delta =
        Step(fun context -> context.Observe(name, spec, beta, additionalPredictor = delta))

    let observeGaussian name spec beta sd =
        Step(fun context -> context.Observe(name, spec, beta, standardDeviation = sd))

    let observeGaussianWithEffects name spec beta sd delta =
        Step(fun context -> context.Observe(name, spec, beta, standardDeviation = sd, additionalPredictor = delta))

    let observeMixed name spec beta (varying: GroupEffect array) =
        let effects = Array.copy varying
        Step(fun context -> context.Observe(name, spec, beta, varying = ReadOnlySpan<GroupEffect>(effects)))

    let observeGaussianMixed name spec beta sd (varying: GroupEffect array) =
        let effects = Array.copy varying
        Step(fun context ->
            context.Observe(name, spec, beta, varying = ReadOnlySpan<GroupEffect>(effects), standardDeviation = sd))
