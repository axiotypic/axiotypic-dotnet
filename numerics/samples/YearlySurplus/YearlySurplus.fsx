#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../BuildForecasting.fsx"
#load "../ForecastingReferences.fsx"

open System
open Axiotypic.Content
open Axiotypic.DataFrames
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics
open Axiotypic.Statistics.Distributions
open Axiotypic.Statistics.Forecasting

// Invented monthly income in thousands of dollars. Each line runs from January through December.
let history =
    Array.concat
        [
            [| 361.; 365.; 405.; 391.; 415.; 386.; 341.; 349.; 427.; 434.; 451.; 486. |]
            [| 367.; 388.; 433.; 419.; 446.; 417.; 377.; 383.; 451.; 453.; 488.; 521. |]
            [| 404.; 414.; 454.; 446.; 455.; 426.; 392.; 376.; 455.; 449.; 483.; 518. |]
            [| 387.; 406.; 453.; 434.; 463.; 436.; 394.; 392.; 480.; 481.; 497.; 513. |]
        ]
    |> Series.Create
let method = Forecasters.Structural(Trend.Linear, season = 12, levelVariance = 16., measurementVariance = 36.)
let year = method.Fit(history).Forecast(horizon = 12).Total

// In this model the total is normal. Its own range already allows for months that move together.
let struct (low, high) = year.GetInterval 0.90
let income = NormalDistribution.FromInterval(low, high, level = 0.90)

// Running costs have a low, a likely and a high estimate. Repairs should be from 100 to 400 in 90% of years.
let running = TriangularDistribution(low = 4800., mode = 5000., high = 5400.)
let repairs = LogNormalDistribution.FromInterval(lower = 100., upper = 400., level = 0.90)

// Each input has its own stream of random numbers, so changing one input leaves the draws of the others as they were.
let simulate (income: ContinuousDistribution) (running: ContinuousDistribution) (repairs: ContinuousDistribution) =
    let years = 100_000
    let incomes = income.Sample(years, Philox(seed = 42, stream = 0u))
    let runnings = running.Sample(years, Philox(seed = 42, stream = 1u))
    let repairBills = repairs.Sample(years, Philox(seed = 42, stream = 2u))
    Array.map3 (fun income running repairs -> income - running - repairs) incomes runnings repairBills |> Series.Create

let surplus = simulate income running repairs

let parts =
    [
        "Income", income.Mean, income.StandardDeviation
        "Running costs", running.Mean, running.StandardDeviation
        "Repairs", repairs.Mean, repairs.StandardDeviation
        "Surplus, exact",
        income.Mean - running.Mean - repairs.Mean,
        sqrt (income.Variance + running.Variance + repairs.Variance)
        "Surplus, simulated", surplus.Mean<float>(), sqrt (surplus.Variance<float>())
    ]

// Each case after the first changes one input and keeps the other two.
let cases =
    [
        "As planned", surplus
        "Income 5% lower",
        simulate (NormalDistribution(0.95 * income.Mean, 0.95 * income.StandardDeviation)) running repairs
        "Running costs up to 5800",
        simulate income (TriangularDistribution(low = 4800., mode = 5000., high = 5800.)) repairs
        "Repairs twice as high",
        simulate income running (LogNormalDistribution.FromInterval(lower = 200., upper = 800., level = 0.90))
    ]

let deficits (years: Series<float>) = years |> Seq.averageBy (fun value -> if value < 0. then 1. else 0.)

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteTable(
        parts,
        ContentColumn("Amount", fun (name, _, _) -> name),
        ContentColumn("Mean", (fun (_, mean, _) -> mean), Format = "F1"),
        ContentColumn("Standard deviation", (fun (_, _, deviation) -> deviation), Format = "F1")
    )
    page.WriteTable(
        cases,
        ContentColumn("Case", fun (name, _) -> name),
        ContentColumn("Mean", (fun (_, years: Series<float>) -> years.Mean<float>()), Format = "F0"),
        ContentColumn("Lower", (fun (_, years: Series<float>) -> years.Quantile<float>(0.05)), Format = "F0"),
        ContentColumn("Upper", (fun (_, years: Series<float>) -> years.Quantile<float>(0.95)), Format = "F0"),
        ContentColumn("Deficits", (fun (_, years) -> deficits years), Format = "P0")
    )
    page.WriteLine "90% of the simulated years are between Lower and Upper. Deficits is the share of years below zero."
