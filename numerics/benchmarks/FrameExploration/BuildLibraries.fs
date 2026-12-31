// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module BuildLibraries

open System.IO

// Publish beside the samples, which already ignore that directory.
let private samples = Path.GetFullPath(Path.Combine(__SOURCE_DIRECTORY__, "../../samples"))
Sample.publish samples "Axiotypic.DataFrames.FSharp"
Sample.publish samples "Axiotypic.Statistics"
