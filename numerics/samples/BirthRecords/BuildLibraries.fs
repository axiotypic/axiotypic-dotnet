// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module BuildLibraries

open System.IO

Sample.publish (Path.GetFullPath(Path.Combine(__SOURCE_DIRECTORY__, ".."))) "Axiotypic.DataFrames.Import"
