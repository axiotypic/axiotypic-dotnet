// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module BuildLibraries

open System.IO

let samples = Path.GetFullPath(Path.Combine(__SOURCE_DIRECTORY__, ".."))
Sample.publish samples "Axiotypic.MachineLearning.Modeling"
Sample.publish samples "../../numerics/src/Axiotypic.DataFrames.Csv"
