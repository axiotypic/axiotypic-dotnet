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

let save (fit: MixedModelFit) path =
    use file = File.Create path
    fit.Save(file, includeKenwardRoger = true)

let load path =
    use file = File.OpenRead path
    GeneralizedLinearMixedModel.Load file

// Each design has only an intercept, so a row count is enough.
let predictSchools (loaded: MixedModelFit) (schools: int array) =
    let effects = loaded.Varying[0]
    let keys = (effects.Groups :?> GroupIndex<int>).Map(ReadOnlySpan schools)
    let known = effects.ForRows(effects.Schema.Transform schools.Length, keys)
    loaded.PredictMean(loaded.Schema.Transform schools.Length, ReadOnlySpan [| known |])

let score = Series.Create([| 0.; 1.; 2.; 2.; 3.; 4.; 4.; 5.; 6.; 6.; 7.; 8. |], name = "score")
let ids = Array.init 12 (fun i -> 1 + i / 3)
let school = Series.Create(ids, name = "school", categories = CategorySet<int>([| 1; 2; 3; 4 |]))
let fit = GeneralizedLinearMixedModel.Fit(Gaussian(score).On(Intercept + Varying(Intercept, school))).GetFitOrThrow()

let folder = Directory.CreateTempSubdirectory()

try
    use page = new ConsoleContentWriter(Console.Out)
    let path = Path.Combine(folder.FullName, "mixed.fit")
    save fit path
    let loaded = load path
    let means = predictSchools loaded [| 4; 1 |]
    let newSchool = loaded.PredictPopulationMean(loaded.Schema.Transform 1)
    let usual = loaded.GetCoefficientTest 0
    let adjusted = loaded.KenwardRoger.GetCoefficientTest 0
    page.WriteLineFormat $"School 4: {means[0]:F2}, school 1: {means[1]:F2}"
    page.WriteLineFormat $"A new school: {newSchool[0]:F2}"
    page.WriteLineFormat $"Degrees of freedom for the mean: {usual.DegreesOfFreedom:F2}"
    page.WriteLineFormat $"With the Kenward-Roger adjustment: {adjusted.DegreesOfFreedom:F2}"
finally
    folder.Delete(recursive = true)
