// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Plot.FSharp.Tests.AssemblyTests

open System.Reflection
open Xunit

[<Fact>]
let ``Every public type is in the F# namespace`` () =
    let library = Assembly.Load "Axiotypic.Plot.FSharp"

    Assert.All(library.GetExportedTypes(), (fun exported -> Assert.Equal("Axiotypic.Plot.FSharp", exported.Namespace)))
