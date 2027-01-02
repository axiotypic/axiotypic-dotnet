// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Figures of fitted models. The statistics come from Categorical and Regression, and Plot only draws them.
module Axiotypic.Plot.FSharp.Tests.ModelGallery

open System
open Axiotypic
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Axiotypic.Statistics.Categorical
open Axiotypic.Statistics.Distributions
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Tables
open Axiotypic.Statistics.Regression

let fitTable spec =
    match LogLinear.Fit spec with
    | :? TableFitResult.Regular as regular -> regular.Fit
    | _ -> failwith "The table has no regular fit."

let adjustedResiduals (fit: TableFit) = [| for cell in TableDiagnostics.From(fit).Series -> cell.AdjustedResidual |]

let residualQuantiles () =
    let machines = [| "A"; "B"; "C"; "D" |]
    let days = [| "Mon"; "Tue"; "Wed"; "Thu"; "Fri" |]
    let machine = TableAxis.Create("machine", machines)
    let day = TableAxis.Create("day", days)
    let counts =
        [| 19L; 24L; 17L; 22L; 21L; 14L; 18L; 15L; 20L; 12L; 25L; 23L; 28L; 21L; 43L; 16L; 13L; 19L; 17L; 15L |]
    let table = CountTable.Create([| machine; day |], counts)
    let terms = GeneratorSet.Maximal(Generator.Of machine, Generator.Of day)
    let residuals = LogLinearSpec.Create(table, terms, SamplingPlan.Poisson) |> fitTable |> adjustedResiduals
    let cells = Mark.qqPlot NormalDistribution.Standard residuals |> Mark.withKey "cells"

    let ranks = (cells |> Panel.single |> Figure.single |> Figure.prepare).GetTable "cells"
    let observed = Seq.toArray (ranks.Values<float> "observed")
    let name rank residual : string | null =
        let levels = table.GetCoordinates(ranks.SourceRows[rank][0])
        if abs residual > 2. then $"{machines[levels[0]]}, {days[levels[1]]}" else null
    let labels =
        Mark.text (Seq.toArray (ranks.Values<float> "theoretical")) observed (Array.mapi name observed)
        |> Mark.withTextPlacement TextPlacement.Left 6.
        |> Mark.withKey "names"
    let equal =
        Mark.line [| -3; 3 |] [| -3; 3 |]
        |> Mark.withKey "equal"
        |> Mark.withDashes LineDashes.Dashed
        |> Mark.withOpacity 0.5

    Panel.create [ equal; cells; labels ]
    |> Panel.withX (Axis.linearBetween (Range<int>(-3, 3)) |> Axis.withTitle "Standard normal quantile")
    |> Panel.withY (Axis.linearBetween (Range<int>(-3, 3)) |> Axis.withTitle "Adjusted residual")
    |> Figure.single
    |> Figure.withTitle "Residuals of defects by machine and day"

/// Draws every adjusted residual, so a cell without one is an error.
let cellQuantiles fit =
    adjustedResiduals fit |> Plots.qqPlot NormalDistribution.Standard |> Figure.single |> Figure.tryPrepare

let fitCurve (responses: int array) (link: MeanLink) =
    let logDoses = ReadOnlySpan(Array.map log [| 0.5; 1.; 2.; 4.; 8. |])
    let design = DesignMatrixBuilder().Intercept().Continuous("log dose", logDoses).Build()
    let response = Response.Binomial(ReadOnlySpan responses, trials = 20)
    Glm.Fit(GlmSpec.Create(design, response, link, VarianceLaw.Binomial)).GetFitOrThrow().Coefficients

let doseCurves () =
    let responses = [| 1; 4; 9; 15; 19 |]
    let curve (link: MeanLink) =
        let line = fitCurve responses link
        Mark.functionCurve (Range<float>(0.5, 8.)) 121 (fun dose -> link.GetMean(line[0] + line[1] * log dose))
    let shares = Mark.points [| 0.5; 1.; 2.; 4.; 8. |] [| for count in responses -> float count / 20. |]

    Panel.create
        [
            curve MeanLink.Logit |> Mark.withKey "logit" |> Mark.withTitle "Logit"
            curve MeanLink.Probit
            |> Mark.withKey "probit"
            |> Mark.withTitle "Probit"
            |> Mark.withDashes LineDashes.Dashed
            shares |> Mark.withKey "observed" |> Mark.withTitle "Observed"
        ]
    |> Panel.withX (Axis.linear |> Axis.withTitle "Dose")
    |> Panel.withY (Axis.linearBetween (Range<int>(0, 1)) |> Axis.withTitle "Probability of a response")
    |> Figure.single
    |> Figure.withTitle "Two curves for the same responses"
