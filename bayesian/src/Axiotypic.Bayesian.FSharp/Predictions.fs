// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian.FSharp

open System
open Axiotypic.Modeling
open Axiotypic.Bayesian

[<Sealed>]
type PredictionRows(design: DesignMatrix, ?trials: int array, ?offset: Offset) =
    let trials = trials |> Option.map Array.copy |> Option.defaultValue [||]
    member internal _.Design = design
    member internal _.Trials = trials
    member internal _.Offset = Option.toObj offset

[<AutoOpen>]
module PredictionProgram =
    let private step (declare: ModelScope -> 'T) = Step.ofFunc (Func<ModelScope, 'T>(declare))

    let freeParameter name = step (fun context -> context.Parameter(name))
    let freeParameterOn name (dimension: Dimension) = step (fun context -> context.Parameter(name, dimension))
    let addLogDensity factor = step (fun context -> context.AddLogDensity(factor))

    let outcomeValues name (distribution: RealDistribution) count =
        step (fun context -> context.Outcome(name, distribution, count))

    let outcomeBinomial name (distribution: BinomialLikelihood) (trials: int array) =
        let counts = Array.copy trials
        step (fun context -> context.Outcome(name, distribution, ReadOnlySpan<int>(counts)))

    let outcomeBetaBinomial name (distribution: BetaBinomial) (trials: int array) =
        let counts = Array.copy trials
        step (fun context -> context.Outcome(name, distribution, ReadOnlySpan<int>(counts)))

    let private regression name spec (rows: PredictionRows) beta (sd: Expr | null) =
        step (fun context ->
            context.Outcome(name, spec, rows.Design, beta, rows.Offset, ReadOnlySpan<int>(rows.Trials), sd))

    let private mixed name spec (rows: PredictionRows) beta (sd: Expr | null) (varying: GroupEffect array) =
        let effects = Array.copy varying
        step (fun context ->
            context.Outcome(
                name,
                spec,
                rows.Design,
                beta,
                ReadOnlySpan<GroupEffect>(effects),
                rows.Offset,
                ReadOnlySpan<int>(rows.Trials),
                sd
            ))

    let outcome name spec rows beta = regression name spec rows beta null
    let outcomeGaussian name spec rows beta sd = regression name spec rows beta sd
    let outcomeMixed name spec rows beta varying = mixed name spec rows beta null varying
    let outcomeGaussianMixed name spec rows beta sd varying = mixed name spec rows beta sd varying

    let private withNewGroups name spec (rows: PredictionRows) beta (sd: Expr | null) (varying: PredictiveGroup array) =
        let effects = Array.copy varying
        step (fun context ->
            context.OutcomeWithNewGroups(
                name,
                spec,
                rows.Design,
                beta,
                ReadOnlySpan<PredictiveGroup>(effects),
                rows.Offset,
                ReadOnlySpan<int>(rows.Trials),
                sd
            ))

    let outcomeWithNewGroups name spec rows beta varying = withNewGroups name spec rows beta null varying
    let outcomeGaussianWithNewGroups name spec rows beta sd varying = withNewGroups name spec rows beta sd varying

    let observeDesign name (design: DesignMatrix) beta sd (observed: float array) =
        let data = Array.copy observed
        step (fun context -> context.Observe(name, design, beta, ReadOnlySpan<float>(data), sd))
