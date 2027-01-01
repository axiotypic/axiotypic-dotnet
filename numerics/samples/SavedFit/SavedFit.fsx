#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.IO
open Axiotypic.Content
open Axiotypic.DataFrames
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression
open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

let save (fit: RegressionFit) path =
    use file = File.Create path
    fit.Save file

let load path =
    use file = File.OpenRead path
    GeneralizedLinearModel.Load<GaussianFit> file

// Reduce a saved fit to what predictions need. The file does not name the column with the hours.
let reduce path =
    use file = File.OpenRead path
    let fit = GeneralizedLinearModel.Load<PoissonFit> file
    fit.ToPredictor(PredictorOptions(OffsetColumn = Col.Named<int>("hours"), IncludeCovariance = false))

let savePredictor (predictor: RegressionPredictor) path =
    use file = File.Create path
    predictor.Save file

// A service loads the small file. It needs only Axiotypic.Statistics.Modeling.
let loadPredictor path =
    use file = File.OpenRead path
    RegressionPredictor.Load file

let x = Series.Create([| -1.; 0.; 1. |], name = "x")
let y = Series.Create([| 2.; 3.; 6. |], name = "score")
let spec = Gaussian(y).On(Intercept + Effect x, offset = Offset.Fixed([| 1.; -1.; 2. |]))
let fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow()

// A fit of visits, with the hours at each site.
let records = DataFrame()
records.Add(Series.Create([| "a"; "b" |], name = "site", categories = CategorySet<string>([| "a"; "b" |])))
records.Add(Series.Create([| 4; 3 |], name = "hours"))
records.Add(Series.Create([| 2; 9 |], name = "events"))
let terms = Formula.Intercept + Formula.Categorical<string>("site")
let visits = Formula.Poisson("events").On(terms, offset = Formula.LogExposure<int>("hours"))
let visitsFit = GeneralizedLinearModel.FitPoisson(visits.Bind records).GetFitOrThrow()

let folder = Directory.CreateTempSubdirectory()

try
    use page = new ConsoleContentWriter(Console.Out)
    let path = Path.Combine(folder.FullName, "model.fit")
    save fit path
    let loaded = load path

    // Build new rows from the schema of the loaded fit.
    let later = DataFrame()
    later.Add(Series.Create([| 2. |], name = "x"))
    let rows = loaded.Schema.Transform later
    let mean = loaded.PredictMean(rows, Offset.Fixed([| 0. |]))[0]
    let slope = loaded.GetCoefficientTest 1
    page.WriteLineFormat $"Mean score at x = 2: {mean:F2}"
    page.WriteLineFormat $"Test of the slope: t = {slope.Statistic:F3}"
    page.WriteLineFormat $"Training rows: {fit.HasTrainingRows}, then {loaded.HasTrainingRows}"

    let visitsPath = Path.Combine(folder.FullName, "visits.fit")
    save visitsFit visitsPath
    let smallPath = Path.Combine(folder.FullName, "visits.predictor")
    savePredictor (reduce visitsPath) smallPath
    let perHour = (loadPredictor smallPath).Predict(records, PredictionScale.Rate)
    page.WriteLineFormat $"Visits per hour: {perHour[0]:F2} at site a, {perHour[1]:F2} at site b"
finally
    folder.Delete(recursive = true)
