// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module BuildLibraries

open System.IO

let samples = Path.GetFullPath(Path.Combine(__SOURCE_DIRECTORY__, ".."))
Sample.publish samples "../../causal/src/Axiotypic.Causal"
Sample.publish samples "../../numerics/src/Axiotypic.Statistics.Regression"
Sample.publish samples "../../plot/src/Axiotypic.Plot"
