// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian.FSharp

open System
open Axiotypic.Modeling
open Axiotypic.Bayesian

[<Sealed>]
type PredictionRows
    (
        design: DesignMatrix,
        ?trials: int array,
        ?offset: Offset,
        ?standardDeviation: Expr,
        ?additionalPredictor: Expr,
        ?varying: GroupEffect array
    ) =
    let trials = trials |> Option.map Array.copy |> Option.defaultValue [||]
    let varying = varying |> Option.map Array.copy |> Option.defaultValue [||]
    member internal _.Design = design
    member internal _.Trials = trials
    member internal _.Offset = Option.toObj offset
    member internal _.StandardDeviation = Option.toObj standardDeviation
    member internal _.AdditionalPredictor = Option.toObj additionalPredictor
    member internal _.Varying = varying

[<AutoOpen>]
module PredictionProgram =
    let private step (declare: ModelScope -> 'T) = Step.ofFunc (Func<ModelScope, 'T>(declare))

    let freeParameter name = step (fun context -> context.FreeParameter(name))
    let freeParameterOn name (dimension: Dimension) = step (fun context -> context.FreeParameter(name, dimension))
    let addLogDensity factor = step (fun context -> context.AddLogDensity(factor))

    let outcomeValues name (distribution: RealDistribution) count =
        step (fun context -> context.Outcome(name, distribution, count))

    let outcomeSuccesses name (distribution: SuccessDistribution) (trials: int array) =
        let counts = Array.copy trials
        step (fun context -> context.Outcome(name, distribution, ReadOnlySpan<int>(counts)))

    let outcomeCounts name (distribution: CountDistribution) (count: int) =
        step (fun context -> context.Outcome(name, distribution, count))

    let outcome name spec (rows: PredictionRows) beta =
        step (fun context ->
            context.Outcome(
                name,
                spec,
                rows.Design,
                beta,
                rows.Offset,
                ReadOnlySpan<int>(rows.Trials),
                rows.StandardDeviation,
                rows.AdditionalPredictor,
                rows.Varying
            ))

    let outcomeWithNewGroups name spec (rows: PredictionRows) beta (groups: PredictiveGroup array) =
        if not (isNull rows.AdditionalPredictor) || rows.Varying.Length > 0 then
            invalidArg
                (nameof rows)
                "A prediction for new groups takes all group effects in its last argument, and no additional predictor."
        let effects = Array.copy groups
        step (fun context ->
            context.OutcomeWithNewGroups(
                name,
                spec,
                rows.Design,
                beta,
                ReadOnlySpan<PredictiveGroup>(effects),
                rows.Offset,
                ReadOnlySpan<int>(rows.Trials),
                rows.StandardDeviation
            ))
